using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Core.Economy;

/// <summary>
/// 시설을 분해해 같은 층의 다른 자리로 나른 뒤 다시 세우는 일. 얼마나 분해하고 세웠는지는 <see cref="Construction"/>이 다른 현장 작업과 함께 센다.
/// </summary>
public sealed class Hauling
{
    private readonly Game _game;

    internal Hauling(Game game) => _game = game;

    private Tuning.BuildingTuning Tuning => _game.Tuning.Building;

    /// <summary>그 시설을 거기로 옮길 수 없는 까닭. 옮길 수 있으면 null이다.</summary>
    public Refusal? Check(Structure structure, Cell at, Facing facing)
    {
        var definition = structure.Definition;
        if (structure.IsGone || structure.Owner != Side.Dungeon || !definition.IsBuildable)
            return Refusal.NotAvailable;
        // 수리나 철거가 걸려 있으면 그것부터 그만두어야 한다. 짓던 시설은 짓던 채로 옮길 수 있다.
        if (structure is { Move: null, Job.Kind: not JobKind.Build })
            return Refusal.AlreadyWorking;
        if (structure.Move is not { Stage: MoveStage.Packed }
            && Construction.AreaOf(definition, at, facing) == structure.Area && facing == structure.Facing)
            return Refusal.NotAvailable;
        if (_game.Construction.CheckPlace(definition, at, facing, structure) is { } refusal)
            return refusal;
        // 아직 짓기 시작하지 않은 것은 나를 것이 없다.
        return structure is { IsPlan: true, Move: null } ? null : CheckWay(RoomOf(structure), _game.Dungeon.RoomAt(at)!);
    }

    /// <summary>시설이나 그 분해물이 지금 있는 방.</summary>
    private Room RoomOf(Structure structure) => structure.Move?.Pack switch
    {
        null => structure.Room,
        { At: { } at } => _game.Dungeon.RoomAt(at)!,
        var pack => _game.Units.HolderOf(pack)!.Room,
    };

    /// <summary>문을 지나 같은 층의 그 방까지 나를 수 없는 까닭. 방 안의 길은 시설을 놓을 때마다 따로 지킨다.</summary>
    private static Refusal? CheckWay(Room from, Room to)
    {
        return Leads(door => !door.IsShut) ? null : Leads(_ => true) ? Refusal.DoorShut : Refusal.NoWay;

        bool Leads(Func<Door, bool> opens)
        {
            var reached = new List<Room> { from };
            for (int i = 0; i < reached.Count; i++)
            {
                foreach (var door in reached[i].Doors.Where(opens))
                {
                    var next = door.A == reached[i] ? door.B : door.A;
                    if (!reached.Contains(next))
                        reached.Add(next);
                }
            }
            return reached.Contains(to);
        }
    }

    /// <summary>시설을 거기로 옮기기로 한다. 이미 옮기는 중이면 목적지를 바꾼다. 값은 들지 않는다.</summary>
    internal Refusal? Move(Structure structure, Cell at, Facing facing)
    {
        if (Check(structure, at, facing) is { } refusal)
            return refusal;
        var to = new Spot(Construction.AreaOf(structure.Definition, at, facing), facing, _game.Dungeon.RoomAt(at)!);
        switch (structure.Move)
        {
            case null when structure.IsPlan:
                _game.Dungeon.Place(structure, to);
                break;
            case null:
                structure.Move = new Relocation(to, structure.Job);
                structure.Job = new Job(JobKind.TakeApart, Tuning.TakeApartSeconds, Cost.Free);
                break;
            case { Stage: MoveStage.TakingApart } move:
                move.Target = to;
                break;
            case { Stage: MoveStage.Packed } move:
                move.Target = to;
                structure.Job ??= Reinstalling();
                _game.Dungeon.Place(structure, to);
                break;
            case { } move:
                // 다시 세우던 것만 허사가 된다. 다시 세우는 동안 입은 피해는 남는다.
                move.Target = to;
                structure.Health = FullHealthOf(structure, structure.Health);
                Pack(structure);
                break;
        }
        _game.Dungeon.NoteChange();
        return null;
    }

    private Job Reinstalling() => new(JobKind.Reinstall, Tuning.ReinstallSeconds, Cost.Free);

    /// <summary>지금 가질 수 있는 가장 큰 체력. 다시 세우는 동안에는 짓고 있는 시설만큼 약하다.</summary>
    public double MostHealthOf(Structure structure) =>
        structure is { IsBuilt: true, Move.Stage: MoveStage.Raising } ? structure.MaxHealth * Tuning.UnfinishedHealth : structure.MaxHealth;

    /// <summary>다시 세우는 동안의 체력을, 다 세웠을 때의 체력으로 바꾼다. 짓던 시설은 다시 세운 뒤에도 짓는 중이라 그대로다.</summary>
    private double FullHealthOf(Structure structure, double health) =>
        structure.IsBuilt ? Math.Min(structure.MaxHealth, health / Tuning.UnfinishedHealth) : health;

    /// <summary>
    /// 다음 단계를 시작할 준비가 되었는지. 분해하려면 안에서 일하던 유닛이 모두 나와야 하고, 다시 세우려면 운반자가 곁에 와야 한다.
    /// </summary>
    /// <param name="crew">현장에 붙어 선 작업자들</param>
    internal bool IsReady(Structure structure, List<Unit> crew)
    {
        if (structure.Move is not { Stage: MoveStage.Packed, Pack: { } pack })
            return (structure.Workplace?.Workers.ToList() ?? []).TrueForAll(_game.Facilities.Leave);
        // 함께 옮기던 다른 시설이 아직 제자리에 있어서, 지금 세우면 방이 잠시 막힐 수도 있다.
        return crew.Exists(u => u.Load.Contains(pack)) && !structure.Area.Cells().Any(c => _game.Dungeon.ItemAt(c) is not null)
            && (structure.Definition.IsWalkable || _game.Passage.IsJoined(structure.Room));
    }

    /// <summary>
    /// 시설을 칸에서 떼어 들고 갈 물건으로 만든다. 곁에 있던 작업자 가운데 새 자리에 가장 먼저 닿을 유닛이 든다.
    /// 만들던 것과 보관하던 것, 걸어 둔 예약은 시설에 그대로 남는다.
    /// </summary>
    internal void Pack(Structure structure)
    {
        var move = structure.Move!;
        var crew = _game.Units.Where(u => Construction.IsWorkingAt(u, structure)).ToList();
        var (from, room) = (Cell.At(structure.Area.Center), structure.Room);
        if (structure.Turret is { } body)
        {
            double ratio = structure.Health / structure.MaxHealth;
            move.Turret = body;
            structure.Turret = null;
            structure.Health = structure.MaxHealth * ratio;
            _game.Units.Vanish(body);
        }
        // 보던 시설이 사라졌으니, 새 자리에서 다시 보기 전에는 어디 있는지 모른다.
        foreach (var unit in _game.Units)
            unit.Mind?.Structures.Remove(structure);

        move.Stage = MoveStage.Packed;
        move.Pack = new Item(_game.NextId(), ItemKind.Pack, _game.Tuning.Humans.Capacity) { Packed = structure, From = structure.Definition };
        structure.Job = Reinstalling();
        _game.Dungeon.Place(structure, move.Target!.Value);
        if (crew.Count == 0)
            _game.Goods.Drop(move.Pack, from, room);
        else
            _game.Goods.PickUp(crew.MinBy(u => (SecondsTo(u, structure.Area), u.Id))!, move.Pack);
    }

    /// <summary>그 곁까지 걸어가는 데 걸리는 시간(초). 갈 수 없으면 아주 크다.</summary>
    private double SecondsTo(Unit unit, CellRect area) => _game.Routes.Plan(unit, PathGoal.Within(area, 1)) is { } path
        ? Routes.Length(unit.At, path) / Math.Max(0.1, unit.Stats.MoveSpeed)
        : double.MaxValue;

    /// <summary>운반자가 짐을 내려 새 자리에 세우기 시작한다. 그때부터 자리를 모두 차지하고, 부서질 수 있다.</summary>
    internal void Raise(Structure structure)
    {
        var move = structure.Move!;
        var carrier = _game.Units.HolderOf(move.Pack!)!;
        carrier.Load.Remove(move.Pack!);
        _game.Units.Refresh(carrier);
        move.Pack = null;
        move.Stage = MoveStage.Raising;
        if (structure.IsBuilt)
            structure.Health *= Tuning.UnfinishedHealth;
    }

    /// <summary>다 세웠다. 전에 입은 피해와 세우는 동안 입은 피해가 모두 남고, 짓던 시설이면 건설을 이어 간다.</summary>
    internal void Settle(Structure structure)
    {
        var move = structure.Move!;
        structure.Move = null;
        structure.Job = move.Building;
        structure.Health = FullHealthOf(structure, structure.Health);
        if (move.Turret is { } before)
        {
            double ratio = structure.Health / structure.MaxHealth;
            _game.Facilities.RaiseTurret(structure);
            var body = structure.Turret!;
            before.Cooldowns.CopyTo(body.Cooldowns, 0);
            body.Mana = before.Mana;
            body.Health = body.Base.MaxHealth * ratio;
        }
        // 안에서 일하던 유닛은 새 자리까지 걸어간다. 다른 방이면 그 방에 머물 자리가 있어야 한다.
        foreach (var worker in _game.Units.WorkersOf(structure).ToList())
        {
            if (!_game.Population.CanMove([(worker, structure.Room)]))
                _game.Population.Dismiss(worker);
            else if (worker.Station != structure.Room)
                (worker.Station, worker.Home) = (structure.Room, null);
        }
        _game.Emit(new StructureMoved(structure));
    }

    /// <summary>
    /// 옮기기를 그만둔다. 분해하기 전이면 제자리에 그대로 남고, 분해한 뒤면 분해물이 바닥에 남는다. 다시 세우던 중이면 작업자만 물러난다.
    /// </summary>
    internal Refusal? Cancel(Structure structure)
    {
        var move = structure.Move!;
        switch (move)
        {
            case { Stage: MoveStage.TakingApart }:
                structure.Move = null;
                structure.Job = move.Building;
                break;
            case { Stage: MoveStage.Packed, Target: not null }:
                SetDown(structure, move);
                break;
            case { Stage: MoveStage.Raising } when _game.Units.BuildersOf(structure).Any():
                break;
            default:
                return Refusal.NotAvailable;
        }
        // 짓던 시설을 제자리에 두기로 했으면 그대로 이어서 짓는다.
        if (structure is not { Move: null, Job: not null })
            _game.Construction.ReleaseCrew(structure);
        _game.Dungeon.NoteChange();
        return null;
    }

    /// <summary>나르던 길이 끊겼다. 내려놓고 그만두며, 새 자리를 대신 골라 주지는 않는다.</summary>
    internal void Abandon(Structure structure, Refusal why)
    {
        if (Cancel(structure) is null)
            _game.Emit(new MoveAbandoned(structure, why));
    }

    private void SetDown(Structure structure, Relocation move)
    {
        _game.Dungeon.Lift(structure);
        move.Target = null;
        structure.Job = null;
        if (_game.Units.HolderOf(move.Pack!) is { } carrier)
            _game.Goods.PutDownLoad(carrier);
        structure.Room = RoomOf(structure);
    }

    /// <summary>다 짓지 않은 시설의 건설을 그만둘 때, 옮기던 것도 함께 끝낸다.</summary>
    internal void Discard(Structure structure)
    {
        if (structure.Move is not { } move)
            return;
        structure.Move = null;
        structure.Job = move.Building;
        if (move.Pack is not { } pack)
            return;
        if (_game.Units.HolderOf(pack) is { } carrier)
        {
            carrier.Load.Remove(pack);
            _game.Units.Refresh(carrier);
        }
        _game.Dungeon.Take(pack);
    }
}
