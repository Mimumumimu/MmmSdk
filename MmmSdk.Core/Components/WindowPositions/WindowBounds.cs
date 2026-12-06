namespace MmmSdk.Core.Components.WindowPositions;

/// <summary>ウィンドウの位置と大きさ</summary>
/// <param name="X">左端</param>
/// <param name="Y">上端</param>
/// <param name="Width">幅</param>
/// <param name="Height">高さ</param>
/// <param name="Dpi">
/// 保存したときの DPI。
/// 100% が 96、150% が 144。
/// 0 は、倍率を覚えていない古い保存。
/// </param>
/// <remarks>
/// 位置と大きさの単位は物理ピクセル。
/// 大きさは、<see cref="Dpi"/> を使って、100% を基準にした論理サイズ (DIP)に直せる。
/// </remarks>
public sealed record WindowBounds(int X, int Y, int Width, int Height, int Dpi = 0)
{
    /// <summary>基準の DPI</summary>
    /// <remarks>100% の値</remarks>
    private const double BaseDpi = 96;

    /// <summary>大きさを論理サイズで返す</summary>
    /// <param name="fallbackScale">倍率を覚えていない保存 (<see cref="Dpi"/> が 0)のときに、保存時の倍率とみなす値</param>
    /// <returns>幅と高さ</returns>
    /// <remarks>単位は 100% を基準にした論理サイズ (DIP)</remarks>
    public (double Width, double Height) SizeDip(double fallbackScale)
    {
        var scale = Dpi > 0 ? Dpi / BaseDpi : fallbackScale;
        return (Width / scale, Height / scale);
    }
}
