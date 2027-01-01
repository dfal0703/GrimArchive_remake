using Grim.Core.Units;

namespace Grim.Core.World;

/// <summary>방 안의 길이 이어져 있는지 따지는 일. 무언가를 놓아도 끊기지 않는지, 어디에 서야 나갈 수 있는지.</summary>
internal sealed class Passage(Dungeon dungeon)
{
    private static readonly CellSize OneCell = new(1, 1);

    private readonly Queue<Cell> _open = new();
    private readonly HashSet<Cell> _reached = [];
    private readonly HashSet<Cell> _wayOut = [];

    /// <summary><see cref="_wayOut"/>이 어느 방에서 어떤 몸으로, 던전이 어떤 모습일 때 센 것인지.</summary>
    private (Room Room, CellSize Size, int Version)? _counted;

    /// <summary>
    /// 방 안의 그 칸들을 막아도 문과 계단 사이를 다닐 수 있고, 시설마다 다가설 수 있고, 갇히는 유닛이 없는지.
    /// 시설을 지을 때와 시체를 놓을 때 확인해, 아무도 지나지 못하는 방이 생기지 않게 한다.
    /// </summary>
    /// <param name="needsAccess">막는 그 자리에도 다가설 수 있어야 하는지</param>
    internal bool KeepsOpen(Room room, CellRect blocked, bool needsAccess = false)
    {
        var gates = room.Gates.Select(g => g.Cells().Where(room.Area.Contains).ToList()).ToList();
        if (gates.Count == 0)
            return true;
        if (gates.Any(gate => !gate.Any(c => IsOpen(c, room, blocked))))
            return false;
        var start = gates[0].First(c => IsOpen(c, room, blocked));
        Flood(_reached, [start], OneCell, room, blocked);
        bool IsReachable(CellRect area) => area.Grow(1).Cells().Any(_reached.Contains);
        if (!gates.All(gate => gate.Any(_reached.Contains))
            || (needsAccess && !IsReachable(blocked))
            || dungeon.Structures.Any(s => s.Room == room && !s.Definition.IsWalkable && s.Definition.Kind != StructureKind.Wall && !IsReachable(s.Area)))
            return false;

        var cutOff = room.Area.Cells().Where(c => dungeon.UnitAt(c) is not null && !blocked.Contains(c) && !_reached.Contains(c)).ToList();
        if (cutOff.Count > 0)
        {
            // 그 전부터 갇혀 있던 유닛 때문에 안 된다고 하지는 않는다.
            Flood(_reached, [start], OneCell, room, null);
            if (cutOff.Any(_reached.Contains))
                return false;
        }
        return !ShutsInLarge(room, blocked);
    }

    /// <summary>
    /// 몸이 한 칸보다 큰 아군이 갇히는지. 칸으로만 이어 보면 그 몸이 지나지 못할 좁은 길도 길로 친다. 야생의 유닛은 길을 막은 것을 부수고 나오므로 따지지 않는다.
    /// </summary>
    private bool ShutsInLarge(Room room, CellRect blocked)
    {
        foreach (var unit in dungeon.UnitsIn(room.Area.Cells()))
        {
            if (unit is not { Side: Side.Dungeon, Definition: { Structure: false, Size.Area: > 1 } }
                || unit.Body.Overlaps(blocked) || !HasWayOut(unit.Body, room))
                continue;
            FloodFromGates(_reached, unit.Definition.Size, room, blocked);
            if (!_reached.Contains(unit.At))
                return true;
        }
        return false;
    }

    /// <summary>
    /// 거기 선 몸이 방의 문이나 계단까지 걸어 나갈 수 있는지. 서 있는 유닛은 비켜 줄 수 있으니 길을 막지 않는 것으로, 짓기로 한 자리는 이미 막힌 것으로 친다.
    /// </summary>
    internal bool HasWayOut(CellRect body, Room room)
    {
        if (_counted != (room, body.Size, dungeon.Version))
        {
            FloodFromGates(_wayOut, body.Size, room, null);
            _counted = (room, body.Size, dungeon.Version);
        }
        return _wayOut.Contains(body.Corner);
    }

    /// <summary>방 안에서 그 칸에 가장 가까운, 걸어 나갈 수 있는 빈자리. 시설과 벽에 둘러싸인 구석은 가까워도 고르지 않는다.</summary>
    internal Cell? NearestWithWayOut(Cell near, CellSize size, Room room) =>
        room.Nearest(near, size, body => dungeon.IsFree(body) && HasWayOut(body, room));

    private bool IsOpen(Cell cell, Room room, CellRect? blocked) =>
        room.Area.Contains(cell) && blocked?.Contains(cell) != true
        && dungeon.StructureAt(cell) is not { Definition.IsWalkable: false } && dungeon.ItemAt(cell) is null;

    private bool IsOpen(CellRect body, Room room, CellRect? blocked)
    {
        foreach (var cell in body.Cells())
        {
            if (!IsOpen(cell, room, blocked))
                return false;
        }
        return true;
    }

    /// <summary>문과 계단 앞에서부터, 그만한 몸을 이끌고 걸어서 닿는 칸을 모두 센다.</summary>
    private void FloodFromGates(HashSet<Cell> reached, CellSize size, Room room, CellRect? blocked)
    {
        var gates = room.Gates.ToList();
        Flood(reached, room.Area.Cells().Where(c => gates.Any(g => g.Overlaps(new CellRect(c, size)))), size, room, blocked);
    }

    /// <summary>방 안에서 그 칸들 가운데 몸이 들어가는 곳부터, 몸을 이끌고 걸어서 닿는 칸을 모두 센다.</summary>
    private void Flood(HashSet<Cell> reached, IEnumerable<Cell> starts, CellSize size, Room room, CellRect? blocked)
    {
        reached.Clear();
        _open.Clear();
        foreach (var start in starts)
            Visit(start);
        while (_open.TryDequeue(out var cell))
        {
            for (var side = Facing.North; side <= Facing.NorthWest; side += 2)
                Visit(cell + side.Step());
        }

        void Visit(Cell cell)
        {
            if (IsOpen(new CellRect(cell, size), room, blocked) && reached.Add(cell))
                _open.Enqueue(cell);
        }
    }
}
