using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Core.Monsters;

/// <summary>
/// 던전과 야생의 몬스터가 스스로 하는 판단. 명령받은 이동이 가장 먼저고, 그다음이 같은 방의 싸움, 맡은 일, 제자리 순이다.
/// 명령 없이는 있는 방을 떠나지 않는다.
/// </summary>
internal sealed class MonsterBrain(Game game)
{
    /// <summary>야생 몬스터가 제자리 둘레를 서성이는 간격(초)과 거리(칸).</summary>
    private const double StrollInterval = 7.0;

    private const int StrollRange = 1;

    /// <summary>경계하며 이쪽저쪽을 번갈아 보는 간격(초).</summary>
    private const double GlanceInterval = 1.6;

    /// <summary>길이 막혀 이만큼 서 있었으면 그 자리에서라도 싸운다(초).</summary>
    private const double StuckSeconds = 0.6;

    /// <summary>가려던 자리를 몇 칸 앞에 두고 이만큼 막혀 있었으면, 붐비는 것으로 보고 선 자리에 머문다(초).</summary>
    private const double CrowdSeconds = 2.0;

    private const int CrowdRange = 3;

    /// <summary>맞은 뒤로 이만큼은 사선을 벗어날 생각을 한다(초).</summary>
    private const double CoverSeconds = 3.0;

    /// <summary>머무는 방으로 돌아갈 길이 막혀 있으면 이만큼 뒤에 다시 찾아본다(초).</summary>
    private const double LostSeconds = 1.0;

    private readonly Labor _labor = new(game);

    internal void Think(Unit unit, double dt)
    {
        if (unit.Definition.Structure)
        {
            if (unit.Tower is { IsHalted: false } && (unit.Side != Side.Dungeon || game.Core.LetsFacilitiesRun))
                game.Tactics.Shoot(unit);
            return;
        }
        if (unit.Inside is { } place)
        {
            _labor.WorkInside(unit, place);
            return;
        }
        if (unit.IsHelpless || unit.Cast is not null)
            return;
        if (unit.Order is MoveOrder move && KeepWalking(unit, move))
            return;
        if (unit.Order is AttackOrder attack && Hunt(unit, attack))
            return;
        if (Fight(unit) || TakeCover(unit))
            return;
        if (unit.Alert > 0.0)
        {
            Guard(unit);
            return;
        }
        if (unit.Order is { } order && _labor.Do(unit, order, dt))
            return;
        // 머무는 방 밖에서는 소리에 멈춰 서지 않고 돌아간다.
        if ((!unit.IsAstray && game.Senses.Listen(unit)) || GoHome(unit))
            return;
        Idle(unit);
    }

    // 싸움

    private bool Fight(Unit unit)
    {
        if (unit.Load.Count > 0 && unit.Awareness.HasEnemy(unit.Room))
            game.Goods.PutDownLoad(unit);
        return game.Tactics.FightOrWatch(unit, unit.Room, game.Tuning.Monsters.AlertSeconds);
    }

    /// <summary>방 밖의 적에게 방금까지 맞고 있었는지.</summary>
    private bool IsShotFromOutside(Unit unit) =>
        game.Time - unit.LastHurt <= CoverSeconds && unit.LastAttacker is { IsTargetable: true } attacker && attacker.Room != unit.Room;

    /// <summary>
    /// 닿을 수 없는 방 밖에서 맞고 있으면, 방 안에서 그 적의 눈이 닿지 않는 자리로 비켜선다. 명령 없이 방을 나가 쫓지는 않는다.
    /// </summary>
    private bool TakeCover(Unit unit)
    {
        if (!IsShotFromOutside(unit))
            return false;
        var shooters = unit.Awareness.Enemies.Keys.Where(e => e.IsTargetable && e.Room != unit.Room).Select(e => e.Body).ToList();
        if (shooters.Count == 0)
            return false;
        if (!unit.Walk.IsMoving && IsHidden(unit.Body))
        {
            unit.Alert = game.Tuning.Monsters.AlertSeconds;
            return false;
        }

        Cell? best = null;
        int bestGap = int.MaxValue;
        foreach (var cell in unit.Room.Area.Cells())
        {
            var body = unit.BodyAt(cell);
            int gap = body.GapTo(unit.Body);
            if (gap < bestGap && unit.Room.Area.Contains(body) && game.Movement.CanStand(unit, body) && IsHidden(body))
                (best, bestGap) = (cell, gap);
        }
        if (best is not { } hideout)
            return false;
        unit.Intent = Intent.TakeCover;
        return game.Movement.Go(unit, PathGoal.Exactly(hideout), new WalkRules(unit.Room));

        bool IsHidden(CellRect body) => !shooters.Any(s => game.Dungeon.HasSight(s, body));
    }

    /// <summary>싸움이 끝나고 둘러본다. 들려오는 소리가 있으면 그쪽을 본다.</summary>
    private void Guard(Unit unit)
    {
        if (game.Senses.Listen(unit, stays: IsShotFromOutside(unit)))
            return;
        unit.Intent = Intent.Alert;
        if (unit.Walk.IsMoving || game.Time < unit.NextStroll)
            return;
        unit.NextStroll = game.Time + GlanceInterval;
        unit.Facing = unit.Facing.Turn(game.Dice.Chance(50.0) ? 2 : -2);
    }

    // 플레이어의 명령

    /// <summary>
    /// 명령받은 자리로 간다. 가는 길에 맞아도 멈추지 않지만, 가려던 방에서 싸움을 알게 되면 끼어든다.
    /// </summary>
    private bool KeepWalking(Unit unit, MoveOrder move)
    {
        bool arrived = unit.Room == move.Room && game.Dungeon.DoorAt(unit.At) is null;
        if (arrived && !move.PlaceFirst && unit.Awareness.Enemies.Keys.Any(e => e.IsTargetable && e.Room == move.Room && !e.Definition.Structure))
            return false;
        if ((unit.At == move.Cell && !unit.Walk.IsStepping) || (!move.PlaceFirst && IsCrowdedOut(unit, move.Cell)))
        {
            unit.Settle(new Post(unit.At, move.Facing ?? unit.Facing));
            return false;
        }
        // 앞에서 싸우는 아군에게 막혀 서 있는 동안에는, 닿는 적을 그 자리에서 친다.
        if (unit.Walk.Blocked > StuckSeconds && game.Tactics.FightFromHere(unit))
            return true;
        unit.Target = null;
        unit.Alert = 0.0;
        unit.Intent = Intent.Move;
        var goal = PathGoal.Exactly(move.Cell);
        if (game.Routes.CanReach(unit, goal, default) && game.Movement.Go(unit, goal))
        {
            // 누군가 그 칸에 자리를 잡았으면, 닿을 수 있는 가까운 빈자리로 바꾼다.
            if (unit.Body.GapTo(move.Cell) <= 1 && game.Dungeon.UnitAt(move.Cell) is { } other && other != unit && !other.Walk.IsMoving)
                Reseat(unit, move);
            return true;
        }
        if (unit.Walk.LostAt == game.Time && Reseat(unit, move))
            return true;
        // 적이 길목을 메우고 있다. 그 앞까지라도 가서 닿는 적을 친다.
        if (game.Movement.Go(unit, goal, new WalkRules(PastEnemies: true)))
            return true;
        // 길이 막혔다고 명령을 거두지는 않는다. 길이 열릴 때까지 기다리되, 아는 적이 있으면 싸우거나 몸을 숨긴다.
        return !unit.Awareness.HasEnemy();
    }

    /// <summary>가려던 자리를 눈앞에 두고 붐벼서 더 다가서지 못하는지.</summary>
    private bool IsCrowdedOut(Unit unit, Cell cell) =>
        unit.Walk.Blocked > CrowdSeconds && unit.Body.GapTo(cell) <= CrowdRange && unit.Room.Area.Contains(cell)
        && game.Dungeon.RoomAt(unit.At) == unit.Room;

    /// <summary>가려던 자리를, 닿을 수 있는 가까운 빈자리로 바꾼다.</summary>
    private bool Reseat(Unit unit, MoveOrder move)
    {
        if (game.Routes.NearestOpen(unit, move.Cell, move.Room) is not { } cell || cell == move.Cell)
            return false;
        unit.Order = move with { Cell = cell };
        return true;
    }

    /// <summary>명령받은 상대를 그 층 어디까지든 쫓는다. 상대가 사라지거나 계단을 올라가 버리면 그 자리에 선다.</summary>
    private bool Hunt(Unit unit, AttackOrder attack)
    {
        if (!attack.Target.IsAlive || !attack.Target.IsEnemyOf(unit) || attack.Target.Room.Floor != unit.Room.Floor)
        {
            unit.Settle(new Post(unit.At, unit.Facing));
            return false;
        }
        unit.Alert = 0.0;
        // 노린 적에게 가는 길을 다른 적이 막고 섰으면 닿는 적부터 친다.
        if (unit.Walk.Blocked > StuckSeconds && game.Tactics.FightFromHere(unit))
            return true;
        return game.Tactics.Fight(unit, null, attack.Target.IsTargetable ? attack.Target : null);
    }

    // 한가할 때

    private bool GoHome(Unit unit)
    {
        if (game.Time < unit.AsideUntil)
            return false;
        if (unit.IsAstray)
            FindWayBack(unit);
        if (unit.Home is not { } home)
            return false;
        if (unit.At == home.Cell && !unit.Walk.IsStepping)
            return false;
        // 지킬 자리를 누가 차지했으면 바로 곁에 선다.
        if (unit.Body.GapTo(home.Cell) <= 1 && !game.Dungeon.IsFree(unit.BodyAt(home.Cell), unit))
            return false;
        if (home != unit.Post && IsCrowdedOut(unit, home.Cell))
        {
            unit.Home = home with { Cell = unit.At };
            return false;
        }
        unit.Intent = Intent.Return;
        return game.Movement.Go(unit, PathGoal.Exactly(home.Cell));
    }

    /// <summary>머무는 방으로 돌아가 설 자리를 정한다. 떠나온 자리로 갈 수 없게 됐으면 그 곁의 빈자리다.</summary>
    private void FindWayBack(Unit unit)
    {
        if (unit.Home is { } home && unit.Station.Area.Contains(home.Cell) && game.Routes.CanReach(unit, PathGoal.Exactly(home.Cell), default))
            return;
        var near = unit.Home?.Cell ?? Cell.At(unit.Station.Area.Center);
        if (game.Routes.NearestOpen(unit, near, unit.Station) is { } cell)
            unit.Home = new Post(cell, unit.Home?.Facing ?? unit.Facing);
        else
            unit.AsideUntil = game.Time + LostSeconds;
    }

    private void Idle(Unit unit)
    {
        unit.Intent = unit.Home is null ? Intent.Idle : Intent.Guard;
        if (unit.Walk.IsMoving)
            return;
        if (unit.Home is { } home && unit.At == home.Cell && unit.Side == Side.Dungeon)
        {
            unit.Facing = home.Facing;
            return;
        }
        if (unit.Side == Side.Wild && unit.Home is { } lair && !unit.Definition.Boss && game.Time >= unit.NextStroll)
        {
            unit.NextStroll = game.Time + StrollInterval * (0.6 + game.Dice.Next());
            Stroll(unit, lair);
        }
    }

    /// <summary>야생 몬스터가 제자리 둘레를 서성인다.</summary>
    private void Stroll(Unit unit, Post lair)
    {
        var cell = new Cell(
            lair.Cell.X + game.Dice.Below(StrollRange * 2 + 1) - StrollRange, lair.Cell.Y + game.Dice.Below(StrollRange * 2 + 1) - StrollRange);
        var body = unit.BodyAt(cell);
        if (unit.Room.Area.Contains(body) && game.Movement.CanStand(unit, body))
            game.Movement.Go(unit, PathGoal.Exactly(cell), new WalkRules(unit.Room));
        // 서성인 자리에 절반쯤 머물다가, 나머지는 제자리로 돌아와 쉰다.
        unit.AsideUntil = (game.Time + unit.NextStroll) / 2.0;
    }
}
