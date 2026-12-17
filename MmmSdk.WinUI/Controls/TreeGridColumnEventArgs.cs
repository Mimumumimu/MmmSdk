namespace MmmSdk.WinUI.Controls;

/// <summary>列を知らせるイベントの内容</summary>
/// <param name="column">対象の列</param>
public sealed class TreeGridColumnEventArgs(TreeGridColumn column) : EventArgs
{
    /// <summary>対象の列</summary>
    public TreeGridColumn Column { get; } = column;
}
