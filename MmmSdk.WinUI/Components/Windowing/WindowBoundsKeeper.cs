using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using MmmSdk.Core.Components.Storage;
using MmmSdk.Core.Components.WindowPositions;
using MmmSdk.WinUI.Utilities;
using Windows.Graphics;

namespace MmmSdk.WinUI.Components.Windowing;

/// <summary>ウィンドウの位置と大きさを覚えて次の起動で復元する</summary>
/// <remarks>
/// 作ったときに保存した位置と大きさを復元する。
/// 保存が無いか、今のモニター構成で十分に見えない (画面外になる)ときは、既定の大きさにする。
/// そのときの位置は指定した初期位置にする。
/// 大きさは 100% を基準にした論理サイズ (DIP)で覚え、置くモニターの倍率に合わせる。
/// モニターを移って倍率が変わったときも、論理サイズを保つように大きさを直す。
/// Windows に任せると、倍率の比で大きさが変わり、縦横の比が崩れることがあるため。
/// 初期位置は <see cref="DefaultWindowPlacement"/> で、既定は Windows に任せる。
/// 位置・大きさが変わったら、動かし終わるのを待ってから (<see cref="SaveDelay"/>)保存する。
/// 最小化・最大化・非表示の間は保存しない。
/// 最小化の座標や、最大化の大きさを、復元の対象にしないため。
/// UI スレッドで <see cref="Attach"/> する。
/// ウィンドウに結び付いて動き、ウィンドウが閉じたら自分で後始末する。
/// 呼び出し側が持ち続けたり、破棄したりしなくてよい。
/// </remarks>
public sealed class WindowBoundsKeeper
{
    /// <summary>基準の DPI</summary>
    /// <remarks>100% の値</remarks>
    private const double BaseDpi = 96;

    /// <summary>復元する位置を「十分に見える」とみなす、ウィンドウ面積に対する見えている割合</summary>
    private const double VisibleRatio = 0.5;

    /// <summary>初期位置を作業領域の端から離す余白</summary>
    private const double ScreenMarginDip = 16;

    /// <summary>位置・大きさが変わってから保存するまでの待ち時間</summary>
    /// <remarks>動かしている間は保存しない</remarks>
    private static readonly TimeSpan SaveDelay = TimeSpan.FromSeconds(1);

    /// <summary>対象のウィンドウ</summary>
    private readonly Window _window;

    /// <summary>位置と大きさの保存・復元</summary>
    private readonly IWindowPositionService _positions;

    /// <summary>ウィンドウを区別するキー</summary>
    private readonly string _key;

    /// <summary>保存を遅らせるタイマー</summary>
    private readonly DispatcherQueueTimer _timer;

    /// <summary>覚えている幅</summary>
    /// <remarks>単位は DIP</remarks>
    private double _widthDip;

    /// <summary>覚えている高さ</summary>
    /// <remarks>単位は DIP</remarks>
    private double _heightDip;

    /// <summary>今のモニターの DPI</summary>
    /// <remarks>倍率が変わったことを知るために覚える</remarks>
    private int _dpi;

    /// <summary>こちらで指定した大きさ</summary>
    /// <remarks>指定した結果の大きさ変更を、利用者が大きさを変えたことと取り違えないために覚える</remarks>
    private SizeInt32 _appliedSize;

    /// <summary>倍率変更後の大きさ直しを予約済みか</summary>
    private bool _reapplyQueued;

    /// <summary>後始末を済ませたか</summary>
    private bool _disposed;

    /// <summary>位置と大きさを復元して変更の監視を始める</summary>
    /// <param name="window">対象のウィンドウ</param>
    /// <param name="positions">位置と大きさの保存・復元</param>
    /// <param name="key">ウィンドウを区別するキー</param>
    /// <param name="defaultWidthDip">
    /// 保存が無いときの幅
    /// 単位は論理サイズの DIP
    /// </param>
    /// <param name="defaultHeightDip">
    /// 保存が無いときの高さ
    /// 単位は論理サイズの DIP
    /// </param>
    /// <param name="defaultPlacement">保存が無いときの初期位置</param>
    /// <remarks>
    /// 戻り値は無い。
    /// ウィンドウのイベントの購読で生き続け、ウィンドウが閉じたら止まる。
    /// 最小の大きさは、<see cref="WindowExtensions.UseFixedPresenter"/> に DIP で渡す。
    /// </remarks>
    public static void Attach(Window window, IWindowPositionService positions, string key, double defaultWidthDip, double defaultHeightDip,
        DefaultWindowPlacement defaultPlacement = DefaultWindowPlacement.System)
        => _ = new WindowBoundsKeeper(window, positions, key, defaultWidthDip, defaultHeightDip, defaultPlacement);

    /// <summary>位置と大きさを復元して変更の監視を始める</summary>
    /// <param name="window">対象のウィンドウ</param>
    /// <param name="positions">位置と大きさの保存・復元</param>
    /// <param name="key">ウィンドウを区別するキー</param>
    /// <param name="defaultWidthDip">
    /// 保存が無いときの幅
    /// 単位は論理サイズの DIP
    /// </param>
    /// <param name="defaultHeightDip">
    /// 保存が無いときの高さ
    /// 単位は論理サイズの DIP
    /// </param>
    /// <param name="defaultPlacement">保存が無いときの初期位置</param>
    private WindowBoundsKeeper(Window window, IWindowPositionService positions, string key, double defaultWidthDip, double defaultHeightDip,
        DefaultWindowPlacement defaultPlacement)
    {
        _window = window;
        _positions = positions;
        _key = key;

        Restore(defaultWidthDip, defaultHeightDip, defaultPlacement);
        _dpi = CurrentDpi();
        _appliedSize = window.AppWindow.Size;

        _timer = window.DispatcherQueue.CreateTimer();
        _timer.Interval = SaveDelay;
        _timer.IsRepeating = false;
        _timer.Tick += OnTimerTick;
        window.AppWindow.Changed += OnChanged;
        window.Closed += OnClosed;
    }

    /// <summary>後始末をする</summary>
    /// <remarks>変更の監視とタイマーを止める</remarks>
    private void Detach()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;

        _timer.Stop();
        _timer.Tick -= OnTimerTick;
        _window.AppWindow.Changed -= OnChanged;
        _window.Closed -= OnClosed;
    }

    /// <summary>保存した位置と大きさを復元する</summary>
    /// <param name="defaultWidthDip">既定の幅 (DIP)</param>
    /// <param name="defaultHeightDip">既定の高さ (DIP)</param>
    /// <param name="defaultPlacement">既定の初期位置</param>
    /// <remarks>使えなければ既定の大きさにする</remarks>
    private void Restore(double defaultWidthDip, double defaultHeightDip, DefaultWindowPlacement defaultPlacement)
    {
        if (_positions.LoadBounds(_key) is { Width: > 0, Height: > 0 } saved
            && WindowPlacement.IsVisibleEnough(new RectInt32(saved.X, saved.Y, saved.Width, saved.Height), VisibleRatio))
        {
            // 先に位置だけ移す。保存した位置のモニターの倍率が作成時と違うと、移した時点で Windows が大きさを倍率の比で変えるため、
            // 大きさはそのあとに、置くモニターの倍率で指定し直す (MoveAndResize 1 回だと、倍率が違うモニターで大きさがずれる)
            _window.AppWindow.Move(new PointInt32(saved.X, saved.Y));
            var savedScale = _window.GetDpiScale();
            (_widthDip, _heightDip) = saved.SizeDip(savedScale);
            _window.AppWindow.MoveAndResize(new RectInt32(saved.X, saved.Y, ToPixels(_widthDip, savedScale), ToPixels(_heightDip, savedScale)));
            return;
        }

        var appWindow = _window.AppWindow;
        var workArea = DisplayArea.Primary.WorkArea;
        if (defaultPlacement == DefaultWindowPlacement.PrimaryBottomRight)
        {
            // 倍率は置くモニターのものを使うため、先に主モニターへ移す
            appWindow.Move(new PointInt32(workArea.X, workArea.Y));
        }

        var scale = _window.GetDpiScale();
        _widthDip = defaultWidthDip;
        _heightDip = defaultHeightDip;
        appWindow.Resize(new SizeInt32(ToPixels(defaultWidthDip, scale), ToPixels(defaultHeightDip, scale)));

        if (defaultPlacement == DefaultWindowPlacement.PrimaryBottomRight)
        {
            var margin = (int)Math.Round(ScreenMarginDip * scale);
            var position = new PointInt32(workArea.X + workArea.Width - appWindow.Size.Width - margin, workArea.Y + workArea.Height - appWindow.Size.Height - margin);
            appWindow.Move(WindowPlacement.ClampToWorkArea(position, appWindow.Size, workArea));
        }
    }

    /// <summary>位置・大きさが変わったら保存を遅らせて待つ</summary>
    /// <param name="sender">イベントの送信元</param>
    /// <param name="args">変更の情報</param>
    /// <remarks>動かしている間は待ち直す</remarks>
    private void OnChanged(AppWindow sender, AppWindowChangedEventArgs args)
    {
        if (!args.DidPositionChange && !args.DidSizeChange)
        {
            return;
        }

        var dpi = CurrentDpi();
        if (dpi != _dpi)
        {
            // 倍率が変わった。Windows が倍率の比で変えた大きさを、覚えている論理サイズに直す
            _dpi = dpi;
            QueueReapply();
        }
        else if (args.DidSizeChange && !_reapplyQueued && sender.Size != _appliedSize && sender.Presenter is not OverlappedPresenter { State: not OverlappedPresenterState.Restored })
        {
            // 利用者が大きさを変えた。最大化の間の大きさは覚えない
            // 倍率変更後の直しを待っている間は、Windows が変えた大きさなので覚えない
            var scale = dpi / BaseDpi;
            _widthDip = sender.Size.Width / scale;
            _heightDip = sender.Size.Height / scale;
            _appliedSize = sender.Size;
        }

        _timer.Stop();
        _timer.Start();
    }

    /// <summary>倍率変更後の大きさ直しを予約する</summary>
    /// <remarks>
    /// 倍率が変わった通知の処理の中で大きさを指定すると、そのあとで Windows が自分の大きさに上書きすることがあるため、処理を抜けてから直す。
    /// 動かしている間に何度も通知が来ても、直しは 1 回にまとめる。
    /// </remarks>
    private void QueueReapply()
    {
        if (_reapplyQueued)
        {
            return;
        }
        _reapplyQueued = true;
        _window.DispatcherQueue.TryEnqueue(() =>
        {
            _reapplyQueued = false;
            if (!_disposed)
            {
                ApplyDip();
            }
        });
    }

    /// <summary>覚えている論理サイズを今の倍率で反映する</summary>
    /// <remarks>最大化・最小化の間は、大きさを触らない。</remarks>
    private void ApplyDip()
    {
        var appWindow = _window.AppWindow;
        var scale = CurrentDpi() / BaseDpi;
        _dpi = CurrentDpi();

        if (appWindow.Presenter is OverlappedPresenter { State: not OverlappedPresenterState.Restored })
        {
            return;
        }

        _appliedSize = new SizeInt32(ToPixels(_widthDip, scale), ToPixels(_heightDip, scale));
        if (appWindow.Size != _appliedSize)
        {
            appWindow.Resize(_appliedSize);
        }
    }

    /// <summary>今のモニターの DPI</summary>
    /// <returns>100% が 96</returns>
    private int CurrentDpi() => (int)Math.Round(_window.GetDpiScale() * BaseDpi);

    /// <summary>論理サイズを物理ピクセルにする</summary>
    /// <param name="dip">論理サイズ</param>
    /// <param name="scale">倍率</param>
    /// <returns>物理ピクセル</returns>
    private static int ToPixels(double dip, double scale) => (int)Math.Round(dip * scale);

    /// <summary>動かし終わったら位置と大きさを保存する</summary>
    /// <param name="sender">イベントの送信元</param>
    /// <param name="args">イベントの情報</param>
    /// <remarks>
    /// 保存に失敗 (ロック・権限・ディスク)しても、位置と大きさが戻らないだけで、ウィンドウは使える。
    /// <c>async void</c> の例外は受け皿が無くアプリごと落ちるため、この失敗だけを受ける。
    /// 次の変更でやり直す。
    /// 設定を読めず保存できない状態では何もしない。
    /// 例外にならない。
    /// </remarks>
    private async void OnTimerTick(DispatcherQueueTimer sender, object args)
    {
        _timer.Stop();

        var appWindow = _window.AppWindow;
        if (!appWindow.IsVisible || appWindow.Presenter is OverlappedPresenter { State: not OverlappedPresenterState.Restored })
        {
            return;
        }

        var position = appWindow.Position;
        var size = appWindow.Size;
        try
        {
            await _positions.SaveBoundsAsync(_key, new WindowBounds(position.X, position.Y, size.Width, size.Height, CurrentDpi()));
        }
        catch (DataFileException)
        {
            // 位置と大きさが保存できないだけなので、続ける
        }
    }

    /// <summary>ウィンドウが閉じたら後始末をする</summary>
    /// <param name="sender">イベントの送信元</param>
    /// <param name="args">閉じたイベントの情報</param>
    private void OnClosed(object sender, WindowEventArgs args) => Detach();
}
