using System.Numerics;
using Grim.Core.Economy;
using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Core.Dev;

/// <summary>
/// 사람 대신 던전을 운영하는 봇. 사람과 똑같이 명령만 내리고, 화면에 보이는 것만 보고 정한다.
/// 한 판이 처음부터 끝까지 막힘없이 돌아가는지 확인하고 균형을 잴 때 쓴다.
/// </summary>
/// <remarks>
/// 유닛을 둘로 나눈다. 지키는 무리는 첫 방에 머물며 침공을 맞고, 나머지는 이길 만한 옆방으로 쳐들어간다.
/// </remarks>
public sealed class AutoPilot
{
    /// <summary>다음 수를 생각하는 간격(초).</summary>
    private const double Interval = 0.5;

    /// <summary>적보다 이만큼은 세야 쳐들어간다.</summary>
    private const double AttackMargin = 1.3;

    /// <summary>쳐들어간 무리가 남은 적의 이만큼도 안 되면 물러난다.</summary>
    private const double RetreatMargin = 0.6;

    /// <summary>지키는 무리가 들어온 적의 이만큼은 되면, 나머지는 돌아오지 않는다.</summary>
    private const double GuardMargin = 0.9;

    /// <summary>다음 침공이 이만큼 남았으면 지키는 무리도 함께 쳐들어간다(초).</summary>
    private const double LongQuiet = 40.0;

    /// <summary>다음 침공이 이만큼 남으면 지키는 무리는 첫 방으로 돌아온다(초).</summary>
    private const double ShortQuiet = 18.0;

    /// <summary>보스는 부하를 불러내므로 보이는 것보다 세게 친다.</summary>
    private const double BossScale = 3.8;

    /// <summary>생명 에너지가 이만큼 쌓이면 자원 시설의 일꾼을 뺀다.</summary>
    private const double PlentyEnergy = 1500.0;

    /// <summary>쳐들어가려면 평균 체력이 이만큼은 되어야 한다.</summary>
    private const double ReadyHealth = 0.75;

    /// <summary>던전에 두고 싶은 몬스터의 비율.</summary>
    private static readonly (string Unit, double Share)[] Wanted =
    [
        ("tumbler", 3.0), ("nutcracker", 3.5), ("matryoshka", 2.0), ("ballerina", 1.5), ("ambulance", 1.2), ("signalman", 1.0),
    ];

    private readonly Game _game;
    private readonly Func<Command, Refusal?> _give;
    private readonly HashSet<Unit> _guards = [];
    private bool _guardsMarch;
    private Room? _target;
    private double _next;

    /// <param name="give">명령을 넣는 곳. 비워 두면 게임에 바로 넣는다</param>
    public AutoPilot(Game game, Func<Command, Refusal?>? give = null)
    {
        _game = game;
        _give = give ?? game.Do;
    }

    private Room Entry => _game.Dungeon.Rooms[1];

    /// <summary>아직 몇 방 얻지 못해, 모두가 앞으로 나가야 할 때인지.</summary>
    private bool IsOpening => _game.Dungeon.Rooms.Count(r => r.IsCleared) < 3;

    /// <summary>게임이 한 스텝 흐를 때마다 부른다.</summary>
    public void Step()
    {
        if (_game.Defeat is not null || _game.Time < _next)
            return;
        _next = _game.Time + Interval;
        TendCore();
        if (!IsSaving())
            Produce();
        Study();
        AssignGuards();
        var raiders = Raiders().ToList();
        double quiet = _game.Invasions.IsUnderWay ? 0.0 : _game.Invasions.Countdown;
        // 이미 쳐들어간 싸움에서는 지키는 무리를 빼 오지 않는다. 남은 무리까지 잃는다.
        if ((raiders.Count > 0 || quiet < ShortQuiet) && _target is not { IsCleared: false })
            _guardsMarch = false;
        else if (quiet > LongQuiet)
            _guardsMarch = true;
        var intruders = raiders.Where(r => r.Room.IsCleared).ToList();
        if (intruders.Count > 0)
        {
            // 지키는 무리로 막을 만하거나 이미 쳐들어간 뒤면, 나머지는 하던 공격을 잇는다. 아니면 모두 돌아와 막는다.
            bool isHeld = _guards.Sum(Power) >= intruders.Sum(Power) * GuardMargin;
            if (!isHeld && _target is not { IsCleared: false })
            {
                Defend(intruders, Mine());
                return;
            }
            Defend(intruders, _guards);
            Advance();
            if (!isHeld)
                return;
        }
        else
        {
            if (!_guardsMarch)
                Send(_guards.Where(u => !IsBusy(u)), Entry);
            Advance();
        }
        Staff();
        Build();
        Tidy();
    }

    // 유닛

    private IEnumerable<Unit> Mine() => _game.Units.Where(u => u.IsCommandable);

    private static bool IsBusy(Unit unit) => unit.Order is WorkOrder or BuildOrder or CollectOrder || unit.Inside is not null;

    /// <summary>1층에 들어와 있는 인류. 던전 입구에는 손이 닿지 않으니 아직 오지 않은 것으로 친다.</summary>
    private IEnumerable<Unit> Raiders() => _game.Units.Where(u => u.IsHuman && !u.Room.IsHall && _game.Territory.CanSee(u));

    /// <summary>쳐들어갈 때 쓰는 무리.</summary>
    private List<Unit> Army() => [.. Mine().Where(u => !IsBusy(u) && (_guardsMarch || !_guards.Contains(u)))];

    /// <summary>쉬고 있어 일을 맡길 수 있는 유닛. 지키는 무리는 자기가 있는 방의 일만 한다.</summary>
    private Unit? Spare(CellRect near) => Mine()
        .Where(u => u is { Order: null, Target: null, Inside: null } && _game.Territory.IsEmptyOfEnemies(u.Room)
            && (!_guards.Contains(u) || u.Room.Area.Overlaps(near)))
        .OrderBy(u => _guards.Contains(u)).ThenBy(u => u.Definition.Id switch { "signalman" => 0, "tumbler" => 1, _ => 2 })
        .ThenBy(u => u.Body.GapTo(near)).ThenBy(u => u.Id)
        .FirstOrDefault();

    private static double Power(Unit unit) =>
        Math.Sqrt(unit.Health * unit.Shells * Math.Max(unit.Stats.Attack, unit.Stats.Magic) * (1.0 + unit.Stats.Defense / 100.0));

    private static Room Heading(Unit unit) => (unit.Order as MoveOrder)?.Room ?? unit.Room;

    /// <summary>
    /// 그 방에 보이는 야생의 힘. 방어 건물은 다가서면 쉽게 부서지므로 덜 친다. 보스는 앞으로 불러낼 부하까지 쳐서 보되, 이미 나와 있는 부하가 더 세면 보이는 대로 친다.
    /// </summary>
    private double Strength(Room room)
    {
        double plain = 0.0, boss = 0.0, called = 0.0;
        foreach (var unit in _game.Units)
        {
            if (unit.Side != Side.Wild || unit.Room != room || !_game.Territory.CanSee(unit))
                continue;
            if (unit.Summoner is not null)
                called += Power(unit);
            else if (unit.Definition.Boss)
                boss += Power(unit);
            else
                plain += Power(unit) * (unit.Definition.Structure ? 0.6 : 1.0);
        }
        return plain + Math.Max(boss * BossScale, boss + called);
    }

    private static Cell Middle(Room room) => new(room.Area.X + room.Area.Width / 2, room.Area.Y + room.Area.Height / 2);

    /// <summary>정원이 허락하는 만큼 가까운 유닛부터 그 방으로 보낸다. 앞에서 싸우는 유닛이 먼저 간다.</summary>
    private void Send(IEnumerable<Unit> units, Room room)
    {
        foreach (var unit in units.Where(u => Heading(u) != room)
            .OrderBy(u => u.Definition.IsRanged).ThenBy(u => u.Body.GapTo(room.Area)).ThenBy(u => u.Id).ToList())
        {
            if (_give(new MoveCommand([unit.Id], Middle(room))) == Refusal.RoomFull)
                return;
        }
    }

    // 코어와 연구

    private void TendCore()
    {
        var core = _game.Core;
        if (core.CheckActivate() is null)
        {
            _give(new ActivateCoreCommand());
        }
        else if (core.State == CoreState.Broken && _game.Territory.IsEmptyOfEnemies(core.Heart.Room))
        {
            int[] hands = [.. Mine().Where(u => u.Target is null && u.Order is not WorkOrder)
                .OrderBy(u => u.Body.GapTo(core.Heart.Area)).ThenBy(u => u.Id).Take(3).Select(u => u.Id)];
            if (core.Heart.Job is null)
                _give(new JobCommand(SiteId.Of(core.Heart), JobKind.Restore, hands));
            else if (!Mine().Any(u => u.Order is BuildOrder order && order.Site == core.Heart))
                _give(new AssistCommand(hands, SiteId.Of(core.Heart)));
        }
    }

    private void Study()
    {
        var studio = _game.Dungeon.Structures.FirstOrDefault(s =>
            s is { Definition.Kind: StructureKind.Research, Owner: Side.Dungeon, IsBuilt: true, Queue.Count: 0 });
        if (studio is null)
            return;
        foreach (var research in _game.Data.Research.Values)
        {
            if (_game.Laboratory.Check(research) is null && _give(new ResearchCommand(studio.Id, research.Id)) is null)
                return;
        }
    }

    // 살림

    private int CountOf(string structure) => _game.Construction.CountOf(_game.Data.Structure(structure));

    /// <summary>벌이를 늘릴 시설을 지으려고 유닛 만들기를 잠시 미루는지.</summary>
    private bool IsSaving()
    {
        int hands = Mine().Count();
        if (IsOpening || hands < 6 || Raiders().Any())
            return false;
        return CountOf("carousel") < 2
            || (hands >= 10 && CountOf("marble_cannon") < 2)
            || (hands >= 13 && CountOf("carousel") < 3)
            || (_game.Core.WasActivated && CountOf("popup_studio") < 1);
    }

    private void Produce()
    {
        int count = Mine().Count();
        int room = _game.Dungeon.Rooms.Where(r => r.IsCleared).Sum(r => r.Definition.Capacity);
        if (count >= Math.Min(room - 1, 22))
            return;
        foreach (var tower in _game.Dungeon.Structures)
        {
            if (tower is not { Line: { Current: null, Orders.Count: 0 }, Owner: Side.Dungeon, IsBuilt: true })
                continue;
            var pick = Wanted
                .Where(w => _game.Data.Units.TryGetValue(w.Unit, out var unit) && _game.Industry.IsUnlocked(unit))
                .Select(w => (Unit: _game.Data.Unit(w.Unit), w.Share))
                .OrderBy(w => Mine().Count(u => u.Definition == w.Unit) / w.Share)
                .FirstOrDefault();
            if (pick.Unit is not null)
                _give(new QueueUnitCommand(tower.Id, pick.Unit.Id, 1));
            return;
        }
    }

    /// <summary>자원 시설과 연구 시설에 일꾼을 넣는다. 싸울 손이 적을 때는 조금만 넣는다.</summary>
    private void Staff()
    {
        if (!_game.Core.LetsFacilitiesRun)
            return;
        foreach (var place in _game.Dungeon.Structures)
        {
            if (place is not { Workplace: { } workplace, Owner: Side.Dungeon, IsBuilt: true }
                || (place.Definition.Kind == StructureKind.Research && place.Queue.Count == 0))
                continue;
            var crew = Mine().Where(u => u.Order is WorkOrder order && order.Structure == place).ToList();
            if (place.Definition.Kind == StructureKind.Resource && _game.Treasury.Available.Energy > PlentyEnergy)
            {
                // 쓸 만큼 쌓였으면 일꾼도 싸움에 보탠다.
                if (crew.Count > 0)
                    _give(new StopCommand([.. crew.Select(u => u.Id)]));
                continue;
            }
            // 일꾼도 정원을 차지하므로, 여러 시설에 한 명씩 나눠 넣는 편이 낫다.
            int wanted = Math.Min(workplace.Capacity, Mine().Count() switch { < 3 => 0, < 16 => 1, _ => 2 });
            if (crew.Count < wanted && Spare(place.Area) is { } worker)
                _give(new WorkCommand([worker.Id], place.Id));
        }
    }

    private void Build()
    {
        double energy = _game.Treasury.Available.Energy;
        // 문을 다시 세우는 것은 급하지 않다. 살림이 넉넉할 때만 한다.
        if (energy >= 600.0 && _game.Dungeon.Doors.FirstOrDefault(d => d is { IsStanding: false, Job: null, A.IsCleared: true, B.IsCleared: true }) is { } gap
            && Spare(gap.Area) is { } smith)
            _give(new JobCommand(SiteId.Of(gap), JobKind.RebuildDoor, [smith.Id]));
        foreach (var structure in _game.Dungeon.Structures)
        {
            if (structure is { Owner: Side.Dungeon, Job: not null } && structure != _game.Core.Heart
                && !Mine().Any(u => u.Order is BuildOrder order && order.Site == structure) && Spare(structure.Area) is { } hand)
                _give(new AssistCommand([hand.Id], SiteId.Of(structure)));
        }
        if (_game.Dungeon.Structures.Any(s => s is { Owner: Side.Dungeon, IsBuilt: false }) || Mine().Count() < 5)
            return;

        if ((_game.Core.WasActivated && Raise("popup_studio", 1, _game.Core.Heart.Room))
            || Raise("carousel", Mine().Count() < 13 ? 2 : 3, null)
            || (_game.Dungeon.Items.Count > 8 && Raise("workshop", 2, null))
            || (Mine().Count() >= 10 && Raise("marble_cannon", 3, Entry))
            || (energy >= 200.0 && Raise("trap_book", 2, Entry))
            || (energy >= 200.0 && Raise("trap_box", 4, Entry))
            || (energy >= 500.0 && Raise("clock_tower", 2, null)))
            return;
        foreach (var structure in _game.Dungeon.Structures)
        {
            if (structure is not { Owner: Side.Dungeon, IsBuilt: true, Job: null } || Spare(structure.Area) is not { } hand)
                continue;
            if (energy >= 250.0 && structure.Health < structure.MaxHealth * 0.6 && _game.Construction.Check(structure, JobKind.Repair) is null)
            {
                _give(new JobCommand(SiteId.Of(structure), JobKind.Repair, [hand.Id]));
                return;
            }
            if (energy >= 600.0 && _game.Construction.Check(structure, JobKind.Upgrade) is null)
            {
                _give(new JobCommand(SiteId.Of(structure), JobKind.Upgrade, [hand.Id]));
                return;
            }
        }
    }

    /// <summary>
    /// 그 시설을 하나 짓기 시작한다. 함정과 방어 건물은 입구에서 가까운 자리부터, 나머지는 싸움이 없는 안쪽 방에서 길을 덜 좁히는 자리부터 고른다.
    /// </summary>
    private bool Raise(string id, int most, Room? only)
    {
        var definition = _game.Data.Structure(id);
        if (_game.Construction.CountOf(definition) >= most || !_game.Industry.IsUnlocked(definition))
            return false;
        var gate = _game.Dungeon.Entrance.Lower.Area.Center;
        foreach (var room in _game.Dungeon.Rooms.Where(r => r.IsCleared && (only is null ? r != Entry : r == only)))
        {
            if (Spare(room.Area) is not { } hand)
                return false;
            var spots = room.Area.Cells().Where(c => _game.Construction.Check(definition, c, Facing.South) is null)
                .Select(c => (Cell: c, Narrowed: Narrowed(room, Construction.AreaOf(definition, c, Facing.South)), Away: Vector2.DistanceSquared(c.Center, gate)))
                .Where(s => only is not null || s.Narrowed <= 2);
            var ordered = only is null ? spots.OrderBy(s => s.Narrowed).ThenByDescending(s => s.Away) : spots.OrderBy(s => s.Away);
            foreach (var spot in ordered)
                return _give(new PlanCommand(id, spot.Cell, Facing.South, [hand.Id])) is null;
        }
        return false;
    }

    /// <summary>그 자리에 무언가를 세우면 한 줄로만 지날 수 있게 되는 칸의 수.</summary>
    private int Narrowed(Room room, CellRect area)
    {
        bool IsShut(Cell cell) => area.Contains(cell) || !room.Area.Contains(cell) || _game.Dungeon.IsBlocked(cell);
        return area.Grow(2).Cells().Count(c => !IsShut(c) && !_game.Dungeon.IsNarrow(c)
            && ((IsShut(c + new Cell(0, -1)) && IsShut(c + new Cell(0, 1))) || (IsShut(c + new Cell(-1, 0)) && IsShut(c + new Cell(1, 0)))));
    }

    /// <summary>싸움이 끝난 방의 시체와 조각을 거둔다.</summary>
    private void Tidy()
    {
        if (Mine().Count(u => u.Order is CollectOrder) >= 3)
            return;
        foreach (var item in _game.Dungeon.Items)
        {
            if (item.ClaimedBy is not null || item.At is not { } at || _game.Dungeon.RoomAt(at) is not { IsCleared: true } room
                || !_game.Territory.IsEmptyOfEnemies(room)
                || item.Kind is ItemKind.CoreShard or ItemKind.Device || Spare(new CellRect(at.X, at.Y, 1, 1)) is not { } hand)
                continue;
            if (_give(new CollectCommand([hand.Id], item.Id)) is null)
                return;
        }
    }

    // 지키기

    /// <summary>첫 방의 정원만큼 지키는 무리를 채운다. 침공이 거듭될수록 늘린다.</summary>
    private void AssignGuards()
    {
        _guards.RemoveWhere(u => !u.IsAlive);
        int wanted = Math.Min(Entry.Definition.Capacity, _game.Invasions.Arrived + 1);
        if (IsOpening)
            wanted = Math.Min(wanted, Mine().Count() / 4);
        foreach (var unit in Mine().Where(u => !IsBusy(u) && !_guards.Contains(u) && Heading(u).IsCleared)
            .OrderBy(u => u.Body.GapTo(Entry.Area)).ThenBy(u => u.Id).ToList())
        {
            int population = _guards.Sum(u => u.Definition.Population);
            if (population + unit.Definition.Population > wanted)
                continue;
            // 쏘는 유닛과 버티는 유닛을 섞는다.
            if (unit.Definition.IsRanged && _guards.Count(g => g.Definition.IsRanged) > _guards.Count / 2)
                continue;
            _guards.Add(unit);
        }
    }

    /// <summary>가장 깊이 들어온 적을 막는다. 힘이 모자라면 그 안쪽 방에 모여서 맞는다.</summary>
    private void Defend(List<Unit> intruders, IEnumerable<Unit> defenders)
    {
        var front = intruders.Select(r => r.Room).MaxBy(r => r.Index)!;
        var hands = defenders.Where(u => !IsBusy(u)).ToList();
        double theirs = intruders.Where(r => r.Room == front).Sum(Power);
        double ours = hands.OrderByDescending(Power).Take(front.Definition.Capacity).Sum(Power);
        var behind = _game.Dungeon.Rooms.Where(r => r.IsCleared && r.Index > front.Index).MinBy(r => r.Index) ?? front;
        if (ours >= theirs * 0.7 || hands.Any(u => u.Room == front))
            Send(hands.Where(u => u.HealthRatio > 0.35), front);
        Send(hands.Where(u => Heading(u) != front), behind);
    }

    // 나아가기

    private void Advance()
    {
        var army = Army();
        if (army.Count == 0)
            return;
        var home = army.Where(u => Heading(u).IsCleared).ToList();
        if (_target is { IsCleared: false } front)
        {
            // 한번 쳐들어가면 끝을 본다. 가는 길에 있는 유닛까지 쳐도 이기지 못할 싸움이면 모두 물러난다.
            var force = army.Where(u => Heading(u) == front).ToList();
            if (force.Sum(Power) >= Strength(front) * RetreatMargin)
            {
                Send(home.Where(u => u.HealthRatio > 0.6), front);
                return;
            }
            _target = null;
            Send(force, front.Doors.First(d => d.Other(front).IsCleared).Other(front));
            return;
        }

        var (target, door) = NextTarget(army);
        var staging = door?.Other(target!) ?? _game.Dungeon.Rooms.Last(r => r.IsCleared);
        bool isGathered = army.Count(u => u.Room == staging) >= Math.Min(army.Count, staging.Definition.Capacity) * 0.7;
        if (door is null || target is null || army.Average(u => u.HealthRatio) < ReadyHealth || !isGathered)
        {
            foreach (var unit in home.Where(u => u is { Order: null, Target: null } && u.Room != staging).ToList())
                _give(new MoveCommand([unit.Id], Middle(staging)));
            return;
        }
        if (door is { IsShut: true, Owner: not Side.Dungeon })
        {
            // 남의 문은 부숴야 지나간다. 쳐들어갈 무리가 함께 두드린다.
            if (army.All(u => u.Order is not BreakOrder))
                _give(new BreakCommand([.. army.Where(u => u.Room == staging).Select(u => u.Id)], door.Id));
            return;
        }
        if (door.IsShut && _give(new DoorCommand(door.Id, true)) is not null)
            return;
        _target = target;
        Send(army, target);
    }

    /// <summary>아직 확보하지 않은 옆방 가운데 가장 이길 만한 곳.</summary>
    private (Room? Target, Door? Door) NextTarget(List<Unit> army)
    {
        (Room? Target, Door? Door) best = (null, null);
        double bestOdds = AttackMargin;
        foreach (var room in _game.Dungeon.Rooms)
        {
            if (room.IsCleared || room.Doors.FirstOrDefault(d => d.Other(room).IsCleared) is not { } door)
                continue;
            double ours = army.OrderByDescending(Power).Take(room.Definition.Capacity).Sum(Power);
            double odds = ours / Math.Max(1.0, Strength(room));
            if (odds > bestOdds)
                (best, bestOdds) = ((room, door), odds);
        }
        return best;
    }
}
