using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace MmmSdk.WinUI.Controls;

/// <summary>表の列の幅のドラッグ</summary>
public sealed partial class TreeGridView
{
    /// <summary>ドラッグで狭められる下限</summary>
    private const double MinColumnWidth = 60;

    /// <summary>固定の列を広げても残すスクロールする列の幅</summary>
    private const double MinScrollableWidth = 120;

    /// <summary>ドラッグ中の列</summary>
    private TreeGridColumn? _resizingColumn;

    /// <summary>ドラッグを始めた位置</summary>
    private double _resizeStartX;

    /// <summary>ドラッグを始めたときの幅</summary>
    private double _resizeStartWidth;

    /// <summary>利用者がドラッグで列の幅を変えた</summary>
    /// <remarks>ドラッグ中に幅が変わるたびに起きる</remarks>
    public event EventHandler<TreeGridColumnEventArgs>? ColumnResized;

    /// <summary>列の境目がダブルクリックされた</summary>
    /// <remarks>使う側が元の幅に直して、<see cref="RefreshColumnWidths"/> を呼ぶ。</remarks>
    public event EventHandler<TreeGridColumnEventArgs>? ColumnWidthResetRequested;

    /// <summary>見出しの右端のつまみを作る</summary>
    /// <param name="column">幅を変える列</param>
    /// <returns>つまみ</returns>
    private TreeGridColumnGrip CreateColumnGrip(TreeGridColumn column)
    {
        var grip = new TreeGridColumnGrip(new Border { Style = (Style)Resources["ResizeLineStyle"] })
        {
            // つまみが重なる右端でも、見出しの右クリックのメニューを出す
            ContextFlyout = column.HeaderContextFlyout,
        };
        grip.PointerPressed += (_, e) =>
        {
            var point = e.GetCurrentPoint(this);
            if (!point.Properties.IsLeftButtonPressed || !grip.CapturePointer(e.Pointer))
            {
                return;
            }
            _resizingColumn = column;
            _resizeStartX = point.Position.X;
            _resizeStartWidth = column.Width;
            e.Handled = true;
        };
        grip.PointerMoved += OnGripPointerMoved;
        grip.PointerReleased += (_, e) =>
        {
            _resizingColumn = null;
            grip.ReleasePointerCapture(e.Pointer);
            e.Handled = true;
        };
        grip.PointerCaptureLost += (_, _) => _resizingColumn = null;
        grip.DoubleTapped += (_, e) =>
        {
            ColumnWidthResetRequested?.Invoke(this, new TreeGridColumnEventArgs(column));
            e.Handled = true;
        };
        return grip;
    }

    /// <summary>ドラッグした分だけ列の幅を変える</summary>
    /// <param name="sender">つまみ</param>
    /// <param name="e">ポインターの情報</param>
    private void OnGripPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (_resizingColumn is not { } column)
        {
            return;
        }

        var width = Math.Round(_resizeStartWidth + e.GetCurrentPoint(this).Position.X - _resizeStartX);
        width = Math.Max(MinColumnWidth, width);
        // 固定の列を広げすぎると、つまみが画面の外に出て戻せない
        if (column.IsFrozen && ViewportWidth > 0)
        {
            var max = ViewportWidth - (FrozenWidth - column.Width) - MinScrollableWidth;
            width = Math.Min(width, Math.Max(MinColumnWidth, max));
        }
        e.Handled = true;
        if (Math.Abs(column.Width - width) < 1)
        {
            return;
        }

        column.Width = width;
        ApplyWidthsWhileResizing();
        ColumnResized?.Invoke(this, new TreeGridColumnEventArgs(column));
    }

    /// <summary>ドラッグ中の幅を見出しと行に反映する</summary>
    /// <remarks>見出しを作り直すと、つまんでいるつまみが無くなるので、幅だけを直す。</remarks>
    private void ApplyWidthsWhileResizing()
    {
        var frozen = _visibleColumns.Where(c => c.IsFrozen).ToList();
        var scrolling = _visibleColumns.Where(c => !c.IsFrozen).ToList();
        var frozenWidth = frozen.Sum(c => c.Width);

        ContentGrid.Width = _visibleColumns.Sum(c => c.Width);
        _headerFrozenPanel.Width = frozenWidth;
        _headerScrollPanel.Margin = new Thickness(frozenWidth, 0, 0, 0);
        _headerScrollPanel.Width = scrolling.Sum(c => c.Width);
        SetHeaderWidths(_headerFrozenPanel.Child as Grid, frozen);
        SetHeaderWidths(_headerScrollPanel.Child as Grid, scrolling);
        foreach (var presenter in _presenters)
        {
            presenter.UpdateWidths();
        }
    }

    /// <summary>見出しの Grid の列の幅を直す</summary>
    /// <param name="grid">見出しの Grid</param>
    /// <param name="columns">並んでいる列</param>
    private static void SetHeaderWidths(Grid? grid, List<TreeGridColumn> columns)
    {
        if (grid is null)
        {
            return;
        }

        for (var i = 0; i < columns.Count && i < grid.ColumnDefinitions.Count; i++)
        {
            grid.ColumnDefinitions[i].Width = new GridLength(columns[i].Width);
        }
    }
}
