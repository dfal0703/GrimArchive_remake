using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Core.Combat;

/// <summary>싸우는 아군을 고치고 지키는 일.</summary>
internal sealed class Support(Game game)
{
    /// <summary>아군을 고치거나 지키는 기술을 쓸 때면 쓴다. 치료가 급한 아군이 멀면 다가간다.</summary>
    internal bool TryHelp(Unit unit, Room? within, bool inFight)
    {
        var marked = unit.Mind?.DirectiveAt(game.Time) is { Kind: DirectiveKind.Suppress } directive ? directive.Target : null;
        var skills = unit.Definition.Skills;
        for (int slot = 0; slot < skills.Count; slot++)
        {
            var skill = skills[slot];
            if (skill.Aim is not (SkillAim.Ally or SkillAim.Tower) || (!inFight && !IsFightNear(unit)))
                continue;
            if (Patient(unit, skill, within, marked) is not { } ally)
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
            return game.Movement.Go(unit, PathGoal.Within(ally.Body, skill.Range), new WalkRules(within), haste);
        }
        return false;
    }

    /// <summary>그 기술로 도울 아군. 체력이 가장 적은 비율로 남은 쪽부터다.</summary>
    /// <param name="marked">리더가 제압하라고 한 적. 공격을 북돋우는 기술은 그 적을 치는 아군부터 준다</param>
    internal Unit? Patient(Unit unit, SkillDefinition skill, Room? within, Unit? marked = null)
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
            if (wanted && (best is null || IsFirst(ally, best)))
                best = ally;
        }
        return best;

        bool IsFirst(Unit ally, Unit other) => use == SkillUse.AllyFighting && marked is not null && (ally.Target == marked) != (other.Target == marked)
            ? ally.Target == marked
            : ally.HealthRatio < other.HealthRatio;
    }

    /// <summary>그쪽에서 도움이 급한 이들. 크게 다친 채, 또는 꼼짝 못 하는 채 공격받고 있다.</summary>
    internal IEnumerable<Unit> InPeril(Side side) => game.Units.Where(u => u.Side == side && u.IsTargetable && !u.Definition.Structure
        && (u.HealthRatio <= game.Tuning.Humans.Directives.LowHealth + 1e-9 || u.IsDisabled) && IsThreatened(u));

    /// <summary>도움이 급한 아군을 노리는 적들. 더 급한 아군을 노리는 쪽이 앞이다.</summary>
    internal IEnumerable<Unit> MenacesOf(Unit unit) => InPeril(unit.Side).OrderBy(a => a.HealthRatio).ThenBy(a => a.Id)
        .SelectMany(a => game.Units.Where(e => IsMenacing(e, a)));

    /// <summary>누군가 그 유닛을 노리고 때리는 중인지.</summary>
    private bool IsThreatened(Unit unit) =>
        unit.IsFighting(game.Time) && game.Units.Any(u => IsMenacing(u, unit));

    private bool IsMenacing(Unit enemy, Unit unit) =>
        enemy.IsEnemyOf(unit) && enemy.IsPresent && enemy.Target == unit && enemy.IsFighting(game.Time);

    private bool IsFightNear(Unit unit) => unit.IsFighting(game.Time) || game.Units.Any(u =>
        u.Side == unit.Side && u.IsPresent && u.Target is not null && u.IsFighting(game.Time) && u.Body.GapTo(unit.Body) <= 8);
}
