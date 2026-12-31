using System.Numerics;
using System.Text.Json;
using Raylib_cs;

namespace Grim.Engine;

/// <summary>이름으로 부르는 그림 모음. 처음 부를 때 읽어 두고, 창을 닫을 때 한꺼번에 지운다.</summary>
public sealed class SpriteBank(string directory) : IDisposable
{
    private readonly Dictionary<string, SpriteSheet> _sheets = [];
    private readonly Dictionary<string, SpriteImage> _images = [];
    private readonly TintShader _shader = new();

    /// <summary>자세가 여럿인 그림. PNG와 JSON이 한 쌍이다.</summary>
    public SpriteSheet Sheet(string name)
    {
        if (!_sheets.TryGetValue(name, out var sheet))
            _sheets[name] = sheet = new SpriteSheet(directory, name, _shader);
        return sheet;
    }

    /// <summary>한 장짜리 그림.</summary>
    public SpriteImage Image(string name)
    {
        if (!_images.TryGetValue(name, out var image))
            _images[name] = image = new SpriteImage(Path.Combine(directory, name + ".png"), _shader);
        return image;
    }

    public bool Has(string name) => File.Exists(Path.Combine(directory, name + ".png"));

    /// <summary>모든 그림을 미리 읽는다. 처음 나오는 순간에 읽으면 그 프레임이 튄다.</summary>
    public void LoadAll()
    {
        foreach (string path in Directory.EnumerateFiles(directory, "*.png", SearchOption.AllDirectories))
        {
            string name = Path.ChangeExtension(Path.GetRelativePath(directory, path), null).Replace('\\', '/');
            if (File.Exists(Path.ChangeExtension(path, ".json")))
                Sheet(name);
            else
                Image(name);
        }
    }

    public void Dispose()
    {
        foreach (var sheet in _sheets.Values)
            sheet.Dispose();
        foreach (var image in _images.Values)
            image.Dispose();
        _shader.Dispose();
    }

    internal static Texture2D Load(string path)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException($"그림을 찾지 못했다: {path}");
        var texture = Raylib.LoadTexture(path);
        // 큰 그림을 작게 그려도 자글거리지 않게 줄인 그림을 함께 둔다.
        Raylib.GenTextureMipmaps(ref texture);
        Raylib.SetTextureFilter(texture, TextureFilter.Trilinear);
        Raylib.SetTextureWrap(texture, TextureWrap.Clamp);
        return texture;
    }
}

/// <summary>그림에 단색을 덧씌우는 셰이더. 맞았을 때의 번쩍임과 윤곽선에 쓴다.</summary>
internal sealed class TintShader : IDisposable
{
    private const string Fragment = """
        #version 330
        in vec2 fragTexCoord;
        in vec4 fragColor;
        uniform sampler2D texture0;
        uniform vec4 overlay;
        out vec4 finalColor;
        void main()
        {
            vec4 pixel = texture(texture0, fragTexCoord) * fragColor;
            finalColor = vec4(mix(pixel.rgb, overlay.rgb, overlay.a), pixel.a);
        }
        """;

    private readonly Shader _shader = Raylib.LoadShaderFromMemory(null, Fragment);
    private readonly int _overlay;

    public TintShader() => _overlay = Raylib.GetShaderLocation(_shader, "overlay");

    public void Begin(Color color)
    {
        Raylib.BeginShaderMode(_shader);
        Raylib.SetShaderValue(
            _shader, _overlay, new Vector4(color.R, color.G, color.B, color.A) / 255f, ShaderUniformDataType.Vec4);
    }

    public static void End() => Raylib.EndShaderMode();

    public void Dispose() => Raylib.UnloadShader(_shader);
}

/// <summary>한 장짜리 그림.</summary>
public sealed class SpriteImage : IDisposable
{
    private readonly TintShader _shader;

    internal SpriteImage(string path, TintShader shader)
    {
        Texture = SpriteBank.Load(path);
        _shader = shader;
    }

    public Texture2D Texture { get; }
    public float Width => Texture.Width;
    public float Height => Texture.Height;

    public void Draw(Rectangle target, Color? color = null, bool mirrored = false) =>
        Draw(new Rectangle(0, 0, Texture.Width, Texture.Height), target, color, mirrored);

    public void Draw(Rectangle source, Rectangle target, Color? color = null, bool mirrored = false)
    {
        if (mirrored)
            source.Width = -source.Width;
        Raylib.DrawTexturePro(Texture, source, target, Vector2.Zero, 0f, color ?? Color.White);
    }

    /// <summary>가운데를 축으로 돌려서 그린다.</summary>
    public void DrawTurned(Vector2 center, Vector2 size, float degrees, Color? color = null) =>
        DrawTurned(new Rectangle(0, 0, Texture.Width, Texture.Height), center, size, degrees, color);

    /// <summary>그림의 한 부분을, 그 가운데를 축으로 돌려서 그린다.</summary>
    public void DrawTurned(Rectangle source, Vector2 center, Vector2 size, float degrees, Color? color = null) =>
        Raylib.DrawTexturePro(
            Texture, source, new Rectangle(center.X, center.Y, size.X, size.Y), size / 2f, degrees, color ?? Color.White);

    /// <summary>모양만 단색으로 그린다.</summary>
    public void DrawShape(Rectangle target, Color color, bool mirrored = false)
    {
        _shader.Begin(new Color(color.R, color.G, color.B, (byte)255));
        Draw(target, Color.White.WithAlpha(color.A / 255f), mirrored);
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
                    Raylib.DrawTexturePro(Texture, from, to, Vector2.Zero, 0f, color ?? Color.White);
            }
        }
    }

    /// <summary>도트 그림을 크게 그릴 때 번지지 않게 한다.</summary>
    public SpriteImage Crisp()
    {
        Raylib.SetTextureFilter(Texture, TextureFilter.Point);
        return this;
    }

    public void Dispose() => Raylib.UnloadTexture(Texture);
}

/// <summary>자세가 여럿인 그림. JSON에 칸의 크기, 발이 닿는 자리, 자세 이름과 칸 번호가 있다.</summary>
public sealed class SpriteSheet : IDisposable
{
    private readonly Texture2D _texture;
    private readonly TintShader _shader;
    private readonly SheetFile _file;

    private sealed record SheetFile(int Columns, int Cell, int FootX, int FootY, Dictionary<string, int> Poses);

    internal SpriteSheet(string directory, string name, TintShader shader)
    {
        string path = Path.Combine(directory, name + ".json");
        if (!File.Exists(path))
            throw new FileNotFoundException($"그림의 자세 정보를 찾지 못했다: {path}");
        _file = JsonSerializer.Deserialize<SheetFile>(File.ReadAllText(path), JsonSerializerOptions.Web)
            ?? throw new InvalidDataException($"{name}.json이 비어 있다.");
        _texture = SpriteBank.Load(Path.Combine(directory, name + ".png"));
        _shader = shader;
    }

    public bool Has(string pose) => _file.Poses.ContainsKey(pose);

    /// <summary>자세 하나를 발끝에 맞춰 그린다.</summary>
    /// <param name="foot">발이 닿는 자리</param>
    /// <param name="size">칸 하나를 몇으로 그릴지</param>
    /// <param name="mirrored">좌우를 뒤집을지. 원본은 모두 왼쪽을 본다</param>
    /// <param name="stretch">발을 축으로 늘리는 비율. 숨 쉬기와 눌림에 쓴다</param>
    /// <param name="degrees">발을 축으로 기울이는 각도</param>
    public void Draw(string pose, Vector2 foot, float size, bool mirrored = false, Color? color = null, Vector2? stretch = null, float degrees = 0f)
    {
        if (!_file.Poses.TryGetValue(pose, out int index))
            index = 0;
        var source = new Rectangle(index % _file.Columns * _file.Cell, index / _file.Columns * _file.Cell, _file.Cell, _file.Cell);
        float footX = mirrored ? _file.Cell - _file.FootX : _file.FootX;
        if (mirrored)
            source.Width = -source.Width;
        var scale = (stretch ?? Vector2.One) * size / _file.Cell;
        Raylib.DrawTexturePro(
            _texture, source, new Rectangle(foot.X, foot.Y, _file.Cell * scale.X, _file.Cell * scale.Y),
            new Vector2(footX * scale.X, _file.FootY * scale.Y), degrees, color ?? Color.White);
    }

    /// <summary>모양만 단색으로 그린다. 윤곽선과 그림자에 쓴다.</summary>
    public void DrawShape(string pose, Vector2 foot, float size, bool mirrored, Color color, Vector2? stretch = null, float degrees = 0f)
    {
        _shader.Begin(new Color(color.R, color.G, color.B, (byte)255));
        Draw(pose, foot, size, mirrored, Color.White.WithAlpha(color.A / 255f), stretch, degrees);
        TintShader.End();
    }

    /// <summary>그림에 색을 섞어 그린다. 색의 알파가 섞는 비율이다.</summary>
    public void DrawBlended(string pose, Vector2 foot, float size, bool mirrored, Color blend, Color? color = null, Vector2? stretch = null, float degrees = 0f)
    {
        _shader.Begin(blend);
        Draw(pose, foot, size, mirrored, color, stretch, degrees);
        TintShader.End();
    }

    /// <summary>둘레에 단색 윤곽선을 두른다. 몸을 그리기 전에 부른다.</summary>
    public void DrawOutline(string pose, Vector2 foot, float size, bool mirrored, Color color, float thickness, Vector2? stretch = null, float degrees = 0f)
    {
        _shader.Begin(new Color(color.R, color.G, color.B, (byte)255));
        for (int i = 0; i < 8; i++)
            Draw(pose, foot + Canvas.Direction(MathF.Tau * i / 8f) * thickness, size, mirrored, Color.White.WithAlpha(color.A / 255f), stretch, degrees);
        TintShader.End();
    }

    public void Dispose() => Raylib.UnloadTexture(_texture);
}
