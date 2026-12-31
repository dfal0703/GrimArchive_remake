using System.Numerics;
using Grim.Core.Humans;
using Grim.Core.Units;

namespace Grim.Core.Combat;

/// <summary>공격이 닿는 순간 맞는 쪽이 막거나 피하는지와, 얼마나 다치는지를 정한다. 식은 <see cref="CombatMath"/>에 있다.</summary>
internal sealed class Strikes(Game game)
{
    /// <summary>공격을 피하려고 비켜서는 거리(칸).</summary>
    private const double DodgeDistance = 1.0;

    private const double EvadeSeconds = 0.18;

    private static readonly Defense[] AllDefenses = [Defense.Guard, Defense.Evade, Defense.Blink, Defense.Parry];

    /// <summary>공격 하나가 들어간다. 맞는 쪽이 막거나 피하는지 보고, 그만큼 다치게 한다.</summary>
    internal StrikeResult Land(Cast cast, Unit target, DamageEffect damage)
    {
        var attacker = cast.Caster;
        var skill = cast.Skill;
        double noticedFor = cast.Noticed.TryGetValue(target, out double since) ? game.Time - since : -1.0;
        double reaction = CombatMath.ReactionSeconds(
            target.Stats, target.IsHuman ? Morale.ReactionScale(target.Mood) : 1.0);
        bool ready = noticedFor >= reaction && !damage.Ambush;
        bool ambush = !ready;
        bool stout = ambush && target.Definition.Trait(TraitKind.AmbushGuard) is not null;

        var result = StrikeResult.Hit;
        double guard = 0.0;
        bool critical = cast.IsCritical;
        if ((ready || stout) && CanDefend(target) && game.Dice.Next() < game.Tuning.Combat.DefenseTrigger)
            result = Defend(cast, target, Math.Max(0.0, noticedFor - reaction), ref critical, out guard);

        double dealt = 0.0;
        if (result is StrikeResult.Hit or StrikeResult.Guarded)
        {
            double raw = CombatMath.RawDamage(skill.Nature, damage.Power, attacker.Stats, target.Stats);
            double scale = (ambush && !stout ? CombatMath.AmbushScale : 1.0) * (critical ? CombatMath.CriticalScale : 1.0)
                * damage.FinishScale(target.HealthRatio) * TakenScale(target, attacker) * GearScale(attacker, target)
                * (attacker.Tower?.Efficiency ?? 1.0);
            dealt = CombatMath.ScaledDamage(raw, scale);
            if (result == StrikeResult.Guarded)
                dealt = CombatMath.GuardedDamage(dealt, guard);
        }

        attacker.NoteFight(target, game.Time);
        game.Emit(new Struck(attacker, target, skill, result, dealt, critical && dealt > 0.0, ambush && !stout));
        if (dealt > 0.0)
        {
            game.Senses.Noise(target.Eye, NoiseKind.Blow, target);
            if (attacker.IsHuman)
                game.Scouting.Record(ExperienceKind.MonsterHit, target.Definition.Id, attacker, target.At);
            game.Wounds.Hurt(target, dealt, attacker, critical);
        }
        return result;
    }

    private static bool CanDefend(Unit unit) => !unit.IsHelpless && !unit.Has(StatusKind.Lock) && !unit.Definition.Structure;

    /// <summary>할 수 있는 방어 가운데 하나를 골라 해 본다.</summary>
    /// <param name="leeway">알아차린 뒤 몸을 움직일 수 있었던 시간(초)</param>
    /// <param name="guard">막았으면 막아 낸 비율(%)</param>
    private StrikeResult Defend(Cast cast, Unit target, double leeway, ref bool critical, out double guard)
    {
        guard = 0.0;
        var attacker = cast.Caster;
        double? morale = target.IsHuman ? target.Morale : null;
        double bonus = target.IsHuman ? Morale.DefenseBonus(target.Mood) : 0.0;
        var escape = SafeCell(cast, target);
        double reach = CombatMath.EvadeReach(target.Stats, leeway);

        var options = new List<Defense>(4);
        var scores = new List<double>(4);
        foreach (var defense in AllDefenses)
        {
            bool possible = defense switch
            {
                Defense.Evade => escape is not null && target.CanMove && !target.Walk.IsStepping && reach >= DodgeDistance,
                Defense.Blink => escape is not null && target.CanMove && !target.Walk.IsStepping
                    && target.Stats.Arcana >= CombatMath.BlinkArcana && target.Mana >= target.Stats.MaxMana * CombatMath.BlinkManaRatio
                    && target.Stats.MaxMana > 0.0,
                _ => true,
            };
            if (!possible)
                continue;
            options.Add(defense);
            scores.Add(CombatMath.DefenseScore(defense, target.Stats, morale));
        }
        int pick = game.Dice.Weighted(CombatMath.DefenseWeights(scores));
        if (pick < 0)
            return StrikeResult.Hit;

        double score = scores[pick];
        double strength = attacker.Stats.Strength;
        switch (options[pick])
        {
            case Defense.Guard:
                guard = CombatMath.GuardChance(score, strength, bonus);
                return StrikeResult.Guarded;

            case Defense.Evade:
                if (game.Dice.Chance(CombatMath.EvadeChance(score, strength, reach - DodgeDistance, bonus)))
                {
                    game.Footwork.Shift(target, escape!.Value, EvadeSeconds, StrikeResult.Evaded);
                    return StrikeResult.Evaded;
                }
                critical = true;
                return StrikeResult.Hit;

            case Defense.Blink:
                bool blinked = game.Dice.Chance(CombatMath.BlinkChance(score, strength, bonus));
                target.Mana -= CombatMath.BlinkMana(target.Stats.MaxMana, target.Mana, blinked);
                if (!blinked)
                    return StrikeResult.Hit;
                game.Footwork.Shift(target, escape!.Value, 0.01, StrikeResult.Blinked);
                return StrikeResult.Blinked;

            default:
                if (game.Dice.Chance(CombatMath.ParryChance(score, attacker.Stats, leeway, bonus)))
                {
                    if (attacker.Body.GapTo(target.Body) <= 1)
                        game.Wounds.Afflict(attacker, new StatusEffect(StatusKind.Stagger, CombatMath.StaggerSeconds), target);
                    return StrikeResult.Parried;
                }
                game.Wounds.Afflict(target, new StatusEffect(StatusKind.Stagger, CombatMath.StaggerSeconds), attacker);
                return StrikeResult.Hit;
        }
    }

    /// <summary>공격 범위 밖의 가까운 빈 칸. 때린 쪽에서 멀어지는 칸을 먼저 고른다.</summary>
    private Cell? SafeCell(Cast cast, Unit target)
    {
        Cell? best = null;
        double bestScore = double.MaxValue;
        var room = game.Dungeon.RoomAt(target.At);
        for (var side = Facing.North; side <= Facing.NorthWest; side++)
        {
            var cell = target.At + side.Step();
            var body = new CellRect(cell, target.Definition.Size);
            if (!game.Dungeon.IsFree(body, target) || (room is not null && game.Dungeon.RoomAt(cell) != room)
                || cast.Cells.Any(body.Contains) || game.Traps.IsKnownAt(target, body))
                continue;
            double score = -Vector2.Distance(body.Center, cast.Caster.Position) + (side.IsDiagonal() ? 0.2 : 0.0);
            if (score < bestScore)
                (best, bestScore) = (cell, score);
        }
        return best;
    }

    /// <summary>맞는 쪽의 상태와 특성에 따라 받는 피해가 달라지는 배율.</summary>
    private double TakenScale(Unit target, Unit attacker)
    {
        double scale = (target.Status(StatusKind.Guard)?.Value ?? 1.0) * (target.Status(StatusKind.Lock)?.Value ?? 1.0);
        bool close = target.Body.GapTo(attacker.Body) <= 1;
        if (close && target.Definition.Trait(TraitKind.Paired) is { } paired
            && game.Units.Any(u => u != target && u.IsPresent && u.Side == target.Side && u.Body.GapTo(target.Body) <= 1))
            scale *= paired.Value;
        if (target.Definition.Trait(TraitKind.WoodenShield) is { } shield && IsAhead(target, attacker))
            scale *= shield.Value;
        return scale;
    }

    /// <summary>그 종에 맞춰 만든 장비를 갖춘 인류는 더 세게 때리고 덜 맞는다.</summary>
    private double GearScale(Unit attacker, Unit target)
    {
        double scale = 1.0;
        if (attacker.Mind?.Briefing.Knows(target.Definition, Insight.Gear) == true)
            scale *= game.Tuning.Humans.GearAttack;
        if (target.Mind?.Briefing.Knows(attacker.Definition, Insight.Gear) == true)
            scale *= game.Tuning.Humans.GearDefense;
        return scale;
    }

    private static bool IsAhead(Unit unit, Unit other)
    {
        var to = other.Position - unit.Position;
        return Facings.AngleBetween(MathF.Atan2(to.Y, to.X), unit.Facing.Angle()) <= MathF.PI * 0.4f;
    }
}
