using System.Numerics;
using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Core.Combat;

/// <summary>
/// 싸움에서 누구를 어떤 기술로 칠지와 어디에 설지를 정한다. 모든 진영이 같은 판단을 쓴다.
/// </summary>
internal sealed class Tactics
{
    private readonly Game _game;
    private readonly Targeting _targeting;
    private readonly AttackChoice _attacks;
    private readonly Support _support;
    private readonly Drill _drill;

    internal Tactics(Game game)
    {
        _game = game;
        _targeting = new Targeting(game);
        _attacks = new AttackChoice(game);
        _support = new Support(game);
        _drill = new Drill(game, _attacks, _support);
    }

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

        var target = forced ?? _targeting.Choose(unit, within);
        unit.Target = target;
        if (_support.TryHelp(unit, within, inFight: target is not null))
            return true;
        if (target is null)
            return false;

        if (!unit.IsHelpless && unit.Recovery <= 0.0 && !_drill.TryAttack(unit))
            Engage(unit, target, within, forced is not null);
        return true;
    }

    /// <summary>그 명령을 받으면 지금 바로 쓸 기술이 있는지.</summary>
    /// <param name="marked">제압할 적</param>
    internal bool CanFollow(Unit unit, DirectiveKind kind, Unit? marked) => _drill.Pick(unit, kind, marked, attacksOnly: false) is not null;

    /// <summary>그 적을 제압할 공격을 지금 쓸 수 있는지.</summary>
    internal bool CanBind(Unit unit, Unit enemy) => _drill.Pick(unit, DirectiveKind.Suppress, enemy, attacksOnly: true) is not null;

    /// <summary>그쪽에서 도움이 급한 이들.</summary>
    internal IEnumerable<Unit> InPeril(Side side) => _support.InPeril(side);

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
        tower.Target = ChooseAtHand(tower);
        if (tower.Target is { } target && _game.Fighting.IsReady(tower, 0))
            _game.Fighting.Begin(tower, 0, target);
    }

    /// <summary>선 자리에서 닿는 적이 있으면 한 번 친다. 다가가지는 않는다.</summary>
    internal bool FightFromHere(Unit unit)
    {
        if (unit.Recovery > 0.0 || unit.Walk.IsStepping
            || ChooseAtHand(unit) is not { } target || _attacks.Choose(unit, target) is not { } slot)
            return false;
        unit.Target = target;
        unit.Intent = Intent.Fight;
        _game.Fighting.Begin(unit, slot, target);
        return true;
    }

    /// <summary>선 자리에서 평타가 닿는 상대.</summary>
    private Unit? ChooseAtHand(Unit unit) => _targeting.Choose(unit, null, enemy => _attacks.InReach(unit, unit.Definition.Basic, enemy));

    /// <summary>그 상대를 친다. 칠 수 없으면 칠 수 있는 자리로 다가간다.</summary>
    private void Engage(Unit unit, Unit target, Room? within, bool forced)
    {
        bool isTracked = unit.Awareness.Enemies.TryGetValue(target, out var sighting) && _game.Senses.IsTracked(sighting);
        if (!isTracked && !forced && unit.Body.GapTo(target.Body) > 1)
        {
            Seek(unit, target, within);
            return;
        }

        if (_attacks.Choose(unit, target) is { } slot)
        {
            unit.Intent = Intent.Fight;
            _game.Fighting.Begin(unit, slot, target);
            return;
        }

        // 걸음을 떼는 중이면 디딜 자리로 따진다. 닿는 자리에 디디면 거기서 멈춘다.
        if (Stance.CanHitFrom(_game.Dungeon, unit, unit.BodyAt(unit.Footing), target.Body))
        {
            if (unit.Definition.FightingRange > 1 && KeepDistance(unit, target, within))
                return;
            unit.Intent = Intent.Fight;
            _game.Movement.Stop(unit);
            if (!unit.Walk.IsStepping)
                unit.Face(target.Position);
            return;
        }

        unit.Intent = Intent.Chase;
        var goal = Stance.Against(unit, target.Body);
        var rules = new WalkRules(within, Quarry: forced ? null : target);
        // 다른 적들이 길을 메우고 있으면 그 앞까지라도 간다.
        if (!_game.Routes.CanReach(unit, goal, rules))
            rules = rules with { PastEnemies = true };
        if (ClearWay(unit, target, goal, rules))
            return;
        double haste = unit.Definition.Trait(TraitKind.LightStep) is { } step && !Stance.HasEnemyBeside(_game.Dungeon, unit) ? 1.0 + step.Value : 1.0;
        _game.Movement.Go(unit, goal, rules, haste);
    }

    /// <summary>
    /// 싸우러 갈 길이 없으면 옆을 막은 시체나 벽을 부수어 새 길을 낸다. 인류는 아군에게 막혀 못 가고 있을 때도 그런다. 누구의 지시도 기다리지 않는다.
    /// 플레이어의 유닛은 그러지 않는다. 시체는 거두어 쓸 자원이고 벽은 제 것이다.
    /// </summary>
    private bool ClearWay(Unit unit, Unit target, PathGoal goal, WalkRules rules)
    {
        if (unit.Side == Side.Dungeon)
            return false;
        if (unit.Obstacle is { } old && (unit.Walk.IsStepping || !_game.Demolition.CanClear(unit, old) || unit.Body.GapTo(old) > 1))
            unit.Obstacle = null;
        if (unit.Obstacle is null && !_game.Routes.CanReach(unit, goal, rules))
        {
            if (FindBreach(unit, goal, rules) is not { } breach)
                return false;
            if (unit.Walk.IsStepping || breach.Stand != unit.At)
                return _game.Movement.Go(unit, PathGoal.Exactly(breach.Stand), rules);
            unit.Obstacle = breach.Obstacle;
        }
        else if (unit.Obstacle is null && unit.IsHuman && unit.Walk.IsStuck)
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

    /// <summary>막은 것을 치우면 열릴 길에서 가장 먼저 걸리는 칸과, 그것을 치우려고 설 자리.</summary>
    private (Cell Stand, Cell Obstacle)? FindBreach(Unit unit, PathGoal goal, WalkRules rules)
    {
        if (_game.Routes.Plan(unit, goal, rules with { Breaching = true }) is not { } way)
            return null;
        var stand = unit.Footing;
        foreach (var next in way)
        {
            foreach (var cell in unit.BodyAt(next).Cells())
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
        var goal = new PathGoal(target.BodyAt(sighting.Cell), 0, unit.Definition.FightingRange, Opening.Sight);
        if (!unit.Walk.IsMoving)
            unit.Face(sighting.Cell.Center);
        if (_game.Movement.IsAt(unit, goal) && _game.Time - sighting.Time > 1.0)
            unit.Awareness.Forget(target);
        else if (!_game.Movement.Go(unit, goal, new WalkRules(within)))
            unit.Awareness.Forget(target);
    }

    /// <summary>
    /// 쏘는 유닛은 다음에 쏠 때까지 틈이 있으면, 붙은 적에게서 한 걸음 물러난다. 상대를 놓치는 자리나 다른 적의 곁으로는 가지 않는다.
    /// 구석에 몰려 떼어 낼 자리가 없으면 선 자리에서 싸우고, 보스는 제자리를 지킨다. 쫓아다니느라 싸움이 늘어지지 않게 한다.
    /// </summary>
    private bool KeepDistance(Unit unit, Unit target, Room? within)
    {
        if (unit.Intent == Intent.KeepDistance && unit.Walk.IsMoving)
            return true;
        if (!unit.CanMove || unit.Walk.IsStepping || unit.Definition.Boss || unit.HasBackedOff || unit.Cooldowns[0] < 0.5
            || !Stance.HasEnemyBeside(_game.Dungeon, unit))
            return false;
        var room = within ?? _game.Dungeon.RoomAt(unit.At);
        Cell? best = null;
        double bestScore = Threat(unit, unit.Body);
        foreach (var side in Facings.All)
        {
            var body = unit.BodyAt(unit.At + side.Step());
            if (!_game.Movement.CanStand(unit, body) || _game.Dungeon.RoomAt(body.Corner) != room
                || !Stance.CanHitFrom(_game.Dungeon, unit, body, target.Body) || Stance.EnemiesBeside(_game.Dungeon, unit, body) > 0)
                continue;
            double score = Threat(unit, body);
            if (score < bestScore - 0.3)
                (best, bestScore) = (body.Corner, score);
        }
        if (best is not { } cell)
            return false;
        unit.Intent = Intent.KeepDistance;
        return unit.HasBackedOff = _game.Movement.Go(unit, PathGoal.Exactly(cell), new WalkRules(room));
    }

    /// <summary>그 자리가 근접 적에게 얼마나 가까운지.</summary>
    private static double Threat(Unit unit, CellRect body)
    {
        double threat = 0.0;
        foreach (var (enemy, sighting) in unit.Awareness.Enemies)
        {
            if (!sighting.InSight || enemy.Definition.FightingRange > 1)
                continue;
            float distance = Vector2.Distance(enemy.Body.Center, body.Center);
            threat += 4.0 / Math.Max(1.0, distance * distance);
        }
        return threat;
    }
}
