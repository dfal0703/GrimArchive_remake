using Grim.Core.Combat;
using Grim.Core.Economy;
using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Core.Commands;

/// <summary>플레이어의 명령을 따져 보고, 할 수 있으면 유닛과 시설에 맡긴다.</summary>
internal sealed class Orders(Game game)
{
    /// <summary>갈 길이 있는지 볼 때의 규칙. 지금 적이 길목을 메우고 있어도 길은 있는 것이다.</summary>
    private static readonly WalkRules Way = new(PastEnemies: true);

    /// <summary>문이 닫혀 있어서 못 가는 것인지 볼 때의 규칙.</summary>
    private static readonly WalkRules WayThroughDoors = new(OpenDoors: true, PastEnemies: true);

    internal Refusal? Do(Command command) => command switch
    {
        MoveCommand move => Move(move),
        AttackCommand attack => Attack(attack),
        StopCommand stop => Stop(stop),
        WorkCommand work => Work(work),
        AssistCommand assist => Site(assist.Site) is { Job: not null } site ? Assign(site, assist.Units) : Refusal.NotAvailable,
        CollectCommand collect => Collect(collect),
        DoorCommand door => MoveDoor(door),
        BreakCommand smash => Break(smash),
        PlanCommand plan => Plan(plan),
        JobCommand job => StartJob(job),
        CancelJobCommand cancel => Site(cancel.Site) is { } site ? game.Construction.Cancel(site, cancel.Scrap) : Refusal.NotAvailable,
        MoveStructureCommand move => MoveStructure(move),
        QueueUnitCommand queue => Queue(queue),
        DequeueUnitCommand dequeue => game.Dungeon.FindStructure(dequeue.Structure) is { } structure
            ? game.Industry.Dequeue(structure, dequeue.Index)
            : Refusal.NotAvailable,
        SetPostCommand post => SetPost(post),
        ClearPostCommand clear => ClearPost(clear),
        ApplyPostsCommand apply => ApplyPosts(apply),
        ActivateCoreCommand => game.Core.Activate(),
        ResearchCommand research => game.Dungeon.FindStructure(research.Structure) is { } structure
            && game.Data.Research.TryGetValue(research.Research, out var definition)
            ? game.Laboratory.Enqueue(structure, definition)
            : Refusal.NotAvailable,
        CancelResearchCommand cancel => game.Data.Research.TryGetValue(cancel.Research, out var definition)
            ? game.Laboratory.Cancel(definition)
            : Refusal.NotAvailable,
        ReorderResearchCommand reorder => game.Data.Research.TryGetValue(reorder.Research, out var definition)
            ? game.Laboratory.Reorder(definition, reorder.Index)
            : Refusal.NotAvailable,
        DisruptCommand disrupt => game.Invasions.Disrupt(disrupt.Way),
        DebugCommand debug => game.Debug.Do(debug.Action),
        DebugStockCommand stock => game.Debug.SetStock(new Cost(stock.Energy, stock.Shards)),
        _ => throw new ArgumentOutOfRangeException(nameof(command)),
    };

    /// <summary>명령을 따를 수 있는 던전의 유닛들.</summary>
    private List<Unit> Hands(IReadOnlyList<int> ids) => [.. ids.Distinct().Select(game.Units.Find).OfType<Unit>().Where(u => u.IsCommandable)];

    private IWorkSite? Site(SiteId id) => id.IsDoor ? game.Dungeon.Doors.ElementAtOrDefault(id.Id) : game.Dungeon.FindStructure(id.Id);

    // 움직임

    private Refusal? Move(MoveCommand command)
    {
        var units = Hands(command.Units);
        if (units.Count == 0)
            return Refusal.NotAvailable;
        var to = game.Dungeon.DoorAt(command.To) is { IsShut: false } door ? Beyond(door, command.To, units[0]) : command.To;
        if (game.Dungeon.RoomAt(to) is not { IsHall: false } room)
            return Refusal.NoWay;
        if (!game.Population.CanMove([.. units.Select(u => (u, room))]))
            return Refusal.RoomFull;

        // 큰 몸부터, 그다음은 가까운 유닛부터 누른 칸 둘레의 자리를 잡는다. 한 명이라도 갈 수 없으면 아무도 보내지 않는다.
        var taken = new List<CellRect>();
        var places = new List<(Unit Unit, Cell Cell)>();
        foreach (var unit in units.OrderByDescending(u => u.Definition.Size.Area).ThenBy(u => u.Body.GapTo(to)).ThenBy(u => u.Id))
        {
            var (cell, refusal) = FindPlace(unit, to, room, units, taken);
            if (refusal is not null)
                return refusal;
            places.Add((unit, cell));
            taken.Add(unit.BodyAt(cell));
        }
        foreach (var (unit, cell) in places)
            Give(unit, new MoveOrder(cell, room, PlaceFirst: unit.Room == room), room);
        return null;
    }

    /// <summary>뚫린 문턱을 눌렀으면 그 너머로 가라는 뜻으로 본다. 그쪽 방에서 누른 곳에 가장 가까운 칸이다.</summary>
    private Cell Beyond(Door door, Cell pressed, Unit from)
    {
        var room = from.Room == door.A || (from.Room != door.B && from.Body.GapTo(door.A.Area) < from.Body.GapTo(door.B.Area)) ? door.B : door.A;
        return door.Threshold(1).Cells().Where(c => game.Dungeon.RoomAt(c) == room).MinBy(c => pressed.ToRect().GapTo(c));
    }

    private (Cell Cell, Refusal? Refusal) FindPlace(Unit unit, Cell near, Room room, List<Unit> group, List<CellRect> taken)
    {
        bool IsOpen(CellRect body)
        {
            if (!room.Area.Contains(body) || game.Dungeon.IsBlocked(body) || taken.Any(t => t.Overlaps(body)))
                return false;
            foreach (var cell in body.Cells())
            {
                if (game.Dungeon.UnitAt(cell) is { } other && other != unit && !group.Contains(other) && !other.Walk.IsMoving)
                    return false;
            }
            return true;
        }

        var candidates = room.Area.Cells()
            .Select(unit.BodyAt)
            .Where(IsOpen)
            .OrderBy(b => System.Numerics.Vector2.DistanceSquared(b.Center, near.Center))
            .Take(6)
            .ToList();
        if (candidates.Count == 0)
            return (default, Refusal.NoSpace);
        foreach (var body in candidates)
        {
            if (CanGo(unit, PathGoal.Exactly(body.Corner), Way))
                return (body.Corner, null);
        }
        return (default, WhyNoWay([unit], PathGoal.Exactly(candidates[0].Corner)));
    }

    private bool CanGo(Unit unit, PathGoal goal, WalkRules rules) => game.Routes.Plan(unit, goal, rules) is not null;

    /// <summary>아무도 갈 수 없는 까닭. 문만 열리면 갈 수 있는지, 아예 길이 없는지.</summary>
    private Refusal WhyNoWay(IEnumerable<Unit> units, PathGoal goal) =>
        units.Any(u => CanGo(u, goal, WayThroughDoors)) ? Refusal.DoorShut : Refusal.NoWay;

    /// <summary>새 명령을 맡긴다. 시설 안에 있었으면 나오고, 들고 있던 것은 내려놓는다.</summary>
    /// <param name="station">옮겨 가 머물 방. 잠깐 다녀오는 일이면 없다</param>
    private void Give(Unit unit, Order? order, Room? station = null)
    {
        if (order is not WorkOrder { Structure: var place } || place != unit.Inside)
            game.Facilities.Leave(unit);
        if (!unit.Load.TrueForAll(i => IsFor(order, i)))
            game.Goods.PutDownLoad(unit);
        unit.Home = order is { IsErrand: true } ? WayBack(unit) : null;
        unit.Station = station ?? unit.Station;
        unit.Order = order;
        unit.Effort = 0.0;
        unit.Alert = 0.0;
        unit.AsideUntil = 0.0;
        unit.ListensUntil = 0.0;
        unit.Walk.YieldUntil = 0.0;
        unit.Think = 0.0;
        if (order is not AttackOrder)
            unit.Target = null;
        game.Movement.Stop(unit);
    }

    /// <summary>들고 있는 물건이 그 명령에서도 들고 있을 것인지.</summary>
    private static bool IsFor(Order? order, Item item) => order switch
    {
        CollectOrder => item.Kind != ItemKind.Pack,
        BuildOrder build => item.Packed is not null && item.Packed == build.Site,
        _ => false,
    };

    /// <summary>잠깐 다녀온 뒤 돌아올 자리. 다른 방으로 가던 길이었으면 그 방에 잡아 둔 자리다.</summary>
    private static Post? WayBack(Unit unit) =>
        unit.Order is MoveOrder move ? new Post(move.Cell, move.Facing ?? unit.Facing)
        : unit.Home ?? (unit.Room == unit.Station ? new Post(unit.Footing, unit.Facing) : null);

    /// <summary>적이 있는 방으로 옮겨 가 싸운다.</summary>
    private Refusal? Attack(AttackCommand command)
    {
        var units = Hands(command.Units);
        if (units.Count == 0 || game.Units.Find(command.Target) is not { } target || target.Side == Side.Dungeon || !game.Territory.CanSee(target))
            return Refusal.NotAvailable;
        var able = units.Where(u => CanGo(u, Stance.Against(u, target.Body), Way)).ToList();
        if (able.Count == 0)
            return WhyNoWay(units, PathGoal.Within(target.Body, 1));
        if (!game.Population.CanMove([.. able.Select(u => (u, target.Room))]))
            return Refusal.RoomFull;
        foreach (var unit in able)
        {
            Give(unit, new AttackOrder(target), target.Room);
            unit.Awareness.Note(target, target.At, game.Time, game.Senses.CanSee(unit, target));
        }
        return null;
    }

    /// <summary>하던 일을 그만두고 지금 있는 방에 머문다.</summary>
    private Refusal? Stop(StopCommand command)
    {
        var units = Hands(command.Units).ConvertAll(u => (Unit: u, Room: RoomUnder(u, u.Footing)));
        if (units.Count == 0)
            return Refusal.NotAvailable;
        if (!game.Population.CanMove(units))
            return Refusal.RoomFull;
        foreach (var (unit, room) in units)
        {
            Give(unit, null, room);
            unit.Home = new Post(unit.Footing, unit.Facing);
        }
        return null;
    }

    /// <summary>유닛이 그 칸에 섰을 때 있게 될 방. 문턱이면 지금 있는 방이다.</summary>
    private Room RoomUnder(Unit unit, Cell cell) => game.Dungeon.RoomAt(cell) ?? unit.Room;

    // 일

    private Refusal? Work(WorkCommand command)
    {
        if (game.Dungeon.FindStructure(command.Structure) is not { Workplace: { } workplace, Owner: Side.Dungeon, IsBuilt: true } structure)
            return Refusal.NotAvailable;
        if (structure.IsBeingMoved)
            return Refusal.BeingMoved;
        if (!game.Core.LetsFacilitiesRun)
            return Refusal.CoreBroken;
        int coming = game.Units.WorkersOf(structure).Count();
        var units = Hands(command.Units).Where(u => (u.Order as WorkOrder)?.Structure != structure).ToList();
        if (units.Count == 0)
            return Refusal.NotAvailable;
        if (coming >= workplace.Capacity)
            return Refusal.FacilityFull;
        if (structure.IsIdleStudio)
            return Refusal.NeedsResearch;
        return Send(units, structure.Area, workplace.Capacity - coming, () => new WorkOrder(structure), _ => structure.Room);
    }

    /// <summary>그곳까지 갈 수 있는 유닛을 가까운 쪽부터 보낸다. 아무도 갈 수 없으면 그 까닭을 돌려준다.</summary>
    /// <param name="station">옮겨 가 머물 방. 잠깐 다녀오는 일이면 없다</param>
    private Refusal? Send(IReadOnlyList<Unit> units, CellRect area, int most, Func<Order> order, Func<Unit, Room>? station = null)
    {
        var beside = PathGoal.Within(area, 1);
        var able = units.Where(u => CanGo(u, beside, Way)).OrderBy(u => u.Body.GapTo(area)).ThenBy(u => u.Id).Take(most).ToList();
        if (able.Count == 0)
            return WhyNoWay(units, beside);
        var moves = able.ConvertAll(u => (Unit: u, Room: station?.Invoke(u) ?? u.Station));
        if (!game.Population.CanMove(moves))
            return Refusal.RoomFull;
        foreach (var (unit, room) in moves)
            Give(unit, order(), room);
        return null;
    }

    private Refusal? Assign(IWorkSite site, IReadOnlyList<int> ids)
    {
        int busy = game.Units.BuildersOf(site).Count(u => !ids.Contains(u.Id));
        if (busy >= Construction.MostHands)
            return Refusal.FacilityFull;
        var units = Hands(ids);
        if (units.Count == 0)
        {
            if (busy > 0)
                return null;
            units = [.. game.Units.Where(u => u.IsSpare).OrderByDescending(u => u.Definition.Trait(TraitKind.SkilledBuilder) is not null)
                .ThenBy(u => u.Body.GapTo(site.Area)).ThenBy(u => u.Id)
                .Where(u => CanGo(u, PathGoal.Within(site.Area, 1), default) && CanCarry(u, site)).Take(1)];
        }
        return units.Count == 0 ? Refusal.NoWorker : Send(units, site.Area, Construction.MostHands - busy, () => new BuildOrder(site));
    }

    private Refusal? Plan(PlanCommand command)
    {
        if (!game.Data.Structures.TryGetValue(command.Structure, out var definition))
            return Refusal.NotAvailable;
        if (game.Construction.Check(definition, command.At, command.Facing) is { } refusal)
            return refusal;
        var structure = game.Construction.Plan(definition, command.At, command.Facing);
        // 지금 갈 유닛이 없어도 계획은 남긴다. 나중에 일꾼을 보내면 된다.
        Assign(structure, command.Workers);
        return null;
    }

    private Refusal? StartJob(JobCommand command)
    {
        if (Site(command.Site) is not { } site)
            return Refusal.NotAvailable;
        if (game.Construction.Assign(site, command.Kind) is { } refusal)
            return refusal;
        Assign(site, command.Workers);
        return null;
    }

    /// <summary>옮길 시설이면 새 자리까지 걸어갈 수 있는지. 몸이 커서 지나지 못하는 길도 있다.</summary>
    private bool CanCarry(Unit unit, IWorkSite site) =>
        site is not Structure { Move.Target: { } target } || CanGo(unit, PathGoal.Within(target.Area, 1), Way);

    private Refusal? MoveStructure(MoveStructureCommand command)
    {
        if (game.Dungeon.FindStructure(command.Structure) is not { } structure)
            return Refusal.NotAvailable;
        if (game.Hauling.Check(structure, command.At, command.Facing) is { } refusal)
            return refusal;
        var beside = PathGoal.Within(Construction.AreaOf(structure.Definition, command.At, command.Facing), 1);
        var units = Hands(command.Workers);
        if (units.Count > 0 && !units.Exists(u => CanGo(u, beside, Way)))
            return WhyNoWay(units, beside);
        game.Hauling.Move(structure, command.At, command.Facing);
        // 지금 갈 유닛이 없어도 옮기기로 한 것은 남는다. 이미 맡은 유닛이 있으면 그들이 이어서 한다.
        if (units.Count > 0 || !game.Units.BuildersOf(structure).Any())
            Assign(structure, command.Workers);
        return null;
    }

    private Refusal? Collect(CollectCommand command)
    {
        var units = Hands(command.Units);
        if (units.Count == 0 || game.Dungeon.Items.FirstOrDefault(i => i.Id == command.Item) is not { At: { } at } first
            || game.Dungeon.RoomAt(at) is not { } room)
            return Refusal.NotAvailable;
        if (first.Kind == ItemKind.Corpse && !game.Dungeon.Structures.Any(s => s is { Refinery: not null, Owner: Side.Dungeon, IsBuilt: true, IsBeingMoved: false }))
            return Refusal.NoRefinery;
        if (!game.Goods.CanCollect(first))
            return first.Kind == ItemKind.Corpse ? Refusal.FacilityFull : Refusal.NotAvailable;

        var items = game.Dungeon.Items
            .Where(i => i == first || (i.At is { } cell && game.Dungeon.RoomAt(cell) == room && i.Kind is ItemKind.Corpse or ItemKind.Salvage && i.ClaimedBy is null))
            .OrderBy(i => i == first ? -1 : at.ToRect().GapTo(i.At!.Value)).ThenBy(i => i.Id)
            .ToList();
        Refusal? last = null;
        int sent = 0;
        foreach (var unit in units.OrderBy(u => u.Body.GapTo(at)).ThenBy(u => u.Id))
        {
            if (sent >= items.Count)
                break;
            last = Send([unit], items[sent].At!.Value.ToRect(), 1, () => new CollectOrder(items[sent], room));
            if (last is null)
                sent++;
        }
        return sent > 0 ? null : last;
    }

    private Refusal? MoveDoor(DoorCommand command)
    {
        if (game.Dungeon.Doors.ElementAtOrDefault(command.Door) is not { IsStanding: true, Job: null } door || door.IsOpen == command.Open)
            return Refusal.NotAvailable;
        if (door.Owner != Side.Dungeon)
            return Refusal.NotOurDoor;
        if (!game.Core.LetsFacilitiesRun)
            return Refusal.CoreBroken;
        if (!command.Open && game.Territory.HasBodiesNear(door))
            return Refusal.UnitsNearDoor;
        door.IsOpen = command.Open;
        game.Dungeon.NoteChange();
        game.Emit(new DoorMoved(door));
        return null;
    }

    private Refusal? Break(BreakCommand command)
    {
        var units = Hands(command.Units);
        if (units.Count == 0 || game.Dungeon.Doors.ElementAtOrDefault(command.Door) is not { IsStanding: true, Owner: not Side.Dungeon } door)
            return Refusal.NotAvailable;
        // 문을 두드릴 쪽의 방에 머문다. 부수고 나면 그 앞을 지킨다.
        return Send(units, door.Area, units.Count, () => new BreakOrder(door),
            u => RoomUnder(u, game.Routes.Plan(u, PathGoal.Within(door.Area, 1), Way) is [.., var last] ? last : u.Footing));
    }

    private Refusal? Queue(QueueUnitCommand command) =>
        game.Dungeon.FindStructure(command.Structure) is { } structure && game.Data.Units.TryGetValue(command.Unit, out var unit)
            ? game.Industry.Enqueue(structure, unit, command.Count)
            : Refusal.NotAvailable;

    // 배치

    private Refusal? SetPost(SetPostCommand command)
    {
        if (game.Units.Find(command.Unit) is not { IsCommandable: true } unit)
            return Refusal.NotAvailable;
        if (!game.Core.LetsFacilitiesRun)
            return Refusal.CoreBroken;
        var body = unit.BodyAt(command.Cell);
        if (game.Dungeon.RoomAt(command.Cell) is not { IsCleared: true } room || !room.Area.Contains(body))
            return Refusal.NotOurRoom;
        if (game.Dungeon.IsBlocked(body) || body.Cells().Any(c => game.Dungeon.StructureAt(c) is not null || game.Dungeon.IsReserved(c))
            || game.Units.Any(u => u != unit && u.Post is { } post && u.BodyAt(post.Cell).Overlaps(body)))
            return Refusal.NoSpace;
        unit.Post = new Post(command.Cell, command.Facing);
        return null;
    }

    private Refusal? ClearPost(ClearPostCommand command)
    {
        if (game.Units.Find(command.Unit) is not { Post: not null } unit)
            return Refusal.NotAvailable;
        unit.Post = null;
        return null;
    }

    private Refusal? ApplyPosts(ApplyPostsCommand command)
    {
        var units = Hands(command.Units).Where(u => u.Post is not null).ToList();
        if (units.Count == 0)
            return Refusal.NotAvailable;
        if (!game.Core.LetsFacilitiesRun)
            return Refusal.CoreBroken;
        if (!game.Population.CanMove([.. units.Select(u => (u, game.Dungeon.RoomAt(u.Post!.Value.Cell)!))]))
            return Refusal.RoomFull;
        foreach (var unit in units)
        {
            var place = PathGoal.Exactly(unit.Post!.Value.Cell);
            if (!CanGo(unit, place, Way))
                return WhyNoWay([unit], place);
        }
        foreach (var unit in units)
        {
            var post = unit.Post!.Value;
            var room = game.Dungeon.RoomAt(post.Cell)!;
            Give(unit, new MoveOrder(post.Cell, room, post.Facing, PlaceFirst: true), room);
        }
        return null;
    }
}
