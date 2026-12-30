using System.Numerics;
using Raylib_cs;

namespace Grim.Engine;

/// <summary>
/// 세계의 밝기를 따로 그려 두었다가 곱한다. 칸마다의 밝기(안개)는 한 칸이 한 픽셀인 작은 그림으로 만들고,
/// 부드럽게 늘려 그리므로 방과 방 사이가 자연스럽게 어두워진다.
/// </summary>
public sealed class LightMap : IDisposable
{
    private const float Shrink = 0.5f;
    private const int GlowSize = 128;

    private readonly int _columns;
    private readonly int _rows;
    private readonly Color[] _cells;
    private readonly Texture2D _fog;
    private readonly Texture2D _glow;
    private RenderTexture2D _target;

    /// <param name="columns">세계의 가로 칸 수</param>
    /// <param name="rows">세계의 세로 칸 수</param>
    public LightMap(int columns, int rows)
    {
        _columns = columns;
        _rows = rows;
        _cells = new Color[columns * rows];
        var blank = Raylib.GenImageColor(columns, rows, Color.Black);
        _fog = Raylib.LoadTextureFromImage(blank);
        Raylib.UnloadImage(blank);
        Raylib.SetTextureFilter(_fog, TextureFilter.Bilinear);
        Raylib.SetTextureWrap(_fog, TextureWrap.Clamp);
        _glow = MakeGlow();
    }

    /// <summary>한 칸의 바탕 밝기.</summary>
    public void SetCell(int x, int y, Color color) => _cells[y * _columns + x] = color;

    /// <summary>빛을 그리기 시작한다. Scene.Prepare 안에서만 부른다.</summary>
    public void Begin(WorldView view)
    {
        int width = Math.Max(1, (int)(Raylib.GetScreenWidth() * Shrink));
        int height = Math.Max(1, (int)(Raylib.GetScreenHeight() * Shrink));
        if (_target.Texture.Width != width || _target.Texture.Height != height)
        {
            if (_target.Id != 0)
                Raylib.UnloadRenderTexture(_target);
            _target = Raylib.LoadRenderTexture(width, height);
            Raylib.SetTextureFilter(_target.Texture, TextureFilter.Bilinear);
        }

        Raylib.UpdateTexture(_fog, _cells);
        Raylib.BeginTextureMode(_target);
        Raylib.ClearBackground(Color.Black);
        Raylib.BeginMode2D(view.CameraFor(Shrink));
        Raylib.DrawTexturePro(
            _fog, new Rectangle(0, 0, _columns, _rows), new Rectangle(0, 0, _columns, _rows), Vector2.Zero, 0f, Color.White);
        Raylib.BeginBlendMode(BlendMode.Additive);
    }

    /// <summary>둥근 빛 하나를 더한다.</summary>
    public void Glow(Vector2 at, float radius, Color color) =>
        Raylib.DrawTexturePro(
            _glow, new Rectangle(0, 0, GlowSize, GlowSize), new Rectangle(at.X - radius, at.Y - radius, radius * 2f, radius * 2f),
            Vector2.Zero, 0f, color);

    public static void End()
    {
        Raylib.EndBlendMode();
        Raylib.EndMode2D();
        Raylib.EndTextureMode();
    }

    /// <summary>지금까지 그린 세계에 밝기를 곱한다. Canvas 좌표에서 부른다.</summary>
    public void Multiply()
    {
        Raylib.EndMode2D();
        Raylib.BeginBlendMode(BlendMode.Multiplied);
        // 텍스처로 그린 그림은 위아래가 뒤집혀 있어, 높이를 음수로 줘서 바로잡는다.
        Raylib.DrawTexturePro(
            _target.Texture, new Rectangle(0, 0, _target.Texture.Width, -_target.Texture.Height),
            new Rectangle(0, 0, Raylib.GetScreenWidth(), Raylib.GetScreenHeight()), Vector2.Zero, 0f, Color.White);
        Raylib.EndBlendMode();
        Raylib.BeginMode2D(Canvas.View);
    }

    /// <summary>세계 위에 바로 더하는 빛. 불꽃과 코어가 번져 보이게 한다. 칸 좌표에서 부른다.</summary>
    public void Bloom(Vector2 at, float radius, Color color)
    {
        Raylib.BeginBlendMode(BlendMode.Additive);
        Glow(at, radius, color);
        Raylib.EndBlendMode();
    }

    private static Texture2D MakeGlow()
    {
        var pixels = new Color[GlowSize * GlowSize];
        for (int y = 0; y < GlowSize; y++)
        {
            for (int x = 0; x < GlowSize; x++)
            {
                float distance = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(GlowSize / 2f)) / (GlowSize / 2f);
                float strength = Math.Clamp(1f - distance, 0f, 1f);
                strength = strength * strength * (3f - 2f * strength);
                pixels[y * GlowSize + x] = new Color((byte)255, (byte)255, (byte)255, (byte)(255 * strength));
            }
        }
        var blank = Raylib.GenImageColor(GlowSize, GlowSize, Color.Blank);
        var texture = Raylib.LoadTextureFromImage(blank);
        Raylib.UnloadImage(blank);
        Raylib.UpdateTexture(texture, pixels);
        Raylib.SetTextureFilter(texture, TextureFilter.Bilinear);
        return texture;
    }

    public void Dispose()
    {
        Raylib.UnloadTexture(_fog);
        Raylib.UnloadTexture(_glow);
        if (_target.Id != 0)
            Raylib.UnloadRenderTexture(_target);
    }
}
