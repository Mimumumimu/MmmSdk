using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using MmmSdk.WinUI.Utilities;
using Windows.System;

namespace MmmSdk.WinUI.Controls;

/// <summary>時刻の入力欄</summary>
/// <remarks>
/// 24 時間で、1 つの枠の中に「時 : 分」の 2 区画を持つ。
/// 区画を押して直接打つ (2 桁打つと時から分へ移る)か、↑↓ キー・マウスホイールで 1 ずつ増減する。
/// 端まで行ったら反対の端へ回る。
/// 打った値は区画を離れたときに確定し、空なら元の値に戻し、範囲を超えたら最大値に収める。
/// 既定ではボタン類を置かない。
/// <see cref="AllowEmpty"/> が true のときだけ、時刻を空 (未設定)にできる。
/// 空のとき薄い「--」を出す。
/// 値があるとき、フォーカス中かポインタ上なら、枠の右端に時刻をクリアする ✕ を出す。
/// Delete キーと、全部を選んだ状態での Backspace キーでも、空になる。
/// </remarks>
public sealed partial class TimeInputBox : UserControl
{
    /// <summary>時の依存関係プロパティ</summary>
    public static readonly DependencyProperty HourProperty = DependencyProperty.Register(
        nameof(Hour), typeof(int), typeof(TimeInputBox), new PropertyMetadata(0, OnValueChanged));

    /// <summary>分の依存関係プロパティ</summary>
    public static readonly DependencyProperty MinuteProperty = DependencyProperty.Register(
        nameof(Minute), typeof(int), typeof(TimeInputBox), new PropertyMetadata(0, OnValueChanged));

    /// <summary>空にできるかの依存関係プロパティ</summary>
    public static readonly DependencyProperty AllowEmptyProperty = DependencyProperty.Register(
        nameof(AllowEmpty), typeof(bool), typeof(TimeInputBox), new PropertyMetadata(false, OnEmptyChanged));

    /// <summary>空かの依存関係プロパティ</summary>
    public static readonly DependencyProperty IsEmptyProperty = DependencyProperty.Register(
        nameof(IsEmpty), typeof(bool), typeof(TimeInputBox), new PropertyMetadata(false, OnEmptyChanged));

    /// <summary>時の最大値</summary>
    private const int MaxHour = 23;
    /// <summary>分の最大値</summary>
    private const int MaxMinute = 59;

    /// <summary>ポインタが枠の上にあるか</summary>
    private bool _pointerOver;

    /// <summary>入力欄を作る</summary>
    public TimeInputBox()
    {
        InitializeComponent();

        foreach (var box in (TextBox[])[HourBox, MinuteBox])
        {
            box.BeforeTextChanging += OnBeforeTextChanging;
            box.GotFocus += OnSegmentGotFocus;
            box.LostFocus += OnSegmentLostFocus;
            box.PreviewKeyDown += OnSegmentKeyDown;
            // 入力欄の中のスクロールが先に処理済みにするので、処理済みのものも受ける
            box.AddHandler(PointerWheelChangedEvent, new PointerEventHandler(OnSegmentWheelChanged), true);
        }
        HourBox.TextChanged += OnHourTextChanged;
        MinuteBox.TextChanged += OnMinuteTextChanged;
        ShowValues();
    }

    /// <summary>空にできるか</summary>
    /// <remarks>
    /// 空は時刻が未設定の状態。
    /// false のとき、常に時と分の値を持つ。
    /// 既定は false。
    /// </remarks>
    public bool AllowEmpty
    {
        get => (bool)GetValue(AllowEmptyProperty);
        set => SetValue(AllowEmptyProperty, value);
    }

    /// <summary>空か</summary>
    /// <remarks>
    /// <see cref="AllowEmpty"/> が true のときだけ効く。
    /// 空のとき <see cref="Hour"/> と <see cref="Minute"/> は 0 で、使わない。
    /// </remarks>
    public bool IsEmpty
    {
        get => (bool)GetValue(IsEmptyProperty);
        set => SetValue(IsEmptyProperty, value);
    }

    /// <summary>空として扱うか</summary>
    private bool Empty => AllowEmpty && IsEmpty;

    /// <summary>時</summary>
    /// <remarks>0〜23</remarks>
    public int Hour
    {
        get => (int)GetValue(HourProperty);
        set => SetValue(HourProperty, value);
    }

    /// <summary>分</summary>
    /// <remarks>0〜59</remarks>
    public int Minute
    {
        get => (int)GetValue(MinuteProperty);
        set => SetValue(MinuteProperty, value);
    }

    /// <summary>値が変わったら区画の表示を合わせる</summary>
    /// <param name="sender">変更されたコントロール</param>
    /// <param name="e">変更の情報</param>
    /// <remarks>
    /// 範囲外の値は範囲内に収める。
    /// バインドなど外から来た範囲外の値 (負の値・24 時など)は表示と値がずれないよう、範囲内 (時は 0〜23・分は 0〜59)に収め直す。
    /// </remarks>
    private static void OnValueChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        var max = e.Property == HourProperty ? MaxHour : MaxMinute;
        if (e.NewValue is int value && (value < 0 || value > max))
        {
            sender.SetValue(e.Property, Math.Clamp(value, 0, max));
            return;
        }

        ((TimeInputBox)sender).ShowValues();
    }

    /// <summary>空かどうか・空にできるかが変わったら表示を合わせる</summary>
    /// <param name="sender">変更されたコントロール</param>
    /// <param name="e">変更の情報</param>
    private static void OnEmptyChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        var box = (TimeInputBox)sender;
        box.ShowValues();
        box.UpdateFrame();
    }

    /// <summary>時と分の表示</summary>
    /// <remarks>
    /// 2 桁で表示する
    /// 空のとき区画の文字を空にする
    /// </remarks>
    private void ShowValues()
    {
        if (Empty)
        {
            HourBox.Text = "";
            MinuteBox.Text = "";
        }
        else
        {
            HourBox.Text = Hour.ToString("00");
            MinuteBox.Text = Minute.ToString("00");
        }

        UpdatePlaceholders();
    }

    /// <summary>空の区画の薄い表示</summary>
    /// <remarks>空のとき文字が無い区画に、薄い「--」を出す。</remarks>
    private void UpdatePlaceholders()
    {
        HourPlaceholder.Visibility = Empty && HourBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        MinutePlaceholder.Visibility = Empty && MinuteBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>時刻を空にする</summary>
    /// <remarks>時と分は 0 に戻す。空のあとに片方だけ打ったとき、前の値が残らないため。</remarks>
    private void Clear()
    {
        Hour = 0;
        Minute = 0;
        IsEmpty = true;
    }

    /// <summary>時刻をクリアするボタンを押した</summary>
    /// <param name="sender">イベントの送信元</param>
    /// <param name="e">イベントの情報</param>
    private void OnClearClick(object sender, RoutedEventArgs e)
    {
        Clear();
        HourBox.Focus(FocusState.Programmatic);
    }

    /// <summary>数字以外は入力させない</summary>
    /// <param name="sender">イベントの送信元</param>
    /// <param name="args">変更前のテキストの情報</param>
    private void OnBeforeTextChanging(TextBox sender, TextBoxBeforeTextChangingEventArgs args)
        => args.Cancel = !args.NewText.All(char.IsAsciiDigit);

    /// <summary>時を 2 桁打ったら分へ移る</summary>
    /// <param name="sender">イベントの送信元</param>
    /// <param name="e">イベントの情報</param>
    /// <remarks>
    /// フォーカス中のキー入力のときだけ
    /// 値の表示を更新したときは移らない
    /// </remarks>
    private void OnHourTextChanged(object sender, TextChangedEventArgs e)
    {
        UpdatePlaceholders();
        if (HourBox.FocusState == FocusState.Keyboard || HourBox.FocusState == FocusState.Pointer)
        {
            if (HourBox.Text.Length == 2 && HourBox.SelectionStart == 2)
            {
                MinuteBox.Focus(FocusState.Keyboard);
            }
        }
    }

    /// <summary>分の文字が変わった</summary>
    /// <param name="sender">イベントの送信元</param>
    /// <param name="e">イベントの情報</param>
    private void OnMinuteTextChanged(object sender, TextChangedEventArgs e) => UpdatePlaceholders();

    /// <summary>区画にフォーカスが来たら、全選択して上書きで打てるようにし、IME をオフにする</summary>
    /// <param name="sender">イベントの送信元</param>
    /// <param name="e">イベントの情報</param>
    private void OnSegmentGotFocus(object sender, RoutedEventArgs e)
    {
        ((TextBox)sender).SelectAll();
        ImeControl.TurnOff();
        UpdateFrame();
    }

    /// <summary>区画を離れたら打った値を確定する</summary>
    /// <param name="sender">イベントの送信元</param>
    /// <param name="e">イベントの情報</param>
    private void OnSegmentLostFocus(object sender, RoutedEventArgs e)
    {
        Commit((TextBox)sender);
        UpdateFrame();
    }

    /// <summary>↑↓ で増減←→ で区画を移る</summary>
    /// <param name="sender">イベントの送信元</param>
    /// <param name="e">キー入力の情報</param>
    private void OnSegmentKeyDown(object sender, KeyRoutedEventArgs e)
    {
        var box = (TextBox)sender;
        switch (e.Key)
        {
            case VirtualKey.Up:
                Step(box, 1);
                e.Handled = true;
                break;
            case VirtualKey.Down:
                Step(box, -1);
                e.Handled = true;
                break;
            case VirtualKey.Delete when AllowEmpty:
                Clear();
                e.Handled = true;
                break;
            case VirtualKey.Back when AllowEmpty && box.Text.Length > 0 && box.SelectionLength == box.Text.Length:
                Clear();
                e.Handled = true;
                break;
            case VirtualKey.Right when box == HourBox && box.SelectionStart == box.Text.Length && box.SelectionLength == 0:
                MinuteBox.Focus(FocusState.Keyboard);
                e.Handled = true;
                break;
            case VirtualKey.Left when box == MinuteBox && box.SelectionStart == 0 && box.SelectionLength == 0:
                HourBox.Focus(FocusState.Keyboard);
                e.Handled = true;
                break;
        }
    }

    /// <summary>ホイールで増減する</summary>
    /// <param name="sender">イベントの送信元</param>
    /// <param name="e">ホイールの情報</param>
    /// <remarks>上で増え、下で減る。</remarks>
    private void OnSegmentWheelChanged(object sender, PointerRoutedEventArgs e)
    {
        var delta = e.GetCurrentPoint((UIElement)sender).Properties.MouseWheelDelta;
        if (delta != 0)
        {
            Step((TextBox)sender, delta > 0 ? 1 : -1);
            e.Handled = true;
        }
    }

    /// <summary>枠の余白を押しても時の区画へフォーカスを移す</summary>
    /// <param name="sender">イベントの送信元</param>
    /// <param name="e">タップの情報</param>
    private void OnFrameTapped(object sender, TappedRoutedEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, Frame))
        {
            HourBox.Focus(FocusState.Pointer);
        }
    }

    /// <summary>ポインタが枠に入った</summary>
    /// <param name="sender">イベントの送信元</param>
    /// <param name="e">ポインタの情報</param>
    private void OnFramePointerEntered(object sender, PointerRoutedEventArgs e)
    {
        _pointerOver = true;
        UpdateFrame();
    }

    /// <summary>ポインタが枠から出た</summary>
    /// <param name="sender">イベントの送信元</param>
    /// <param name="e">ポインタの情報</param>
    private void OnFramePointerExited(object sender, PointerRoutedEventArgs e)
    {
        _pointerOver = false;
        UpdateFrame();
    }

    /// <summary>枠の見た目を標準の入力欄に合わせる</summary>
    /// <remarks>
    /// 対象は通常・ポインタ上・フォーカス中。
    /// 色は XAML のビジュアルステート (<c>ThemeResource</c>)が持つので、テーマの切り替えに追従する。
    /// </remarks>
    private void UpdateFrame()
    {
        var focused = HourBox.FocusState != FocusState.Unfocused || MinuteBox.FocusState != FocusState.Unfocused;
        VisualStateManager.GoToState(this, focused ? "Focused" : _pointerOver ? "PointerOver" : "Normal", false);

        // クリアのボタンは、空にできるときだけ場所を取り、値があって、フォーカス中かポインタ上のときだけ見せる
        var clearVisible = AllowEmpty && !IsEmpty && (focused || _pointerOver);
        ClearButton.Visibility = AllowEmpty ? Visibility.Visible : Visibility.Collapsed;
        ClearButton.Opacity = clearVisible ? 1 : 0;
        ClearButton.IsHitTestVisible = clearVisible;
    }

    /// <summary>区画の値を 1 つ増減する</summary>
    /// <param name="box">増減する区画</param>
    /// <param name="delta">増減する量</param>
    /// <remarks>端を越えたら反対の端へ回る</remarks>
    private void Step(TextBox box, int delta)
    {
        Commit(box);
        if (Empty)
        {
            IsEmpty = false;
        }

        if (box == HourBox)
        {
            Hour = Wrap(Hour + delta, MaxHour);
        }
        else
        {
            Minute = Wrap(Minute + delta, MaxMinute);
        }
        box.SelectAll();
    }

    /// <summary>区画に打った値を確定する</summary>
    /// <param name="box">確定する区画</param>
    /// <remarks>
    /// 空なら元の値にし、範囲外は最大値にする。
    /// 全体が空のとき空のまま保つ。
    /// 空から数字を打ったとき空を外し、打っていない側は 0 にする。
    /// </remarks>
    private void Commit(TextBox box)
    {
        if (Empty && box.Text.Length == 0)
        {
            return;
        }

        var max = box == HourBox ? MaxHour : MaxMinute;
        var current = box == HourBox ? Hour : Minute;
        var value = int.TryParse(box.Text, out var typed) ? Math.Min(typed, max) : current;

        if (Empty)
        {
            IsEmpty = false;
        }

        if (box == HourBox) Hour = value; else Minute = value;
        // 値が同じでも「8」→「08」のように表示を整える
        ShowValues();
    }

    /// <summary>0〜最大値の範囲で回す</summary>
    /// <param name="value">回す値</param>
    /// <param name="max">最大値</param>
    /// <returns>0〜最大値の範囲に収めた値</returns>
    private static int Wrap(int value, int max) => (value % (max + 1) + max + 1) % (max + 1);
}
