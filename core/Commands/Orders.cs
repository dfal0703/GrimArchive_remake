using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Core.Commands;

/// <summary>플레이어의 명령을 따져 보고, 할 수 있으면 유닛과 시설에 맡긴다.</summary>
internal sealed class Orders(Game game)
{
    /// <summary>한 곳에서 함께 일할 수 있는 수.</summary>
    private const int MostHands = 4;

    /// <summary>갈 길이 있는지 볼 때의 규칙. 지금 적이 길목을 메우고 있어도 길은 있는 것이다.</summary>
    private static readonly Movement.Rules Way = new(PastEnemies: true);

    /// <summary>문이 닫혀 있어서 못 가는 것인지 볼 때의 규칙.</summary>
    private static readonly Movement.Rules WayThroughDoors = new(OpenDoors: true, PastEnemies: true);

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
        CancelJobCommand cancel => Site(cancel.Site) is { } site ? game.Construction.Cancel(site) : Refusal.NotAvailable,
        QueueUnitCommand queue => Queue(queue),
        DequeueUnitCommand dequeue => game.FindStructure(dequeue.Structure) is { } structure
            ? game.Industry.Dequeue(structure, dequeue.Index)
            : Refusal.NotAvailable,
        SetPostCommand post => SetPost(post),
        ClearPostCommand clear => ClearPost(clear),
        ApplyPostsCommand apply => ApplyPosts(apply),
        ActivateCoreCommand => game.Core.Activate(),
        ResearchCommand research => game.FindStructure(research.Structure) is { } structure
            && game.Data.Research.TryGetValue(research.Research, out var definition)
            ? game.Laboratory.Enqueue(structure, definition)
            : Refusal.NotAvailable,
        CancelResearchCommand cancel => game.Data.Research.TryGetValue(cancel.Research, out var definition)
            ? game.Laboratory.Cancel(definition)
            : Refusal.NotAvailable,
        DisruptCommand disrupt => game.Invasions.Disrupt(disrupt.Way),
        DebugCommand debug => game.Debug.Do(debug.Action),
        DebugStockCommand stock => game.Debug.SetStock(new Cost(stock.Energy, stock.Shards)),
        _ => throw new ArgumentOutOfRangeException(nameof(command)),
    };

    /// <summary>명령을 따를 수 있는 던전의 유닛들.</summary>
    private List<Unit> Hands(IReadOnlyList<int> ids) => [.. ids.Distinct().Select(game.FindUnit).OfType<Unit>().Where(u => u.IsCommandable)];

    private IWorkSite? Site(SiteId id) => id.IsDoor ? game.Dungeon.Doors.ElementAtOrDefault(id.Id) : game.FindStructure(id.Id);

    // 움직임

    private Refusal? Move(MoveCommand command)
    {
        var units = Hands(command.Units);
        if (units.Count == 0)
            return Refusal.NotAvailable;
        var to = game.Dungeon.DoorAt(command.To) is { IsShut: false } door ? Beyond(door, command.To, units[0]) : command.To;
        if (game.Dungeon.RoomAt(to) is not { IsHall: false } room)
            return Refusal.NoWay;
        if (!game.Population.CanAdmit(room, units.Sum(u => u.Definition.Population), units))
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
            taken.Add(new CellRect(cell, unit.Definition.Size));
        }
        foreach (var (unit, cell) in places)
            Give(unit, new MoveOrder(cell, room, PlaceFirst: unit.Room == room));
        return null;
    }

    /// <summary>뚫린 문턱을 눌렀으면 그 너머로 가라는 뜻으로 본다. 그쪽 방에서 누른 곳에 가장 가까운 칸이다.</summary>
    private Cell Beyond(Door door, Cell pressed, Unit from)
    {
        var room = from.Room == door.A || (from.Room != door.B && from.Body.GapTo(door.A.Area) < from.Body.GapTo(door.B.Area)) ? door.B : door.A;
        return door.Threshold(1).Cells().Where(c => game.Dungeon.RoomAt(c) == room).MinBy(c => new CellRect(c.X, c.Y, 1, 1).GapTo(pressed));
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
            .Select(c => new CellRect(c, unit.Definition.Size))
            .Where(IsOpen)
            .OrderBy(b => System.Numerics.Vector2.DistanceSquared(b.Center, near.Center))
            .Take(6)
            .ToList();
        if (candidates.Count == 0)
            return (default, Refusal.NoSpace);
        foreach (var body in candidates)
        {
            if (game.Movement.Plan(unit, PathGoal.Exactly(body.Corner), Way) is not null)
                return (body.Corner, null);
        }
        bool doorShut = game.Movement.Plan(unit, PathGoal.Exactly(candidates[0].Corner), WayThroughDoors) is not null;
        return (default, doorShut ? Refusal.DoorShut : Refusal.NoWay);
    }

    /// <summary>새 명령을 맡긴다. 시설 안에 있었으면 나오고, 들고 있던 것은 내려놓는다.</summary>
    private void Give(Unit unit, Order? order)
    {
        if (order is not WorkOrder { Structure: var place } || place != unit.Inside)
            game.ComeOut(unit);
        if (order is not CollectOrder && unit.Load.Count > 0)
            game.PutDownLoad(unit);
        unit.Order = order;
        unit.Home = null;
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

    private Refusal? Attack(AttackCommand command)
    {
        var units = Hands(command.Units);
        if (units.Count == 0 || game.FindUnit(command.Target) is not { } target || target.Side == Side.Dungeon || !game.Territory.CanSee(target))
            return Refusal.NotAvailable;
        var able = units.Where(u => CanGo(u, Combat.Tactics.StanceAgainst(u, target.Body), Way)).ToList();
        if (able.Count == 0)
            return units.Any(u => CanGo(u, PathGoal.Within(target.Body, 1), WayThroughDoors)) ? Refusal.DoorShut : Refusal.NoWay;
        foreach (var unit in able)
        {
            Give(unit, new AttackOrder(target));
            unit.Awareness.Note(target, target.At, game.Time, game.Senses.CanSee(unit, target));
        }
        return null;
    }

    private bool CanGo(Unit unit, PathGoal goal, Movement.Rules rules) => game.Movement.Plan(unit, goal, rules) is not null;

    private Refusal? Stop(StopCommand command)
    {
        var units = Hands(command.Units);
        foreach (var unit in units)
        {
            Give(unit, null);
            unit.Home = new Post(unit.Walk.IsStepping ? unit.Walk.Next : unit.At, unit.Facing);
        }
        return units.Count == 0 ? Refusal.NotAvailable : null;
    }

    // 일

    private Refusal? Work(WorkCommand command)
    {
        if (game.FindStructure(command.Structure) is not { Workplace: { } workplace, Owner: Side.Dungeon, IsBuilt: true } structure)
            return Refusal.NotAvailable;
        if (!game.Core.LetsFacilitiesRun)
            return Refusal.CoreBroken;
        int coming = game.Units.Count(u => u.Order is WorkOrder order && order.Structure == structure);
        var units = Hands(command.Units).Where(u => (u.Order as WorkOrder)?.Structure != structure).ToList();
        if (units.Count == 0)
            return Refusal.NotAvailable;
        if (coming >= workplace.Capacity)
            return Refusal.FacilityFull;
        if (structure.Definition.Kind == StructureKind.Research && structure.Queue.Count == 0)
            return Refusal.NeedsResearch;
        return Send(units, structure.Area, workplace.Capacity - coming, () => new WorkOrder(structure));
    }

    /// <summary>그곳까지 갈 수 있는 유닛을 가까운 쪽부터 보낸다. 아무도 갈 수 없으면 그 까닭을 돌려준다.</summary>
    private Refusal? Send(IReadOnlyList<Unit> units, CellRect area, int most, Func<Order> order)
    {
        var beside = PathGoal.Within(area, 1);
        var able = units.Where(u => CanGo(u, beside, Way)).OrderBy(u => u.Body.GapTo(area)).ThenBy(u => u.Id).Take(most).ToList();
        if (able.Count == 0)
            return units.Any(u => CanGo(u, beside, WayThroughDoors)) ? Refusal.DoorShut : Refusal.NoWay;
        foreach (var unit in able)
            Give(unit, order());
        return null;
    }

    private Refusal? Assign(IWorkSite site, IReadOnlyList<int> ids)
    {
        int busy = game.Units.Count(u => u.Order is BuildOrder order && order.Site == site && !ids.Contains(u.Id));
        if (busy >= MostHands)
            return Refusal.FacilityFull;
        var units = Hands(ids);
        if (units.Count == 0)
        {
            if (busy > 0)
                return null;
            units = [.. Resting().OrderByDescending(u => u.Definition.Trait(TraitKind.SkilledBuilder) is not null)
                .ThenBy(u => u.Body.GapTo(site.Area)).ThenBy(u => u.Id).Where(u => CanGo(u, PathGoal.Within(site.Area, 1), default)).Take(1)];
        }
        return units.Count == 0 ? Refusal.NoWorker : Send(units, site.Area, MostHands - busy, () => new BuildOrder(site));
    }

    /// <summary>맡은 일이 없어 불러 쓸 수 있는 유닛들.</summary>
    private IEnumerable<Unit> Resting() => game.Units.Where(u => u is { IsCommandable: true, Order: null, Target: null, Inside: null });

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

    private Refusal? Collect(CollectCommand command)
    {
        var units = Hands(command.Units);
        if (units.Count == 0 || game.Dungeon.Items.FirstOrDefault(i => i.Id == command.Item) is not { At: { } at } first
            || game.Dungeon.RoomAt(at) is not { } room)
            return Refusal.NotAvailable;
        if (first.Kind == ItemKind.Corpse && !game.Dungeon.Structures.Any(s => s is { Refinery: not null, Owner: Side.Dungeon, IsBuilt: true }))
            return Refusal.NoRefinery;
        if (!game.CanCollect(first))
            return first.Kind == ItemKind.Corpse ? Refusal.FacilityFull : Refusal.NotAvailable;

        var items = game.Dungeon.Items
            .Where(i => i == first || (i.At is { } cell && game.Dungeon.RoomAt(cell) == room && i.Kind is ItemKind.Corpse or ItemKind.Salvage && i.ClaimedBy is null))
            .OrderBy(i => i == first ? -1 : new CellRect(at.X, at.Y, 1, 1).GapTo(i.At!.Value)).ThenBy(i => i.Id)
            .ToList();
        Refusal? last = null;
        int sent = 0;
        foreach (var unit in units.OrderBy(u => u.Body.GapTo(at)).ThenBy(u => u.Id))
        {
            if (sent >= items.Count)
                break;
            var cell = items[sent].At!.Value;
            last = Send([unit], new CellRect(cell.X, cell.Y, 1, 1), 1, () => new CollectOrder(items[sent], room));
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
        return Send(units, door.Area, units.Count, () => new BreakOrder(door));
    }

    private Refusal? Queue(QueueUnitCommand command) =>
        game.FindStructure(command.Structure) is { } structure && game.Data.Units.TryGetValue(command.Unit, out var unit)
            ? game.Industry.Enqueue(structure, unit, command.Count)
            : Refusal.NotAvailable;

    // 배치

    private Refusal? SetPost(SetPostCommand command)
    {
        if (game.FindUnit(command.Unit) is not { IsCommandable: true } unit)
            return Refusal.NotAvailable;
        if (!game.Core.LetsFacilitiesRun)
            return Refusal.CoreBroken;
        var body = new CellRect(command.Cell, unit.Definition.Size);
        if (game.Dungeon.RoomAt(command.Cell) is not { IsCleared: true } room || !room.Area.Contains(body))
            return Refusal.NotOurRoom;
        if (game.Dungeon.IsBlocked(body) || body.Cells().Any(c => game.Dungeon.StructureAt(c) is not null)
            || game.Units.Any(u => u != unit && u.Post is { } post && new CellRect(post.Cell, u.Definition.Size).Overlaps(body)))
            return Refusal.NoSpace;
        unit.Post = new Post(command.Cell, command.Facing);
        return null;
    }

    private Refusal? ClearPost(ClearPostCommand command)
    {
        if (game.FindUnit(command.Unit) is not { Post: not null } unit)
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
        foreach (var group in units.GroupBy(u => game.Dungeon.RoomAt(u.Post!.Value.Cell)!))
        {
            if (!game.Population.CanAdmit(group.Key, group.Sum(u => u.Definition.Population), units))
                return Refusal.RoomFull;
        }
        foreach (var unit in units)
        {
            if (game.Movement.Plan(unit, PathGoal.Exactly(unit.Post!.Value.Cell), Way) is null)
            {
                return game.Movement.Plan(unit, PathGoal.Exactly(unit.Post.Value.Cell), WayThroughDoors) is null
                    ? Refusal.NoWay
                    : Refusal.DoorShut;
            }
        }
        foreach (var unit in units)
        {
            var post = unit.Post!.Value;
            Give(unit, new MoveOrder(post.Cell, game.Dungeon.RoomAt(post.Cell)!, post.Facing, PlaceFirst: true));
        }
        return null;
    }
}
