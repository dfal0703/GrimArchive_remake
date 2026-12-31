using System.Numerics;
using Grim.Core.Units;

namespace Grim.Core.Combat;

/// <summary>날아가는 것 하나. 노린 상대를 따라가다가, 벽이나 닫힌 문에 막히면 사라진다.</summary>
public sealed class Projectile
{
    /// <param name="from">쏘는 몸에서 상대가 보이는 칸</param>
    /// <param name="spot">상대의 몸에서 겨눈 곳. 몸 한가운데에서 떨어진 거리다</param>
    internal Projectile(int id, Cast cast, Unit target, Vector2 position, Cell from, Vector2 spot)
    {
        Id = id;
        Cast = cast;
        Target = target;
        Position = position;
        Clear = from;
        Spot = spot;
        Direction = Vector2.Normalize(target.Position + spot - position + new Vector2(1e-4f, 0f));
    }

    public int Id { get; }
    public Cast Cast { get; }
    public SkillDefinition Skill => Cast.Skill;
    public Unit Target { get; }
    public Vector2 Position { get; internal set; }

    /// <summary>날아가는 쪽. 길이는 1이다.</summary>
    public Vector2 Direction { get; internal set; }

    internal Vector2 Spot { get; }

    /// <summary>마지막으로 지난 트인 칸.</summary>
    internal Cell Clear { get; set; }
}
