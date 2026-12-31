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

    /// <summary>아군에게 막혀 이만큼 서 있었으면 다른 적을 찾거나 다른 길을 뚫는다(초).</summary>
    private const double StuckSeconds = 1.0;

    /// <summary>방 밖의 적을 쏘려고 비켜서는 거리(칸).</summary>
    private const int SidestepRange = 3;

    /// <summary>길이 막혀 포기한 상대를 이만큼은 다시 노리지 않는다(초). 두 상대 사이를 오가지 않게 한다.</summary>
    private const double GiveUpSeconds = 3.0;

    /// <summary>상대를 고르며 길을 따져 보는 적의 수.</summary>
    private const int MostTries = 4;

    /// <summary>마지막으로 때리거나 맞은 지 이만큼까지는 싸우는 중으로 본다(초).</summary>
    private const double FightSeconds = 3.0;

    private readonly Game _game;
    private readonly List<Candidate> _candidates = [];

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

    /// <summary>싸울 적이 있으면 싸우고, 방금 싸움이 끝났으면 멈춰 서서 그만큼 경계하게 한다.</summary>
    internal bool FightOrWatch(Unit unit, Room? within, double alertSeconds)
    {
        bool wasFighting = unit.Target is not null;
        if (Fight(unit, within))
        {
            unit.Alert = 0.0;
            return true;
        }
        if (wasFighting)
        {
            unit.Alert = alertSeconds;
            _game.Movement.Stop(unit);
        }
        return false;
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
        unit.Intent = Intent.Fight;
        _game.Fighting.Begin(unit, slot, target);
        return true;
    }

    // 누구를 노릴까

    /// <summary>노릴 만한 적.</summary>
    /// <param name="Body">그 적이 있는 것으로 아는 자리</param>
    /// <param name="Rank">이쪽을 공격하는 적이 2, 그 밖에 어디 있는지 아는 적이 1, 놓친 적이 0이다. 높은 쪽이 언제나 먼저다</param>
    /// <param name="Score">급이 같은 적끼리 견주는 점수</param>
    private readonly record struct Candidate(Unit Enemy, CellRect Body, int Rank, double Score);

    private Unit? ChooseTarget(Unit unit, Room? within, Func<Unit, bool>? only = null)
    {
        _candidates.Clear();
        Candidate? current = null;
        foreach (var (enemy, sighting) in unit.Awareness.Enemies)
        {
            bool isTracked = _game.Senses.IsTracked(sighting);
            var body = isTracked ? enemy.Body : new CellRect(sighting.Cell, enemy.Definition.Size);
            if (!enemy.IsTargetable || !IsEngageable(unit, enemy, body, isTracked, within) || only?.Invoke(enemy) == false)
                continue;
            var candidate = new Candidate(enemy, body, !isTracked ? 0 : IsAttacking(enemy, unit.Side) ? 2 : 1, Score(unit, enemy));
            _candidates.Add(candidate);
            if (enemy == unit.Target)
                current = candidate;
        }
        if (_candidates.Count == 0)
            return null;
        if (current is not null && unit.Definition.Structure)
            return current.Value.Enemy;

        // 급과 점수가 같으면 먼저 닿을 수 있는 쪽을 친다.
        _candidates.Sort((a, b) =>
        {
            int order = b.Rank.CompareTo(a.Rank);
            if (order == 0)
                order = b.Score.CompareTo(a.Score);
            if (order == 0)
                order = a.Body.GapTo(unit.Body).CompareTo(b.Body.GapTo(unit.Body));
            return order != 0 ? order : a.Enemy.Id.CompareTo(b.Enemy.Id);
        });
        return current is { } now ? NextTarget(unit, now, within) : FirstTarget(unit, within);
    }

    /// <summary>싸움을 시작할 상대. 앞선 몇만 길을 따져 보고, 모두 막혀 있으면 가장 앞선 적이다.</summary>
    private Unit FirstTarget(Unit unit, Room? within)
    {
        for (int i = 0; i < Math.Min(MostTries, _candidates.Count); i++)
        {
            if (CanApproach(unit, _candidates[i], within))
                return _candidates[i].Enemy;
        }
        return _candidates[0].Enemy;
    }

    /// <summary>
    /// 지금 상대를 두고 다른 적으로 바꿀지. 고른 상대는 한 번은 치고 나서 바꾼다. 치지는 않고 두 적 사이를 오가지 않게 한다.
    /// </summary>
    private Unit NextTarget(Unit unit, Candidate current, Room? within)
    {
        bool isAtHand = CanHit(unit, current);
        if (isAtHand && !unit.HasStruck)
            return current.Enemy;

        // 싸우던 상대를 떠나 옮겨 갈 수 있는 거리(전투 목표 문서). 공격을 할 때까지는 그 사이에 걸은 칸도 함께 센다.
        double farthest = unit.Definition.Role == UnitRole.MeleeFighter ? 6.0 : 4.0;
        if (unit.SwitchedAt is { } switchedAt)
            farthest -= unit.Walk.Steps - switchedAt;
        // 길이 끊기거나 아군이 메워 지금 상대에게 갈 수 없으면, 점수가 낮아도 칠 수 있는 적으로 바꾼다.
        bool isCutOff = !isAtHand && (unit.Walk.Blocked > StuckSeconds || !CanApproach(unit, current, within));
        // 지금 상대에게 가려면 멀리 돌아야 하는데 닿아 있는 적이 있으면 그쪽부터 친다.
        bool isFar = !isAtHand && !isCutOff && unit.Walk.Path.Count > farthest;
        int tries = 0;
        foreach (var candidate in _candidates)
        {
            if (candidate.Enemy == current.Enemy)
            {
                if (!isCutOff && !isFar)
                    return current.Enemy;
                continue;
            }
            bool isBetter = candidate.Rank > current.Rank || (candidate.Rank == current.Rank && IsWorthSwitching(unit, candidate.Score, current.Score));
            if (CanHit(unit, candidate))
            {
                if (!isBetter && !isCutOff && !(isFar && candidate.Rank == current.Rank))
                    continue;
            }
            else
            {
                if (isCutOff ? IsGivenUp(unit, candidate.Enemy) : !isBetter || !(unit.HasStruck || candidate.Rank > current.Rank))
                    continue;
                if (++tries > MostTries)
                    break;
                var rules = new Movement.Rules(within, AvoidUnits: true, Quarry: candidate.Enemy);
                if (_game.Movement.Plan(unit, StanceAgainst(unit, candidate.Body), rules, isCutOff ? double.MaxValue : farthest) is null)
                    continue;
            }

            if (isCutOff)
                unit.OutOfReach[current.Enemy] = _game.Time + GiveUpSeconds;
            else
                unit.SwitchedAt ??= unit.Walk.Steps;
            return candidate.Enemy;
        }
        return current.Enemy;
    }

    /// <summary>점수만 보고 바꿀 만큼 나은지. 인류는 눈에 띄게 나아야 바꾼다.</summary>
    private bool IsWorthSwitching(Unit unit, double score, double current) =>
        score > current && (!unit.IsHuman || score >= current * _game.Tuning.Combat.HumanSwitchScale);

    private bool IsGivenUp(Unit unit, Unit enemy) => unit.OutOfReach.TryGetValue(enemy, out double until) && _game.Time < until;

    /// <summary>선 자리에서 칠 수 있는 적인지.</summary>
    private bool CanHit(Unit unit, Candidate enemy) =>
        CanHitFrom(unit, unit.Body, enemy.Body) && (unit.Awareness.Sees(enemy.Enemy) || unit.Body.GapTo(enemy.Body) <= 1);

    /// <summary>그 자리에 서면 평소 싸우는 거리에서 칠 수 있는지.</summary>
    internal bool CanHitFrom(Unit unit, CellRect body, CellRect enemy)
    {
        var stance = StanceAgainst(unit, enemy);
        return _game.Dungeon.Reaches(body, enemy, stance.Far, stance.Opening);
    }

    /// <summary>
    /// 그 적과 싸우려고 서는 자리. 떨어져 싸우는 유닛은 쏜 것이 벽에 걸리지 않는 곳에, 앞면으로 휩쓰는 유닛은 그 적을 앞면에 두는 곳에 선다.
    /// </summary>
    public static PathGoal StanceAgainst(Unit unit, CellRect enemy)
    {
        int range = PreferredRange(unit);
        var opening = range > 1 ? Opening.Shot : unit.Definition.Basic.Area == SkillArea.FrontRow ? Opening.Face : Opening.Sight;
        return PathGoal.Within(enemy, range, opening);
    }

    /// <summary>맡은 역할이 그 적을 노리는 정도. 인류는 그 종이 얼마나 위험한지도 따진다.</summary>
    private static double Score(Unit unit, Unit enemy)
    {
        double score = RoleInterest[(int)unit.Definition.Role, (int)enemy.Definition.Role]
            * (enemy.Definition.Boss ? 1.5 : enemy.Definition.Structure ? 1.15 : 1.0);
        return unit.IsHuman ? score * unit.Mind!.Briefing.DangerOf(enemy.Definition) : score;
    }

    private bool IsAttacking(Unit enemy, Side side) =>
        enemy.Target is { IsAlive: true } prey && prey.Side == side && IsInFight(enemy);

    private bool IsInFight(Unit unit) => _game.Time - unit.LastFought < FightSeconds;

    /// <param name="body">그 적이 있는 것으로 아는 자리</param>
    /// <param name="isTracked">그 자리가 확실한지</param>
    private bool IsEngageable(Unit unit, Unit enemy, CellRect body, bool isTracked, Room? within)
    {
        // 플레이어의 몬스터는 방어 건물을 스스로 노리지 않는다. 우클릭으로 명령해야 한다.
        if (enemy.Definition.Structure && unit.Side == Side.Dungeon)
            return false;
        if (within is null || body.Overlaps(within.Area))
            return true;
        if (!isTracked)
            return false;
        // 방 밖의 적은, 떨어져 싸우는 유닛이 선 자리에서나 두어 걸음 비켜서서 쏠 수 있을 때만 상대한다.
        return PreferredRange(unit) > 1
            ? CanHitFrom(unit, unit.Body, body)
                || (body.GapTo(unit.Body) <= PreferredRange(unit) + SidestepRange
                    && _game.Movement.Plan(unit, StanceAgainst(unit, body), new Movement.Rules(within, AvoidUnits: true, Quarry: enemy), SidestepRange) is not null)
            : body.GapTo(within.Area) <= 1 && CanStandBeside(within, body);
    }

    /// <summary>문턱에 선 적을 방 안에서 칠 수 있는 칸이 있는지.</summary>
    private bool CanStandBeside(Room room, CellRect body)
    {
        foreach (var cell in body.Grow(1).Cells())
        {
            if (room.Area.Contains(cell) && !_game.Dungeon.IsBlocked(cell)
                && _game.Dungeon.HasSight(cell.ToRect(), body))
                return true;
        }
        return false;
    }

    private bool CanApproach(Unit unit, Candidate enemy, Room? within) => CanHitFrom(unit, unit.Body, enemy.Body)
        || _game.Movement.CanReach(unit, StanceAgainst(unit, enemy.Body), new Movement.Rules(within, Quarry: enemy.Enemy));

    // 어떤 기술로 칠까

    private void Engage(Unit unit, Unit target, Room? within, bool forced)
    {
        bool isTracked = unit.Awareness.Enemies.TryGetValue(target, out var sighting) && _game.Senses.IsTracked(sighting);
        if (!isTracked && !forced && unit.Body.GapTo(target.Body) > 1)
        {
            Seek(unit, target, within);
            return;
        }

        int slot = ChooseAttack(unit, target);
        if (slot >= 0)
        {
            unit.Intent = Intent.Fight;
            _game.Fighting.Begin(unit, slot, target);
            return;
        }

        // 걸음을 떼는 중이면 디딜 자리로 따진다. 닿는 자리에 디디면 거기서 멈춘다.
        if (CanHitFrom(unit, unit.Walk.IsStepping ? new CellRect(unit.Walk.Next, unit.Definition.Size) : unit.Body, target.Body))
        {
            if (PreferredRange(unit) > 1 && KeepDistance(unit, target, within))
                return;
            unit.Intent = Intent.Fight;
            _game.Movement.Stop(unit);
            if (!unit.Walk.IsStepping)
                unit.Face(target.Position);
            return;
        }

        unit.Intent = Intent.Chase;
        var goal = StanceAgainst(unit, target.Body);
        var rules = new Movement.Rules(within, Quarry: forced ? null : target);
        // 다른 적들이 길을 메우고 있으면 그 앞까지라도 간다.
        if (!_game.Movement.CanReach(unit, goal, rules))
            rules = rules with { PastEnemies = true };
        if (ClearWay(unit, target, goal, rules))
            return;
        double haste = unit.Definition.Trait(TraitKind.LightStep) is { } step && !HasEnemyBeside(unit) ? 1.0 + step.Value : 1.0;
        _game.Movement.Go(unit, goal, rules, haste);
    }

    /// <summary>
    /// 싸우러 갈 길이 없으면 옆을 막은 시체나 벽을 부수어 새 길을 낸다. 인류는 아군에게 막혀 못 가고 있을 때도 그런다. 누구의 지시도 기다리지 않는다.
    /// 플레이어의 유닛은 그러지 않는다. 시체는 거두어 쓸 자원이고 벽은 제 것이다.
    /// </summary>
    private bool ClearWay(Unit unit, Unit target, PathGoal goal, Movement.Rules rules)
    {
        if (unit.Side == Side.Dungeon)
            return false;
        if (unit.Obstacle is { } old && (unit.Walk.IsStepping || !_game.Demolition.CanClear(unit, old) || !IsBeside(unit, old)))
            unit.Obstacle = null;
        if (unit.Obstacle is null && !_game.Movement.CanReach(unit, goal, rules))
        {
            if (FindBreach(unit, goal, rules) is not { } breach)
                return false;
            if (unit.Walk.IsStepping || breach.Stand != unit.At)
                return _game.Movement.Go(unit, PathGoal.Exactly(breach.Stand), rules);
            unit.Obstacle = breach.Obstacle;
        }
        else if (unit.Obstacle is null && unit.IsHuman && unit.Walk.Blocked > StuckSeconds)
        {
            unit.Obstacle = FindObstacle(unit, target);
        }
        if (unit.Obstacle is not { } cell)
            return false;
        _game.Movement.Stop(unit);
        unit.Intent = Intent.Demolish;
        if (_game.Dungeon.ItemAt(cell) is { } corpse)
            _game.Demolition.Trample(unit, corpse, Game.ThinkInterval);
        else if (_game.Dungeon.StructureAt(cell) is { } wall)
            _game.Demolition.Strike(unit, wall, Game.ThinkInterval);
        return true;
    }

    private static bool IsBeside(Unit unit, Cell cell) => unit.Body.GapTo(cell) <= 1;

    /// <summary>막은 것을 치우면 열릴 길에서 가장 먼저 걸리는 칸과, 그것을 치우려고 설 자리.</summary>
    private (Cell Stand, Cell Obstacle)? FindBreach(Unit unit, PathGoal goal, Movement.Rules rules)
    {
        if (_game.Movement.Plan(unit, goal, rules with { Breaching = true }) is not { } way)
            return null;
        var stand = unit.Walk.IsStepping ? unit.Walk.Next : unit.At;
        foreach (var next in way)
        {
            foreach (var cell in new CellRect(next, unit.Definition.Size).Cells())
            {
                if (_game.Demolition.CanClear(unit, cell))
                    return (stand, cell);
            }
            stand = next;
        }
        return null;
    }

    /// <summary>맞닿은 칸 가운데, 상대에게 더 가까우면서 부술 수 있는 것이 막은 칸.</summary>
    private Cell? FindObstacle(Unit unit, Unit target)
    {
        Cell? best = null;
        float nearest = Vector2.DistanceSquared(unit.Body.Center, target.Body.Center);
        foreach (var cell in unit.Body.Grow(1).Cells())
        {
            float distance = Vector2.DistanceSquared(cell.Center, target.Body.Center);
            if (distance < nearest && _game.Demolition.CanClear(unit, cell))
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
        unit.Intent = Intent.Search;
        var goal = new PathGoal(new CellRect(sighting.Cell, target.Definition.Size), 0, PreferredRange(unit), Opening.Sight);
        if (!unit.Walk.IsMoving)
            unit.Face(sighting.Cell.Center);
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
        return CombatMath.SkillPriority(skill, knowsHealth && expected >= target.Health, unit.Stats.MaxMana, bonus);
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
            ? _game.Dungeon.Reaches(unit.Body, target.Body, skill.Range, skill.IsStraight ? Opening.Shot : Opening.Sight)
            : _game.Fighting.CellsOf(unit, skill, target).Any(target.Body.Contains) && _game.Dungeon.HasSight(unit.Body, target.Body);
    }

    /// <summary>기술을 쓰기 알맞은 때인지.</summary>
    private bool IsRightTime(Unit unit, SkillDefinition skill, Unit target)
    {
        double value = skill.When?.Value ?? 0.0;
        return (skill.When?.Use ?? SkillUse.Always) switch
        {
            SkillUse.Always => true,
            SkillUse.Crowd => EnemiesBeside(unit, unit.Body) >= value,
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
                unit.Intent = Intent.Support;
                _game.Fighting.Begin(unit, slot, ally);
                return true;
            }
            bool isHealer = unit.Definition.Role is UnitRole.MeleeSupport or UnitRole.RangedSupport;
            if (!isHealer || unit.Cooldowns[slot] > 1.0 || unit.Recovery > 0.0 || _game.Dungeon.Reaches(unit.Body, ally.Body, skill.Range))
                continue;
            unit.Intent = Intent.Support;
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
    private bool IsThreatened(Unit unit) =>
        IsInFight(unit) && _game.Units.Any(u => u.IsEnemyOf(unit) && u.IsPresent && u.Target == unit && IsInFight(u));

    private bool IsFightNear(Unit unit) => IsInFight(unit) || _game.Units.Any(u =>
        u.Side == unit.Side && u.IsPresent && u.Target is not null && IsInFight(u) && u.Body.GapTo(unit.Body) <= 8);

    // 어디에 설까

    /// <summary>평소에 서서 싸우는 거리(칸).</summary>
    private static int PreferredRange(Unit unit)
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
    /// 쏘는 유닛은 다음에 쏠 때까지 틈이 있으면, 붙은 적에게서 한 걸음 물러난다. 상대를 놓치는 자리나 다른 적의 곁으로는 가지 않는다.
    /// 구석에 몰려 떼어 낼 자리가 없으면 선 자리에서 싸우고, 보스는 제자리를 지킨다. 쫓아다니느라 싸움이 늘어지지 않게 한다.
    /// </summary>
    private bool KeepDistance(Unit unit, Unit target, Room? within)
    {
        if (unit.Intent == Intent.KeepDistance && unit.Walk.IsMoving)
            return true;
        if (!unit.CanMove || unit.Walk.IsStepping || unit.Definition.Boss || unit.HasBackedOff || unit.Cooldowns[0] < 0.5 || !HasEnemyBeside(unit))
            return false;
        var room = within ?? _game.Dungeon.RoomAt(unit.At);
        Cell? best = null;
        double bestScore = Threat(unit, unit.Body);
        for (var side = Facing.North; side <= Facing.NorthWest; side++)
        {
            var body = new CellRect(unit.At + side.Step(), unit.Definition.Size);
            if (!_game.Dungeon.IsFree(body, unit) || _game.Dungeon.RoomAt(body.Corner) != room || _game.Traps.IsKnownAt(unit, body)
                || !CanHitFrom(unit, body, target.Body) || EnemiesBeside(unit, body) > 0)
                continue;
            double score = Threat(unit, body);
            if (score < bestScore - 0.3)
                (best, bestScore) = (body.Corner, score);
        }
        if (best is not { } cell)
            return false;
        unit.Intent = Intent.KeepDistance;
        return unit.HasBackedOff = _game.Movement.Go(unit, PathGoal.Exactly(cell), new Movement.Rules(room));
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

    private bool HasEnemyBeside(Unit unit) => EnemiesBeside(unit, unit.Body) > 0;

    /// <summary>그 자리에 서면 곁에 있을, 아는 적의 수.</summary>
    private int EnemiesBeside(Unit unit, CellRect body)
    {
        int count = 0;
        foreach (var enemy in unit.Awareness.Enemies.Keys)
        {
            if (enemy.IsTargetable && enemy.Body.GapTo(body) <= 1 && _game.Dungeon.HasSight(body, enemy.Body))
                count++;
        }
        return count;
    }
}
