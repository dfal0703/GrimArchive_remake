using System.Numerics;
using System.Text.Json;
using Raylib_cs;

namespace Grim.Engine;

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
        var ink = _shader.BeginShape(color);
        Draw(pose, foot, size, mirrored, ink, stretch, degrees);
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
        var ink = _shader.BeginShape(color);
        for (int i = 0; i < 8; i++)
            Draw(pose, foot + Canvas.Direction(MathF.Tau * i / 8f) * thickness, size, mirrored, ink, stretch, degrees);
        TintShader.End();
    }

    public void Dispose() => Raylib.UnloadTexture(_texture);
}
