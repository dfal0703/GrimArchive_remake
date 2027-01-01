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
