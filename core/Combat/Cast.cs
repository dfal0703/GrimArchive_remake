using Grim.Core.Units;

namespace Grim.Core.Combat;

/// <summary>쓰고 있는 기술 하나. 준비 시간이 지나면 효과가 나간다.</summary>
public sealed class Cast
{
    internal Cast(Unit caster, int slot, Unit? target, Facing facing, IReadOnlyList<Cell> cells, double windup, bool critical)
    {
        Caster = caster;
        Slot = slot;
        Skill = caster.Definition.Skills[slot];
        Target = target;
        Facing = facing;
        Cells = cells;
        Windup = windup;
        IsCritical = critical;
        Strikes = Skill.Area == SkillArea.Ring ? cells.Count : Skill.Damage?.Hits ?? 1;
        NextStrike = windup;
    }

    public Unit Caster { get; }
    public int Slot { get; }
    public SkillDefinition Skill { get; }

    /// <summary>노린 유닛. 자기 둘레에 쓰는 기술이면 없을 수 있다.</summary>
    public Unit? Target { get; }

    public Facing Facing { get; }

    /// <summary>효과가 닿을 칸. 기술을 쓰기 시작할 때 정해지고 그 뒤로 바뀌지 않는다.</summary>
    public IReadOnlyList<Cell> Cells { get; }

    /// <summary>준비 시간(초).</summary>
    public double Windup { get; }

    public double Elapsed { get; internal set; }

    /// <summary>치명타인지. 시작할 때 미리 정한다.</summary>
    public bool IsCritical { get; }

    /// <summary>효과가 나가기 전인지.</summary>
    public bool IsWindingUp => StrikesDone == 0;

    internal int Strikes { get; }

    internal int StrikesDone { get; set; }

    internal double NextStrike { get; set; }

    /// <summary>위협을 알아차린 유닛과 그때.</summary>
    internal Dictionary<Unit, double> Noticed { get; } = [];
}
