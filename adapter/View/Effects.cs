using System.Numerics;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.View;

/// <summary>잠깐 나타났다 사라지는 그림들. 칸 좌표로 그리고, 글자만 화면 좌표로 그린다.</summary>
internal sealed class Effects(SpriteBank sprites)
{
    /// <param name="Delay">이만큼 늦게 나타난다(초)</param>
    private sealed record Shape(float Life, Action<float> Draw, float Delay)
    {
        public float Age { get; set; } = -Delay;
    }

    private sealed record Label(string Text, Vector2 At, Color Color, float Size, float Drift, float Life)
    {
        public float Age { get; set; }
    }

    private readonly List<Shape> _shapes = [];
    private readonly List<Label> _labels = [];
    private readonly ParticleSystem _particles = new();
    private readonly Random _random = new(11);

    public void Update(float dt)
    {
        _particles.Update(dt);
        foreach (var shape in _shapes)
            shape.Age += dt;
        _shapes.RemoveAll(s => s.Age >= s.Life);
        foreach (var label in _labels)
            label.Age += dt;
        _labels.RemoveAll(l => l.Age >= l.Life);
    }

    public void Draw()
    {
        foreach (var shape in _shapes)
        {
            if (shape.Age >= 0f)
                shape.Draw(shape.Age / shape.Life);
        }
        _particles.Draw();
    }

    public void DrawLabels(WorldView camera)
    {
        foreach (var label in _labels)
        {
            float t = label.Age / label.Life;
            var at = camera.ToCanvas(label.At) + new Vector2(label.Drift * t, -46f * Ease.OutCubic(t));
            float pop = label.Age < 0.12f ? 1f + 0.5f * (1f - label.Age / 0.12f) : 1f;
            float size = label.Size * pop * Math.Clamp(camera.Zoom, 0.6f, 1.4f);
            float alpha = 1f - Ease.InCubic(t);
            Canvas.OutlinedText(label.Text, at - new Vector2(0f, size / 2f), size, label.Color.WithAlpha(alpha), Color.Black.WithAlpha(alpha), TextAlign.Center);
        }
    }

    /// <param name="draw">0에서 1까지 흐르는 시간을 받아 그린다</param>
    public void Add(float life, Action<float> draw, float delay = 0f) => _shapes.Add(new Shape(life, draw, delay));

    // 글자

    public void Text(Vector2 at, string text, Color color, float size = 26f) => _labels.Add(
        new Label(text, at + new Vector2(_random.NextSingle() - 0.5f, 0f) * 0.4f, color, size, (_random.NextSingle() - 0.5f) * 40f, 0.95f));

    // 휘두르기

    /// <summary>초승달 모양의 자취. 끝에서 끝까지 훑고 사라진다.</summary>
    /// <param name="sweep">훑는 각도(라디안). 음수면 반대로 돈다</param>
    public void Slash(Vector2 center, float angle, float radius, float sweep, Color color, float thickness = 0.34f, float life = 0.24f, float delay = 0f) =>
        Add(life, t => DrawCrescent(center, angle, radius, sweep, thickness, t, color), delay);

    private static void DrawCrescent(Vector2 center, float angle, float radius, float sweep, float thickness, float t, Color color)
    {
        const int Steps = 14;
        float head = Ease.OutCubic(t * 1.7f);
        float tail = Ease.InOut(Math.Clamp(t * 1.7f - 0.7f, 0f, 1f));
        float from = angle - sweep / 2f;
        for (int layer = 0; layer < 2; layer++)
        {
            // 색 있는 넓은 자취 위에 흰 심을 얹는다.
            var ink = (layer == 0 ? color : Color.White).WithAlpha((layer == 0 ? 0.75f : 0.9f) * (1f - t * t));
            float width = layer == 0 ? thickness : thickness * 0.4f;
            for (int i = 0; i < Steps; i++)
            {
                float a = tail + (head - tail) * i / Steps;
                float b = tail + (head - tail) * (i + 1) / Steps;
                float wa = width * MathF.Sin(MathF.PI * i / Steps);
                float wb = width * MathF.Sin(MathF.PI * (i + 1) / Steps);
                var da = Canvas.Direction(from + sweep * a);
                var db = Canvas.Direction(from + sweep * b);
                Canvas.Polygon([center + da * radius, center + db * radius, center + db * (radius - wb), center + da * (radius - wa)], ink);
            }
        }
    }

    /// <summary>앞으로 곧게 내지른 자취.</summary>
    public void Thrust(Vector2 from, Vector2 to, Color color, float width = 0.2f, float delay = 0f) => Add(0.2f, t =>
    {
        var along = to - from;
        var side = Vector2.Normalize(new Vector2(-along.Y, along.X)) * width * (1f - t);
        var head = from + along * Ease.OutCubic(t * 1.6f);
        var tail = from + along * Ease.InOut(t);
        Canvas.Polygon([tail, Vector2.Lerp(tail, head, 0.7f) + side, head, Vector2.Lerp(tail, head, 0.7f) - side], color.WithAlpha(0.8f * (1f - t)));
        Canvas.Polygon([tail, Vector2.Lerp(tail, head, 0.7f) + side * 0.4f, head, Vector2.Lerp(tail, head, 0.7f) - side * 0.4f], Color.White.WithAlpha(1f - t));
    }, delay);

    /// <summary>팽팽하게 당겼다 놓은 실.</summary>
    public void String(Vector2 from, Vector2 to, Color color) => Add(0.3f, t =>
    {
        var along = to - from;
        var side = Vector2.Normalize(new Vector2(-along.Y, along.X));
        var previous = from;
        for (int i = 1; i <= 16; i++)
        {
            float s = i / 16f;
            float wave = MathF.Sin(s * MathF.PI) * MathF.Sin(t * 26f) * 0.16f * (1f - t);
            var next = from + along * s + side * wave;
            Raylib.DrawLineEx(previous, next, 0.05f, color.WithAlpha(1f - t));
            previous = next;
        }
    });

    // 번짐

    public void Ring(Vector2 at, float radius, Color color, float life = 0.35f, float thickness = 0.12f, float delay = 0f) =>
        Add(life, t => Canvas.Ring(at, radius * Ease.OutCubic(t), thickness * (1f - t), color.WithAlpha(1f - t)), delay);

    /// <summary>부딪힌 자리의 번쩍임과 튀는 불꽃.</summary>
    public void Spark(Vector2 at, Vector2 direction, Color color, float weight)
    {
        Add(0.13f, t =>
        {
            float r = (0.2f + 0.16f * weight) * (1f - t * 0.5f);
            for (int i = 0; i < 4; i++)
            {
                var axis = Canvas.Direction(MathF.PI * i / 4f + 0.3f);
                var side = new Vector2(-axis.Y, axis.X) * 0.05f * weight;
                float reach = i % 2 == 0 ? r * 1.5f : r;
                Canvas.Polygon([at - axis * reach, at + side, at + axis * reach, at - side], Color.White.WithAlpha(1f - t));
            }
        });
        _particles.Burst(at, 4 + (int)(4 * weight), 4.5f + weight, 0.26f, 0.09f, color, ParticleShape.Spark, drag: 5f, direction: direction, spread: 2.2f);
    }

    public void Dust(Vector2 at, int count = 4) => _particles.Burst(
        at, count, 0.9f, 0.45f, 0.2f, Canvas.Rgb(0xb8a894).WithAlpha(0.4f), ParticleShape.Circle, drag: 3f, gravity: -0.4f);

    public void Smoke(Vector2 at, int count, Color color, float size = 0.3f) => _particles.Burst(
        at, count, 1.3f, 0.7f, size, color.WithAlpha(0.6f), ParticleShape.Circle, drag: 2.4f, gravity: -0.7f);

    /// <summary>원본의 작은 그림 하나가 떠올랐다 사라진다.</summary>
    public void Icon(string name, Vector2 at, Color color, float size = 0.4f, float life = 0.8f, float delay = 0f)
    {
        var image = sprites.Image(name).Crisp();
        Add(life, t => image.Draw(
            new Rectangle(at.X - size / 2f, at.Y - size / 2f - 0.6f * Ease.OutCubic(t), size, size), color.WithAlpha(1f - Ease.InCubic(t))), delay);
    }

    /// <summary>치유의 빛. 십자가 몇 개가 떠오른다.</summary>
    public void Heal(Vector2 at, Color color)
    {
        for (int i = 0; i < 4; i++)
        {
            var spot = at + new Vector2((_random.NextSingle() - 0.5f) * 0.8f, (_random.NextSingle() - 0.3f) * 0.6f);
            Icon("vfx/heal", spot, color, 0.16f + _random.NextSingle() * 0.12f, 0.8f, i * 0.07f);
        }
    }

    /// <summary>불러내는 자리의 둥근 문양.</summary>
    public void Circle(Vector2 at, float radius, Color color) => Add(0.9f, t =>
    {
        float open = Ease.OutBack(Math.Clamp(t * 3f, 0f, 1f)) * radius;
        var ink = color.WithAlpha(1f - Ease.InCubic(t));
        Canvas.Ring(at, open, 0.07f, ink);
        Canvas.Ring(at, open * 0.72f, 0.03f, ink);
        for (int i = 0; i < 5; i++)
        {
            var a = at + Canvas.Direction(t * 2f + MathF.Tau * i / 5f) * open * 0.72f;
            var b = at + Canvas.Direction(t * 2f + MathF.Tau * (i + 2) / 5f) * open * 0.72f;
            Raylib.DrawLineEx(a, b, 0.03f, ink);
        }
    });

    /// <summary>적을 가리키는 표시. 위에서 내려와 박힌다.</summary>
    public void Mark(Func<Vector2> at, Color color, float life = 1.1f) => Add(life, t =>
    {
        float drop = (1f - Ease.OutCubic(Math.Clamp(t * 5f, 0f, 1f))) * 0.8f;
        var tip = at() + new Vector2(0f, -0.08f - drop);
        var ink = color.WithAlpha(1f - Ease.InCubic(t));
        Canvas.Polygon([tip, tip + new Vector2(-0.18f, -0.26f), tip + new Vector2(0.18f, -0.26f)], ink);
        Canvas.Rect(tip.X - 0.07f, tip.Y - 0.5f, 0.14f, 0.26f, ink);
    });

    /// <summary>빠르게 지나간 자리에 남는 잔상 줄.</summary>
    public void Trail(Vector2 from, Vector2 to, Color color, float width = 0.5f) => Add(0.28f, t =>
    {
        var along = to - from;
        if (along.LengthSquared() < 0.01f)
            return;
        var side = Vector2.Normalize(new Vector2(-along.Y, along.X)) * width / 2f * (1f - t);
        var tail = Vector2.Lerp(from, to, Ease.InOut(t));
        Canvas.Polygon([tail, to + side, to - side], color.WithAlpha(0.5f * (1f - t)));
    });

    /// <summary>폭발. 번쩍임, 불꽃, 연기, 파편.</summary>
    public void Blast(Vector2 at, float radius)
    {
        Add(0.4f, t =>
        {
            Canvas.Circle(at, radius * Ease.OutCubic(t), Canvas.Rgb(0xffb347).WithAlpha(0.7f * (1f - t)));
            Canvas.Circle(at, radius * 0.6f * Ease.OutCubic(t), Canvas.Rgb(0xfff2c0).WithAlpha(1f - t));
        });
        Ring(at, radius * 1.4f, Canvas.Rgb(0xffd98a));
        Smoke(at, 10, Canvas.Rgb(0x4a4048), 0.45f);
        foreach (uint hex in (uint[])[0xd05050, 0x5078c8, 0xe0b040, 0x60a060])
            _particles.Burst(at, 4, 5f, 0.7f, 0.13f, Canvas.Rgb(hex), ParticleShape.Square, drag: 1.5f, gravity: 7f);
    }

    /// <summary>부서져 튀는 조각.</summary>
    public void Debris(Vector2 at, Color color, int count = 8) =>
        _particles.Burst(at, count, 3.2f, 0.55f, 0.13f, color, ParticleShape.Square, drag: 1.2f, gravity: 8f);
}
