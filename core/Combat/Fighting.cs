using System.Numerics;
using Grim.Core.Units;

namespace Grim.Core.Combat;

/// <summary>기술을 쓰는 일. 준비하고, 뻗거나 쏘고, 효과를 주고, 몸을 추스른다.</summary>
public sealed class Fighting
{
    /// <summary>한 바퀴 휘두를 때 한 칸에서 다음 칸으로 넘어가는 시간(초).</summary>
    private const double RingInterval = 0.05;

    /// <summary>이어서 때리는 기술의 간격(초).</summary>
    private const double HitInterval = 0.16;

    /// <summary>날아가던 것이 벽 모서리를 이만큼까지 파고들어도 스친 것으로 본다(칸). 움직이는 상대를 따라가느라 길이 휠 수 있다.</summary>
    private const float Graze = 0.15f;

    private readonly Game _game;
    private readonly Strikes _strikes;
    private readonly List<Projectile> _projectiles = [];

    internal Fighting(Game game)
    {
        _game = game;
        _strikes = new Strikes(game);
    }

    public IReadOnlyList<Projectile> Projectiles => _projectiles;

    /// <summary>쿨타임과 마나가 되고, 지금 몸을 쓸 수 있는지. 거리와 때는 보지 않는다.</summary>
    public bool IsReady(Unit unit, int slot)
    {
        var skill = unit.Definition.Skills[slot];
        return unit.CanAct && !unit.Walk.IsStepping && unit.Cooldowns[slot] <= 0.0 && unit.Mana >= skill.Mana;
    }

    /// <summary>기술을 쓰기 시작한다. 사거리와 조건은 부르는 쪽에서 확인했다.</summary>
    internal void Begin(Unit unit, int slot, Unit? target)
    {
        var skill = unit.Definition.Skills[slot];
        unit.Walk.Halt();
        unit.Mana -= skill.Mana;
        if (target is not null && target != unit)
            unit.Face(target.Position);
        bool critical = skill is { Critical: true, Damage: not null } && _game.Dice.Chance(unit.Stats.Critical);
        double windup = CombatMath.Windup(skill, unit.Stats, unit.IsHuman ? Morale.WindupScale(unit.Mood) : 1.0);
        var cast = new Cast(unit, slot, target, unit.Facing, Footprint.Of(_game.Dungeon, unit, skill, target), windup, critical);
        unit.Cast = cast;
        unit.HasBackedOff = false;
        if (skill.When is { Use: SkillUse.Rage })
            unit.Spent.Add(skill.Id);
        unit.NoteFight(target, _game.Time);
        NoticeThreat(cast);
        _game.Emit(new CastStarted(cast));
    }

    internal void Step(double dt)
    {
        // 기술이 새 유닛을 불러낼 수 있어서 번호로 돈다.
        for (int i = 0; i < _game.Units.Count; i++)
        {
            var unit = _game.Units[i];
            if (!unit.IsAlive)
                continue;
            _game.Wounds.StepStatuses(unit, dt);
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

    private static void StepRecovery(Unit unit, double dt)
    {
        // 고치거나 옮기느라 멈춘 방어 건물의 쿨타임은 다시 가동할 때까지 그대로 남는다.
        if (unit.Tower is not { IsHalted: true })
        {
            for (int i = 0; i < unit.Cooldowns.Length; i++)
                unit.Cooldowns[i] = Math.Max(0.0, unit.Cooldowns[i] - dt);
        }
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
    private bool IsAnyoneInWay(Cast cast) => Footprint.Of(_game.Dungeon, cast.Caster, cast.Skill, cast.Target)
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
                _game.Footwork.MoveBehind(unit, prey);
            _game.Emit(new CastReleased(cast, strike));
            _game.Senses.Noise(unit.Eye, NoiseKind.Attack, unit);
        }
        else if (skill.Area != SkillArea.Ring)
        {
            _game.Emit(new CastReleased(cast, strike));
        }

        if (skill.Projectile)
        {
            _projectiles.Add(new Projectile(cast, cast.Target!, unit.Position, spot!.Value));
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
                    _game.Wounds.Afflict(unit, status, unit);
                    break;
                case SummonEffect summon:
                    _game.Units.Summon(unit, summon);
                    break;
                case CommandEffect when cast.Target is { } prey:
                    foreach (var doll in _game.Units.Where(u => u.IsDollOf(unit)))
                        _game.Wounds.Afflict(doll, new StatusEffect(StatusKind.Taunt, skill.Cooldown, 0.0), prey);
                    break;
            }
        }
        _game.Footwork.Follow(cast);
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
        return _game.Dungeon.UnitsIn(cells).Where(u => u.IsEnemyOf(unit) && u.IsTargetable && _game.Dungeon.HasSight(unit.Body, u.Body));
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
                    result = _strikes.Land(cast, target, damage);
                    if (result is not (StrikeResult.Hit or StrikeResult.Guarded) || !target.IsAlive)
                        return;
                    break;
                case HealEffect heal:
                    _game.Wounds.Heal(target, heal.Amount * HealPower(unit), unit);
                    break;
                case ShieldEffect shield:
                    target.Shield = Math.Max(target.Shield, shield.Amount);
                    target.ShieldSeconds = shield.Seconds;
                    break;
                case StatusEffect { Self: false } status when _game.Dice.Next() * 100.0 >= target.Stats.Resistance || cast.Skill.Aim != SkillAim.Enemy:
                    _game.Wounds.Afflict(target, status, unit);
                    break;
                case PushEffect push when result != StrikeResult.Guarded:
                    _game.Footwork.Push(unit, target, push);
                    break;
                case MoraleEffect morale when target.IsHuman:
                    _game.Nerve.Shake(target, -morale.Change);
                    break;
            }
        }
    }

    /// <summary>마력이 셀수록 잘 낫게 한다. 기술에 적힌 양은 마법 공격력이 유닛 정의와 같을 때의 값이다.</summary>
    private static double HealPower(Unit healer) =>
        healer.Definition.Stats.Magic <= 0.0 ? 1.0 : healer.Stats.Magic / healer.Definition.Stats.Magic;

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

    /// <summary>한자리에서 이어 쏘면 다음 평타가 빨라진다. 움직이면 처음부터다.</summary>
    private static double SteadyScale(Unit unit, int slot)
    {
        if (unit.Definition.Trait(TraitKind.SteadyAim) is not { } aim || unit.Definition.Skills[slot].Kind != SkillKind.Basic)
            return 1.0;
        unit.SteadyShots = unit.SteadyAt == unit.At ? unit.SteadyShots + 1 : 1;
        unit.SteadyAt = unit.At;
        return Math.Max(0.6, 1.0 - aim.Value * unit.SteadyShots);
    }
}
