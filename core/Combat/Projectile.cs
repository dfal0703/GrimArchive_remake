using System.Numerics;
using Grim.Core.Units;

namespace Grim.Core.Combat;

/// <summary>
/// 날아가는 것 하나. 노린 상대를 따라가다가, 그 상대가 벽 뒤로 숨으면 벽에 맞고 먼저 쓰러지면 마지막으로 겨눈 곳에 떨어진다.
/// </summary>
public sealed class Projectile
{
    /// <param name="spot">상대의 몸에서 겨눈 곳. 몸 한가운데에서 떨어진 거리다</param>
    internal Projectile(int id, Cast cast, Unit target, Vector2 position, Vector2 spot)
    {
        Id = id;
        Cast = cast;
        Target = target;
        Position = position;
        Spot = spot;
        Aim = target.Position + spot;
        Direction = Vector2.Normalize(Aim - position + new Vector2(1e-4f, 0f));
    }

    public int Id { get; }
    public Cast Cast { get; }
    public SkillDefinition Skill => Cast.Skill;
    public Unit Target { get; }
    public Vector2 Position { get; internal set; }

    /// <summary>날아가는 쪽. 길이는 1이다.</summary>
    public Vector2 Direction { get; internal set; }

    internal Vector2 Spot { get; }

    /// <summary>지금 향하는 자리.</summary>
    internal Vector2 Aim { get; set; }

    /// <summary>상대를 놓쳐, 마지막으로 겨눈 자리로 그냥 날아가는지.</summary>
    internal bool IsStray { get; set; }
}
