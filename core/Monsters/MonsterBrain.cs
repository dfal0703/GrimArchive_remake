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

    /// <summary>길이 막혀 이만큼 서 있었으면 그 자리에서라도 싸운다(초).</summary>
    private const double StuckSeconds = 0.6;

    /// <summary>가려던 자리를 몇 칸 앞에 두고 이만큼 막혀 있었으면, 붐비는 것으로 보고 선 자리에 머문다(초).</summary>
    private const double CrowdSeconds = 2.0;

    private const int CrowdRange = 3;

    /// <summary>이어서 거둘 것을 고를 때 길까지 따져 보는 물건의 수.</summary>
    private const int NearbyItems = 6;

    /// <summary>맞은 뒤로 이만큼은 사선을 벗어날 생각을 한다(초).</summary>
    private const double CoverSeconds = 3.0;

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
            WorkInside(unit, place);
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
        if (unit.Order is { } order && DoWork(unit, order, dt))
            return;
        if (game.Senses.Listen(unit) || GoHome(unit))
            return;
        Idle(unit);
    }

    // 싸움

    private bool Fight(Unit unit)
    {
        bool wasFighting = unit.Target is not null;
        if (unit.Load.Count > 0 && unit.Awareness.Enemies.Keys.Any(e => e.IsTargetable && e.Room == unit.Room))
            game.PutDownLoad(unit);
        if (game.Tactics.Fight(unit, unit.Room))
        {
            unit.Alert = 0.0;
            return true;
        }
        if (wasFighting)
        {
            unit.Alert = game.Tuning.Monsters.AlertSeconds;
            game.Movement.Stop(unit);
        }
        return false;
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
            var body = new CellRect(cell, unit.Definition.Size);
            int gap = body.GapTo(unit.Body);
            if (gap < bestGap && unit.Room.Area.Contains(body) && game.Dungeon.IsFree(body, unit) && !game.Traps.IsKnownAt(unit, body) && IsHidden(body))
                (best, bestGap) = (cell, gap);
        }
        if (best is not { } hideout)
            return false;
        unit.Intent = new Intent(IntentKind.TakeCover, null, hideout);
        return game.Movement.Go(unit, PathGoal.Exactly(hideout), new Movement.Rules(unit.Room));

        bool IsHidden(CellRect body) => !shooters.Any(s => game.Dungeon.HasSight(s, body));
    }

    /// <summary>싸움이 끝나고 둘러본다. 들려오는 소리가 있으면 그쪽을 본다.</summary>
    private void Guard(Unit unit)
    {
        if (game.Senses.Listen(unit, stays: IsShotFromOutside(unit)))
            return;
        unit.Intent = new Intent(IntentKind.Alert);
        Glance(unit, 1.6);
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
        if (unit.At == move.Cell && !unit.Walk.IsStepping)
        {
            Settle(unit, new Post(unit.At, move.Facing ?? unit.Facing));
            return false;
        }
        if (!move.PlaceFirst && IsCrowdedOut(unit, move.Cell))
        {
            Settle(unit, new Post(unit.At, move.Facing ?? unit.Facing));
            return false;
        }
        // 앞에서 싸우는 아군에게 막혀 서 있는 동안에는, 닿는 적을 그 자리에서 친다.
        if (unit.Walk.Blocked > StuckSeconds && game.Tactics.FightFromHere(unit))
            return true;
        unit.Target = null;
        unit.Alert = 0.0;
        unit.Intent = new Intent(IntentKind.Move, null, move.Cell);
        var goal = PathGoal.Exactly(move.Cell);
        if (game.Movement.CanReach(unit, goal, default) && game.Movement.Go(unit, goal))
        {
            // 누군가 그 칸에 자리를 잡았으면, 닿을 수 있는 가까운 빈자리로 바꾼다.
            if (unit.Body.GapTo(move.Cell) <= 1 && game.Dungeon.UnitAt(move.Cell) is { } other && other != unit && !other.Walk.IsMoving)
                Reseat(unit, move);
            return true;
        }
        if (unit.Walk.LostAt == game.Time && Reseat(unit, move))
            return true;
        // 적이 길목을 메우고 있다. 그 앞까지라도 가서 닿는 적을 친다.
        if (game.Movement.Go(unit, goal, new Movement.Rules(PastEnemies: true)))
            return true;
        // 길이 막혔다고 명령을 거두지는 않는다. 길이 열릴 때까지 기다리되, 아는 적이 있으면 싸우거나 몸을 숨긴다.
        return !unit.Awareness.Enemies.Keys.Any(e => e.IsTargetable);
    }

    private bool IsCrowdedOut(Unit unit, Cell cell) =>
        unit.Walk.Blocked > CrowdSeconds && unit.Body.GapTo(cell) <= CrowdRange && unit.Room.Area.Contains(cell)
        && game.Dungeon.RoomAt(unit.At) == unit.Room;

    private bool Reseat(Unit unit, MoveOrder move)
    {
        if (game.Movement.NearestOpen(unit, move.Cell, move.Room) is not { } cell || cell == move.Cell)
            return false;
        unit.Order = move with { Cell = cell };
        return true;
    }

    /// <summary>다 와서 그 자리를 지킬 곳으로 삼는다.</summary>
    private static void Settle(Unit unit, Post post)
    {
        unit.Order = null;
        unit.Home = post;
        unit.Facing = post.Facing;
        unit.Intent = Intent.Idle;
    }

    /// <summary>명령받은 상대를 그 층 어디까지든 쫓는다. 상대가 사라지거나 계단을 올라가 버리면 그 자리에 선다.</summary>
    private bool Hunt(Unit unit, AttackOrder attack)
    {
        if (!attack.Target.IsAlive || !attack.Target.IsEnemyOf(unit) || attack.Target.Room.Floor != unit.Room.Floor)
        {
            Settle(unit, new Post(unit.At, unit.Facing));
            return false;
        }
        unit.Alert = 0.0;
        // 노린 적에게 가는 길을 다른 적이 막고 섰으면 닿는 적부터 친다.
        if (unit.Walk.Blocked > StuckSeconds && game.Tactics.FightFromHere(unit))
            return true;
        return game.Tactics.Fight(unit, null, attack.Target.IsTargetable ? attack.Target : null);
    }

    // 일

    private bool DoWork(Unit unit, Order order, double dt)
    {
        switch (order)
        {
            case BreakOrder smash:
                return BreakDown(unit, smash.Door, dt);
            case BuildOrder build:
                return Build(unit, build);
            case WorkOrder work:
                return GoInside(unit, work);
            case CollectOrder collect:
                return Collect(unit, collect, dt);
            default:
                return false;
        }
    }

    /// <summary>맡은 일이 끝났다. 정해 둔 지킬 자리가 있으면 그리로 돌아간다.</summary>
    private static void FinishWork(Unit unit)
    {
        unit.Order = null;
        unit.Effort = 0.0;
        unit.Home = unit.Post;
    }

    /// <summary>남의 문이 부서질 때까지 두드린다. 부서지면 그 앞을 지킨다.</summary>
    private bool BreakDown(Unit unit, Door door, double dt)
    {
        if (door is not { IsStanding: true, Owner: not Side.Dungeon })
        {
            Settle(unit, new Post(unit.Walk.IsStepping ? unit.Walk.Next : unit.At, unit.Facing));
            return false;
        }
        unit.Intent = new Intent(IntentKind.Breach, null, door.Area.Corner);
        game.Demolition.Assault(unit, door, null, 1.0, dt);
        return true;
    }

    private bool Build(Unit unit, BuildOrder build)
    {
        if (build.Site.Job is null)
        {
            FinishWork(unit);
            return false;
        }
        unit.Intent = new Intent(IntentKind.Build, null, build.Site.Area.Corner);
        if (unit.Body.GapTo(build.Site.Area) == 1 && !unit.Walk.IsStepping)
        {
            game.Movement.Stop(unit);
            return true;
        }
        game.Movement.GoBeside(unit, build.Site.Area);
        return true;
    }

    private bool GoInside(Unit unit, WorkOrder work)
    {
        var structure = work.Structure;
        if (structure is not { Workplace: { } workplace, Owner: Side.Dungeon, IsBuilt: true } || game.FindStructure(structure.Id) is null
            || (structure.Definition.Kind == StructureKind.Research && structure.Queue.Count == 0))
        {
            FinishWork(unit);
            return false;
        }
        if (IsSuspended(unit, structure))
            return false;
        if (workplace.Crew.Count >= workplace.Capacity)
        {
            FinishWork(unit);
            return false;
        }
        unit.Intent = new Intent(IntentKind.Work, null, structure.Area.Corner);
        if (unit.Body.GapTo(structure.Area) > 1 || unit.Walk.IsStepping)
        {
            game.Movement.GoBeside(unit, structure.Area);
            return true;
        }
        game.Movement.Stop(unit);
        game.Movement.Leave(unit);
        unit.Inside = structure;
        unit.Target = null;
        workplace.Crew.Add(unit);
        return true;
    }

    private void WorkInside(Unit unit, Structure place)
    {
        unit.Intent = new Intent(IntentKind.Work, null, place.Area.Corner);
        bool isOver = unit.Order is not WorkOrder order || order.Structure != place
            || (place.Definition.Kind == StructureKind.Research && place.Queue.Count == 0);
        if (!isOver && !IsSuspended(unit, place))
            return;
        if (ComeOut(unit) && isOver && unit.Order is WorkOrder)
            FinishWork(unit);
    }

    /// <summary>그 시설의 일을 잠시 미루어야 하는지. 멈춰 두었거나, 코어가 부서졌거나, 방에 적이 들어와 있다.</summary>
    private bool IsSuspended(Unit unit, Structure place) => place.IsHalted || !game.Core.LetsFacilitiesRun
        || game.Units.Any(u => u.IsEnemyOf(unit) && u.IsTargetable && u.Room == place.Room && !u.Definition.Structure);

    /// <summary>시설에서 나온다. 나올 자리가 없으면 안에서 기다린다.</summary>
    internal bool ComeOut(Unit unit)
    {
        if (unit.Inside is not { } place)
            return true;
        if (game.NearestFree(unit.At, unit.Definition.Size, place.Room) is not { } cell)
            return false;
        place.Workplace?.Crew.Remove(unit);
        unit.Inside = null;
        unit.At = cell;
        unit.Room = place.Room;
        unit.Facing = Facings.Of(cell.Center - place.Area.Center) ?? unit.Facing;
        game.Dungeon.Occupy(unit.Body, unit);
        return true;
    }

    // 물건 거두기

    private bool Collect(Unit unit, CollectOrder collect, double dt)
    {
        if (unit.Load.Count > 0)
            return Deliver(unit, collect);

        var item = collect.Item;
        if (item.At is not { } at || (item.ClaimedBy is { } other && other != unit) || !CanCollect(item))
        {
            // 먼저 거둬 갔으면 같은 방에 남은 다른 시체를 찾는다.
            if (NextItem(unit, collect.Room) is not { } next)
            {
                FinishWork(unit);
                return false;
            }
            next.ClaimedBy = unit;
            unit.Order = collect with { Item = next };
            return true;
        }
        item.ClaimedBy = unit;
        unit.Intent = new Intent(IntentKind.Collect, null, at);
        var area = new CellRect(at.X, at.Y, 1, 1);
        if (unit.Body.GapTo(area) > 1 || unit.Walk.IsStepping)
        {
            unit.Effort = 0.0;
            // 다른 시체에 가려 닿지 않으면 닿는 것부터 치운다.
            if (!game.Movement.GoBeside(unit, area) && NextItem(unit, collect.Room) is { } nearer)
                unit.Order = collect with { Item = nearer };
            return true;
        }
        game.Movement.Stop(unit);
        unit.Facing = Facings.Of(at.Center - unit.Position) ?? unit.Facing;
        unit.Effort += dt;
        if (unit.Effort < game.Tuning.Monsters.PickUpSeconds)
            return true;
        unit.Effort = 0.0;
        if (item.Kind == ItemKind.Salvage)
        {
            // 조각은 그 자리에서 자원으로 되돌린다.
            game.Dungeon.Take(item);
            var value = new Cost(Math.Floor(item.From!.Cost * game.Tuning.Economy.SalvageRatio));
            game.Treasury.Refund(value);
            game.Emit(new ResourceGained(at.Center, value));
            return true;
        }
        game.PickUp(unit, item);
        return true;
    }

    /// <summary>던전이 거둘 수 있는 물건인지. 시체는 넣을 정제 시설이 있어야 한다.</summary>
    internal bool CanCollect(Item item) => item.Kind switch
    {
        ItemKind.Corpse => FreeRefinery(item) is not null,
        ItemKind.Salvage or ItemKind.Relic => true,
        _ => false,
    };

    /// <summary>그 방에서 이어서 거둘, 닿을 수 있는 가장 가까운 시체나 조각.</summary>
    private Item? NextItem(Unit unit, Room room) => game.Dungeon.Items
        .Where(i => i.Kind is ItemKind.Corpse or ItemKind.Salvage && i.At is { } at && game.Dungeon.RoomAt(at) == room && i.ClaimedBy is null && CanCollect(i))
        .OrderBy(i => unit.Body.GapTo(i.At!.Value)).ThenBy(i => i.Id).Take(NearbyItems)
        .FirstOrDefault(i => game.Movement.CanReach(unit, PathGoal.Within(new CellRect(i.At!.Value.X, i.At.Value.Y, 1, 1), 1), default));

    /// <summary>그 시체를 받아 줄 정제 시설. 이미 오고 있는 시체의 자리는 비워 둔다.</summary>
    internal Structure? FreeRefinery(Item corpse)
    {
        foreach (var structure in game.Dungeon.Structures)
        {
            if (structure is not { Refinery: { } refinery, Owner: Side.Dungeon, IsBuilt: true })
                continue;
            double coming = game.Units.Where(u => u.Order is CollectOrder).SelectMany(u => u.Load).Where(i => i != corpse).Sum(i => i.Share);
            if (refinery.Used + coming + corpse.Share <= refinery.Capacity + 1e-6)
                return structure;
        }
        return null;
    }

    private bool Deliver(Unit unit, CollectOrder collect)
    {
        var item = unit.Load[0];
        CellRect area;
        Structure? refinery = null;
        if (item.Kind == ItemKind.Relic)
        {
            var placement = game.Data.Floor.Structures.First(s => game.Data.Structure(s.Structure).Kind == StructureKind.Relic);
            area = new CellRect(placement.At.X, placement.At.Y, 1, 1);
        }
        else if (FreeRefinery(item) is { } found)
        {
            refinery = found;
            area = found.Area;
        }
        else
        {
            // 넣을 곳이 없어졌다. 그 자리에 내려놓고 일을 마친다.
            game.PutDownLoad(unit);
            FinishWork(unit);
            return false;
        }
        unit.Intent = new Intent(IntentKind.Carry, null, area.Corner);
        if (unit.Body.GapTo(area) > 1 || unit.Walk.IsStepping)
        {
            game.Movement.GoBeside(unit, area);
            return true;
        }
        game.Movement.Stop(unit);
        unit.Load.RemoveAt(0);
        game.Refresh(unit);
        if (refinery is not null)
        {
            refinery.Refinery!.Bodies.Add(item);
            game.Emit(new ItemMoved(item, unit, PickedUp: false));
            return true;
        }
        game.ReturnRelic(item, unit);
        unit.Order = collect with { Item = item };
        return true;
    }

    // 한가할 때

    private bool GoHome(Unit unit)
    {
        if (unit.Home is not { } home || game.Time < unit.AsideUntil)
            return false;
        if (unit.At == home.Cell && !unit.Walk.IsStepping)
            return false;
        // 지킬 자리를 누가 차지했으면 바로 곁에 선다.
        if (unit.Body.GapTo(home.Cell) <= 1 && !game.Dungeon.IsFree(new CellRect(home.Cell, unit.Definition.Size), unit))
            return false;
        if (home != unit.Post && IsCrowdedOut(unit, home.Cell))
        {
            unit.Home = home with { Cell = unit.At };
            return false;
        }
        unit.Intent = new Intent(IntentKind.Return, null, home.Cell);
        return game.Movement.Go(unit, PathGoal.Exactly(home.Cell));
    }

    private void Idle(Unit unit)
    {
        unit.Intent = unit.Home is null ? Intent.Idle : new Intent(IntentKind.Guard);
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
        var body = new CellRect(cell, unit.Definition.Size);
        if (unit.Room.Area.Contains(body) && game.Dungeon.IsFree(body, unit) && !game.Traps.IsKnownAt(unit, body))
            game.Movement.Go(unit, PathGoal.Exactly(cell), new Movement.Rules(unit.Room));
        // 서성인 자리에 절반쯤 머물다가, 나머지는 제자리로 돌아와 쉰다.
        unit.AsideUntil = (game.Time + unit.NextStroll) / 2.0;
    }

    /// <summary>이쪽저쪽을 번갈아 본다.</summary>
    private void Glance(Unit unit, double interval)
    {
        if (unit.Walk.IsMoving || game.Time < unit.NextStroll)
            return;
        unit.NextStroll = game.Time + interval;
        unit.Facing = unit.Facing.Turn(game.Dice.Chance(50.0) ? 2 : -2);
    }
}
