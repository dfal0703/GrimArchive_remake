using System.Numerics;
using Grim.Core.Humans;
using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Core.Combat;

/// <summary>
/// 싸움에서 누구를 어떤 기술로 칠지와 어디에 설지를 정한다. 모든 진영이 같은 판단을 쓴다.
/// </summary>
public sealed class Tactics
{
    /// <summary>맡은 역할(줄)이 적의 역할(칸)을 노리는 정도. 전투 목표 문서의 표다.</summary>
    private static readonly double[,] RoleInterest =
    {
        // 근접 탱커, 근접 공격, 원거리 공격, 근접 지원, 원거리 지원
        { 1.10, 1.20, 1.00, 1.00, 1.00 },
        { 0.90, 1.10, 1.15, 1.10, 1.20 },
        { 0.90, 1.00, 1.20, 1.15, 1.30 },
        { 1.00, 1.15, 1.00, 1.05, 1.10 },
        { 0.90, 1.00, 1.20, 1.15, 1.30 },
    };

    /// <summary>아군에게 막혀 이만큼 서 있었으면 다른 길을 뚫는다(초).</summary>
    private const double StuckSeconds = 1.0;

    private readonly Game _game;
    private readonly List<(Unit Enemy, double Score)> _candidates = [];

    internal Tactics(Game game) => _game = game;

    /// <summary>
    /// 아는 적이 있으면 싸운다. 이번 생각을 싸움에 썼으면 참이다.
    /// </summary>
    /// <param name="within">이 방을 벗어나지 않는다. null이면 어디까지든 쫓는다</param>
    /// <param name="forced">플레이어나 도발이 정한 상대</param>
    internal bool Fight(Unit unit, Room? within, Unit? forced = null)
    {
        if (unit.Cast is not null)
            return true;
        if (unit.Status(StatusKind.Taunt)?.Source is { IsTargetable: true } taunter)
            forced = taunter;

        var target = forced ?? ChooseTarget(unit, within);
        unit.Target = target;
        if (TrySupport(unit, within, inFight: target is not null))
            return true;
        if (target is null)
            return false;

        if (!unit.IsHelpless && unit.Recovery <= 0.0)
            Engage(unit, target, within, forced is not null);
        return true;
    }

    /// <summary>움직이지 못하는 방어 건물이 사거리 안의 적을 쏜다.</summary>
    internal void Shoot(Unit tower)
    {
        if (tower.Cast is not null)
            return;
        var target = ChooseTarget(tower, null, enemy => InReach(tower, tower.Definition.Basic, enemy));
        tower.Target = target;
        if (target is not null && _game.Fighting.IsReady(tower, 0))
            _game.Fighting.Begin(tower, 0, target);
    }

    /// <summary>선 자리에서 닿는 적이 있으면 한 번 친다. 다가가지는 않는다.</summary>
    internal bool FightFromHere(Unit unit)
    {
        if (unit.Recovery > 0.0 || unit.Walk.IsStepping
            || ChooseTarget(unit, null, enemy => InReach(unit, unit.Definition.Basic, enemy)) is not { } target
            || ChooseAttack(unit, target) is not (>= 0 and int slot))
            return false;
        unit.Target = target;
        unit.Intent = new Intent(IntentKind.Fight, target);
        _game.Fighting.Begin(unit, slot, target);
        return true;
    }

    // 누구를 노릴까

    private Unit? ChooseTarget(Unit unit, Room? within, Func<Unit, bool>? only = null)
    {
        _candidates.Clear();
        foreach (var (enemy, sighting) in unit.Awareness.Enemies)
        {
            if (!enemy.IsTargetable || !IsEngageable(unit, enemy, sighting, within) || only?.Invoke(enemy) == false)
                continue;
            _candidates.Add((enemy, Score(unit, enemy)));
        }
        if (_candidates.Count == 0)
            return null;

        var current = _candidates.FirstOrDefault(c => c.Enemy == unit.Target);
        if (current.Enemy is not null && unit.Definition.Structure)
            return current.Enemy;

        // 점수가 같으면 먼저 닿을 수 있는 쪽을 친다.
        _candidates.Sort((a, b) => a.Score != b.Score
            ? b.Score.CompareTo(a.Score)
            : a.Enemy.Body.GapTo(unit.Body) != b.Enemy.Body.GapTo(unit.Body)
                ? a.Enemy.Body.GapTo(unit.Body).CompareTo(b.Enemy.Body.GapTo(unit.Body))
                : a.Enemy.Id.CompareTo(b.Enemy.Id));

        double margin = unit.IsHuman ? _game.Tuning.Combat.HumanSwitchScale : 1.0;
        // 길이 끊기거나 아군이 메워 지금 상대에게 갈 수 없으면, 점수가 낮아도 칠 수 있는 적으로 바꾼다.
        bool isHeld = current.Enemy is { } now && !CanHit(unit, now)
            && (unit.Walk.Blocked > _game.Tuning.Movement.DetourAfter || !CanApproach(unit, now, within));
        int tries = 0;
        foreach (var (enemy, score) in _candidates)
        {
            if (enemy == current.Enemy)
            {
                if (!isHeld)
                    return enemy;
                continue;
            }
            if (current.Enemy is not null && !isHeld && score <= current.Score * margin)
                continue;
            if (current.Enemy is null ? CanApproach(unit, enemy, within) : CanSwitch(unit, enemy, within))
                return enemy;
            if (++tries >= 4)
                break;
        }
        return current.Enemy ?? _candidates[0].Enemy;
    }

    /// <summary>지금 상대를 두고 바꿀 만한 적인지. 선 자리에서 칠 수 있거나, 비어 있는 길로 조금만 가면 칠 수 있어야 한다.</summary>
    private bool CanSwitch(Unit unit, Unit enemy, Room? within)
    {
        double farthest = unit.Definition.Role == UnitRole.MeleeFighter ? 6.0 : 4.0;
        return CanHit(unit, enemy)
            || _game.Movement.Plan(unit, PathGoal.Within(enemy.Body, PreferredRange(unit)), new Movement.Rules(within, AvoidUnits: true), farthest) is not null;
    }

    /// <summary>선 자리에서 칠 수 있는 적인지.</summary>
    private bool CanHit(Unit unit, Unit enemy) =>
        _game.Dungeon.Reaches(unit.Body, enemy.Body, PreferredRange(unit)) && (unit.Awareness.Sees(enemy) || unit.Body.GapTo(enemy.Body) <= 1);

    /// <summary>공격하고 있는 적은 그렇지 않은 적보다 언제나 먼저다. 그 안에서는 역할과 종류로 견준다.</summary>
    private double Score(Unit unit, Unit enemy)
    {
        double score = RoleInterest[(int)unit.Definition.Role, (int)enemy.Definition.Role]
            * (enemy.Definition.Boss ? 1.5 : enemy.Definition.Structure ? 1.15 : 1.0);
        if (unit.IsHuman)
            score *= unit.Mind!.Briefing.DangerOf(enemy.Definition) / 40.0;
        return score + (IsAttacking(enemy, unit.Side) ? 1000.0 : 0.0);
    }

    private bool IsAttacking(Unit enemy, Side side) =>
        enemy.Target is { IsAlive: true } prey && prey.Side == side && _game.Time - enemy.LastFought < 3.0;

    private bool IsEngageable(Unit unit, Unit enemy, Sighting sighting, Room? within)
    {
        // 플레이어의 몬스터는 방어 건물을 스스로 노리지 않는다. 우클릭으로 명령해야 한다.
        if (enemy.Definition.Structure && unit.Side == Side.Dungeon)
            return false;
        if (within is null)
            return true;
        var body = sighting.InSight ? enemy.Body : new CellRect(sighting.Cell, enemy.Definition.Size);
        if (body.Overlaps(within.Area))
            return true;
        return sighting.InSight && (body.GapTo(within.Area) <= 1
            ? CanStandBeside(within, body)
            : PreferredRange(unit) > 1 && _game.Dungeon.Reaches(unit.Body, body, PreferredRange(unit)));
    }

    /// <summary>문턱에 선 적을 방 안에서 칠 수 있는 칸이 있는지.</summary>
    private bool CanStandBeside(Room room, CellRect body)
    {
        foreach (var cell in body.Grow(1).Cells())
        {
            if (room.Area.Contains(cell) && !_game.Dungeon.IsBlocked(cell)
                && _game.Dungeon.HasSight(new CellRect(cell.X, cell.Y, 1, 1), body))
                return true;
        }
        return false;
    }

    private bool CanApproach(Unit unit, Unit enemy, Room? within)
    {
        int range = PreferredRange(unit);
        return _game.Dungeon.Reaches(unit.Body, enemy.Body, range)
            || _game.Movement.CanReach(unit, PathGoal.Within(enemy.Body, range), new Movement.Rules(within));
    }

    // 어떤 기술로 칠까

    private void Engage(Unit unit, Unit target, Room? within, bool forced)
    {
        var known = unit.Awareness;
        bool visible = known.Sees(target) || forced || unit.Body.GapTo(target.Body) <= 1;
        if (!visible)
        {
            Seek(unit, target, within);
            return;
        }

        int slot = ChooseAttack(unit, target);
        if (slot >= 0)
        {
            unit.Intent = new Intent(IntentKind.Fight, target);
            _game.Fighting.Begin(unit, slot, target);
            return;
        }

        int range = PreferredRange(unit);
        if (_game.Dungeon.Reaches(unit.Body, target.Body, range) && !unit.Walk.IsStepping)
        {
            unit.Intent = new Intent(IntentKind.Fight, target);
            if (range > 1 && KeepDistance(unit, target, within, range))
                return;
            _game.Movement.Stop(unit);
            unit.Facing = Facings.Of(target.Position - unit.Position) ?? unit.Facing;
            return;
        }

        unit.Intent = new Intent(IntentKind.Chase, target, target.At);
        if (unit.Mind is { } mind && ClearWay(unit, mind, target))
            return;
        double haste = unit.Definition.Trait(TraitKind.LightStep) is { } step && !HasEnemyBeside(unit) ? 1.0 + step.Value : 1.0;
        var goal = PathGoal.Within(target.Body, range);
        var rules = new Movement.Rules(within);
        // 다른 적들이 길을 메우고 있으면 그 앞까지라도 간다.
        _game.Movement.Go(unit, goal, _game.Movement.CanReach(unit, goal, rules) ? rules : rules with { PastEnemies = true }, haste);
    }

    /// <summary>
    /// 인류는 아군에게 막혀 싸우러 가지 못하고 있으면, 옆을 막은 시체나 벽을 부수어 새 길을 낸다. 누구의 지시도 기다리지 않는다.
    /// </summary>
    private bool ClearWay(Unit unit, HumanMind mind, Unit target)
    {
        if (mind.Obstacle is { } old && (unit.Walk.IsStepping || !IsBreakable(old) || !IsBeside(unit, old)))
            mind.Obstacle = null;
        if (mind.Obstacle is null && unit.Walk.Blocked > StuckSeconds)
            mind.Obstacle = FindObstacle(unit, target);
        if (mind.Obstacle is not { } cell)
            return false;
        _game.Movement.Stop(unit);
        unit.Intent = new Intent(IntentKind.Demolish, target, cell);
        if (_game.Dungeon.ItemAt(cell) is { } corpse)
            _game.Demolition.Trample(unit, corpse, Game.ThinkInterval);
        else if (_game.Dungeon.StructureAt(cell) is { } wall)
            _game.Demolition.Strike(unit, wall, Game.ThinkInterval);
        return true;
    }

    private static bool IsBeside(Unit unit, Cell cell) => unit.Body.GapTo(new CellRect(cell.X, cell.Y, 1, 1)) <= 1;

    private bool IsBreakable(Cell cell) => _game.Dungeon.ItemAt(cell) is { Kind: ItemKind.Corpse }
        || _game.Dungeon.StructureAt(cell) is { Definition.Kind: StructureKind.Wall };

    /// <summary>맞닿은 칸 가운데, 상대에게 더 가까우면서 부술 수 있는 것이 막은 칸.</summary>
    private Cell? FindObstacle(Unit unit, Unit target)
    {
        Cell? best = null;
        float nearest = Vector2.DistanceSquared(unit.Body.Center, target.Body.Center);
        foreach (var cell in unit.Body.Grow(1).Cells())
        {
            float distance = Vector2.DistanceSquared(cell.Center, target.Body.Center);
            if (distance < nearest && IsBreakable(cell))
                (best, nearest) = (cell, distance);
        }
        return best;
    }

    /// <summary>안 보이는 적은 마지막으로 본 자리에 아직 있는 것처럼 다가가 보고, 거기 없으면 잊는다.</summary>
    /// <remarks>돌아가는 길에서 등을 져 놓치는 일이 흔하다. 볼 때와 다른 곳으로 가면 돌아섰다 되돌아오기를 되풀이한다.</remarks>
    private void Seek(Unit unit, Unit target, Room? within)
    {
        if (!unit.Awareness.Enemies.TryGetValue(target, out var sighting))
            return;
        unit.Intent = new Intent(IntentKind.Search, target, sighting.Cell);
        var goal = new PathGoal(new CellRect(sighting.Cell, target.Definition.Size), 0, PreferredRange(unit), true);
        unit.Facing = unit.Walk.IsMoving ? unit.Facing : Facings.Of(sighting.Cell.Center - unit.Position) ?? unit.Facing;
        if (_game.Movement.IsAt(unit, goal) && _game.Time - sighting.Time > 1.0)
            unit.Awareness.Forget(target);
        else if (!_game.Movement.Go(unit, goal, new Movement.Rules(within)))
            unit.Awareness.Forget(target);
    }

    /// <summary>지금 자리에서 그 상대에게 쓸 가장 좋은 기술. 없으면 -1이다.</summary>
    private int ChooseAttack(Unit unit, Unit target)
    {
        int best = -1;
        double bestScore = double.MinValue;
        var skills = unit.Definition.Skills;
        for (int slot = 0; slot < skills.Count; slot++)
        {
            var skill = skills[slot];
            if (skill.Aim is SkillAim.Ally or SkillAim.Tower || !_game.Fighting.IsReady(unit, slot))
                continue;
            bool usable = skill.Aim == SkillAim.Self
                ? IsRightTime(unit, skill, target) && CanSummon(unit, skill)
                : InReach(unit, skill, target) && IsRightTime(unit, skill, target);
            if (!usable)
                continue;
            double score = Priority(unit, skill, target);
            if (score > bestScore)
                (best, bestScore) = (slot, score);
        }
        return best;
    }

    private double Priority(Unit unit, SkillDefinition skill, Unit target)
    {
        double expected = 0.0;
        if (skill.Damage is { } damage)
        {
            double raw = skill.Nature == DamageNature.Magic
                ? CombatMath.RawDamage(unit.Stats.Magic, damage.Power, target.Stats.MagicDefense)
                : CombatMath.RawDamage(unit.Stats.Attack, damage.Power, target.Stats.Defense);
            double scale = (damage.Ambush ? CombatMath.AmbushScale : 1.0)
                * (damage.FinishBelow > 0.0 && target.HealthRatio <= damage.FinishBelow ? damage.FinishBonus : 1.0);
            expected = raw * scale * damage.Hits;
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
        return CombatMath.SkillPriority(skill, knowsHealth && expected >= target.Health, 0, unit.Stats.MaxMana, bonus);
    }

    private double AreaBonus(Unit unit, SkillDefinition skill, Unit target)
    {
        var cells = _game.Fighting.CellsOf(unit, skill, target);
        int targets = cells.Select(_game.Dungeon.UnitAt).OfType<Unit>().Distinct().Count(u => u.IsEnemyOf(unit) && u.IsTargetable);
        return CombatMath.AreaBonus(cells.Count, targets);
    }

    private static bool IsStraight(Unit unit, Unit target)
    {
        var to = target.At - unit.At;
        return to.X == 0 || to.Y == 0 || Math.Abs(to.X) == Math.Abs(to.Y);
    }

    /// <summary>기술이 닿는 자리에 그 상대가 있는지.</summary>
    private bool InReach(Unit unit, SkillDefinition skill, Unit target)
    {
        if (skill.Motion == SkillMotion.Behind && _game.Fighting.CellBehind(unit, target) is null)
            return false;
        return skill.Area == SkillArea.Target
            ? _game.Dungeon.Reaches(unit.Body, target.Body, skill.Range)
            : _game.Fighting.CellsOf(unit, skill, target).Any(target.Body.Contains) && _game.Dungeon.HasSight(unit.Body, target.Body);
    }

    /// <summary>기술을 쓰기 알맞은 때인지.</summary>
    private bool IsRightTime(Unit unit, SkillDefinition skill, Unit target)
    {
        double value = skill.When?.Value ?? 0.0;
        return (skill.When?.Use ?? SkillUse.Always) switch
        {
            SkillUse.Always => true,
            SkillUse.Crowd => EnemiesBeside(unit) >= value,
            SkillUse.FarTarget => unit.Body.GapTo(target.Body) > value,
            SkillUse.CloseTarget => unit.Body.GapTo(target.Body) <= 1,
            SkillUse.SelfHurt => unit.HealthRatio <= value && HasEnemyBeside(unit),
            SkillUse.Unnoticed => target.Target != unit && unit.Body.GapTo(target.Body) <= Math.Max(1, skill.Range),
            SkillUse.TargetHealed => _game.Time - target.LastHealed <= 6.0 && !target.Has(StatusKind.HealCut),
            SkillUse.Rage => unit.HealthRatio <= value && !unit.Spent.Contains(skill.Id),
            _ => false,
        };
    }

    private bool CanSummon(Unit unit, SkillDefinition skill)
    {
        foreach (var effect in skill.Effects)
        {
            if (effect is SummonEffect summon
                && _game.Units.Count(u => u.IsAlive && u.Summoner == unit && u.Definition.Id == summon.Unit) >= summon.Limit)
                return false;
            if (effect is CommandEffect && !_game.Units.Any(u => Fighting.IsDollOf(u, unit) && !u.Has(StatusKind.Taunt)))
                return false;
        }
        return true;
    }

    // 아군 돕기

    /// <summary>아군을 고치거나 지키는 기술을 쓸 때면 쓴다. 치료가 급한 아군이 멀면 다가간다.</summary>
    private bool TrySupport(Unit unit, Room? within, bool inFight)
    {
        var skills = unit.Definition.Skills;
        for (int slot = 0; slot < skills.Count; slot++)
        {
            var skill = skills[slot];
            if (skill.Aim is not (SkillAim.Ally or SkillAim.Tower) || (!inFight && !IsFightNear(unit)))
                continue;
            if (Patient(unit, skill, within) is not { } ally)
                continue;
            if (_game.Fighting.IsReady(unit, slot) && _game.Dungeon.Reaches(unit.Body, ally.Body, skill.Range))
            {
                unit.Intent = new Intent(IntentKind.Support, ally);
                _game.Fighting.Begin(unit, slot, ally);
                return true;
            }
            bool isHealer = unit.Definition.Role is UnitRole.MeleeSupport or UnitRole.RangedSupport;
            if (!isHealer || unit.Cooldowns[slot] > 1.0 || unit.Recovery > 0.0 || _game.Dungeon.Reaches(unit.Body, ally.Body, skill.Range))
                continue;
            unit.Intent = new Intent(IntentKind.Support, ally, ally.At);
            double haste = 1.0 + (unit.Definition.Trait(TraitKind.EmergencyDispatch)?.Value ?? 0.0);
            return _game.Movement.Go(unit, PathGoal.Within(ally.Body, skill.Range), new Movement.Rules(within), haste);
        }
        return false;
    }

    /// <summary>그 기술로 도울 아군. 체력이 가장 적은 비율로 남은 쪽부터다.</summary>
    private Unit? Patient(Unit unit, SkillDefinition skill, Room? within)
    {
        double value = skill.When?.Value ?? 1.0;
        var use = skill.When?.Use ?? SkillUse.AllyHurt;
        Unit? best = null;
        foreach (var ally in _game.Units)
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
    public bool IsThreatened(Unit unit)
    {
        foreach (var enemy in _game.Units)
        {
            if (enemy.IsEnemyOf(unit) && enemy.IsPresent && enemy.Target == unit && _game.Time - enemy.LastFought < 3.0
                && _game.Time - unit.LastFought < 3.0)
                return true;
        }
        return false;
    }

    private bool IsFightNear(Unit unit) => _game.Time - unit.LastFought < 3.0 || _game.Units.Any(u =>
        u.Side == unit.Side && u.IsPresent && u.Target is not null && _game.Time - u.LastFought < 3.0 && u.Body.GapTo(unit.Body) <= 8);

    // 어디에 설까

    /// <summary>평소에 서서 싸우는 거리(칸).</summary>
    public static int PreferredRange(Unit unit)
    {
        int basic = unit.Definition.Basic.Range;
        if (basic > 1 || !unit.Definition.IsRanged)
            return basic;
        int longest = 1;
        foreach (var skill in unit.Definition.Skills)
        {
            if (skill is { Aim: SkillAim.Enemy, Damage: not null, Projectile: true })
                longest = Math.Max(longest, skill.Range);
        }
        return longest;
    }

    /// <summary>
    /// 쏘는 유닛은 다음에 쏠 때까지 틈이 있으면, 붙은 적에게서 한 걸음 물러난다. 상대를 놓치는 자리로는 가지 않는다.
    /// 보스는 제자리를 지킨다. 쫓아다니느라 싸움이 늘어지지 않게 한다.
    /// </summary>
    private bool KeepDistance(Unit unit, Unit target, Room? within, int range)
    {
        if (!unit.CanMove || unit.Definition.Boss || unit.Cooldowns[0] < 0.5 || !HasEnemyBeside(unit))
            return unit.Walk.IsMoving;
        var room = within ?? _game.Dungeon.RoomAt(unit.At);
        Cell? best = null;
        double bestScore = Threat(unit, unit.Body);
        for (var side = Facing.North; side <= Facing.NorthWest; side++)
        {
            var body = new CellRect(unit.At + side.Step(), unit.Definition.Size);
            if (!_game.Dungeon.IsFree(body, unit) || _game.Dungeon.RoomAt(body.Corner) != room || _game.Traps.IsKnownAt(unit, body)
                || !_game.Dungeon.Reaches(body, target.Body, range))
                continue;
            double score = Threat(unit, body);
            if (score < bestScore - 0.3)
                (best, bestScore) = (body.Corner, score);
        }
        if (best is not { } cell)
            return false;
        unit.Intent = new Intent(IntentKind.KeepDistance, target, cell);
        return _game.Movement.Go(unit, PathGoal.Exactly(cell), new Movement.Rules(room));
    }

    /// <summary>그 자리가 근접 적에게 얼마나 가까운지.</summary>
    private static double Threat(Unit unit, CellRect body)
    {
        double threat = 0.0;
        foreach (var (enemy, sighting) in unit.Awareness.Enemies)
        {
            if (!sighting.InSight || PreferredRange(enemy) > 1)
                continue;
            float distance = Vector2.Distance(enemy.Body.Center, body.Center);
            threat += 4.0 / Math.Max(1.0, distance * distance);
        }
        return threat;
    }

    public bool HasEnemyBeside(Unit unit) => EnemiesBeside(unit) > 0;

    private int EnemiesBeside(Unit unit)
    {
        int count = 0;
        foreach (var enemy in unit.Awareness.Enemies.Keys)
        {
            if (enemy.IsTargetable && enemy.Body.GapTo(unit.Body) <= 1 && _game.Dungeon.HasSight(unit.Body, enemy.Body))
                count++;
        }
        return count;
    }
}
