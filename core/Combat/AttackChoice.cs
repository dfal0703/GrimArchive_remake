using Grim.Core.Humans;
using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Core.Combat;

/// <summary>상대를 어떤 기술로 칠지 고른다.</summary>
internal sealed class AttackChoice(Game game)
{
    /// <summary>지금 자리에서 그 상대에게 쓸 가장 좋은 기술. 쓸 것이 없으면 null이다.</summary>
    internal int? Choose(Unit unit, Unit target)
    {
        int? best = null;
        double bestScore = double.MinValue;
        var skills = unit.Definition.Skills;
        for (int slot = 0; slot < skills.Count; slot++)
        {
            if (!CanUse(unit, slot, target))
                continue;
            double score = Priority(unit, skills[slot], target);
            if (score > bestScore)
                (best, bestScore) = (slot, score);
        }
        return best;
    }

    /// <summary>지금 자리에서 그 상대에게 쓸 수 있는 공격인지.</summary>
    internal bool CanUse(Unit unit, int slot, Unit target)
    {
        var skill = unit.Definition.Skills[slot];
        return skill.Aim is not (SkillAim.Ally or SkillAim.Tower) && game.Fighting.IsReady(unit, slot)
            && (skill.Aim == SkillAim.Self ? CanSummon(unit, skill) : InReach(unit, skill, target)) && IsRightTime(unit, skill, target);
    }

    /// <summary>쓸 수 있는 공격끼리 견주는 점수.</summary>
    internal double Priority(Unit unit, SkillDefinition skill, Unit target)
    {
        double expected = 0.0;
        if (skill.Damage is { } damage)
        {
            double scale = (damage.Ambush ? CombatMath.AmbushScale : 1.0) * damage.FinishScale(target.HealthRatio);
            expected = CombatMath.RawDamage(skill.Nature, damage.Power, unit.Stats, target.Stats) * scale * damage.Hits;
        }

        // 인류는 그 종의 체력을 알 만큼 겪어야 얼마나 깎이는지를 셈에 넣는다.
        bool knowsHealth = unit.Mind?.Briefing.Knows(target.Definition, Insight.Health) ?? true;
        int gap = unit.Body.GapTo(target.Body);
        double bonus = skill.Kind switch
        {
            SkillKind.Basic or SkillKind.Single => knowsHealth ? CombatMath.SingleBonus(expected, target.Health) : 0.0,
            SkillKind.Area => AreaBonus(unit, skill, target),
            SkillKind.Evasive => CombatMath.EvasiveBonus(gap, unit.HealthRatio, unit.IsHuman ? unit.Morale : null),
            SkillKind.Breakthrough => CombatMath.BreakthroughBonus(gap, IsStraight(unit, target)),
            _ => 0.0,
        };
        return CombatMath.SkillPriority(skill, knowsHealth && expected >= target.Health, unit.Stats.MaxMana, bonus);
    }

    private double AreaBonus(Unit unit, SkillDefinition skill, Unit target)
    {
        var cells = Footprint.Of(game.Dungeon, unit, skill, target);
        int targets = game.Dungeon.UnitsIn(cells).Count(u => u.IsEnemyOf(unit) && u.IsTargetable);
        return CombatMath.AreaBonus(cells.Count, targets);
    }

    private static bool IsStraight(Unit unit, Unit target)
    {
        var to = target.At - unit.At;
        return to.X == 0 || to.Y == 0 || Math.Abs(to.X) == Math.Abs(to.Y);
    }

    /// <summary>기술이 닿는 자리에 그 상대가 있는지.</summary>
    internal bool InReach(Unit unit, SkillDefinition skill, Unit target)
    {
        if (skill.Motion == SkillMotion.Behind && game.Footwork.CellBehind(unit, target) is null)
            return false;
        return skill.Area == SkillArea.Target
            ? game.Dungeon.Reaches(unit.Body, target.Body, skill.Range, skill.IsStraight ? Opening.Shot : Opening.Sight)
            : Footprint.Of(game.Dungeon, unit, skill, target).Any(target.Body.Contains) && game.Dungeon.HasSight(unit.Body, target.Body);
    }

    /// <summary>기술을 쓰기 알맞은 때인지.</summary>
    private bool IsRightTime(Unit unit, SkillDefinition skill, Unit target)
    {
        double value = skill.When?.Value ?? 0.0;
        return (skill.When?.Use ?? SkillUse.Always) switch
        {
            SkillUse.Always => true,
            SkillUse.Crowd => Stance.EnemiesBeside(game.Dungeon, unit, unit.Body) >= value,
            SkillUse.FarTarget => unit.Body.GapTo(target.Body) > value,
            SkillUse.CloseTarget => unit.Body.GapTo(target.Body) <= 1,
            SkillUse.SelfHurt => unit.HealthRatio <= value && Stance.HasEnemyBeside(game.Dungeon, unit),
            SkillUse.Unnoticed => target.Target != unit && unit.Body.GapTo(target.Body) <= Math.Max(1, skill.Range),
            SkillUse.TargetHealed => game.Time - target.LastHealed <= 6.0 && !target.Has(StatusKind.HealCut),
            SkillUse.Rage => unit.HealthRatio <= value && !unit.Spent.Contains(skill.Id),
            _ => false,
        };
    }

    /// <summary>불러낼 자리가 남았는지. 인형에게 내리는 명령이면 그 명령을 아직 받지 않은 인형이 있는지.</summary>
    private bool CanSummon(Unit unit, SkillDefinition skill)
    {
        foreach (var effect in skill.Effects)
        {
            if (effect is SummonEffect summon
                && game.Units.Count(u => u.IsAlive && u.Summoner == unit && u.Definition.Id == summon.Unit) >= summon.Limit)
                return false;
            if (effect is CommandEffect && !game.Units.Any(u => u.IsDollOf(unit) && !u.Has(StatusKind.Taunt)))
                return false;
        }
        return true;
    }
}
