using System.Numerics;
using Raylib_cs;

namespace Grim.Engine;

public enum ParticleShape
{
    Square,
    Circle,
    Spark,
    Ring,
}

/// <summary>입자 하나의 처음 모습. 위치와 속도의 단위는 그리는 좌표(칸)를 따른다.</summary>
/// <param name="Drag">1초마다 속도가 줄어드는 정도</param>
/// <param name="Gravity">1초마다 아래로 더해지는 속도</param>
/// <param name="EndSize">사라질 때의 크기 비율</param>
public readonly record struct Particle(
    Vector2 Position, Vector2 Velocity, float Life, float Size, Color Color,
    ParticleShape Shape = ParticleShape.Square, float Drag = 0f, float Gravity = 0f, float EndSize = 0f, Color? EndColor = null);

/// <summary>잠깐 흩어졌다 사라지는 조각들.</summary>
public sealed class ParticleSystem(int seed = 7)
{
    private readonly List<(Particle Start, Vector2 Position, Vector2 Velocity, float Age)> _items = [];
    private readonly Random _random = new(seed);

    public int Count => _items.Count;

    public void Add(Particle particle) => _items.Add((particle, particle.Position, particle.Velocity, 0f));

    /// <summary>한 점에서 사방으로 흩뿌린다.</summary>
    public void Burst(Vector2 at, int count, float speed, float life, float size, Color color, ParticleShape shape = ParticleShape.Square,
        float gravity = 0f, float drag = 3f, Vector2 direction = default, float spread = MathF.Tau)
    {
        float aim = direction == default ? 0f : MathF.Atan2(direction.Y, direction.X);
        for (int i = 0; i < count; i++)
        {
            float angle = aim + (_random.NextSingle() - 0.5f) * spread;
            float power = speed * (0.4f + 0.6f * _random.NextSingle());
            Add(new Particle(
                at, Canvas.Direction(angle) * power, life * (0.6f + 0.4f * _random.NextSingle()), size * (0.6f + 0.6f * _random.NextSingle()),
                color, shape, drag, gravity));
        }
    }

    public void Update(float dt)
    {
        for (int i = _items.Count - 1; i >= 0; i--)
        {
            var (start, position, velocity, age) = _items[i];
            age += dt;
            if (age >= start.Life)
            {
                _items[i] = _items[^1];
                _items.RemoveAt(_items.Count - 1);
                continue;
            }
            velocity *= MathF.Exp(-start.Drag * dt);
            velocity.Y += start.Gravity * dt;
            _items[i] = (start, position + velocity * dt, velocity, age);
        }
    }

    public void Draw()
    {
        foreach (var (start, position, velocity, age) in _items)
        {
            float t = age / start.Life;
            float size = start.Size * (1f + (start.EndSize - 1f) * t);
            var color = Canvas.Mix(start.Color, start.EndColor ?? start.Color, t).WithAlpha(1f - t * t);
            switch (start.Shape)
            {
                case ParticleShape.Circle:
                    Raylib.DrawCircleSector(position, size / 2f, 0f, 360f, 12, color);
                    break;
                case ParticleShape.Spark:
                    var tail = velocity.LengthSquared() > 0.0001f ? Vector2.Normalize(velocity) * size * 2.5f : new Vector2(size, 0f);
                    Raylib.DrawLineEx(position - tail / 2f, position + tail / 2f, size * 0.35f, color);
                    break;
                case ParticleShape.Ring:
                    Canvas.Ring(position, size / 2f, size * 0.08f, color);
                    break;
                default:
                    Raylib.DrawRectangleRec(new Rectangle(position.X - size / 2f, position.Y - size / 2f, size, size), color);
                    break;
            }
        }
    }

    public void Clear() => _items.Clear();
}
