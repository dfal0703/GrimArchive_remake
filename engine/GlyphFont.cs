using System.Numerics;
using Raylib_cs;

namespace Grim.Engine;

/// <summary>
/// 글꼴 하나. 글자를 실제로 그려질 픽셀 크기로 그때그때 구워 둔다.
/// 한글은 글자 수가 많아 미리 다 구우면 느리고, 한 크기로 구워 늘리면 흐려진다.
/// </summary>
internal sealed unsafe class GlyphFont : IDisposable
{
    private const int AtlasSize = 2048;
    private const int Gap = 1;

    private readonly byte[] _file;
    private readonly Dictionary<(int Codepoint, int Pixels), Glyph> _glyphs = [];
    private readonly List<int> _missing = [];
    private readonly Texture2D _atlas;
    private int _x = Gap;
    private int _y = Gap;
    private int _rowHeight;

    /// <param name="Source">아틀라스 안의 자리</param>
    /// <param name="Offset">줄의 왼쪽 위에서 글자 그림까지(픽셀)</param>
    /// <param name="Advance">다음 글자까지(픽셀)</param>
    private readonly record struct Glyph(Rectangle Source, Vector2 Offset, float Advance);

    public GlyphFont(string path)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException($"글꼴을 찾지 못했다: {path}");
        _file = File.ReadAllBytes(path);
        var blank = Raylib.GenImageColor(AtlasSize, AtlasSize, new Color(255, 255, 255, 0));
        _atlas = Raylib.LoadTextureFromImage(blank);
        Raylib.UnloadImage(blank);
        Raylib.SetTextureFilter(_atlas, TextureFilter.Bilinear);
    }

    /// <summary>글자의 폭(픽셀).</summary>
    public float Measure(ReadOnlySpan<char> text, int pixels)
    {
        Bake(text, pixels);
        float width = 0f;
        foreach (char c in text)
            width += _glyphs[(c, pixels)].Advance;
        return width;
    }

    /// <param name="at">줄의 왼쪽 위(Canvas 좌표)</param>
    /// <param name="pixels">글자를 구울 크기(창 픽셀)</param>
    /// <param name="unit">창 픽셀 하나가 Canvas에서 차지하는 크기</param>
    public void Draw(ReadOnlySpan<char> text, Vector2 at, int pixels, float unit, Color color)
    {
        Bake(text, pixels);
        float x = at.X;
        foreach (char c in text)
        {
            var glyph = _glyphs[(c, pixels)];
            if (glyph.Source.Width > 0f)
            {
                var target = new Rectangle(
                    x + glyph.Offset.X * unit, at.Y + glyph.Offset.Y * unit,
                    glyph.Source.Width * unit, glyph.Source.Height * unit);
                Raylib.DrawTexturePro(_atlas, glyph.Source, target, Vector2.Zero, 0f, color);
            }
            x += glyph.Advance * unit;
        }
    }

    /// <summary>아직 굽지 않은 글자를 굽는다. 굽는 도중 자리가 다 차서 비워졌으면 한 번 더 돈다.</summary>
    private void Bake(ReadOnlySpan<char> text, int pixels)
    {
        for (int attempt = 0; attempt < 2; attempt++)
        {
            _missing.Clear();
            foreach (char c in text)
            {
                if (!_glyphs.ContainsKey((c, pixels)) && !_missing.Contains(c))
                    _missing.Add(c);
            }
            if (_missing.Count == 0)
                return;
            BakeMissing(pixels);
        }
    }

    private void BakeMissing(int pixels)
    {
        int[] codepoints = [.. _missing];
        int count = 0;
        GlyphInfo* infos;
        fixed (byte* file = _file)
        fixed (int* points = codepoints)
            infos = Raylib.LoadFontData(file, _file.Length, pixels, points, codepoints.Length, FontType.Default, &count);
        for (int i = 0; i < count; i++)
            _glyphs[(infos[i].Value, pixels)] = Store(infos[i]);
        Raylib.UnloadFontData(infos, count);

        // 글꼴에 없는 글자는 빈칸으로 둔다. 같은 글자를 매번 다시 굽지 않게 한다.
        foreach (int codepoint in codepoints)
            _glyphs.TryAdd((codepoint, pixels), new Glyph(default, Vector2.Zero, pixels * 0.3f));
    }

    private Glyph Store(GlyphInfo info)
    {
        int width = info.Image.Width;
        int height = info.Image.Height;
        if (width <= 0 || height <= 0 || info.Image.Data is null || info.Value == ' ')
            return new Glyph(default, Vector2.Zero, info.AdvanceX);

        if (_x + width + Gap > AtlasSize)
        {
            _x = Gap;
            _y += _rowHeight + Gap;
            _rowHeight = 0;
        }
        if (_y + height + Gap > AtlasSize)
            StartOver();

        var pixels = new Color[width * height];
        byte* gray = (byte*)info.Image.Data;
        for (int i = 0; i < pixels.Length; i++)
            pixels[i] = new Color((byte)255, (byte)255, (byte)255, gray[i]);
        var area = new Rectangle(_x, _y, width, height);
        Raylib.UpdateTextureRec(_atlas, area, pixels);
        _x += width + Gap;
        _rowHeight = Math.Max(_rowHeight, height);
        return new Glyph(area, new Vector2(info.OffsetX, info.OffsetY), info.AdvanceX);
    }

    /// <summary>자리가 다 차면 비우고 처음부터 다시 굽는다. 그리려고 모아 둔 것은 옛 그림을 쓰므로 먼저 내보낸다.</summary>
    private void StartOver()
    {
        Rlgl.DrawRenderBatchActive();
        _glyphs.Clear();
        _x = Gap;
        _y = Gap;
        _rowHeight = 0;
    }

    public void Dispose() => Raylib.UnloadTexture(_atlas);
}
