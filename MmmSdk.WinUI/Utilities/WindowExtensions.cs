using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using MmmSdk.WinUI.Interop;
using Windows.Graphics;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace MmmSdk.WinUI.Utilities;

/// <summary>Window の拡張メソッド</summary>
/// <remarks>Win32 を直接使う処理</remarks>
public static class WindowExtensions
{
    /// <summary>ウィンドウを前面に出す</summary>
    /// <param name="window">対象のウィンドウ</param>
    /// <remarks>
    /// 表示 (<c>Activate</c>)のあとに呼ぶ
    /// 別のアプリが前面にあると Windows の制限で前面にならないことがある
    /// </remarks>
    public static void SetForeground(this Window window)
        => window.AppWindow.SetForeground();

    /// <summary>ウィンドウを前面に出す</summary>
    /// <param name="appWindow">対象のウィンドウ</param>
    /// <remarks>
    /// 別のアプリが前面にあると Windows の制限で前面にならないことがある
    /// <see cref="SetForeground(Window)"/> の <see cref="AppWindow"/> 版
    /// </remarks>
    public static void SetForeground(this AppWindow appWindow)
        => PInvoke.SetForegroundWindow((HWND)Win32Interop.GetWindowFromWindowId(appWindow.Id));

    /// <summary>トレイ・最小化・非表示から確実に戻して前面に出す</summary>
    /// <param name="window">対象のウィンドウ</param>
    /// <remarks>
    /// 別の仮想デスクトップ (Win+Tab のデスクトップ)にあるときはいま見ているデスクトップへ移してから、復元 (最小化しているとき)→ 表示 → 前面化の順に行う。
    /// 移さずに前面にすると Windows がウィンドウのあるデスクトップへ切り替えてしまうため。
    /// 別のアプリが前面にあると Windows の制限で前面にならないことがある。
    /// 関連は <see cref="SetForeground(Window)"/>。
    /// </remarks>
    public static void BringToFront(this Window window)
    {
        NativeMethods.MoveToCurrentVirtualDesktop((nint)Win32Interop.GetWindowFromWindowId(window.AppWindow.Id));
        if (window.AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } presenter)
        {
            presenter.Restore();
        }
        window.AppWindow.Show(activateWindow: true);
        window.Activate();
        window.SetForeground();
    }

    /// <summary>ウィンドウが見えていて、アプリが前面にないときだけ、タスクバーのボタンを点滅させる</summary>
    /// <param name="appWindow">対象のウィンドウ</param>
    /// <returns>
    /// 点滅させたとき true
    /// トレイへ退避している・最小化している・アプリのウィンドウが前面にあるときは何もせず false
    /// </returns>
    /// <remarks>
    /// 前面のウィンドウが自分のプロセスのものなら、別ウィンドウやモーダルを含め、アプリを使っている最中なので点滅させない。
    /// 点滅はアプリが前面に戻った時点で Windows が止める (<c>FLASHW_TIMERNOFG</c>)ので、止める呼び出しは要らない。
    /// 最小化・トレイへの退避中はタスクバーのボタンを使って気づいてもらう場面ではないため、対象にしない。
    /// </remarks>
    public static unsafe bool FlashTaskbarIfInactive(this AppWindow appWindow)
    {
        if (!appWindow.IsVisible || appWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized })
        {
            return false;
        }

        var foreground = PInvoke.GetForegroundWindow();
        if (foreground != HWND.Null)
        {
            uint foregroundProcessId;
            PInvoke.GetWindowThreadProcessId(foreground, &foregroundProcessId);
            if (foregroundProcessId == (uint)Environment.ProcessId)
            {
                return false;
            }
        }

        var info = new FLASHWINFO
        {
            cbSize = (uint)sizeof(FLASHWINFO),
            hwnd = (HWND)Win32Interop.GetWindowFromWindowId(appWindow.Id),
            dwFlags = FLASHWINFO_FLAGS.FLASHW_TRAY | FLASHWINFO_FLAGS.FLASHW_TIMERNOFG,
        };
        PInvoke.FlashWindowEx(in info);
        return true;
    }

    /// <summary>前面化の結果を文字列で返す計測</summary>
    /// <param name="window">対象のウィンドウ</param>
    /// <returns>前面化の前後の前面ウィンドウと、<c>SetForegroundWindow</c> の戻り値。</returns>
    /// <remarks>
    /// 一時の計測。
    /// <see cref="BringToFront"/> と同じ手順で前面に出し、前面化の結果を文字列で返す。
    /// 通知のクリックで画面が後ろに残る原因を調べるための一時の関数。
    /// 原因が決まったら消す。
    /// </remarks>
    public static string BringToFrontTraced(this Window window)
    {
        var hwnd = (HWND)Win32Interop.GetWindowFromWindowId(window.AppWindow.Id);
        var before = DescribeForeground();
        var minimized = window.AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized };

        NativeMethods.MoveToCurrentVirtualDesktop((nint)hwnd);
        if (window.AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } presenter)
        {
            presenter.Restore();
        }
        window.AppWindow.Show(activateWindow: true);
        window.Activate();
        var accepted = PInvoke.SetForegroundWindow(hwnd);

        var after = DescribeForeground();
        var isSelf = PInvoke.GetForegroundWindow() == hwnd;
        return $"SetForegroundWindow={(bool)accepted} / 最小化={minimized} / 前面が自分={isSelf} / 前={before} / 後={after}";
    }

    /// <summary>【一時の計測】いまの前面ウィンドウをハンドルとプロセス名で表す</summary>
    private static unsafe string DescribeForeground()
    {
        var foreground = PInvoke.GetForegroundWindow();
        if (foreground == HWND.Null)
        {
            return "なし";
        }

        uint processId;
        PInvoke.GetWindowThreadProcessId(foreground, &processId);
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById((int)processId);
            return $"0x{(nint)foreground:X} {process.ProcessName}({processId})";
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // 調べている間に終了した・権限が無いプロセス。名前だけ諦める
            return $"0x{(nint)foreground:X} (プロセス不明 {processId})";
        }
    }

    /// <summary>アプリのアイコンを付けてタイトルバーを自分で描く</summary>
    /// <param name="window">対象のウィンドウ</param>
    /// <param name="titleBar">ドラッグでウィンドウを動かせるタイトルバーの領域</param>
    /// <param name="iconPath">アイコンファイル (.ico)のパス</param>
    /// <remarks>コンテンツをタイトルバーまで広げる</remarks>
    public static void UseCustomTitleBar(this Window window, UIElement titleBar, string iconPath)
    {
        window.AppWindow.SetIcon(iconPath);
        window.ExtendsContentIntoTitleBar = true;
        window.SetTitleBar(titleBar);
    }

    /// <summary>タイトルバーの上に置いたボタンの範囲をドラッグ・ダブルクリックの対象から外す</summary>
    /// <param name="window">対象のウィンドウ (<see cref="UseCustomTitleBar"/> を済ませたもの)</param>
    /// <param name="element">タイトルバーの上に置いた要素</param>
    /// <remarks>
    /// 押せない状態のボタンを連打すると、そこがタイトルバーとして扱われ、ダブルクリックでウィンドウが最大化されるため、範囲を指定して防ぐ。
    /// 外せる範囲はウィンドウごとに 1 つの要素だけで、呼ぶたびに前の指定を置き換える。
    /// </remarks>
    public static void KeepClickableInTitleBar(this Window window, FrameworkElement element)
    {
        void Update()
        {
            if (element.XamlRoot is not { } xamlRoot)
            {
                return;
            }

            var scale = xamlRoot.RasterizationScale;
            var origin = element.TransformToVisual(null).TransformPoint(new Windows.Foundation.Point(0, 0));
            var rect = new RectInt32((int)(origin.X * scale), (int)(origin.Y * scale), (int)(element.ActualWidth * scale), (int)(element.ActualHeight * scale));
            Microsoft.UI.Input.InputNonClientPointerSource.GetForWindowId(window.AppWindow.Id).SetRegionRects(Microsoft.UI.Input.NonClientRegionKind.Passthrough, [rect]);
        }

        element.SizeChanged += (_, _) => Update();
        element.Loaded += (_, _) =>
        {
            Update();
            element.XamlRoot.Changed += (_, _) => Update();
        };
    }

    /// <summary>最小化できない重ね合わせ型のウィンドウにする</summary>
    /// <param name="window">対象のウィンドウ</param>
    /// <param name="isDialog">ダイアログ用の見た目 (<see cref="OverlappedPresenter.CreateForDialog"/>)にするか</param>
    /// <param name="isResizable">大きさを変えられるか</param>
    /// <param name="minimumSizeDip">
    /// 最小の大きさで、単位は論理サイズの DIP。
    /// 0 なら指定しない。
    /// </param>
    /// <param name="scale">
    /// 最初の最小の大きさを求める倍率。
    /// 0 なら、ウィンドウが今いるモニターの倍率。
    /// 表示する前に、置く先のモニターの倍率が分かっているときに渡す。
    /// </param>
    /// <param name="isMaximizable">
    /// 最大化できるか。
    /// true なら、最大化ボタンとタイトルバーのダブルクリックで最大化できる。
    /// <paramref name="isResizable"/> が true のときだけ有効。
    /// </param>
    /// <remarks>
    /// 最大化は引数で選ぶ。
    /// 最小の大きさは、ほかの倍率のモニターへ移ったときも論理サイズを保つよう、倍率が変わるたびに指定し直す。
    /// ウィンドウが閉じたら止まる。
    /// </remarks>
    public static void UseFixedPresenter(this Window window, bool isDialog, bool isResizable, Windows.Foundation.Size minimumSizeDip = default, double scale = 0,
        bool isMaximizable = false)
    {
        var presenter = isDialog ? OverlappedPresenter.CreateForDialog() : OverlappedPresenter.Create();
        presenter.IsResizable = isResizable;
        presenter.IsMaximizable = isMaximizable && isResizable;
        presenter.IsMinimizable = false;
        ApplyMinimumSize(presenter, minimumSizeDip, scale > 0 ? scale : window.GetDpiScale());
        window.AppWindow.SetPresenter(presenter);

        if (minimumSizeDip.Width > 0 || minimumSizeDip.Height > 0)
        {
            KeepMinimumSize(window, presenter, minimumSizeDip);
        }
    }

    /// <summary>最小の大きさを倍率に合わせて指定する</summary>
    /// <param name="presenter">対象のプレゼンター</param>
    /// <param name="minimumSizeDip">最小の大きさで、単位は DIP。0 の辺は指定しない。</param>
    /// <param name="scale">倍率</param>
    private static void ApplyMinimumSize(OverlappedPresenter presenter, Windows.Foundation.Size minimumSizeDip, double scale)
    {
        if (minimumSizeDip.Width > 0)
        {
            presenter.PreferredMinimumWidth = (int)Math.Round(minimumSizeDip.Width * scale);
        }
        if (minimumSizeDip.Height > 0)
        {
            presenter.PreferredMinimumHeight = (int)Math.Round(minimumSizeDip.Height * scale);
        }
    }

    /// <summary>倍率が変わるたびに最小の大きさを指定し直す</summary>
    /// <param name="window">対象のウィンドウ</param>
    /// <param name="presenter">対象のプレゼンター</param>
    /// <param name="minimumSizeDip">最小の大きさで、単位は DIP</param>
    /// <remarks>
    /// 倍率の違うモニターへ移ると、物理ピクセルで指定した最小の大きさが論理サイズとずれ、大きさが詰まったり縮められなかったりするため。
    /// ウィンドウが閉じたら購読を外す。
    /// </remarks>
    private static void KeepMinimumSize(Window window, OverlappedPresenter presenter, Windows.Foundation.Size minimumSizeDip)
    {
        var appWindow = window.AppWindow;
        var lastScale = window.GetDpiScale();

        void OnChanged(AppWindow sender, AppWindowChangedEventArgs args)
        {
            if (!args.DidPositionChange && !args.DidSizeChange)
            {
                return;
            }
            var scale = window.GetDpiScale();
            if (scale != lastScale)
            {
                lastScale = scale;
                ApplyMinimumSize(presenter, minimumSizeDip, scale);
            }
        }

        appWindow.Changed += OnChanged;
        window.Closed += (_, _) => appWindow.Changed -= OnChanged;
    }

    /// <summary>クライアント領域の大きさを論理サイズと倍率から決める</summary>
    /// <param name="window">対象のウィンドウ</param>
    /// <param name="width">幅 (DIP)</param>
    /// <param name="height">高さ (DIP)</param>
    /// <param name="scale">DPI 倍率 (<see cref="GetDpiScale"/> や <c>XamlRoot.RasterizationScale</c>)</param>
    /// <param name="roundUp">
    /// 端数を切り上げるか
    /// false なら切り捨て
    /// 中身をちょうど収めたいときは true
    /// </param>
    /// <remarks>論理サイズの単位は DIP</remarks>
    public static void ResizeClientDip(this Window window, double width, double height, double scale, bool roundUp = false)
    {
        var w = roundUp ? Math.Ceiling(width * scale) : Math.Floor(width * scale);
        var h = roundUp ? Math.Ceiling(height * scale) : Math.Floor(height * scale);
        window.AppWindow.ResizeClient(new SizeInt32((int)w, (int)h));
    }

    /// <summary>ウィンドウの高さを中身の高さにちょうど合わせる</summary>
    /// <param name="window">対象のウィンドウ</param>
    /// <param name="content">
    /// 中身の最上位の要素。
    /// ウィンドウの内容で、画面に載っていること。
    /// </param>
    /// <param name="width">
    /// 幅で、単位は DIP。
    /// 中身の高さを測るときの幅。
    /// </param>
    /// <returns>
    /// 大きさを変えたとき true。
    /// 測れなかったとき (まだ画面に載る前・閉じたあと)は false で、何もしない。
    /// </returns>
    /// <remarks>
    /// 幅は変えない。
    /// 中身が出入りする画面 (お知らせ・入力欄の切り替え)で、出入りのあとに測り直すために使う。
    /// 測り直しを順番待ちに回すと、閉じたあとに実行されることがある (閉じたウィンドウは <see cref="Window.AppWindow"/> が無く、載る前は <c>XamlRoot</c> が無い)ので、測れないときは何もしない。
    /// 呼び出し側が大きさを変えたあとに、位置を置き直す。
    /// </remarks>
    public static bool ResizeToContentHeight(this Window window, FrameworkElement content, double width)
    {
        if (window.AppWindow is not { } appWindow || content.XamlRoot is not { } xamlRoot)
        {
            return false;
        }

        content.Measure(new Windows.Foundation.Size(width, double.PositiveInfinity));
        var scale = xamlRoot.RasterizationScale;
        // ResizeClient は、タイトルバーを自分で描いていても、タイトルバーの高さを上に足した大きさにする。中身だけの高さにするため、その分を引く
        var height = content.DesiredSize.Height - appWindow.TitleBar.Height / scale;
        window.ResizeClientDip(width, height, scale, roundUp: true);
        return true;
    }

    /// <summary>指定した範囲の中央に置く</summary>
    /// <param name="window">対象のウィンドウ</param>
    /// <param name="bounds">
    /// 中央に合わせる範囲で、物理ピクセル。
    /// 親ウィンドウや作業領域。
    /// </param>
    /// <remarks>
    /// 作業領域からはみ出す分は内側へ寄せる
    /// 収める作業領域はその範囲にいちばん近いモニターのもの
    /// </remarks>
    public static void MoveCentered(this Window window, RectInt32 bounds)
    {
        var size = window.AppWindow.Size;
        var position = new PointInt32(bounds.X + (bounds.Width - size.Width) / 2, bounds.Y + (bounds.Height - size.Height) / 2);
        var workArea = DisplayArea.GetFromRect(bounds, DisplayAreaFallback.Nearest).WorkArea;
        window.AppWindow.Move(WindowPlacement.ClampToWorkArea(position, size, workArea));
    }

    /// <summary>ウィンドウの DPI 倍率</summary>
    /// <param name="window">対象のウィンドウ</param>
    /// <returns>ウィンドウがあるモニターの DPI 倍率</returns>
    /// <remarks>
    /// 100% で 1.0
    /// 表示する前に大きさを決めるために使う
    /// <c>XamlRoot</c> は表示するまで無いため
    /// </remarks>
    public static double GetDpiScale(this Window window)
        => PInvoke.GetDpiForWindow((HWND)Win32Interop.GetWindowFromWindowId(window.AppWindow.Id)) / 96.0;
}
