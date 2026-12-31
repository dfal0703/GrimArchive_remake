using System.Numerics;
using Raylib_cs;

namespace Grim.Engine;

/// <summary>한 장짜리 그림.</summary>
public sealed class SpriteImage : IDisposable
{
    private readonly Texture2D _texture;
    private readonly TintShader _shader;

    internal SpriteImage(string path, TintShader shader)
    {
        _texture = SpriteBank.Load(path);
        _shader = shader;
    }

    public float Width => _texture.Width;
    public float Height => _texture.Height;

    public void Draw(Rectangle target, Color? color = null, bool mirrored = false) =>
        Draw(new Rectangle(0, 0, Width, Height), target, color, mirrored);

    public void Draw(Rectangle source, Rectangle target, Color? color = null, bool mirrored = false)
    {
        if (mirrored)
            source.Width = -source.Width;
        Raylib.DrawTexturePro(_texture, source, target, Vector2.Zero, 0f, color ?? Color.White);
    }

    /// <summary>비율을 지키며 네모에 꽉 차게, 한가운데에 그린다.</summary>
    public void DrawFitted(Rectangle area, Color? color = null)
    {
        float scale = Math.Min(area.Width / Width, area.Height / Height);
        float width = Width * scale;
        float height = Height * scale;
        Draw(new Rectangle(area.X + (area.Width - width) / 2f, area.Y + (area.Height - height) / 2f, width, height), color);
    }

    /// <summary>가운데를 축으로 돌려서 그린다.</summary>
    public void DrawTurned(Vector2 center, Vector2 size, float degrees, Color? color = null) =>
        DrawTurned(new Rectangle(0, 0, Width, Height), center, size, degrees, color);

    /// <summary>그림의 한 부분을, 그 가운데를 축으로 돌려서 그린다.</summary>
    public void DrawTurned(Rectangle source, Vector2 center, Vector2 size, float degrees, Color? color = null) =>
        Raylib.DrawTexturePro(
            _texture, source, new Rectangle(center.X, center.Y, size.X, size.Y), size / 2f, degrees, color ?? Color.White);

    /// <summary>모양만 단색으로 그린다.</summary>
    public void DrawShape(Rectangle source, Rectangle target, Color color)
    {
        var ink = _shader.BeginShape(color);
        Draw(source, target, ink);
        TintShader.End();
    }

    /// <summary>아홉 조각으로 나눠, 모서리는 그대로 두고 가운데만 늘린다.</summary>
    /// <param name="scale">그림의 픽셀 하나를 몇으로 그릴지</param>
    public void DrawNinePatch(Rectangle source, float left, float right, float top, float bottom, Rectangle target, float scale, Color? color = null)
    {
        Span<float> sourceX = [source.X, source.X + left, source.X + source.Width - right, source.X + source.Width];
        Span<float> sourceY = [source.Y, source.Y + top, source.Y + source.Height - bottom, source.Y + source.Height];
        Span<float> targetX = [target.X, target.X + left * scale, target.X + target.Width - right * scale, target.X + target.Width];
        Span<float> targetY = [target.Y, target.Y + top * scale, target.Y + target.Height - bottom * scale, target.Y + target.Height];
        for (int row = 0; row < 3; row++)
        {
            for (int column = 0; column < 3; column++)
            {
                var from = new Rectangle(sourceX[column], sourceY[row], sourceX[column + 1] - sourceX[column], sourceY[row + 1] - sourceY[row]);
                var to = new Rectangle(targetX[column], targetY[row], targetX[column + 1] - targetX[column], targetY[row + 1] - targetY[row]);
                if (from.Width > 0f && from.Height > 0f && to.Width > 0f && to.Height > 0f)
                    Raylib.DrawTexturePro(_texture, from, to, Vector2.Zero, 0f, color ?? Color.White);
            }
        }
    }

    /// <summary>도트 그림을 크게 그릴 때 번지지 않게 한다.</summary>
    public SpriteImage Crisp()
    {
        Raylib.SetTextureFilter(_texture, TextureFilter.Point);
        return this;
    }

    public void Dispose() => Raylib.UnloadTexture(_texture);
}
