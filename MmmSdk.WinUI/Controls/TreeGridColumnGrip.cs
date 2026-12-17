using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace MmmSdk.WinUI.Controls;

/// <summary>見出しの右端の列の幅を変えるつまみ</summary>
/// <remarks>ポインターの形を変えるため、<see cref="Grid"/> を継ぐ。</remarks>
internal sealed partial class TreeGridColumnGrip : Grid
{
    /// <summary>つまめる幅</summary>
    private const double GripWidth = 8;

    /// <summary>つまみを作る</summary>
    /// <param name="line">境目を示す線</param>
    public TreeGridColumnGrip(Border line)
    {
        Width = GripWidth;
        HorizontalAlignment = HorizontalAlignment.Right;
        // 背景が無いと、線の外ではポインターを受けられない
        Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent);
        // タッチやペンで引いたときに、表のスクロールに取られないようにする
        ManipulationMode = Microsoft.UI.Xaml.Input.ManipulationModes.TranslateX;
        ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.SizeWestEast);
        Children.Add(line);
    }
}
