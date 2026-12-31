using System.Numerics;
using Raylib_cs;

namespace Grim.Engine;

public enum TextAlign
{
    Left,
    Center,
    Right,
}

/// <summary>1920×1080 좌표로 그리는 도구. raylib의 그리기를 게임에서 쓰는 모양으로 묶는다.</summary>
public static class Canvas
{
    public const int Width = 1920;
    public const int Height = 1080;
    public static readonly Vector2 Size = new(Width, Height);
    public static readonly Vector2 Center = new(Width / 2f, Height / 2f);

    private static GlyphFont _plain = null!;
    private static GlyphFont _bold = null!;

    /// <summary>Canvas를 창에 맞추는 카메라. 호스트가 매 프레임 바꾼다.</summary>
    public static Camera2D View { get; internal set; } = new(Vector2.Zero, Vector2.Zero, 0f, 1f);

    // --- 색 ---

    public static Color Rgb(uint hex) => new((byte)(hex >> 16), (byte)(hex >> 8), (byte)hex, (byte)255);

    public static Color WithAlpha(this Color color, float alpha) =>
        new(color.R, color.G, color.B, (byte)(color.A * Math.Clamp(alpha, 0f, 1f)));

    public static Color Mix(Color from, Color to, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return new Color(
            (byte)(from.R + (to.R - from.R) * t),
            (byte)(from.G + (to.G - from.G) * t),
            (byte)(from.B + (to.B - from.B) * t),
            (byte)(from.A + (to.A - from.A) * t));
    }

    // --- 도형 ---

    public static void Rect(float x, float y, float width, float height, Color color) =>
        Raylib.DrawRectangleRec(new Rectangle(x, y, width, height), color);

    public static void Rect(Rectangle area, Color color) => Raylib.DrawRectangleRec(area, color);

    /// <summary>안쪽으로 두께를 갖는 테두리.</summary>
    public static void Frame(Rectangle area, float thickness, Color color) =>
        Raylib.DrawRectangleLinesEx(area, thickness, color);

    /// <summary>위에서 아래로 변하는 사각형.</summary>
    public static void Gradient(Rectangle area, Color top, Color bottom) =>
        Raylib.DrawRectangleGradientEx(area, top, bottom, bottom, top);

    /// <summary>왼쪽에서 오른쪽으로 변하는 사각형.</summary>
    public static void GradientAcross(Rectangle area, Color left, Color right) =>
        Raylib.DrawRectangleGradientEx(area, left, left, right, right);

    public static void Circle(Vector2 center, float radius, Color color) =>
        Raylib.DrawCircleSector(center, radius, 0f, 360f, 48, color);

    public static void Ellipse(Vector2 center, float radiusX, float radiusY, Color color)
    {
        Span<Vector2> points = stackalloc Vector2[36];
        for (int i = 0; i < points.Length; i++)
        {
            var (sin, cos) = MathF.SinCos(MathF.Tau * i / points.Length);
            points[i] = center + new Vector2(cos * radiusX, sin * radiusY);
        }
        Polygon(points, color);
    }

    public static void Ring(Vector2 center, float radius, float thickness, Color color) =>
        Arc(center, radius, thickness, 0f, 1f, color);

    /// <summary>위쪽(12시)에서 시계 방향으로 재는 호. from과 to는 0~1이다.</summary>
    public static void Arc(Vector2 center, float radius, float thickness, float from, float to, Color color) =>
        Raylib.DrawRing(
            center, Math.Max(0f, radius - thickness / 2f), radius + thickness / 2f,
            from * 360f - 90f, to * 360f - 90f, 48, color);

    /// <summary>끝이 둥근 선.</summary>
    public static void Line(Vector2 from, Vector2 to, float thickness, Color color)
    {
        Raylib.DrawLineEx(from, to, thickness, color);
        Raylib.DrawCircleSector(from, thickness / 2f, 0f, 360f, 12, color);
        Raylib.DrawCircleSector(to, thickness / 2f, 0f, 360f, 12, color);
    }

    /// <summary>볼록 다각형. raylib은 점의 방향이 반대면 그리지 않으므로 방향을 맞춰서 넘긴다.</summary>
    public static void Polygon(ReadOnlySpan<Vector2> points, Color color)
    {
        float area = 0f;
        for (int i = 0; i < points.Length; i++)
        {
            var a = points[i];
            var b = points[(i + 1) % points.Length];
            area += a.X * b.Y - b.X * a.Y;
        }
        for (int i = 1; i + 1 < points.Length; i++)
        {
            if (area > 0f)
                Raylib.DrawTriangle(points[0], points[i + 1], points[i], color);
            else
                Raylib.DrawTriangle(points[0], points[i], points[i + 1], color);
        }
    }

    public static Vector2 Direction(float radians) => new(MathF.Cos(radians), MathF.Sin(radians));

    // --- 가림 ---

    /// <summary>EndClip까지 이 네모 밖에는 그리지 않는다. 겹쳐 쓸 수 없다.</summary>
    public static void BeginClip(Rectangle area)
    {
        var corner = new Vector2(area.X, area.Y) * View.Zoom + View.Offset;
        Raylib.BeginScissorMode(
            (int)MathF.Round(corner.X), (int)MathF.Round(corner.Y),
            (int)MathF.Round(area.Width * View.Zoom), (int)MathF.Round(area.Height * View.Zoom));
    }

    public static void EndClip() => Raylib.EndScissorMode();

    // --- 글자 ---

    internal static void LoadFonts(string directory)
    {
        _plain = new GlyphFont(Path.Combine(directory, "plain.ttf"));
        _bold = new GlyphFont(Path.Combine(directory, "bold.ttf"));
    }

    internal static void UnloadFonts()
    {
        _plain?.Dispose();
        _bold?.Dispose();
    }

    /// <param name="size">한 줄의 높이</param>
    public static float TextWidth(ReadOnlySpan<char> text, float size, bool bold = false) =>
        (bold ? _bold : _plain).Measure(text, PixelsOf(size)) / View.Zoom;

    /// <param name="at">줄의 위쪽. 가로는 align에 따라 왼쪽, 가운데, 오른쪽이다</param>
    /// <param name="size">한 줄의 높이</param>
    public static void Text(
        ReadOnlySpan<char> text, Vector2 at, float size, Color color, TextAlign align = TextAlign.Left, bool bold = false) =>
        (bold ? _bold : _plain).Draw(text, Placed(text, at, size, align, bold), PixelsOf(size), 1f / View.Zoom, color);

    /// <summary>배경이 무엇이든 읽히도록 어두운 테두리를 두른 글자.</summary>
    public static void OutlinedText(
        ReadOnlySpan<char> text, Vector2 at, float size, Color color, Color outline, TextAlign align = TextAlign.Left, bool bold = true)
    {
        var font = bold ? _bold : _plain;
        var origin = Placed(text, at, size, align, bold);
        int pixels = PixelsOf(size);
        float unit = 1f / View.Zoom;
        float step = MathF.Max(1f, MathF.Round(size * 0.07f * View.Zoom)) * unit;
        // 테두리는 여러 번 겹쳐 그리므로, 반투명할 때 겹친 만큼 진해지지 않게 한 겹을 더 옅게 한다.
        var layer = new Color(outline.R, outline.G, outline.B, (byte)255)
            .WithAlpha(1f - MathF.Pow(1f - outline.A / 255f, 1f / 4f));
        // 큰 글자는 테두리가 두꺼워 여덟 방향만으로는 모서리가 층진다.
        int directions = step * View.Zoom > 4f ? 24 : 8;
        for (int i = 0; i < directions; i++)
        {
            var way = Direction(MathF.Tau * i / directions);
            font.Draw(text, origin + (directions == 8 ? new Vector2(MathF.Round(way.X), MathF.Round(way.Y)) : way) * step, pixels, unit, layer);
        }
        font.Draw(text, origin, pixels, unit, color);
    }

    /// <summary>폭을 넘으면 띄어쓰기에서 줄을 바꾼다. 줄바꿈 문자도 따른다.</summary>
    public static List<string> Wrap(string text, float size, float width, bool bold = false)
    {
        var lines = new List<string>();
        foreach (string paragraph in text.Split('\n'))
        {
            string line = "";
            foreach (string word in paragraph.Split(' '))
            {
                string longer = line.Length == 0 ? word : line + " " + word;
                if (line.Length > 0 && TextWidth(longer, size, bold) > width)
                {
                    lines.Add(line);
                    line = word;
                }
                else
                {
                    line = longer;
                }
            }
            lines.Add(line);
        }
        return lines;
    }

    /// <summary>폭을 넘으면 끝을 …로 줄인다.</summary>
    public static string Fit(string text, float size, float width, bool bold = false)
    {
        if (TextWidth(text, size, bold) <= width)
            return text;
        int length = text.Length;
        while (length > 0 && TextWidth(string.Concat(text.AsSpan(0, length), "…"), size, bold) > width)
            length--;
        return string.Concat(text.AsSpan(0, length), "…");
    }

    private static int PixelsOf(float size) => Math.Max(6, (int)MathF.Round(size * View.Zoom));

    /// <summary>정렬한 자리를 창의 픽셀에 맞춘다. 반 픽셀에 걸치면 글자가 흐려진다.</summary>
    private static Vector2 Placed(ReadOnlySpan<char> text, Vector2 at, float size, TextAlign align, bool bold)
    {
        float shift = align switch
        {
            TextAlign.Center => TextWidth(text, size, bold) / 2f,
            TextAlign.Right => TextWidth(text, size, bold),
            _ => 0f,
        };
        return new Vector2(Snap(at.X - shift, View.Offset.X), Snap(at.Y, View.Offset.Y));
    }

    private static float Snap(float value, float offset) =>
        (MathF.Round(value * View.Zoom + offset) - offset) / View.Zoom;
}
