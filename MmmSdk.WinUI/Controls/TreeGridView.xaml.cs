using System.Collections;
using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;

namespace MmmSdk.WinUI.Controls;

/// <summary>木構造の列と普通の入力列を持つ表</summary>
/// <remarks>
/// <para>
/// 見えている行を 1 つの一覧にならして持ち、各行が字下げの段と開閉の状態を持つ。
/// </para>
/// <para>
/// 行 (<see cref="ITreeGridRow"/>)は使う側が作って <see cref="ItemsSource"/> に渡す。
/// 開閉に合わせた行の増減も使う側が行う。
/// セルの見た目は列の <see cref="TreeGridColumn.CellTemplate"/> で決まる。
/// 行がデータとして渡る。
/// 行の高さは固定で、見えている行だけを作る仮想化を行う。
/// </para>
/// <para>
/// 固定の列 (<see cref="TreeGridColumn.IsFrozen"/>)は横にスクロールしても左に残り、見出しの行は縦にスクロールしても上に残る。
/// どちらも、スクロールの位置に合わせて、コンポジションの式で、要素を逆向きに動かして実現する。
/// スクロールのたびにコードは動かない。
/// </para>
/// </remarks>
public sealed partial class TreeGridView : UserControl
{
    /// <summary>画面に出ている行の表示部品</summary>
    /// <remarks>列の変更・選択の変更を伝えるために持つ</remarks>
    private readonly HashSet<TreeGridRowPresenter> _presenters = [];

    /// <summary>見出しの固定の列の部分</summary>
    private readonly Border _headerFrozenPanel = new();

    /// <summary>見出しのスクロールする列の部分</summary>
    private readonly Border _headerScrollPanel = new();

    /// <summary>表示する列</summary>
    /// <remarks>固定の列が先</remarks>
    private List<TreeGridColumn> _visibleColumns = [];

    /// <summary>スクロールの位置を表すコンポジションの値の集まり</summary>
    private CompositionPropertySet? _scrollProperties;

    /// <summary>選んだ行</summary>
    private ITreeGridRow? _selectedRow;

    /// <summary>列を作り直した回数</summary>
    /// <remarks>行の表示部品が自分のセルが古いかを知るために使う</remarks>
    internal int ColumnsVersion { get; private set; }

    /// <summary>表示する列</summary>
    /// <remarks>固定の列が先</remarks>
    internal IReadOnlyList<TreeGridColumn> VisibleColumns => _visibleColumns;

    /// <summary>列の定義</summary>
    /// <remarks>並べた順に出るので、固定の列を先に並べる。</remarks>
    public IList<TreeGridColumn> Columns { get; } = [];

    /// <summary>行の高さ</summary>
    public double RowHeight { get; set; } = 36;

    /// <summary>見出しの高さ</summary>
    public double HeaderHeight { get; set; } = 32;

    /// <summary>字下げの 1 段の幅</summary>
    public double IndentWidth { get; set; } = 18;

    /// <summary>行の右クリックのメニュー</summary>
    /// <remarks>行と行の中の入力欄で開く</remarks>
    public FlyoutBase? RowContextFlyout { get; set; }

    /// <summary>直近の右クリックで当たった列のキー</summary>
    /// <remarks>
    /// 押下で当たった、入力できるセルの列のキー。
    /// 行のメニューを開くときに押した所の列に合わせて項目を変えるために使う。
    /// キーボードでメニューを開いたときは null。
    /// </remarks>
    public string? ContextColumnKey { get; internal set; }

    /// <summary>直近の右クリックで当たったセル</summary>
    /// <remarks>
    /// 押下で当たった、入力できるセルそのもの。
    /// 行のメニューの項目から、押した所のセルの下に入れ物を出すために使う。
    /// 行のメニューの対象は行全体なので、行の左端の下に出てしまうのを防ぐ。
    /// キーボードでメニューを開いたときは null。
    /// </remarks>
    public FrameworkElement? ContextCell { get; internal set; }

    /// <summary>行のない所の右クリックのメニュー</summary>
    public FlyoutBase? BlankContextFlyout
    {
        get => Scroller.ContextFlyout;
        set => Scroller.ContextFlyout = value;
    }

    /// <summary>行の一覧</summary>
    /// <remarks>
    /// <see cref="ITreeGridRow"/> の一覧
    /// 増減を通知する一覧にすると差分だけが反映される
    /// </remarks>
    public object? ItemsSource
    {
        get => Repeater.ItemsSource;
        set => Repeater.ItemsSource = value;
    }

    /// <summary>行の一覧を表に付け直して、見える範囲の行の表示部品を作り直させる</summary>
    /// <remarks>
    /// 画面に出ている行の前に、行の塊を差し込む・抜くと、表 (<c>ItemsRepeater</c>)はすでに作ってある表示部品を、ずれた位置のまま持ち、
    /// スクロールするまで、見える範囲に行を作り直さないことがある。
    /// 行はあるのに表が空に見える。
    /// 一覧そのものは変わらない。
    /// 大きな塊を増減したあとに呼ぶ。
    /// 行を 1 つずつ増減するだけなら、呼ばなくてよい。
    /// </remarks>
    public void RebindRows()
    {
        var source = Repeater.ItemsSource;
        Repeater.ItemsSource = null;
        Repeater.ItemsSource = source;
    }

    /// <summary>上に固定する行の表示部品</summary>
    /// <remarks><see cref="PinnedTopRows"/> と同じ並び</remarks>
    private readonly List<TreeGridRowPresenter> _pinnedTopPresenters = [];

    /// <summary>上に固定する行</summary>
    private IReadOnlyList<ITreeGridRow> _pinnedTopRows = [];

    /// <summary>上に固定する行</summary>
    /// <remarks>
    /// 縦にスクロールしても見出しのすぐ下に残る。
    /// 横はほかの行と一緒に動く。
    /// 全体の合計のようにいつも見せておく行に使う。
    /// <see cref="ItemsSource"/> の行とは別に渡し、同じ行を両方には入れない。
    /// 列・セルの見た目・固定の列・行の色はほかの行と同じ。
    /// 行の数だけ、行が見える高さが減るので、少ない数で使う。
    /// Tab・矢印キーの移動では行の一覧の前に並ぶ行として扱う。
    /// <see cref="FocusCell(ITreeGridRow, string)"/>・<see cref="FindCell"/> はこの行を探さない。
    /// 同じ並びを渡したときは何もしない。
    /// </remarks>
    public IReadOnlyList<ITreeGridRow> PinnedTopRows
    {
        get => _pinnedTopRows;
        set
        {
            if (_pinnedTopRows.SequenceEqual(value, ReferenceEqualityComparer.Instance))
            {
                return;
            }

            foreach (var presenter in _pinnedTopPresenters)
            {
                presenter.Release();
                _presenters.Remove(presenter);
            }
            _pinnedTopPresenters.Clear();
            PinnedTopHost.Children.Clear();

            _pinnedTopRows = (ITreeGridRow[])[.. value];
            foreach (var row in _pinnedTopRows)
            {
                var presenter = new TreeGridRowPresenter { IsPinned = true };
                _presenters.Add(presenter);
                _pinnedTopPresenters.Add(presenter);
                PinnedTopHost.Children.Add(presenter);
                presenter.Bind(this, row);
            }
        }
    }

    /// <summary>選んだ行</summary>
    /// <remarks>行の中の入力欄にフォーカスが入ったときと右クリックしたときに変わる</remarks>
    public ITreeGridRow? SelectedRow
    {
        get => _selectedRow;
        set
        {
            if (ReferenceEquals(_selectedRow, value))
            {
                return;
            }

            _selectedRow = value;
            foreach (var presenter in _presenters)
            {
                presenter.UpdateSelected();
            }
            SelectedRowChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>クリックで選ぶ列のセルがクリックされた</summary>
    /// <remarks>対象の列は <see cref="TreeGridColumn.IsInvokable"/></remarks>
    public event EventHandler<TreeGridCellEventArgs>? CellInvoked;

    /// <summary>セルの中の要素を入力を始めない場所にする</summary>
    /// <remarks>
    /// 添付プロパティで、要素に付ける。
    /// その中のクリックでは入力を始めない。
    /// 名前のセルの右端の、押せる印を並べた領域のように、印と印のすき間のクリックでも、入力を始めたくない所に付ける。
    /// 要素がクリックを受けるよう、背景は透明で塗っておくこと。
    /// 背景が無いと、すき間のクリックは要素に当たらない。
    /// </remarks>
    public static readonly DependencyProperty NoEditAreaProperty = DependencyProperty.RegisterAttached(
        "NoEditArea",
        typeof(bool),
        typeof(TreeGridView),
        new PropertyMetadata(false));

    /// <summary>入力を始めない場所かを読む</summary>
    /// <param name="element">要素</param>
    /// <returns>入力を始めない場所なら true</returns>
    /// <remarks><see cref="NoEditAreaProperty"/> の値を読む</remarks>
    public static bool GetNoEditArea(DependencyObject element) => (bool)element.GetValue(NoEditAreaProperty);

    /// <summary>入力を始めない場所かを書く</summary>
    /// <param name="element">要素</param>
    /// <param name="value">入力を始めない場所にするなら true</param>
    /// <remarks><see cref="NoEditAreaProperty"/> の値を書く</remarks>
    public static void SetNoEditArea(DependencyObject element, bool value) => element.SetValue(NoEditAreaProperty, value);

    /// <summary>固定の列の背景</summary>
    /// <remarks>
    /// 入力できる行の固定の列の背景。
    /// null なら、既定の色。
    /// 固定の列を、スクロールする列と、背景の色で区別したいときに使う。
    /// 例は初回だけ入力する列を薄い色にする。
    /// 横にスクロールしたセルを隠すので、不透明な色にすること。
    /// </remarks>
    public Microsoft.UI.Xaml.Media.Brush? FrozenBackground
    {
        get => (Microsoft.UI.Xaml.Media.Brush?)GetValue(FrozenBackgroundProperty);
        set => SetValue(FrozenBackgroundProperty, value);
    }

    /// <summary>固定の列の背景の依存関係プロパティ</summary>
    public static readonly DependencyProperty FrozenBackgroundProperty = DependencyProperty.Register(
        nameof(FrozenBackground),
        typeof(Microsoft.UI.Xaml.Media.Brush),
        typeof(TreeGridView),
        new PropertyMetadata(null, (d, _) =>
        {
            foreach (var presenter in ((TreeGridView)d)._presenters)
            {
                presenter.UpdateSummary();
            }
        }));

    /// <summary>集計の行の背景</summary>
    /// <remarks>
    /// null なら、既定の色。
    /// 使う側のテーマの色を渡すときに使う。
    /// <c>{ThemeResource ...}</c> で渡すとテーマの切り替えにも追従する。
    /// </remarks>
    public Microsoft.UI.Xaml.Media.Brush? SummaryBackground
    {
        get => (Microsoft.UI.Xaml.Media.Brush?)GetValue(SummaryBackgroundProperty);
        set => SetValue(SummaryBackgroundProperty, value);
    }

    /// <summary>集計の行の背景の依存関係プロパティ</summary>
    public static readonly DependencyProperty SummaryBackgroundProperty = DependencyProperty.Register(
        nameof(SummaryBackground),
        typeof(Microsoft.UI.Xaml.Media.Brush),
        typeof(TreeGridView),
        new PropertyMetadata(null, (d, _) =>
        {
            foreach (var presenter in ((TreeGridView)d)._presenters)
            {
                presenter.UpdateSummary();
            }
        }));

    /// <summary>入力が取りやめられた</summary>
    /// <remarks>
    /// 入力中のセルで Esc が押されたとき
    /// 入力欄を元の値に戻すために使う
    /// </remarks>
    public event EventHandler<TreeGridCellEventArgs>? EditCanceled;

    /// <summary>入力中のセルが表示用に戻される直前</summary>
    /// <remarks>
    /// 取りやめ以外の理由で戻されるとき。
    /// 理由はほかのセルのクリック・表の外のクリックなど。
    /// 使う側は入力欄がまだ表の中にあるこの時点で、入力した値を確定する。
    /// フォーカスが外れた通知 (<c>LostFocus</c>)は入力欄を外したあとに届く・届かないことがあり、そのときは入力欄から行をたどれず、確定できないため。
    /// Esc で取りやめるときは起きない。
    /// 取りやめは <see cref="EditCanceled"/> で知らせる。
    /// </remarks>
    public event EventHandler<TreeGridCellEventArgs>? EditEnding;

    /// <summary>選んだ行が変わった</summary>
    public event EventHandler? SelectedRowChanged;

    /// <summary>開閉ボタンが押された</summary>
    /// <remarks>使う側が開閉の状態と行の一覧を直す</remarks>
    public event EventHandler<TreeGridRowEventArgs>? RowToggleRequested;

    /// <summary>表を作る</summary>
    public TreeGridView()
    {
        InitializeComponent();

        _headerFrozenPanel.Style = (Style)Resources["HeaderPanelStyle"];
        _headerFrozenPanel.HorizontalAlignment = HorizontalAlignment.Left;
        _headerScrollPanel.HorizontalAlignment = HorizontalAlignment.Left;
        HeaderHost.Children.Add(_headerScrollPanel);
        HeaderHost.Children.Add(_headerFrozenPanel);

        // 入力中のセルの外が押されたら、入力を終える。行の中でも外でも終え、入力欄はクリックでフォーカスが移らない所があるので、自分で閉じる
        Scroller.AddHandler(PointerPressedEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler((_, e) =>
        {
            foreach (var presenter in _presenters)
            {
                presenter.EndEditIfOutside(e.OriginalSource as DependencyObject);
            }
        }), handledEventsToo: true);

        // Tab・Shift+Tab は、入力中のセルから、次・前の入力できるセルへ移す
        Scroller.AddHandler(KeyDownEvent, new Microsoft.UI.Xaml.Input.KeyEventHandler(OnScrollerKeyDown), handledEventsToo: false);
        Scroller.GotFocus += (_, e) =>
        {
            // セルの外 (開閉ボタンなど)にフォーカスが来たら、「今のセル」を外す (枠が、前のセルと二重に残らないように)
            var inCell = false;
            for (var current = e.OriginalSource as DependencyObject; current is not null; current = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(current))
            {
                if (current is TreeGridRowPresenter presenter)
                {
                    inCell = presenter.GetFocusedColumnKey(e.OriginalSource as DependencyObject) is not null;
                    break;
                }
            }
            if (!inCell && CursorCell is not null)
            {
                CursorCell = null;
                RefreshFrames();
            }
        };
        Loaded += (_, _) =>
        {
            AttachHeaderAnimations();
            foreach (var presenter in _presenters)
            {
                presenter.TryAnchor();
            }
        };
    }

    /// <summary>今のセル</summary>
    /// <remarks>フォーカスの枠を出すセル</remarks>
    internal FrameworkElement? CursorCell { get; private set; }

    /// <summary>今のセルを切り替えて枠を直す</summary>
    /// <param name="cell">フォーカスの来たセル</param>
    /// <remarks>ポップアップ (メニューなど)は開くのが少し遅れるので、遅れても枠を直す。</remarks>
    internal void SetCursor(FrameworkElement cell)
    {
        CursorCell = cell;
        RefreshFrames();
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, RefreshFrames);
    }

    /// <summary>すべての行のセルの枠を直す</summary>
    private void RefreshFrames()
    {
        foreach (var presenter in _presenters)
        {
            presenter.RefreshFrames();
        }
    }

    /// <summary>キー入力で今のセルを移す</summary>
    /// <param name="sender">イベントの送信元</param>
    /// <param name="e">キー入力の情報</param>
    /// <remarks>
    /// 対象は Tab・Shift+Tab・矢印キー。
    /// Esc は入力の取りやめ。
    /// XAML の標準の移動に任せると、表全体が 1 つの止まる所になって Tab でセルの間を移れず、矢印キーは見えないセルに移る。
    /// そこで、すべてのセル (入力できないセルも)を、行と列の並びで、自分で移す。
    /// 移ったセルはフォーカスと枠だけで、入力は始めない。
    /// Tab は入力中でも同じで、入力はフォーカスが外れて確定する。
    /// 矢印キーはセルそのものにフォーカスがあるときだけで、入力欄の中では文字のカーソルを動かす。
    /// Tab で、表の最後・最初のセルから先へは移らず、そのまま表の外へ出る。
    /// </remarks>
    private void OnScrollerKeyDown(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.Escape)
        {
            // Esc は、どのセルでも同じ: 入力を取りやめ、元の値に戻して、セルに戻る
            foreach (var presenter in _presenters)
            {
                if (presenter.TryCancelEdit(e.OriginalSource as DependencyObject))
                {
                    e.Handled = true;
                    return;
                }
            }
            return;
        }

        if (e.Key is not (Windows.System.VirtualKey.Tab or Windows.System.VirtualKey.Left or Windows.System.VirtualKey.Right or Windows.System.VirtualKey.Up or Windows.System.VirtualKey.Down)
            || Repeater.ItemsSource is not IList rows)
        {
            return;
        }

        for (var current = e.OriginalSource as DependencyObject; current is not null; current = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(current))
        {
            if (current is not TreeGridRowPresenter { Row: { } row } presenter)
            {
                continue;
            }

            // フォーカスを受けない列 (TreeGridColumn.IsFocusable が false)は、移る先にしない
            var focusable = _visibleColumns.Where(c => c.IsFocusable).ToList();
            var key = presenter.GetFocusedColumnKey(e.OriginalSource as DependencyObject);
            var column = focusable.FindIndex(c => c.Key == key);

            // 行の並びは、上に固定する行が先で、そのあとに、行の一覧が続く
            var pinnedCount = _pinnedTopPresenters.Count;
            var rowCount = pinnedCount + rows.Count;
            var listIndex = presenter.IsPinned ? -1 : rows.IndexOf(row);
            var rowIndex = presenter.IsPinned ? _pinnedTopPresenters.IndexOf(presenter) : listIndex < 0 ? -1 : pinnedCount + listIndex;
            if (key is null || column < 0 || rowIndex < 0)
            {
                return;
            }

            var count = focusable.Count;
            int target;
            if (e.Key == Windows.System.VirtualKey.Tab)
            {
                var shift = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.Shift).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
                target = (rowIndex * count) + column + (shift ? -1 : 1);
                if (target < 0 || target >= rowCount * count)
                {
                    return;
                }
            }
            else if (presenter.IsCellItself(e.OriginalSource as DependencyObject))
            {
                var (rowStep, columnStep) = e.Key switch
                {
                    Windows.System.VirtualKey.Left => (0, -1),
                    Windows.System.VirtualKey.Right => (0, 1),
                    Windows.System.VirtualKey.Up => (-1, 0),
                    _ => (1, 0),
                };
                var nextRow = rowIndex + rowStep;
                var nextColumn = column + columnStep;
                e.Handled = true;
                if (nextRow < 0 || nextRow >= rowCount || nextColumn < 0 || nextColumn >= count)
                {
                    return;
                }
                target = (nextRow * count) + nextColumn;
            }
            else
            {
                return;
            }

            e.Handled = true;
            var targetRowIndex = target / count;
            if (targetRowIndex < pinnedCount)
            {
                // 上に固定する行は、いつも作ってあり、見えているので、そのまま移す
                _pinnedTopPresenters[targetRowIndex].FocusCell(focusable[target % count].Key, false);
            }
            else if (rows[targetRowIndex - pinnedCount] is ITreeGridRow targetRow)
            {
                FocusCell(targetRow, focusable[target % count].Key, false);
            }
            return;
        }
    }

    /// <summary>セルが見える位置になるようスクロールする</summary>
    /// <param name="cell">セル</param>
    /// <param name="isFrozen">固定の列のセルか (横には動かさない)</param>
    /// <param name="isPinned">上に固定する行のセルか (縦には動かさない)</param>
    /// <remarks>
    /// 固定の列は見かけの位置だけをずらしているので、並び上はスクロールする列の左端に重なる。
    /// そのため、<c>StartBringIntoView</c> では固定の列の下に隠れたセルを、見えているものとして扱ってしまう。
    /// そこで、固定の列の幅と、見出しと上に固定する行の高さを除いた範囲に、セルが入るように、位置を決める。
    /// </remarks>
    internal void RevealCell(FrameworkElement cell, bool isFrozen, bool isPinned)
    {
        if (cell.ActualWidth <= 0)
        {
            return;
        }

        var bounds = cell.TransformToVisual(ContentGrid).TransformBounds(new Windows.Foundation.Rect(0, 0, cell.ActualWidth, cell.ActualHeight));
        var frozenWidth = _visibleColumns.Where(c => c.IsFrozen).Sum(c => c.Width);

        double? x = null;
        if (!isFrozen)
        {
            if (bounds.Left < Scroller.HorizontalOffset + frozenWidth)
            {
                x = bounds.Left - frozenWidth;
            }
            else if (bounds.Right > Scroller.HorizontalOffset + Scroller.ViewportWidth)
            {
                x = bounds.Right - Scroller.ViewportWidth;
            }
        }

        double? y = null;
        var topHeight = HeaderHeight + (_pinnedTopRows.Count * RowHeight);
        if (isPinned)
        {
            // 上に固定する行は、いつも見えているので、縦には動かさない
        }
        else if (bounds.Top < Scroller.VerticalOffset + topHeight)
        {
            y = bounds.Top - topHeight;
        }
        else if (bounds.Bottom > Scroller.VerticalOffset + Scroller.ViewportHeight)
        {
            y = bounds.Bottom - Scroller.ViewportHeight;
        }

        if (x is not null || y is not null)
        {
            Scroller.ChangeView(x, y, null, true);
        }
    }

    /// <summary>列の変更を表に反映する</summary>
    /// <remarks>
    /// 変更は追加・表示・非表示・幅
    /// 列を並べ終えたあと・表示の切り替えのあとに呼ぶ
    /// </remarks>
    public void RefreshColumns()
    {
        _visibleColumns = [.. Columns.Where(c => c.IsVisible).OrderBy(c => c.IsFrozen ? 0 : 1)];
        ColumnsVersion++;
        ContentGrid.Width = _visibleColumns.Sum(c => c.Width);
        RebuildHeader();
        foreach (var presenter in _presenters)
        {
            presenter.Rebuild();
        }
    }

    /// <summary>入力用の見た目を表示用に戻す</summary>
    /// <param name="element">入力欄 (入力用の見た目の中の要素)</param>
    /// <remarks>
    /// 入力を確定したとき・プルダウンや日付の選択を閉じたときに呼ぶ。
    /// フォーカスが入力欄にあれば、セルに戻す。
    /// フォーカスが外れたときは自動で戻るので、呼ばなくてよい。
    /// </remarks>
    public static void EndEdit(DependencyObject element)
    {
        for (var current = element; current is not null; current = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(current))
        {
            if (current is TreeGridRowPresenter presenter)
            {
                presenter.EndEditLater();
                return;
            }
        }
    }

    /// <summary>列の幅の変更だけを表に反映する</summary>
    /// <remarks>
    /// <see cref="RefreshColumns"/> と違い、セルを作り直さない。
    /// 入力中のフォーカスを保つため。
    /// 列の表示・非表示・見出し・並びを変えたときは <see cref="RefreshColumns"/> を呼ぶ。
    /// </remarks>
    public void RefreshColumnWidths()
    {
        // ドラッグ中に見出しを作り直すと、つまんでいるつまみが無くなる
        if (_resizingColumn is not null)
        {
            ApplyWidthsWhileResizing();
            return;
        }

        ContentGrid.Width = _visibleColumns.Sum(c => c.Width);
        RebuildHeader();
        foreach (var presenter in _presenters)
        {
            presenter.UpdateWidths();
        }
    }

    /// <summary>横のスクロールの位置</summary>
    /// <remarks>左端からの距離</remarks>
    public double HorizontalOffset => Scroller.HorizontalOffset;

    /// <summary>表が見えている幅</summary>
    /// <remarks>固定の列の幅を含む</remarks>
    public double ViewportWidth => Scroller.ViewportWidth;

    /// <summary>固定の列の幅の合計</summary>
    public double FrozenWidth => _visibleColumns.Where(c => c.IsFrozen).Sum(c => c.Width);

    /// <summary>横のスクロールの位置を変える</summary>
    /// <param name="offset">左端からの距離 (範囲の外は端に収まる)</param>
    /// <remarks>
    /// アニメーションなしで動かす。
    /// 表がまだ画面に出ていないなど、幅が決まる前は動かない。
    /// </remarks>
    public void ScrollHorizontally(double offset) => Scroller.ChangeView(Math.Max(0, offset), null, null, true);

    /// <summary>行のセルにフォーカスを移す</summary>
    /// <param name="row">行</param>
    /// <param name="columnKey">列のキー (<see cref="TreeGridColumn.Key"/>)</param>
    /// <remarks>
    /// 行が画面の外なら、見える所までスクロールする。
    /// 行を作って配置し終えてから移すので、少し遅れて動く。
    /// </remarks>
    public void FocusCell(ITreeGridRow row, string columnKey) => FocusCell(row, columnKey, true);

    /// <summary>セルにフォーカスを移す</summary>
    /// <param name="row">行</param>
    /// <param name="columnKey">列のキー</param>
    /// <param name="edit">
    /// 入力も始めるなら true
    /// フォーカスだけ移す (枠が出るだけ)なら false
    /// </param>
    private void FocusCell(ITreeGridRow row, string columnKey, bool edit)
    {
        var index = (Repeater.ItemsSource as IList)?.IndexOf(row) ?? -1;
        if (index < 0)
        {
            return;
        }

        (Repeater.TryGetElement(index) ?? Repeater.GetOrCreateElement(index)).StartBringIntoView(new BringIntoViewOptions { AnimationDesired = false });
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (Repeater.TryGetElement(index) is TreeGridRowPresenter presenter)
            {
                presenter.FocusCell(columnKey, edit);
            }
        });
    }

    /// <summary>行のセルを返す</summary>
    /// <param name="row">行</param>
    /// <param name="columnKey">列のキー (<see cref="TreeGridColumn.Key"/>)</param>
    /// <returns>
    /// セル。
    /// 行が画面の外で作られていないとき、列が表示されていないときは null。
    /// </returns>
    /// <remarks>セルの下に吹き出しなどを出す位置を知るために使う</remarks>
    public FrameworkElement? FindCell(ITreeGridRow row, string columnKey)
    {
        var index = (Repeater.ItemsSource as IList)?.IndexOf(row) ?? -1;
        return index >= 0 && Repeater.TryGetElement(index) is TreeGridRowPresenter presenter ? presenter.FindCell(columnKey) : null;
    }

    /// <summary>要素が属する行を返す</summary>
    /// <param name="element">行の中の要素 (行の表示部品そのものでもよい)</param>
    /// <returns>
    /// 属する行
    /// 行の外なら null
    /// </returns>
    /// <remarks>行の中の入力欄・メニューの対象から、行を知るために使う。</remarks>
    public static ITreeGridRow? GetRow(DependencyObject? element)
    {
        for (var current = element; current is not null; current = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(current))
        {
            if (current is TreeGridRowPresenter presenter)
            {
                return presenter.Row;
            }
        }
        return null;
    }

    /// <summary>スクロールの位置を表すコンポジションの値の集まりを返す</summary>
    /// <returns>値の集まり (Translation がスクロールと逆向きに動く)</returns>
    internal CompositionPropertySet GetScrollProperties()
        => _scrollProperties ??= ElementCompositionPreview.GetScrollViewerManipulationPropertySet(Scroller);

    /// <summary>セルがクリックされたことを知らせる</summary>
    /// <param name="row">行</param>
    /// <param name="columnKey">列のキー</param>
    /// <param name="cell">セル</param>
    internal void RaiseCellInvoked(ITreeGridRow row, string columnKey, FrameworkElement cell)
        => CellInvoked?.Invoke(this, new TreeGridCellEventArgs(row, columnKey, cell));

    /// <summary>入力が取りやめられたことを知らせる</summary>
    /// <param name="row">行</param>
    /// <param name="columnKey">列のキー</param>
    /// <param name="cell">セル</param>
    internal void RaiseEditCanceled(ITreeGridRow row, string columnKey, FrameworkElement cell)
        => EditCanceled?.Invoke(this, new TreeGridCellEventArgs(row, columnKey, cell));

    /// <summary>入力中のセルが表示用に戻される直前であることを知らせる</summary>
    /// <param name="row">行</param>
    /// <param name="columnKey">列のキー</param>
    /// <param name="cell">セル</param>
    internal void RaiseEditEnding(ITreeGridRow row, string columnKey, FrameworkElement cell)
        => EditEnding?.Invoke(this, new TreeGridCellEventArgs(row, columnKey, cell));

    /// <summary>行の開閉ボタンが押されたことを知らせる</summary>
    /// <param name="row">押された行</param>
    internal void RaiseRowToggleRequested(ITreeGridRow row) => RowToggleRequested?.Invoke(this, new TreeGridRowEventArgs(row));

    /// <summary>行の中にフォーカスが入った・右クリックされたとき、その行を選ぶ</summary>
    /// <param name="row">その行</param>
    internal void NotifyRowActivated(ITreeGridRow row) => SelectedRow = row;

    /// <summary>行の表示部品を作ったときに登録する</summary>
    /// <param name="sender">イベントの送信元</param>
    /// <param name="args">表示部品の情報</param>
    private void OnElementPrepared(ItemsRepeater sender, ItemsRepeaterElementPreparedEventArgs args)
    {
        if (args.Element is TreeGridRowPresenter presenter && Repeater.ItemsSourceView.GetAt(args.Index) is ITreeGridRow row)
        {
            _presenters.Add(presenter);
            presenter.Bind(this, row);
        }
    }

    /// <summary>行の表示部品を使い回しに戻すときに外す</summary>
    /// <param name="sender">イベントの送信元</param>
    /// <param name="args">表示部品の情報</param>
    private void OnElementClearing(ItemsRepeater sender, ItemsRepeaterElementClearingEventArgs args)
    {
        if (args.Element is TreeGridRowPresenter presenter)
        {
            presenter.Unbind();
            _presenters.Remove(presenter);
        }
    }

    /// <summary>見出しの行を作り直す</summary>
    private void RebuildHeader()
    {
        HeaderHost.Height = HeaderHeight;
        var frozen = _visibleColumns.Where(c => c.IsFrozen).ToList();
        var scrolling = _visibleColumns.Where(c => !c.IsFrozen).ToList();
        var frozenWidth = frozen.Sum(c => c.Width);

        _headerFrozenPanel.Width = frozenWidth;
        _headerFrozenPanel.Child = BuildHeaderGrid(frozen);
        _headerScrollPanel.Margin = new Thickness(frozenWidth, 0, 0, 0);
        _headerScrollPanel.Width = scrolling.Sum(c => c.Width);
        _headerScrollPanel.Style = (Style)Resources["ScrollPanelStyle"];
        _headerScrollPanel.Child = BuildHeaderGrid(scrolling);
    }

    /// <summary>見出しのセルを並べた Grid を作る</summary>
    /// <param name="columns">並べる列</param>
    /// <returns>見出しのセルを並べた Grid</returns>
    private Grid BuildHeaderGrid(List<TreeGridColumn> columns)
    {
        var grid = new Grid();
        for (var i = 0; i < columns.Count; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(columns[i].Width) });
            var cell = new Border
            {
                // 背景が無いと、見出しの右クリックを受けられない (透明なら受ける)
                Background = columns[i].HeaderBackground ?? new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                ContextFlyout = columns[i].HeaderContextFlyout,
                BorderBrush = columns[i].HeaderUnderline,
                BorderThickness = new Thickness(0, 0, 0, columns[i].HeaderUnderline is null ? 0 : 2),
            };
            cell.Child = columns[i].HeaderFactory?.Invoke() ?? new TextBlock { Text = columns[i].Header, Style = (Style)Resources["HeaderTextStyle"] };
            if (columns[i].HeaderToolTip is { } toolTip)
            {
                ToolTipService.SetToolTip(cell, toolTip);
            }
            Grid.SetColumn(cell, i);
            grid.Children.Add(cell);
            if (columns[i].IsResizable)
            {
                var grip = CreateColumnGrip(columns[i]);
                Grid.SetColumn(grip, i);
                grid.Children.Add(grip);
            }
        }
        return grid;
    }

    /// <summary>見出しをスクロールの位置に合わせて動かす式を設定する</summary>
    /// <remarks>見出しの行全体と、上に固定する行の入れ物は縦のスクロールの分だけ、固定の列の部分は横のスクロールの分だけ、逆向きに動かして、画面に残す。</remarks>
    private void AttachHeaderAnimations()
    {
        var scroll = GetScrollProperties();
        Anchor(HeaderHost, scroll, "-scroll.Translation.Y", "Translation.Y");
        Anchor(PinnedTopHost, scroll, "-scroll.Translation.Y", "Translation.Y");
        Anchor(_headerFrozenPanel, scroll, "-scroll.Translation.X", "Translation.X");
    }

    /// <summary>要素をスクロールの位置に合わせて動かす式を設定する</summary>
    /// <param name="element">動かす要素</param>
    /// <param name="scroll">スクロールの位置を表す値の集まり</param>
    /// <param name="expression">動かす量の式</param>
    /// <param name="property">動かす対象のプロパティ (Translation.X など)</param>
    internal static void Anchor(UIElement element, CompositionPropertySet scroll, string expression, string property)
    {
        ElementCompositionPreview.SetIsTranslationEnabled(element, true);
        var visual = ElementCompositionPreview.GetElementVisual(element);
        visual.Properties.InsertVector3("Translation", Vector3.Zero);
        var animation = visual.Compositor.CreateExpressionAnimation(expression);
        animation.SetReferenceParameter("scroll", scroll);
        visual.StartAnimation(property, animation);
    }
}
