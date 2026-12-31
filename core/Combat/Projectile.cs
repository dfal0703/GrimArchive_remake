using System.Numerics;
using Grim.Core.Units;

namespace Grim.Core.Combat;

/// <summary>날아가는 것 하나. 노린 상대를 따라가다가, 벽이나 닫힌 문에 닿으면 사라진다.</summary>
public sealed class Projectile
{
    internal Projectile(int id, Cast cast, Unit target, Vector2 position)
    {
        Id = id;
        Cast = cast;
        Target = target;
        Position = position;
        Direction = Vector2.Normalize(target.Position - position + new Vector2(1e-4f, 0f));
    }

    public int Id { get; }
    public Cast Cast { get; }
    public SkillDefinition Skill => Cast.Skill;
    public Unit Target { get; }
    public Vector2 Position { get; internal set; }

    /// <summary>날아가는 쪽. 길이는 1이다.</summary>
    public Vector2 Direction { get; internal set; }
}
