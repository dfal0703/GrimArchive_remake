using System.Numerics;
using Grim.Core.Units;

namespace Grim.Core.World;

/// <summary>
/// 칸마다 무엇이 있는지. 무엇이 길과 시야를 막는지도 여기서 정한다. 층들은 한 칸판 위에 멀찍이 떨어져 놓여 있다.
/// </summary>
public sealed class Dungeon
{
    /// <summary>곧게 날아가는 것이 벽 모서리에서 떨어져 지나야 하는 거리(칸).</summary>
    private const float ShotRadius = 0.2f;

    private readonly bool[] _rock;
    private readonly Room?[] _room;
    private readonly Door?[] _door;
    private readonly Structure?[] _structure;
    private readonly Item?[] _item;
    private readonly Unit?[] _unit;
    private readonly List<Room> _rooms = [];
    private readonly List<Door> _doors = [];
    private readonly List<Structure> _structures = [];
    private readonly List<Item> _items = [];
    private readonly Queue<Cell> _open = new();
    private readonly HashSet<Cell> _reached = [];

    public Dungeon(FloorDefinition definition, double doorHealth)
    {
        Definition = definition;
        Width = definition.Width;
        Height = definition.Height;
        int cells = Width * Height;
        _rock = new bool[cells];
        _room = new Room?[cells];
        _door = new Door?[cells];
        _structure = new Structure?[cells];
        _item = new Item?[cells];
        _unit = new Unit?[cells];
        Array.Fill(_rock, true);

        Hall = new Room(0, new RoomDefinition("hall", "던전 입구", definition.Hall.Area, int.MaxValue), isHall: true);
        _rooms.Add(Hall);
        foreach (var room in definition.Rooms)
            _rooms.Add(new Room(_rooms.Count, room));
        Floors =
        [
            new Floor(0, Hall.Name, definition.Hall.Inside, [Hall]),
            new Floor(1, "1층", Around(definition.Rooms.Select(r => r.Area)), [.. _rooms.Skip(1)]),
        ];
        foreach (var floor in Floors)
        {
            foreach (var room in floor.Rooms)
                room.Floor = floor;
        }
        foreach (var room in _rooms)
        {
            foreach (var cell in room.Area.Cells())
            {
                _rock[Index(cell)] = false;
                _room[Index(cell)] = room;
            }
        }

        foreach (var door in definition.Doors)
            AddDoor(door, doorHealth);
        Entrance = new Stairway(
            new StairEnd(Hall, definition.Hall.Stairs), new StairEnd(Room(definition.Entrance.Room), definition.Entrance.Area));
        AddStairs(Entrance.Upper);
        AddStairs(Entrance.Lower);
    }

    public FloorDefinition Definition { get; }
    public int Width { get; }
    public int Height { get; }

    /// <summary>위에서부터의 층들. 맨 앞이 던전 입구다.</summary>
    public IReadOnlyList<Floor> Floors { get; }

    /// <summary>인류가 줄을 서는 던전 입구.</summary>
    public Room Hall { get; }

    /// <summary>던전 입구와 1층을 잇는 계단.</summary>
    public Stairway Entrance { get; }

    public IReadOnlyList<Room> Rooms => _rooms;
    public IReadOnlyList<Door> Doors => _doors;
    public IReadOnlyList<Structure> Structures => _structures;

    /// <summary>바닥에 놓인 물건.</summary>
    public IReadOnlyList<Item> Items => _items;

    /// <summary>벽이나 문이나 시설이 바뀔 때마다 커진다. 길을 다시 찾을 때를 알려 준다.</summary>
    public int Version { get; private set; }

    public Room Room(string id) => _rooms.First(r => r.Definition.Id == id);

    public int Index(Cell cell) => cell.Y * Width + cell.X;

    public Cell CellAt(int index) => new(index % Width, index / Width);

    public bool Contains(Cell cell) => (uint)cell.X < (uint)Width && (uint)cell.Y < (uint)Height;

    /// <summary>그 칸이 있는 층. 어느 방에도 들지 않는 칸은 가장 가까운 층의 것으로 친다.</summary>
    public Floor FloorAt(Cell cell) => Floors.MinBy(f => f.Area.GapTo(cell))!;

    /// <summary>파낸 적 없는 바위인지. 계단이 차지한 자리도 바위로 친다. 문이 선 자리는 바위가 아니다.</summary>
    public bool IsRock(Cell cell) => !Contains(cell) || _rock[Index(cell)];

    /// <summary>그 칸이 속한 방. 문이 선 칸은 어느 방에도 들지 않는다.</summary>
    public Room? RoomAt(Cell cell) => Contains(cell) ? _room[Index(cell)] : null;

    public Door? DoorAt(Cell cell) => Contains(cell) ? _door[Index(cell)] : null;

    public Structure? StructureAt(Cell cell) => Contains(cell) ? _structure[Index(cell)] : null;

    /// <summary>그 칸에 놓인 물건. 여럿이 쌓였으면 맨 위의 것이다.</summary>
    public Item? ItemAt(Cell cell) => Contains(cell) ? _item[Index(cell)] : null;

    /// <summary>그 칸에 쌓인 물건 모두. 위에서부터다.</summary>
    public IEnumerable<Item> ItemsAt(Cell cell)
    {
        for (var item = ItemAt(cell); item is not null; item = item.Below)
            yield return item;
    }

    /// <summary>물건이 막고 있는 그 방의 칸 수.</summary>
    internal int HeapsIn(Room room) => room.Area.Cells().Count(c => _item[Index(c)] is not null);

    public Unit? UnitAt(Cell cell) => Contains(cell) ? _unit[Index(cell)] : null;

    /// <summary>시야와 소리와 날아가는 것을 막는 칸인지.</summary>
    public bool BlocksSight(Cell cell)
    {
        if (IsRock(cell))
            return true;
        int index = Index(cell);
        return _door[index] is { IsShut: true } || _structure[index] is { IsSolid: true, Definition.BlocksSight: true };
    }

    /// <summary>몸이 모서리도 스칠 수 없는 단단한 칸인지. 바위, 닫힌 문, 시설이다.</summary>
    /// <param name="openDoors">닫힌 문도 열린 것으로 친다</param>
    public bool IsSolid(Cell cell, bool openDoors = false)
    {
        if (IsRock(cell))
            return true;
        int index = Index(cell);
        return (!openDoors && _door[index] is { IsShut: true }) || _structure[index] is { IsSolid: true, Definition.IsWalkable: false };
    }

    public bool IsSolid(CellRect body)
    {
        for (int y = body.Y; y < body.Bottom; y++)
        {
            for (int x = body.X; x < body.Right; x++)
            {
                if (IsSolid(new Cell(x, y)))
                    return true;
            }
        }
        return false;
    }

    /// <summary>한 줄로만 지나갈 수 있는 칸인지. 양옆이 모두 막혀 있으면 마주 오는 유닛을 비켜 갈 수 없다.</summary>
    public bool IsNarrow(Cell cell) => (IsShut(cell + Facing.North.Step()) && IsShut(cell + Facing.South.Step()))
        || (IsShut(cell + Facing.West.Step()) && IsShut(cell + Facing.East.Step()));

    /// <summary>맞닿은 두 칸 사이가 한 줄로만 지나는 길목인지. 그 옆으로 나란히 지날 자리가 어느 쪽에도 없는 걸음이다.</summary>
    public bool IsStrait(Cell from, Cell to)
    {
        var step = to - from;
        if (step.X != 0 && step.Y != 0)
            return IsShut(new Cell(to.X, from.Y)) && IsShut(new Cell(from.X, to.Y));
        var side = new Cell(step.Y, step.X);
        return (IsShut(from + side) || IsShut(to + side)) && (IsShut(from - side) || IsShut(to - side));
    }

    private bool IsShut(Cell cell) => !Contains(cell) || IsBlocked(cell);

    /// <summary>유닛과 상관없이 지나갈 수 없는 칸인지. 단단한 칸과 바닥의 물건이다.</summary>
    public bool IsBlocked(Cell cell) => IsSolid(cell) || _item[Index(cell)] is not null;

    public bool IsBlocked(CellRect body)
    {
        for (int y = body.Y; y < body.Bottom; y++)
        {
            for (int x = body.X; x < body.Right; x++)
            {
                if (IsBlocked(new Cell(x, y)))
                    return true;
            }
        }
        return false;
    }

    /// <summary>그 자리에 설 수 있는지. 자기 몸은 막는 것으로 치지 않는다.</summary>
    public bool IsFree(CellRect body, Unit? self = null)
    {
        if (IsBlocked(body))
            return false;
        for (int y = body.Y; y < body.Bottom; y++)
        {
            for (int x = body.X; x < body.Right; x++)
            {
                if (UnitAt(new Cell(x, y)) is { } unit && unit != self)
                    return false;
            }
        }
        return true;
    }

    /// <summary>두 칸 사이가 트였는지. 어느 쪽에서 보아도 같은 답이 나온다.</summary>
    public bool HasSight(Cell a, Cell b)
    {
        if (a.Y > b.Y || (a.Y == b.Y && a.X > b.X))
            (a, b) = (b, a);
        int dx = b.X - a.X;
        int dy = b.Y - a.Y;
        int steps = Math.Max(Math.Abs(dx), dy);
        var previous = a;
        for (int i = 1; i <= steps; i++)
        {
            var next = new Cell(a.X + RoundedShare(dx, i, steps), a.Y + RoundedShare(dy, i, steps));
            if (i < steps && BlocksSight(next))
                return false;
            // 벽 두 개가 모서리로 맞닿은 틈으로는 볼 수 없다.
            if (next.X != previous.X && next.Y != previous.Y
                && BlocksSight(new Cell(next.X, previous.Y)) && BlocksSight(new Cell(previous.X, next.Y)))
                return false;
            previous = next;
        }
        return true;
    }

    /// <summary>두 몸의 어느 한 칸끼리라도 트였는지.</summary>
    public bool HasSight(CellRect a, CellRect b)
    {
        for (int ay = a.Y; ay < a.Bottom; ay++)
        {
            for (int ax = a.X; ax < a.Right; ax++)
            {
                for (int by = b.Y; by < b.Bottom; by++)
                {
                    for (int bx = b.X; bx < b.Right; bx++)
                    {
                        if (HasSight(new Cell(ax, ay), new Cell(bx, by)))
                            return true;
                    }
                }
            }
        }
        return false;
    }

    /// <summary>
    /// 한 점에서 다른 점까지 곧게 날아가면서 벽이나 닫힌 문에 걸리지 않는지. 칸으로 어림잡는 시야보다 까다로워, 모서리 너머로 보이는 상대라도 쏘지는 못할 수 있다.
    /// </summary>
    public bool HasShot(Vector2 from, Vector2 to)
    {
        if (from.Y > to.Y)
            (from, to) = (to, from);
        var way = to - from;
        int last = (int)MathF.Floor(to.Y + ShotRadius);
        for (int y = (int)MathF.Floor(from.Y - ShotRadius); y <= last; y++)
        {
            // 이 가로줄을 지나는 동안 훑는 칸들만 본다.
            float enter = way.Y > 1e-4f ? Math.Clamp((y - ShotRadius - from.Y) / way.Y, 0f, 1f) : 0f;
            float leave = way.Y > 1e-4f ? Math.Clamp((y + 1f + ShotRadius - from.Y) / way.Y, 0f, 1f) : 1f;
            float left = from.X + way.X * (way.X > 0f ? enter : leave);
            float right = from.X + way.X * (way.X > 0f ? leave : enter);
            for (int x = (int)MathF.Floor(left - ShotRadius); x <= (int)MathF.Floor(right + ShotRadius); x++)
            {
                if (BlocksSight(new Cell(x, y)))
                    return false;
            }
        }
        return true;
    }

    /// <summary>그 점에서 곧게 쏘아 맞힐 수 있는 곳. 몸 한가운데가 가렸으면 드러난 칸 가운데 가까운 쪽이고, 다 가렸으면 null이다.</summary>
    public Vector2? AimAt(Vector2 from, CellRect body)
    {
        if (HasShot(from, body.Center))
            return body.Center;
        Vector2? best = null;
        float nearest = float.MaxValue;
        for (int y = body.Y; y < body.Bottom; y++)
        {
            for (int x = body.X; x < body.Right; x++)
            {
                var center = new Cell(x, y).Center;
                float distance = Vector2.DistanceSquared(from, center);
                if (distance < nearest && HasShot(from, center))
                    (best, nearest) = (center, distance);
            }
        }
        return best;
    }

    /// <summary>두 몸 사이가 그렇게 트여 있는지.</summary>
    public bool IsOpen(CellRect from, CellRect to, Opening opening) => opening switch
    {
        Opening.Sight => HasSight(from, to),
        Opening.Face => ((from.X < to.Right && to.X < from.Right) || (from.Y < to.Bottom && to.Y < from.Bottom)) && HasSight(from, to),
        Opening.Shot => AimAt(from.Center, to) is not null,
        _ => true,
    };

    /// <summary>몸이 그만큼 떨어진 상대를 칠 수 있는지. 벽 너머는 맞닿아도 닿지 않는다.</summary>
    public bool Reaches(CellRect from, CellRect to, int range, Opening opening = Opening.Sight) =>
        from.GapTo(to) <= range && IsOpen(from, to, opening);

    /// <summary>
    /// 방 안의 그 칸들을 막아도 문과 계단 사이를 다닐 수 있고, 시설마다 다가설 수 있고, 갇히는 유닛이 없는지.
    /// 시설을 지을 때와 시체를 놓을 때 확인해, 아무도 지나지 못하는 방이 생기지 않게 한다.
    /// </summary>
    /// <param name="needsAccess">막는 그 자리에도 다가설 수 있어야 하는지</param>
    public bool KeepsWay(Room room, CellRect blocked, bool needsAccess = false)
    {
        var gates = room.Gates.Select(g => g.Cells().Where(room.Area.Contains).ToList()).ToList();
        if (gates.Count == 0)
            return true;
        if (gates.Any(gate => !gate.Any(c => IsOpen(c, room, blocked))))
            return false;
        var start = gates[0].First(c => IsOpen(c, room, blocked));
        Flood(start, room, blocked);
        bool IsReachable(CellRect area) => area.Grow(1).Cells().Any(_reached.Contains);
        if (!gates.All(gate => gate.Any(_reached.Contains))
            || (needsAccess && !IsReachable(blocked))
            || _structures.Any(s => s.Room == room && !s.Definition.IsWalkable && s.Definition.Kind != StructureKind.Wall && !IsReachable(s.Area)))
            return false;

        var cutOff = room.Area.Cells().Where(c => _unit[Index(c)] is not null && !blocked.Contains(c) && !_reached.Contains(c)).ToList();
        if (cutOff.Count == 0)
            return true;
        // 그 전부터 갇혀 있던 유닛 때문에 안 된다고 하지는 않는다.
        Flood(start, room, null);
        return !cutOff.Any(_reached.Contains);
    }

    private bool IsOpen(Cell cell, Room room, CellRect? blocked) =>
        room.Area.Contains(cell) && blocked?.Contains(cell) != true
        && _structure[Index(cell)] is not { Definition.IsWalkable: false } && _item[Index(cell)] is null;

    /// <summary>방 안에서 그 칸부터 걸어서 닿는 칸을 모두 센다.</summary>
    private void Flood(Cell start, Room room, CellRect? blocked)
    {
        _reached.Clear();
        _open.Clear();
        _open.Enqueue(start);
        _reached.Add(start);
        while (_open.TryDequeue(out var cell))
        {
            for (var side = Facing.North; side <= Facing.NorthWest; side += 2)
            {
                var next = cell + side.Step();
                if (IsOpen(next, room, blocked) && _reached.Add(next))
                    _open.Enqueue(next);
            }
        }
    }

    internal void Add(Structure structure)
    {
        _structures.Add(structure);
        foreach (var cell in structure.Area.Cells())
            _structure[Index(cell)] = structure;
        Version++;
    }

    internal void Remove(Structure structure)
    {
        _structures.Remove(structure);
        foreach (var cell in structure.Area.Cells())
            _structure[Index(cell)] = null;
        Version++;
    }

    /// <summary>물건을 칸에 놓는다. 이미 다른 물건이 있으면 그 위에 쌓인다.</summary>
    internal void Put(Item item, Cell cell)
    {
        item.At = cell;
        item.ClaimedBy = null;
        _items.Add(item);
        int index = Index(cell);
        item.Below = _item[index];
        _item[index] = item;
        if (item.Below is null)
            Version++;
    }

    internal void Take(Item item)
    {
        if (item.At is not { } cell)
            return;
        item.At = null;
        _items.Remove(item);
        int index = Index(cell);
        if (_item[index] == item)
            _item[index] = item.Below;
        else
            ItemsAt(cell).First(i => i.Below == item).Below = item.Below;
        item.Below = null;
        if (_item[index] is null)
            Version++;
    }

    internal void Occupy(CellRect body, Unit unit)
    {
        foreach (var cell in body.Cells())
            _unit[Index(cell)] = unit;
    }

    /// <summary>몸이 차지하던 칸을 비운다. 남겨 둘 칸은 그대로 둔다.</summary>
    internal void Release(CellRect body, Unit unit, CellRect? keep = null)
    {
        foreach (var cell in body.Cells())
        {
            if (keep?.Contains(cell) != true && _unit[Index(cell)] == unit)
                _unit[Index(cell)] = null;
        }
    }

    /// <summary>문을 여닫거나 부수거나 세운 뒤에 부른다.</summary>
    internal void NoteChange() => Version++;

    /// <summary>문의 양쪽 벽을 파내 문을 넓힌다.</summary>
    internal void Widen(Door door, CellRect area, double healthScale)
    {
        door.Widen(area, healthScale);
        foreach (var cell in area.Cells())
        {
            _rock[Index(cell)] = false;
            _door[Index(cell)] = door;
        }
        Version++;
    }

    private static CellRect Around(IEnumerable<CellRect> areas)
    {
        var all = areas.ToList();
        int x = all.Min(a => a.X);
        int y = all.Min(a => a.Y);
        return new CellRect(x, y, all.Max(a => a.Right) - x, all.Max(a => a.Bottom) - y);
    }

    /// <summary>계단이 차지한 칸은 방에서 빼고, 벽과 같게 다룬다.</summary>
    private void AddStairs(StairEnd end)
    {
        end.Room.Stairs = end.Area;
        foreach (var cell in end.Area.Cells())
        {
            _rock[Index(cell)] = true;
            _room[Index(cell)] = null;
        }
    }

    private void AddDoor(DoorDefinition definition, double health)
    {
        var a = Room(definition.From);
        var b = Room(definition.To);
        // 처음부터 있던 문은 모두 야생의 것이다.
        var door = new Door(_doors.Count, definition.Area, a, b, health, Side.Wild);
        _doors.Add(door);
        a.Add(door);
        b.Add(door);
        foreach (var cell in definition.Area.Cells())
        {
            _rock[Index(cell)] = false;
            _door[Index(cell)] = door;
        }
    }

    private static int RoundedShare(int length, int i, int steps)
    {
        int twice = 2 * length * i + steps;
        int divisor = 2 * steps;
        return twice >= 0 ? twice / divisor : -((-twice + divisor - 1) / divisor);
    }
}
