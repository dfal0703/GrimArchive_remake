using System.Numerics;
using Raylib_cs;

namespace Grim.Engine;

public enum ParticleShape
{
    Square,
    Circle,
    Spark,
}

/// <summary>잠깐 흩어졌다 작아지며 사라지는 조각들. 거리의 단위는 그리는 좌표(칸)를 따른다.</summary>
public sealed class ParticleSystem
{
    private readonly record struct Particle(
        Vector2 Position, Vector2 Velocity, float Life, float Size, Color Color, ParticleShape Shape, float Drag, float Gravity, float Age = 0f);

    private readonly List<Particle> _items = [];
    private readonly Random _random = new(7);

    /// <summary>한 점에서 사방으로 흩뿌린다.</summary>
    /// <param name="drag">1초마다 속도가 줄어드는 정도</param>
    /// <param name="gravity">1초마다 아래로 더해지는 속도</param>
    /// <param name="direction">흩뿌릴 쪽. 주지 않으면 모든 쪽이다</param>
    /// <param name="spread">그쪽에서 벌어지는 각도(라디안)</param>
    public void Burst(Vector2 at, int count, float speed, float life, float size, Color color, ParticleShape shape,
        float drag, float gravity = 0f, Vector2 direction = default, float spread = MathF.Tau)
    {
        float aim = direction == default ? 0f : MathF.Atan2(direction.Y, direction.X);
        for (int i = 0; i < count; i++)
        {
            float angle = aim + (_random.NextSingle() - 0.5f) * spread;
            float power = speed * (0.4f + 0.6f * _random.NextSingle());
            _items.Add(new Particle(
                at, Canvas.Direction(angle) * power, life * (0.6f + 0.4f * _random.NextSingle()), size * (0.6f + 0.6f * _random.NextSingle()),
                color, shape, drag, gravity));
        }
    }

    public void Update(float dt)
    {
        for (int i = _items.Count - 1; i >= 0; i--)
        {
            var item = _items[i];
            float age = item.Age + dt;
            if (age >= item.Life)
            {
                _items[i] = _items[^1];
                _items.RemoveAt(_items.Count - 1);
                continue;
            }
            var velocity = item.Velocity * MathF.Exp(-item.Drag * dt);
            velocity.Y += item.Gravity * dt;
            _items[i] = item with { Position = item.Position + velocity * dt, Velocity = velocity, Age = age };
        }
    }

    public void Draw()
    {
        foreach (var item in _items)
        {
            float t = item.Age / item.Life;
            float size = item.Size * (1f - t);
            var color = item.Color.WithAlpha(1f - t * t);
            switch (item.Shape)
            {
                case ParticleShape.Circle:
                    Raylib.DrawCircleSector(item.Position, size / 2f, 0f, 360f, 12, color);
                    break;
                case ParticleShape.Spark:
                    var tail = item.Velocity.LengthSquared() > 0.0001f ? Vector2.Normalize(item.Velocity) * size * 2.5f : new Vector2(size, 0f);
                    Raylib.DrawLineEx(item.Position - tail / 2f, item.Position + tail / 2f, size * 0.35f, color);
                    break;
                default:
                    Canvas.Rect(item.Position.X - size / 2f, item.Position.Y - size / 2f, size, size, color);
                    break;
            }
        }
    }
}
