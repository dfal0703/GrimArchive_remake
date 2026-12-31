using System.Numerics;
using Grim.Core.Humans;
using Grim.Core.Units;

namespace Grim.Core.Combat;

/// <summary>기술을 쓰고 피해를 주고받는 일. 식은 <see cref="CombatMath"/>에 있다.</summary>
public sealed class Fighting
{
    /// <summary>한 바퀴 휘두를 때 한 칸에서 다음 칸으로 넘어가는 시간(초).</summary>
    private const double RingInterval = 0.05;

    /// <summary>이어서 때리는 기술의 간격(초).</summary>
    private const double HitInterval = 0.16;

    /// <summary>날아가던 것이 벽 모서리를 이만큼까지 파고들어도 스친 것으로 본다(칸). 움직이는 상대를 따라가느라 길이 휠 수 있다.</summary>
    private const float Graze = 0.15f;

    private const double EvadeSeconds = 0.18;
    private const double PushSeconds = 0.22;

    private static readonly Defense[] AllDefenses = [Defense.Guard, Defense.Evade, Defense.Blink, Defense.Parry];

    private readonly Game _game;
    private readonly List<Projectile> _projectiles = [];
    private int _nextProjectile;

    internal Fighting(Game game) => _game = game;

    public IReadOnlyList<Projectile> Projectiles => _projectiles;

    /// <summary>쿨타임과 마나가 되고, 지금 몸을 쓸 수 있는지. 거리와 때는 보지 않는다.</summary>
    public bool IsReady(Unit unit, int slot)
    {
        var skill = unit.Definition.Skills[slot];
        return unit.CanAct && !unit.Walk.IsStepping && unit.Cooldowns[slot] <= 0.0 && unit.Mana >= skill.Mana;
    }

    /// <summary>기술을 쓰기 시작한다. 사거리와 조건은 부르는 쪽에서 확인했다.</summary>
    internal Cast Begin(Unit unit, int slot, Unit? target)
    {
        var skill = unit.Definition.Skills[slot];
        unit.Walk.Halt();
        unit.Mana -= skill.Mana;
        if (target is not null && target != unit)
            unit.Facing = Facings.Of(target.Position - unit.Position) ?? unit.Facing;
        bool critical = skill is { Critical: true, Damage: not null } && _game.Dice.Chance(unit.Stats.Critical);
        double windup = CombatMath.Windup(skill, unit.Stats, unit.IsHuman ? Morale.WindupScale(StageOf(unit)) : 1.0);
        var cast = new Cast(unit, slot, target, unit.Facing, CellsOf(unit, skill, target), windup, critical);
        unit.Cast = cast;
        unit.HasBackedOff = false;
        if (skill.When is { Use: SkillUse.Rage })
            unit.Spent.Add(skill.Id);
        NoteFight(unit, target);
        NoticeThreat(cast);
        _game.Emit(new CastStarted(cast));
        return cast;
    }

    /// <summary>기술이 닿을 칸들.</summary>
    public IReadOnlyList<Cell> CellsOf(Unit unit, SkillDefinition skill, Unit? target)
    {
        var body = unit.Body;
        var toward = target is null || target == unit ? unit.Facing : Facings.Of(target.Position - unit.Position) ?? unit.Facing;
        switch (skill.Area)
        {
            case SkillArea.Target:
                return target is null ? [] : [.. AimedBody(target).Cells()];
            case SkillArea.Front:
                return [.. body.Cells().Select(c => c + toward.Step()).Where(c => !body.Contains(c)).Distinct()];
            case SkillArea.Around:
                return [.. body.Grow(skill.Reach).Cells().Where(c => !body.Contains(c) && !_game.Dungeon.IsRock(c))];
            case SkillArea.Ring:
                return [.. body.Grow(1).Cells().Where(c => !body.Contains(c)).OrderBy(c => TurnFrom(toward, c, body))];
            case SkillArea.FrontRow:
                var side = Straight(target is null ? unit.Facing.Step().ToVector() : target.Position - unit.Position);
                return [.. body.Cells().Select(c => c + side.Step()).Where(c => !body.Contains(c))];
            case SkillArea.Line:
                return Line(unit, target, skill.Reach);
            default:
                throw new ArgumentOutOfRangeException(nameof(skill));
        }
    }

    internal void Step(double dt)
    {
        // 기술이 새 유닛을 불러낼 수 있어서 번호로 돈다.
        for (int i = 0; i < _game.Units.Count; i++)
        {
            var unit = _game.Units[i];
            if (!unit.IsAlive)
                continue;
            StepStatuses(unit, dt);
            StepRecovery(unit, dt);
            if (unit.Cast is { } cast && !unit.Has(StatusKind.Stagger))
                StepCast(cast, dt);
        }
        StepProjectiles(dt);
    }

    /// <summary>하던 기술을 그만둔다. 쓴 마나는 돌아오지 않는다.</summary>
    internal void Cancel(Unit unit)
    {
        if (unit.Cast is not { } cast)
            return;
        unit.Cast = null;
        if (!cast.IsWindingUp)
            unit.Cooldowns[cast.Slot] = CombatMath.Cooldown(cast.Skill, unit.Stats);
    }

    /// <summary>그 유닛이 다른 층으로 사라졌다. 노리던 기술은 끊기고, 날아가던 것은 마지막으로 겨눈 곳에 떨어진다.</summary>
    internal void LoseAim(Unit gone)
    {
        foreach (var projectile in _projectiles)
            projectile.IsStray |= projectile.Target == gone;
        foreach (var unit in _game.Units)
        {
            if (unit != gone && unit.Cast?.Target == gone)
                Cancel(unit);
        }
    }

    // 시간의 흐름

    private void StepStatuses(Unit unit, double dt)
    {
        if (unit.Statuses.Count == 0)
            return;
        // 독으로 쓰러지는 순간 새 상태가 걸릴 수 있어서 뒤에서부터 돈다.
        for (int i = unit.Statuses.Count - 1; i >= 0; i--)
        {
            var status = unit.Statuses[i];
            status.Remaining -= dt;
            if (status.Kind is not (StatusKind.Poison or StatusKind.Mend))
                continue;
            status.Tick += dt;
            if (status.Tick < 1.0)
                continue;
            status.Tick -= 1.0;
            if (status.Kind == StatusKind.Mend)
                Heal(unit, status.Value, null);
            else if (HurtBy(unit, status.Value, StatusKind.Poison))
                return;
        }
        if (unit.RemoveExpired() > 0)
            _game.Refresh(unit);
    }

    private static void StepRecovery(Unit unit, double dt)
    {
        for (int i = 0; i < unit.Cooldowns.Length; i++)
            unit.Cooldowns[i] = Math.Max(0.0, unit.Cooldowns[i] - dt);
        unit.Recovery = Math.Max(0.0, unit.Recovery - dt);
        if (unit.Shield > 0.0 && (unit.ShieldSeconds -= dt) <= 0.0)
            unit.Shield = 0.0;
    }

    private void StepCast(Cast cast, double dt)
    {
        cast.Elapsed += dt;
        NoticeThreat(cast);
        var unit = cast.Caster;
        if (cast is { IsWindingUp: true, Skill.Aim: SkillAim.Enemy, Target.IsTargetable: false } && !IsAnyoneInWay(cast))
        {
            Lower(cast);
            return;
        }
        while (unit.Cast == cast && cast.Elapsed >= cast.NextStrike)
        {
            if (cast is { IsWindingUp: true, Skill.IsStraight: true } && AimOf(cast) is null)
            {
                Lower(cast);
                return;
            }
            Release(cast, cast.StrikesDone);
            cast.StrikesDone++;
            cast.NextStrike += cast.Skill.Area == SkillArea.Ring ? RingInterval : HitInterval;
            if (cast.StrikesDone >= cast.Strikes)
                Finish(cast);
        }
    }

    private void StepProjectiles(double dt)
    {
        float move = (float)(_game.Tuning.Combat.ProjectileSpeed * dt);
        for (int i = _projectiles.Count - 1; i >= 0; i--)
        {
            var projectile = _projectiles[i];
            projectile.IsStray |= !projectile.Target.IsTargetable;
            if (!projectile.IsStray)
                projectile.Aim = projectile.Target.Position + projectile.Spot;
            var to = projectile.Aim - projectile.Position;
            float length = to.Length();
            if (length > 1e-3f)
                projectile.Direction = to / length;
            projectile.Position += projectile.Direction * MathF.Min(move, length);

            bool isThere = length - move <= 0.35f;
            if (!isThere && !IsInWall(projectile.Position))
                continue;
            _projectiles.RemoveAt(i);
            if (isThere && !projectile.IsStray)
                Hit(projectile.Cast, projectile.Target);
            else
                _game.Emit(new ShotSpent(projectile));
        }
    }

    /// <summary>벽 속까지 파고든 자리인지. 모서리를 스친 것은 아니라고 본다.</summary>
    private bool IsInWall(Vector2 at)
    {
        bool IsWall(float x, float y) => _game.Dungeon.BlocksSight(Cell.At(at + new Vector2(x, y)));
        return IsWall(-Graze, -Graze) && IsWall(Graze, -Graze) && IsWall(-Graze, Graze) && IsWall(Graze, Graze);
    }

    /// <summary>지금 뻗으면 상대의 몸에서 맞을 곳. 몸 한가운데에서 떨어진 거리다. 상대가 사라졌거나 벽 뒤로 숨었으면 null이다.</summary>
    private Vector2? AimOf(Cast cast) => cast.Target is { IsTargetable: true } target
        ? _game.Dungeon.AimAt(cast.Caster.Position, target.Body) - target.Body.Center
        : null;

    /// <summary>노리던 상대가 쓰러진 자리에 대신 맞을 적이 있는지.</summary>
    private bool IsAnyoneInWay(Cast cast) => CellsOf(cast.Caster, cast.Skill, cast.Target)
        .Any(c => _game.Dungeon.UnitAt(c) is { IsTargetable: true } other && other.IsEnemyOf(cast.Caster));

    /// <summary>
    /// 치려던 상대가 먼저 쓰러졌거나, 쏘려는 순간 벽 뒤로 숨었으면 무기를 내린다. 쓴 마나는 돌아오고 쿨타임도 돌지 않는다.
    /// </summary>
    private static void Lower(Cast cast)
    {
        var unit = cast.Caster;
        unit.Cast = null;
        unit.Mana = Math.Min(unit.Stats.MaxMana, unit.Mana + cast.Skill.Mana);
    }

    // 효과가 나가는 순간

    private void Release(Cast cast, int strike)
    {
        var unit = cast.Caster;
        var skill = cast.Skill;
        // 이어 쏘는 사이에 상대가 숨었으면 남은 발은 쏘지 않는다.
        var spot = skill.IsStraight ? AimOf(cast) : null;
        if (skill.IsStraight && spot is null)
            return;
        if (strike == 0)
        {
            if (skill.Aim is SkillAim.Enemy or SkillAim.Self)
                unit.OnStruck();
            if (skill.Motion == SkillMotion.Behind && cast.Target is { } prey)
                MoveBehind(unit, prey);
            _game.Emit(new CastReleased(cast, strike));
            _game.Senses.Noise(unit.Eye, NoiseKind.Attack, unit);
        }
        else if (skill.Area != SkillArea.Ring)
        {
            _game.Emit(new CastReleased(cast, strike));
        }

        if (skill.Projectile)
        {
            _projectiles.Add(new Projectile(_nextProjectile++, cast, cast.Target!, unit.Position, spot!.Value));
            return;
        }

        foreach (var target in TargetsOf(cast, strike).ToList())
            Hit(cast, target);
    }

    private void Finish(Cast cast)
    {
        var unit = cast.Caster;
        var skill = cast.Skill;
        unit.Cast = null;
        unit.Recovery = _game.Tuning.Combat.RecoverySeconds;
        unit.Cooldowns[cast.Slot] = CombatMath.Cooldown(skill, unit.Stats) * SteadyScale(unit, cast.Slot);

        foreach (var effect in skill.Effects)
        {
            switch (effect)
            {
                case StatusEffect { Self: true } status:
                    Afflict(unit, status, unit);
                    break;
                case SummonEffect summon:
                    _game.Summon(unit, summon);
                    break;
                case CommandEffect when cast.Target is { } prey:
                    foreach (var doll in _game.Units.Where(u => IsDollOf(u, unit)))
                        Afflict(doll, new StatusEffect(StatusKind.Taunt, skill.Cooldown, 0.0), prey);
                    break;
            }
        }

        switch (skill.Motion)
        {
            case SkillMotion.LeapBack when cast.Target is { } from:
                LeapBack(unit, from, skill.MotionCells);
                break;
            case SkillMotion.PassThrough when cast.Target is { } through:
                PassThrough(unit, through, skill.MotionCells);
                break;
            case SkillMotion.FlankRush when cast.Target is { } beside:
                PassThrough(unit, beside, skill.MotionCells);
                break;
            case SkillMotion.Swap when cast.Target is { } ally:
                Swap(unit, ally);
                break;
        }
    }

    private IEnumerable<Unit> TargetsOf(Cast cast, int strike)
    {
        var unit = cast.Caster;
        var skill = cast.Skill;
        switch (skill.Aim)
        {
            case SkillAim.Self:
                return [unit];
            case SkillAim.Ally or SkillAim.Tower:
                return cast.Target is { IsPresent: true } ally ? [ally] : [];
        }
        if (skill.Area == SkillArea.Target)
        {
            // 한 명을 노린 공격은, 그 상대가 노린 칸에 있거나 아직 닿는 거리에 있으면 맞는다.
            return cast.Target is { IsTargetable: true } target
                && (cast.Cells.Any(target.Body.Contains) || _game.Dungeon.Reaches(unit.Body, target.Body, skill.Range))
                ? [target]
                : [];
        }
        var cells = skill.Area == SkillArea.Ring ? [cast.Cells[strike]] : cast.Cells;
        return cells.Select(_game.Dungeon.UnitAt).OfType<Unit>().Distinct()
            .Where(u => u.IsEnemyOf(unit) && u.IsTargetable && _game.Dungeon.HasSight(unit.Body, u.Body));
    }

    /// <summary>기술의 효과를 대상 하나에게 준다.</summary>
    private void Hit(Cast cast, Unit target)
    {
        var unit = cast.Caster;
        var result = StrikeResult.Hit;
        foreach (var effect in cast.Skill.Effects)
        {
            switch (effect)
            {
                case DamageEffect damage:
                    result = Strike(cast, target, damage);
                    if (result is not (StrikeResult.Hit or StrikeResult.Guarded) || !target.IsAlive)
                        return;
                    break;
                case HealEffect heal:
                    Heal(target, heal.Amount * HealPower(unit), unit);
                    break;
                case ShieldEffect shield:
                    target.Shield = Math.Max(target.Shield, shield.Amount);
                    target.ShieldSeconds = shield.Seconds;
                    break;
                case StatusEffect { Self: false } status when _game.Dice.Next() * 100.0 >= target.Stats.Resistance || cast.Skill.Aim != SkillAim.Enemy:
                    Afflict(target, status, unit);
                    break;
                case PushEffect push:
                    Push(unit, target, push, result == StrikeResult.Guarded);
                    break;
                case MoraleEffect morale when target.IsHuman:
                    _game.ShakeMorale(target, -morale.Change);
                    break;
            }
        }
    }

    // 공격과 방어

    private StrikeResult Strike(Cast cast, Unit target, DamageEffect damage)
    {
        var attacker = cast.Caster;
        var skill = cast.Skill;
        double noticedFor = cast.Noticed.TryGetValue(target, out double since) ? _game.Time - since : -1.0;
        double reaction = CombatMath.ReactionSeconds(
            target.Stats, target.IsHuman ? Morale.ReactionScale(StageOf(target)) : 1.0);
        bool ready = noticedFor >= reaction && !damage.Ambush;
        bool ambush = !ready;
        bool stout = ambush && target.Definition.Trait(TraitKind.AmbushGuard) is not null;

        var result = StrikeResult.Hit;
        double guard = 0.0;
        bool critical = cast.IsCritical;
        if ((ready || stout) && CanDefend(target) && _game.Dice.Next() < _game.Tuning.Combat.DefenseTrigger)
            result = Defend(cast, target, Math.Max(0.0, noticedFor - reaction), ref critical, out guard);

        double dealt = 0.0;
        if (result is StrikeResult.Hit or StrikeResult.Guarded)
        {
            double raw = skill.Nature == DamageNature.Magic
                ? CombatMath.RawDamage(attacker.Stats.Magic, damage.Power, target.Stats.MagicDefense)
                : CombatMath.RawDamage(attacker.Stats.Attack, damage.Power, target.Stats.Defense);
            double scale = (ambush && !stout ? CombatMath.AmbushScale : 1.0) * (critical ? CombatMath.CriticalScale : 1.0)
                * (damage.FinishBelow > 0.0 && target.HealthRatio <= damage.FinishBelow ? damage.FinishBonus : 1.0)
                * TakenScale(target, attacker) * GearScale(attacker, target)
                * (attacker.Tower?.Efficiency ?? 1.0);
            dealt = CombatMath.ScaledDamage(raw, scale);
            if (result == StrikeResult.Guarded)
                dealt = CombatMath.GuardedDamage(dealt, guard);
        }

        NoteFight(attacker, target);
        _game.Emit(new Struck(attacker, target, skill, result, dealt, critical && dealt > 0.0, ambush && !stout));
        if (dealt > 0.0)
        {
            _game.Senses.Noise(target.Eye, NoiseKind.Blow, target);
            if (attacker.IsHuman)
                _game.Witness(ExperienceKind.MonsterHit, target.Definition.Id, attacker, target.At);
            Hurt(target, dealt, attacker, critical);
        }
        return result;
    }

    private bool CanDefend(Unit unit) => !unit.IsHelpless && !unit.Has(StatusKind.Lock) && !unit.Definition.Structure;

    private StrikeResult Defend(Cast cast, Unit target, double leeway, ref bool critical, out double guard)
    {
        guard = 0.0;
        var attacker = cast.Caster;
        double? morale = target.IsHuman ? target.Morale : null;
        double bonus = target.IsHuman ? Morale.DefenseBonus(StageOf(target)) : 0.0;
        var (escape, needed) = SafeCell(cast, target);
        double reach = CombatMath.EvadeReach(target.Stats, leeway);

        var options = new List<Defense>(4);
        var scores = new List<double>(4);
        foreach (var defense in AllDefenses)
        {
            bool possible = defense switch
            {
                Defense.Evade => escape is not null && target.CanMove && !target.Walk.IsStepping && reach >= needed,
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
        int pick = _game.Dice.Weighted(CombatMath.DefenseWeights(scores));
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
                if (_game.Dice.Chance(CombatMath.EvadeChance(score, strength, reach - needed, bonus)))
                {
                    Shift(target, escape!.Value, EvadeSeconds, StrikeResult.Evaded);
                    return StrikeResult.Evaded;
                }
                critical = true;
                return StrikeResult.Hit;

            case Defense.Blink:
                bool blinked = _game.Dice.Chance(CombatMath.BlinkChance(score, strength, bonus));
                target.Mana -= CombatMath.BlinkMana(target.Stats.MaxMana, target.Mana, blinked);
                if (!blinked)
                    return StrikeResult.Hit;
                Shift(target, escape!.Value, 0.01, StrikeResult.Blinked);
                return StrikeResult.Blinked;

            default:
                if (_game.Dice.Chance(CombatMath.ParryChance(score, attacker.Stats, leeway, bonus)))
                {
                    if (attacker.Body.GapTo(target.Body) <= 1)
                        Afflict(attacker, new StatusEffect(StatusKind.Stagger, CombatMath.StaggerSeconds), target);
                    return StrikeResult.Parried;
                }
                Afflict(target, new StatusEffect(StatusKind.Stagger, CombatMath.StaggerSeconds), attacker);
                return StrikeResult.Hit;
        }
    }

    /// <summary>공격 범위 밖의 가까운 빈 칸. 때린 쪽에서 멀어지는 칸을 먼저 고른다.</summary>
    private (Cell? Cell, double Distance) SafeCell(Cast cast, Unit target)
    {
        Cell? best = null;
        double bestScore = double.MaxValue;
        var room = _game.Dungeon.RoomAt(target.At);
        for (var side = Facing.North; side <= Facing.NorthWest; side++)
        {
            var cell = target.At + side.Step();
            var body = new CellRect(cell, target.Definition.Size);
            if (!_game.Dungeon.IsFree(body, target) || (room is not null && _game.Dungeon.RoomAt(cell) != room)
                || cast.Cells.Any(body.Contains) || _game.Traps.IsKnownAt(target, body))
                continue;
            double score = -Vector2.Distance(body.Center, cast.Caster.Position) + (side.IsDiagonal() ? 0.2 : 0.0);
            if (score < bestScore)
                (best, bestScore) = (cell, score);
        }
        return (best, 1.0);
    }

    /// <summary>맞는 쪽의 상태와 특성에 따라 받는 피해가 달라지는 배율.</summary>
    private double TakenScale(Unit target, Unit attacker)
    {
        double scale = (target.Status(StatusKind.Guard)?.Value ?? 1.0) * (target.Status(StatusKind.Lock)?.Value ?? 1.0);
        bool close = target.Body.GapTo(attacker.Body) <= 1;
        if (close && target.Definition.Trait(TraitKind.Paired) is { } paired
            && _game.Units.Any(u => u != target && u.IsPresent && u.Side == target.Side && u.Body.GapTo(target.Body) <= 1))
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
            scale *= _game.Tuning.Humans.GearAttack;
        if (target.Mind?.Briefing.Knows(attacker.Definition, Insight.Gear) == true)
            scale *= _game.Tuning.Humans.GearDefense;
        return scale;
    }

    private static bool IsAhead(Unit unit, Unit other)
    {
        var to = other.Position - unit.Position;
        return Facings.AngleBetween(MathF.Atan2(to.Y, to.X), unit.Facing.Angle()) <= MathF.PI * 0.4f;
    }

    // 피해와 회복

    /// <summary>체력을 깎는다. 보호막과 겹과 대신 맞는 인형을 차례로 따진다.</summary>
    internal void Hurt(Unit target, double damage, Unit? attacker, bool critical = false)
    {
        if (!target.IsAlive)
            return;
        if (target.Shield > 0.0)
        {
            double absorbed = Math.Min(target.Shield, damage);
            target.Shield -= absorbed;
            damage -= absorbed;
        }
        if (damage > 0.0 && target.Definition.Trait(TraitKind.StandIn) is { } standIn && NearestDoll(target) is { } doll)
        {
            double shared = Math.Floor(damage * standIn.Value);
            damage -= shared;
            if (shared > 0.0)
            {
                _game.Emit(new Harmed(doll, shared, null));
                Hurt(doll, shared, attacker);
            }
        }
        if (damage <= 0.0)
            return;

        target.LastFought = _game.Time;
        target.LastHurt = _game.Time;
        target.LastAttacker = attacker ?? target.LastAttacker;
        if (damage >= target.Base.MaxHealth * 0.1)
            _game.Senses.Noise(target.Eye, NoiseKind.Cry, target);
        if (damage >= target.Health && target.Shells > 1)
        {
            // 겹이 깨지면 넘친 피해는 사라지고, 안에 있던 다음 겹이 온전한 몸으로 나온다.
            target.Shells--;
            target.Health = target.Base.MaxHealth;
            _game.Emit(new ShellBroken(target, target.Shells));
            return;
        }
        if (damage >= target.Health && !target.HasPlayedDead && target.Definition.Trait(TraitKind.PlayDead) is { } trick)
        {
            target.HasPlayedDead = true;
            target.Health = 1.0;
            Cancel(target);
            Afflict(target, new StatusEffect(StatusKind.PlayDead, trick.Value), target);
            return;
        }

        target.Health = Math.Max(0.0, target.Health - damage);
        if (target.IsHuman)
            _game.OnHumanHurt(target, damage, critical, attacker);
        if (target.Health <= 0.0)
            _game.Die(target, attacker);
        else
            _game.OnHurt(target, attacker);
    }

    /// <summary>때린 사람이 없는 피해를 준다. 죽었으면 참이다.</summary>
    internal bool HurtBy(Unit target, double damage, StatusKind? status = null)
    {
        _game.Emit(new Harmed(target, damage, status));
        Hurt(target, damage, null);
        return !target.IsAlive;
    }

    internal void Heal(Unit target, double amount, Unit? healer)
    {
        if (!target.IsAlive)
            return;
        Restore(target, amount);
        if (healer?.Definition.Trait(TraitKind.SpillingLight) is not { } light)
            return;
        foreach (var ally in _game.Units)
        {
            if (ally != target && ally.IsPresent && ally.Side == target.Side && ally.Body.GapTo(target.Body) <= 1)
                Restore(ally, amount * light.Value);
        }
    }

    private void Restore(Unit target, double amount)
    {
        double healed = Math.Min(amount * (target.Status(StatusKind.HealCut)?.Value ?? 1.0), target.Base.MaxHealth - target.Health);
        target.LastHealed = _game.Time;
        if (healed < 0.5)
            return;
        target.Health += healed;
        _game.Emit(new Healed(target, healed));
    }

    /// <summary>마력이 셀수록 잘 낫게 한다. 기술에 적힌 양은 마법 공격력이 유닛 정의와 같을 때의 값이다.</summary>
    private static double HealPower(Unit healer) =>
        healer.Definition.Stats.Magic <= 0.0 ? 1.0 : healer.Stats.Magic / healer.Definition.Stats.Magic;

    internal void Afflict(Unit target, StatusEffect effect, Unit source)
    {
        if (!target.IsAlive)
            return;
        double seconds = effect.Status == StatusKind.Stagger
            ? effect.Seconds * 100.0 / (100.0 + target.Stats.Resistance)
            : effect.Seconds;
        target.Apply(new Status(effect.Status, seconds, effect.Value, source));
        if (target.IsHuman && target.IsEnemyOf(source))
            _game.Witness(ExperienceKind.Afflicted, source.Definition.Id, target, target.At);
        if (effect.Status is StatusKind.Stun or StatusKind.Caught or StatusKind.Lock)
            Cancel(target);
        _game.Refresh(target);
        _game.Emit(new StatusApplied(target, effect.Status));
    }

    // 움직임이 딸린 효과

    private void Push(Unit unit, Unit target, PushEffect push, bool guarded)
    {
        if (target.Definition.Structure || target.Definition.Size.Area > 2 || guarded)
            return;
        var away = Facings.Of(target.Position - unit.Position) ?? unit.Facing;
        var cell = target.At;
        Unit? bumped = null;
        for (int i = 0; i < push.Cells; i++)
        {
            var body = new CellRect(cell + away.Step(), target.Definition.Size);
            if (!_game.Dungeon.IsFree(body, target))
            {
                bumped = body.Cells().Select(_game.Dungeon.UnitAt).FirstOrDefault(u => u is not null && u != target);
                break;
            }
            cell = body.Corner;
        }
        if (cell != target.At)
        {
            Cancel(target);
            Shift(target, cell, PushSeconds, null);
        }
        if (bumped is not null && bumped.IsEnemyOf(unit) && push.Collision > 0.0)
            HurtBy(bumped, CombatMath.RawDamage(unit.Stats.Attack, push.Collision, 0.0));
    }

    /// <summary>주변 어딘가로 밀어낸다. 함정이 쓴다.</summary>
    internal void Shove(Unit target, Facing away, int cells)
    {
        var cell = target.At;
        for (int i = 0; i < cells; i++)
        {
            var next = cell + away.Step();
            if (!_game.Dungeon.IsFree(new CellRect(next, target.Definition.Size), target))
                break;
            cell = next;
        }
        if (cell == target.At)
            return;
        Cancel(target);
        Shift(target, cell, PushSeconds, null);
    }

    /// <summary>그 유닛의 등 뒤 칸. 비어 있지 않으면 null이다.</summary>
    public Cell? CellBehind(Unit unit, Unit target)
    {
        var cell = target.At + target.Facing.Turn(4).Step();
        var body = new CellRect(cell, unit.Definition.Size);
        return _game.Dungeon.IsFree(body, unit) && _game.Dungeon.RoomAt(cell) == _game.Dungeon.RoomAt(unit.At)
            && !_game.Traps.IsKnownAt(unit, body) ? cell : null;
    }

    private void MoveBehind(Unit unit, Unit target)
    {
        if (CellBehind(unit, target) is not { } cell)
            return;
        Shift(unit, cell, 0.12, null);
        unit.Facing = Facings.Of(target.Position - unit.Body.Center) ?? unit.Facing;
    }

    private void LeapBack(Unit unit, Unit from, int cells)
    {
        var away = Facings.Of(unit.Position - from.Position) ?? unit.Facing.Turn(4);
        var facing = unit.Facing;
        // 곧장 뒤가 막혔으면 비스듬한 뒤쪽으로 뛴다.
        foreach (int turn in new[] { 0, 1, -1, 2, -2 })
        {
            var side = away.Turn(turn);
            var cell = unit.At;
            for (int i = 0; i < cells; i++)
            {
                var body = new CellRect(cell + side.Step(), unit.Definition.Size);
                if (!_game.Dungeon.IsFree(body, unit) || _game.Dungeon.RoomAt(body.Corner) != _game.Dungeon.RoomAt(unit.At)
                    || _game.Traps.IsKnownAt(unit, body))
                    break;
                cell = body.Corner;
            }
            if (cell == unit.At)
                continue;
            Shift(unit, cell, 0.25, null);
            unit.Facing = facing;
            return;
        }
    }

    /// <summary>대상을 지나 반대쪽으로 나아간다. 지나온 뒤에는 대상을 등지지 않는다.</summary>
    private void PassThrough(Unit unit, Unit target, int cells)
    {
        var ahead = Facings.Of(target.Position - unit.Position) ?? unit.Facing;
        for (int i = cells + 1; i >= 2; i--)
        {
            var cell = unit.At + ahead.Step() * i;
            var body = new CellRect(cell, unit.Definition.Size);
            if (!_game.Dungeon.IsFree(body, unit) || _game.Dungeon.RoomAt(cell) != _game.Dungeon.RoomAt(unit.At)
                || !_game.Dungeon.HasSight(unit.At, cell))
                continue;
            Shift(unit, cell, 0.2, null);
            unit.Facing = Facings.Of(target.Position - unit.Body.Center) ?? unit.Facing;
            return;
        }
    }

    private void Swap(Unit unit, Unit ally)
    {
        if (unit.Definition.Size != ally.Definition.Size || !ally.IsPresent || ally.Walk.IsStepping || unit.Walk.IsStepping)
            return;
        Cancel(ally);
        _game.Movement.Swap(unit, ally, 0.2);
    }

    private void Shift(Unit unit, Cell cell, double seconds, StrikeResult? cause)
    {
        var from = unit.Position;
        _game.Movement.Shift(unit, cell, seconds);
        _game.Emit(new Shifted(unit, from, cause));
    }

    // 도움

    /// <summary>위협받는 유닛들 가운데 공격하는 쪽을 보고 있는 유닛이 위협을 알아차린다.</summary>
    private void NoticeThreat(Cast cast)
    {
        if (cast.Skill.Damage is null)
            return;
        if (cast.Target is { } target && cast.Skill.Aim == SkillAim.Enemy)
            Notice(cast, target);
        if (cast.Skill.Area == SkillArea.Target)
            return;
        foreach (var cell in cast.Cells)
        {
            if (_game.Dungeon.UnitAt(cell) is { } unit && unit.IsEnemyOf(cast.Caster))
                Notice(cast, unit);
        }
    }

    private void Notice(Cast cast, Unit unit)
    {
        if (!cast.Noticed.ContainsKey(unit) && _game.Senses.CanSee(unit, cast.Caster))
            cast.Noticed[unit] = _game.Time;
    }

    private void NoteFight(Unit attacker, Unit? target)
    {
        attacker.LastFought = _game.Time;
        if (target is not null && target.IsEnemyOf(attacker))
            target.LastFought = _game.Time;
    }

    /// <summary>한자리에서 이어 쏘면 다음 평타가 빨라진다. 움직이면 처음부터다.</summary>
    private static double SteadyScale(Unit unit, int slot)
    {
        if (unit.Definition.Trait(TraitKind.SteadyAim) is not { } aim || unit.Definition.Skills[slot].Kind != SkillKind.Basic)
            return 1.0;
        unit.SteadyShots = unit.SteadyAt == unit.At ? unit.SteadyShots + 1 : 1;
        unit.SteadyAt = unit.At;
        return Math.Max(0.6, 1.0 - aim.Value * unit.SteadyShots);
    }

    private Unit? NearestDoll(Unit master) => _game.Units
        .Where(u => u.IsPresent && IsDollOf(u, master))
        .MinBy(u => u.Body.GapTo(master.Body));

    /// <summary>그 유닛이 불러낸 일반 인형인지. 필살기로 부른 골렘은 스스로 싸우고, 대신 맞지도 않는다.</summary>
    internal static bool IsDollOf(Unit unit, Unit master) => unit.IsAlive && unit.Summoner == master && unit.Lifetime is not null;

    /// <summary>움직이는 상대는 곧 들어설 칸을 노린다.</summary>
    private static CellRect AimedBody(Unit target) =>
        target.Walk.IsStepping ? new CellRect(target.Walk.Next, target.Definition.Size) : target.Body;

    private List<Cell> Line(Unit unit, Unit? target, int reach)
    {
        var to = target is null ? unit.Facing.Step().ToVector() : target.Position - unit.Position;
        float longest = MathF.Max(MathF.Abs(to.X), MathF.Abs(to.Y));
        var cells = new List<Cell>();
        if (longest < 1e-3f)
            return cells;
        for (int i = 1; cells.Count < reach && i < reach + 4; i++)
        {
            var cell = Cell.At(unit.Body.Center + to / longest * i);
            if (unit.Body.Contains(cell))
                continue;
            if (_game.Dungeon.BlocksSight(cell))
                break;
            cells.Add(cell);
        }
        return cells;
    }

    private static float TurnFrom(Facing start, Cell cell, CellRect body)
    {
        var to = cell.Center - body.Center;
        float turn = MathF.Atan2(to.Y, to.X) - start.Angle();
        return (turn + MathF.Tau * 2f + 1e-3f) % MathF.Tau;
    }

    private static Facing Straight(Vector2 to) => MathF.Abs(to.X) >= MathF.Abs(to.Y)
        ? to.X >= 0f ? Facing.East : Facing.West
        : to.Y >= 0f ? Facing.South : Facing.North;

    private static MoraleStage StageOf(Unit unit) => Morale.StageOf(unit.Morale);
}
