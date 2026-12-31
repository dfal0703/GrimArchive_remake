using System.Numerics;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.UI;

/// <summary>화면의 색. 돌과 청동, 버건디로 이뤄져 있다.</summary>
internal static class Palette
{
    public static readonly Color Ink = Canvas.Rgb(0x0e0d12);
    public static readonly Color Stone = Canvas.Rgb(0x201d26);
    public static readonly Color StoneLight = Canvas.Rgb(0x3a3541);
    public static readonly Color Bronze = Canvas.Rgb(0x8c6a35);
    public static readonly Color BronzeLight = Canvas.Rgb(0xe6c27a);
    public static readonly Color Burgundy = Canvas.Rgb(0x6b2535);

    public static readonly Color Text = Canvas.Rgb(0xe8dcc0);
    public static readonly Color Dim = Canvas.Rgb(0xa89c84);
    public static readonly Color Off = Canvas.Rgb(0x6f6757);
    public static readonly Color Warning = Canvas.Rgb(0xe0a040);
    public static readonly Color Danger = Canvas.Rgb(0xe0605a);
    public static readonly Color Good = Canvas.Rgb(0x8fc06a);

    /// <summary>생명 에너지</summary>
    public static readonly Color Energy = Canvas.Rgb(0x8fe07a);

    /// <summary>영혼 파편</summary>
    public static readonly Color Shard = Canvas.Rgb(0xb79cff);
}

/// <summary>테마 그림에서 잘라 쓰는 조각. 가장자리는 그대로 두고 가운데만 늘인다.</summary>
internal readonly record struct Slice(float X, float Y, float Width, float Height, float Left, float Right, float Top, float Bottom)
{
    private Slice(float x, float y, float width, float height, float edge)
        : this(x, y, width, height, edge, edge, edge, edge)
    {
    }

    public Rectangle Source => new(X, Y, Width, Height);

    public static readonly Slice Panel = new(2, 2, 24, 24, 6);
    public static readonly Slice Inset = new(28, 2, 12, 12, 3);
    public static readonly Slice Header = new(42, 2, 24, 16, 6);
    public static readonly Slice HeaderBlue = new(68, 2, 24, 16, 6);
    public static readonly Slice Tooltip = new(94, 2, 12, 12, 4);
    public static readonly Slice Button = new(108, 2, 16, 16, 4);
    public static readonly Slice ButtonHover = new(2, 28, 16, 16, 4);
    public static readonly Slice ButtonPressed = new(20, 28, 16, 16, 4);
    public static readonly Slice ButtonOff = new(38, 28, 16, 16, 4);
    public static readonly Slice ButtonActive = new(56, 28, 16, 16, 4);
    public static readonly Slice Tab = new(92, 28, 16, 16, 4, 4, 4, 2);
    public static readonly Slice TabActive = new(110, 28, 16, 16, 4, 4, 4, 2);
    public static readonly Slice Row = new(2, 46, 8, 8, 2);
    public static readonly Slice RowHover = new(12, 46, 8, 8, 2);
    public static readonly Slice RowSelected = new(22, 46, 8, 8, 2);
    public static readonly Slice BarTrack = new(32, 46, 8, 8, 2);
    public static readonly Slice BarRed = new(42, 46, 8, 8, 2);
    public static readonly Slice BarBlue = new(52, 46, 8, 8, 2);
    public static readonly Slice BarBronze = new(62, 46, 8, 8, 2);
    public static readonly Slice Slot = new(72, 46, 16, 16, 4);
    public static readonly Slice ScrollTrack = new(90, 46, 6, 6, 2);
    public static readonly Slice ScrollThumb = new(98, 46, 6, 6, 2);
    public static readonly Slice Divider = new(2, 64, 24, 5, 8, 8, 0, 0);
}

/// <summary>테마 그림으로 틀을 그린다.</summary>
internal sealed class Theme(SpriteBank sprites)
{
    /// <summary>테마 그림의 한 점이 화면에서 차지하는 크기.</summary>
    public const float Texel = 2f;

    private readonly SpriteImage _image = sprites.Image("ui/theme").Crisp();

    public void Draw(Slice slice, Rectangle area, Color? color = null) =>
        _image.DrawNinePatch(slice.Source, slice.Left, slice.Right, slice.Top, slice.Bottom, area, Texel, color);

    /// <summary>가운데 마름모가 있는 가로줄.</summary>
    public void DrawDivider(Vector2 at, float width) =>
        Draw(Slice.Divider, new Rectangle(at.X, at.Y, width, Slice.Divider.Height * Texel));
}
