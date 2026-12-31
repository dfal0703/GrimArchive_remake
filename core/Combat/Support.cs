using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Core.Combat;

/// <summary>싸우는 아군을 고치고 지키는 일.</summary>
internal sealed class Support(Game game)
{
    /// <summary>아군을 고치거나 지키는 기술을 쓸 때면 쓴다. 치료가 급한 아군이 멀면 다가간다.</summary>
    internal bool TryHelp(Unit unit, Room? within, bool inFight)
    {
        var skills = unit.Definition.Skills;
        for (int slot = 0; slot < skills.Count; slot++)
        {
            var skill = skills[slot];
            if (skill.Aim is not (SkillAim.Ally or SkillAim.Tower) || (!inFight && !IsFightNear(unit)))
                continue;
            if (Patient(unit, skill, within) is not { } ally)
                continue;
            if (game.Fighting.IsReady(unit, slot) && game.Dungeon.Reaches(unit.Body, ally.Body, skill.Range))
            {
                unit.Intent = Intent.Support;
                game.Fighting.Begin(unit, slot, ally);
                return true;
            }
            bool isHealer = unit.Definition.Role is UnitRole.MeleeSupport or UnitRole.RangedSupport;
            if (!isHealer || unit.Cooldowns[slot] > 1.0 || unit.Recovery > 0.0 || game.Dungeon.Reaches(unit.Body, ally.Body, skill.Range))
                continue;
            unit.Intent = Intent.Support;
            double haste = 1.0 + (unit.Definition.Trait(TraitKind.EmergencyDispatch)?.Value ?? 0.0);
            return game.Movement.Go(unit, PathGoal.Within(ally.Body, skill.Range), new Movement.Rules(within), haste);
        }
        return false;
    }

    /// <summary>그 기술로 도울 아군. 체력이 가장 적은 비율로 남은 쪽부터다.</summary>
    private Unit? Patient(Unit unit, SkillDefinition skill, Room? within)
    {
        double value = skill.When?.Value ?? 1.0;
        var use = skill.When?.Use ?? SkillUse.AllyHurt;
        Unit? best = null;
        foreach (var ally in game.Units)
        {
            if (ally.Side != unit.Side || !ally.IsPresent || ally.Has(StatusKind.PlayDead)
                || (ally == unit && use != SkillUse.AllyHurt) || ally.Definition.Structure != (use == SkillUse.TowerHurt)
                || (within is not null && !ally.Body.Overlaps(within.Area)))
                continue;
            bool wanted = use switch
            {
                SkillUse.AllyHurt => ally.HealthRatio <= value && !(skill.Effects[0] is ShieldEffect && ally.Shield > 0.0),
                SkillUse.TowerHurt => ally.HealthRatio <= value && !ally.Has(StatusKind.Mend),
                SkillUse.AllyThreatened => ally.HealthRatio <= value && ally.Shield <= 0.0 && IsThreatened(ally),
                SkillUse.AllyBeside => ally.Body.GapTo(unit.Body) <= 1 && IsThreatened(ally) && !ally.Has(StatusKind.Guard),
                SkillUse.AllyFighting => ally.Target is not null && !ally.Has(StatusKind.AttackUp),
                SkillUse.LeaderThreatened => ally.Mind?.Party.Leader == ally && IsThreatened(ally),
                _ => false,
            };
            if (wanted && (best is null || ally.HealthRatio < best.HealthRatio))
                best = ally;
        }
        return best;
    }

    /// <summary>누군가 그 유닛을 노리고 때리는 중인지.</summary>
    private bool IsThreatened(Unit unit) =>
        unit.IsFighting(game.Time) && game.Units.Any(u => u.IsEnemyOf(unit) && u.IsPresent && u.Target == unit && u.IsFighting(game.Time));

    private bool IsFightNear(Unit unit) => unit.IsFighting(game.Time) || game.Units.Any(u =>
        u.Side == unit.Side && u.IsPresent && u.Target is not null && u.IsFighting(game.Time) && u.Body.GapTo(unit.Body) <= 8);
}
