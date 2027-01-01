using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Core.Economy;

/// <summary>짓고, 고치고, 강화하고, 허무는 현장 작업. 옮기려고 분해하고 다시 세우는 일도 여기서 나아간다.</summary>
public sealed class Construction
{
    /// <summary>한 현장에서 함께 일할 수 있는 수.</summary>
    public const int MostHands = 4;

    private readonly Game _game;

    internal Construction(Game game) => _game = game;

    private Tuning.BuildingTuning Tuning => _game.Tuning.Building;

    /// <summary>그 방향으로 놓았을 때 차지하는 칸.</summary>
    public static CellRect AreaOf(StructureDefinition definition, Cell at, Facing facing) =>
        new(at, facing is Facing.East or Facing.West ? definition.Size.Turn() : definition.Size);

    /// <summary>계획까지 세어 지금 있는 수.</summary>
    public int CountOf(StructureDefinition definition) =>
        _game.Dungeon.Structures.Count(s => s.Definition == definition && s.Owner == Side.Dungeon);

    /// <summary>함께 둘 수 있는 가장 많은 수. 한도가 없는 시설이면 null이다.</summary>
    public int? LimitOf(StructureDefinition definition) =>
        definition.Limit <= 0 ? null : definition.Limit + _game.Laboratory.ExtraLimit(definition);

    /// <summary>거기에 지을 수 없는 까닭. 지을 수 있으면 null이다.</summary>
    public Refusal? Check(StructureDefinition definition, Cell at, Facing facing)
    {
        if (!_game.Industry.IsUnlocked(definition))
            return Refusal.NotAvailable;
        if (definition.NeedsCore && !_game.Core.WasActivated)
            return Refusal.NeedsCore;
        if (CheckPlace(definition, at, facing) is { } refusal)
            return refusal;
        if (LimitOf(definition) is { } limit && CountOf(definition) >= limit)
            return Refusal.LimitReached;
        return _game.Treasury.Check(new Cost(definition.Cost));
    }

    /// <summary>그 자리에 설 수 없는 까닭. 설 수 있으면 null이다.</summary>
    /// <param name="moving">거기로 옮기려는 시설. 지금 있는 자리는 비는 것으로 친다</param>
    internal Refusal? CheckPlace(StructureDefinition definition, Cell at, Facing facing, Structure? moving = null)
    {
        var area = AreaOf(definition, at, facing);
        if (_game.Dungeon.RoomAt(at) is not { } room || !room.Area.Contains(area) || !room.IsCleared)
            return Refusal.NotOurRoom;
        if (definition.CoreRoomOnly && !room.IsCoreRoom)
            return Refusal.CoreRoomOnly;
        foreach (var cell in area.Cells())
        {
            if ((_game.Dungeon.StructureAt(cell) ?? moving) != moving || _game.Dungeon.IsReserved(cell, moving)
                || _game.Dungeon.ItemsAt(cell).Any(i => moving is null || i.Packed != moving))
                return Refusal.NoSpace;
        }
        if (!definition.IsWalkable)
        {
            if (room.Gates.Any(g => g.Overlaps(area)))
                return Refusal.BlocksDoor;
            if (!_game.Passage.KeepsOpen(room, area, needsAccess: definition.Kind != StructureKind.Wall, moving))
                return Refusal.BlocksWay;
        }
        return null;
    }

    internal Structure Plan(StructureDefinition definition, Cell at, Facing facing)
    {
        var area = AreaOf(definition, at, facing);
        var structure = _game.Facilities.Create(definition, area, facing, _game.Dungeon.RoomAt(at)!, Side.Dungeon);
        structure.IsBuilt = false;
        structure.Health = 0.0;
        var cost = new Cost(definition.Cost);
        structure.Job = new Job(JobKind.Build, definition.BuildSeconds, cost);
        _game.Treasury.Hold(cost);
        return structure;
    }

    /// <summary>고치거나 강화하거나 허물기로 한다. 작업자가 도착해야 시작한다.</summary>
    internal Refusal? Assign(IWorkSite site, JobKind kind)
    {
        if (site.Job is not null)
            return Refusal.AlreadyWorking;
        var (refusal, job) = JobFor(site, kind);
        if (job is null)
            return refusal;
        if (_game.Treasury.Check(job.Cost) is { } shortage)
            return shortage;
        _game.Treasury.Hold(job.Cost);
        site.Job = job;
        return null;
    }

    /// <summary>작업에 드는 값. 화면에서 누르기 전에 보여 준다.</summary>
    public Cost CostOf(IWorkSite site, JobKind kind) => JobFor(site, kind).Job?.Cost ?? Cost.Free;

    /// <summary>지금 그 작업을 걸 수 있는지.</summary>
    public Refusal? Check(IWorkSite site, JobKind kind) => site.Job is not null ? Refusal.AlreadyWorking : JobFor(site, kind).Refusal;

    /// <summary>그곳에 걸 작업. 걸 수 없으면 그 까닭이다.</summary>
    private (Refusal? Refusal, Job? Job) JobFor(IWorkSite site, JobKind kind) => site switch
    {
        Structure structure => JobFor(structure, kind),
        Door door => JobFor(door, kind),
        _ => (Refusal.NotAvailable, null),
    };

    private (Refusal? Refusal, Job? Job) JobFor(Structure structure, JobKind kind)
    {
        if (structure is not { Owner: Side.Dungeon, IsBuilt: true, Move: null })
            return (Refusal.NotAvailable, null);
        if (structure.Definition.Kind == StructureKind.Core)
            return kind == JobKind.Restore ? _game.Core.RestoreJob() : (Refusal.NotAvailable, null);
        if (structure.Definition.Kind is StructureKind.Stairs or StructureKind.Relic)
            return (Refusal.NotAvailable, null);
        double damage = 1.0 - structure.Health / structure.MaxHealth;
        switch (kind)
        {
            case JobKind.Repair:
                return damage < 0.005
                    ? (Refusal.NotDamaged, null)
                    : (null, new Job(kind, Tuning.RepairSeconds * damage, new Cost(Math.Ceiling(Tuning.RepairCost * damage))));
            case JobKind.Upgrade:
                return structure.IsUpgraded || !_game.Laboratory.CanUpgrade(structure.Definition)
                    ? (Refusal.NotAvailable, null)
                    : (null, new Job(kind, Tuning.UpgradeSeconds, new Cost(Tuning.UpgradeCost, Tuning.UpgradeShards)));
            case JobKind.Dismantle:
                return (null, new Job(kind, Tuning.DismantleSeconds, Cost.Free));
            default:
                return (Refusal.NotAvailable, null);
        }
    }

    private (Refusal? Refusal, Job? Job) JobFor(Door door, JobKind kind)
    {
        // 부서진 문은 누가 세웠던 것이든, 확보한 방에 붙은 자리면 새로 세울 수 있다.
        bool isOurs = door is { IsStanding: true, Owner: Side.Dungeon };
        switch (kind)
        {
            case JobKind.RebuildDoor when !door.IsStanding && (door.A.IsCleared || door.B.IsCleared):
                return (null, new Job(kind, Tuning.DoorSeconds, new Cost(Tuning.DoorCost)));
            case JobKind.Repair when isOurs && door.Health < door.MaxHealth - 0.5:
                double damage = 1.0 - door.Health / door.MaxHealth;
                return (null, new Job(kind, Tuning.DoorSeconds * damage, new Cost(Math.Ceiling(Tuning.DoorCost * damage))));
            case JobKind.WidenDoor when isOurs && !door.IsWidened && WidenedArea(door) is not null:
                return (null, new Job(kind, Tuning.WidenSeconds, new Cost(Tuning.WidenCost)));
            default:
                return (Refusal.NotAvailable, null);
        }
    }

    /// <summary>양쪽으로 절반씩 넓힌 문의 자리. 옆이 방 밖이면 넓힐 수 없어 null이다.</summary>
    private CellRect? WidenedArea(Door door)
    {
        int width = Math.Max(door.Area.Width, door.Area.Height);
        if (width >= 4)
            return null;
        int side = width / 2;
        var area = door.IsVertical
            ? new CellRect(door.Area.X - side, door.Area.Y, door.Area.Width + side * 2, door.Area.Height)
            : new CellRect(door.Area.X, door.Area.Y - side, door.Area.Width, door.Area.Height + side * 2);
        bool Faces(Room room) => door.IsVertical
            ? area.X >= room.Area.X && area.Right <= room.Area.Right
            : area.Y >= room.Area.Y && area.Bottom <= room.Area.Bottom;
        return Faces(door.A) && Faces(door.B) && area.Cells().All(c => _game.Dungeon.DoorAt(c) is not { } other || other == door)
            ? area
            : null;
    }

    /// <summary>걸어 둔 작업을 그만둔다. 시작하기 전이면 잡아 둔 자원이 풀리고, 시작한 뒤면 낸 자원을 돌려받는다.</summary>
    /// <param name="scrap">짓던 시설을 옮기는 중이면, 옮기기만이 아니라 건설까지 그만둔다</param>
    internal Refusal? Cancel(IWorkSite site, bool scrap = false)
    {
        if (site is Structure { Move: { } move } moving)
        {
            if (!scrap)
                return _game.Hauling.Cancel(moving);
            if (move.Building is null)
                return Refusal.NotAvailable;
            _game.Hauling.Discard(moving);
        }
        if (site.Job is not { } job)
            return Refusal.NotAvailable;
        if (job.Started)
            _game.Treasury.Refund(job.Cost);
        else
            _game.Treasury.Free(job.Cost);
        site.Job = null;
        if (job is { Kind: JobKind.Restore, Started: true })
            _game.Core.AbandonRestore();
        if (site is Structure { IsBuilt: false } structure)
            _game.Dungeon.Remove(structure);
        ReleaseCrew(site);
        _game.Dungeon.NoteChange();
        return null;
    }

    internal void Step(double dt)
    {
        foreach (var structure in _game.Dungeon.Structures.Where(s => s.Job is not null).ToList())
            Step(structure, dt);
        foreach (var door in _game.Dungeon.Doors)
        {
            if (door.Job is not null)
                Step(door, dt);
        }
    }

    private void Step(IWorkSite site, double dt)
    {
        var job = site.Job!;
        var crew = _game.Units.Where(u => IsWorkingAt(u, site)).ToList();
        if (crew.Count == 0)
            return;
        if (!job.Started && !TryStart(site, job, crew))
            return;
        double speed = Workplace.TeamSpeed(crew.Select(WorkSpeed)) * (1.0 + _game.Laboratory.Bonus(OperationKind.BuildSpeed));
        job.Done += dt * speed;
        foreach (var worker in crew)
            worker.Face(site.Area.Center);
        if (job.Done >= job.Work)
            Finish(site, job);
    }

    /// <summary>현장이 준비되었으면 값을 내고 실제로 시작한다.</summary>
    private bool TryStart(IWorkSite site, Job job, List<Unit> crew)
    {
        if (site is Structure { Move: not null } moving && !_game.Hauling.IsReady(moving, crew))
            return false;
        if (site is Structure { IsPlan: true, Definition.IsWalkable: false } plan && !(ClearGround(plan) && ClearInside(plan)))
            return false;
        _game.Treasury.PayHeld(job.Cost);
        job.Started = true;
        // 방어 건물이 멈추면 쏘려던 것도 그만둔다.
        if (site is Structure { Turret: { } body })
            _game.Fighting.Cancel(body);
        switch (site)
        {
            case Structure structure when job.Kind == JobKind.Build:
                structure.Health = structure.MaxHealth * Tuning.UnfinishedHealth;
                break;
            case Structure structure when job.Kind == JobKind.Reinstall:
                _game.Hauling.Raise(structure);
                break;
            case Structure when job.Kind == JobKind.Restore:
                _game.Core.BeginRestore();
                break;
            case Door { IsStanding: true } door when job.Kind != JobKind.RebuildDoor:
                door.IsOpen = true;
                break;
        }
        _game.Dungeon.NoteChange();
        return true;
    }

    private void Finish(IWorkSite site, Job job)
    {
        site.Job = null;
        switch (site)
        {
            case Structure structure:
                Finish(structure, job);
                break;
            case Door door when job.Kind == JobKind.WidenDoor:
                _game.Dungeon.Widen(door, WidenedArea(door)!.Value, Tuning.WidenHealth);
                _game.Emit(new DoorBuilt(door));
                break;
            case Door door:
                // 새로 세운 문도 고친 문처럼 열린 채 남는다. 우리 유닛의 길을 막지 않게, 닫는 때는 플레이어가 정한다.
                door.Owner = Side.Dungeon;
                door.Health = door.MaxHealth;
                door.IsOpen = true;
                _game.Emit(new DoorBuilt(door));
                break;
        }
        _game.Dungeon.NoteChange();
        // 옮기는 시설은 다음 단계가 이어지므로, 맡은 이들이 그대로 남는다.
        if (site.Job is null)
            ReleaseCrew(site);
    }

    private void Finish(Structure structure, Job job)
    {
        switch (job.Kind)
        {
            case JobKind.Build:
                structure.IsBuilt = true;
                structure.Health = structure.MaxHealth;
                _game.Facilities.RaiseTurret(structure);
                _game.Emit(new StructureBuilt(structure));
                break;
            case JobKind.Repair:
                structure.Health = structure.MaxHealth;
                _game.Emit(new StructureBuilt(structure));
                break;
            case JobKind.Upgrade:
                double ratio = structure.Health / structure.MaxHealth;
                structure.IsUpgraded = true;
                if (structure.Turret is { } body)
                    _game.Units.Refresh(body);
                else
                    structure.MaxHealth *= Tuning.UpgradeHealth;
                structure.Health = structure.MaxHealth * ratio;
                _game.Emit(new StructureBuilt(structure));
                break;
            case JobKind.Restore:
                _game.Core.FinishRestore();
                break;
            case JobKind.TakeApart:
                _game.Hauling.Pack(structure);
                break;
            case JobKind.Reinstall:
                _game.Hauling.Settle(structure);
                break;
            case JobKind.Dismantle:
                _game.Treasury.Refund(new Cost(Math.Floor(structure.Definition.Cost * Tuning.DismantleRefund)));
                _game.Facilities.Dismantle(structure);
                break;
        }
    }

    /// <summary>지을 자리에 선 유닛들을 비키게 한다. 다 비었으면 참이다.</summary>
    private bool ClearGround(Structure plan)
    {
        bool clear = true;
        foreach (var unit in _game.Dungeon.UnitsIn(plan.Area.Cells()))
        {
            clear = false;
            if (unit.Side == Side.Dungeon && !unit.Walk.IsMoving && unit.Cast is null && AsideFrom(unit, plan) is { } aside)
                StepAside(unit, aside, plan);
        }
        return clear;
    }

    /// <summary>다 지으면 안쪽에 갇힐 유닛들을 먼저 나오게 한다. 하던 일이 있으면 마칠 때까지 기다린다. 다 나왔으면 참이다.</summary>
    private bool ClearInside(Structure plan)
    {
        bool clear = true;
        foreach (var unit in _game.Units)
        {
            // 지금도 나올 길이 없으면 이 시설과 상관없이 전부터 갇혀 있던 것이다.
            if (unit is not { Side: Side.Dungeon, IsPresent: true, Definition.Structure: false }
                || !plan.Room.Area.Contains(unit.Body) || _game.Passage.HasWayOut(unit.Body, plan.Room)
                || AsideFrom(unit, plan) is not { } aside)
                continue;
            clear = false;
            if (!unit.Walk.IsMoving && unit.Cast is null && unit.Target is null
                && (unit.Order is null || (unit.Order as BuildOrder)?.Site == plan || (unit.Order as WorkOrder)?.Structure == plan))
                StepAside(unit, aside, plan);
        }
        return clear;
    }

    /// <summary>다 지은 뒤에도 방을 드나들 수 있는, 지금 걸어서 닿는 가장 가까운 빈자리.</summary>
    private Cell? AsideFrom(Unit unit, Structure plan) => _game.Routes.NearestOpen(unit, unit.At, plan.Room, hasWayOut: true);

    private void StepAside(Unit unit, Cell aside, Structure plan)
    {
        _game.Movement.Go(unit, PathGoal.Exactly(aside));
        // 지키던 자리가 지을 자리거나 그 안쪽이면, 비켜선 곳을 새로 지킨다. 그러지 않으면 되돌아와 다시 막는다.
        if (unit.Home is { } home && _game.Dungeon.RoomAt(home.Cell) == plan.Room && !_game.Passage.HasWayOut(unit.BodyAt(home.Cell), plan.Room))
            unit.Home = home with { Cell = aside };
    }

    private static double WorkSpeed(Unit unit) => 1.0 + (unit.Definition.Trait(TraitKind.SkilledBuilder)?.Value ?? 0.0);

    public static bool IsWorkingAt(Unit unit, IWorkSite site) =>
        unit.Order is BuildOrder order && order.Site == site && unit.CanAct && !unit.Walk.IsStepping && unit.Target is null
        && unit.Body.GapTo(site.Area) == 1;

    /// <summary>일을 마친 작업자들은 이어서 할 가까운 일을 찾고, 없으면 돌아간다.</summary>
    internal void ReleaseCrew(IWorkSite site)
    {
        foreach (var unit in _game.Units.BuildersOf(site))
        {
            if (NextSite(unit) is { } next)
                unit.Order = new BuildOrder(next);
            else
                _game.Population.Dismiss(unit);
        }
    }

    /// <summary>일손이 없는 가까운 현장. 옮기던 시설은 맡은 이가 모두 떠났더라도 아무나 저절로 맡지 않는다.</summary>
    private IWorkSite? NextSite(Unit unit) => _game.Dungeon.Structures.Where(s => s.Move is null).Cast<IWorkSite>().Concat(_game.Dungeon.Doors)
        .Where(s => s.Job is not null && _game.Units.BuildersOf(s).All(u => u == unit))
        .OrderBy(s => s.Area.GapTo(unit.Body))
        .FirstOrDefault(s => _game.Routes.Plan(unit, PathGoal.Within(s.Area, 1)) is not null);
}
