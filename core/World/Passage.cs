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

    /// <summary>따져 볼 방의 모습. 아무것도 적지 않으면 지금 그대로다.</summary>
    /// <param name="Blocked">막아 보는 칸들</param>
    /// <param name="Without">없는 것으로 치는 시설. 옮길 자리를 볼 때, 옮기려는 시설과 그 분해물이다</param>
    /// <param name="Settled">벌써 새 자리로 옮겨 간 것으로 치는 시설들</param>
    private readonly record struct Layout(CellRect? Blocked = null, Structure? Without = null, IReadOnlyList<Structure>? Settled = null)
    {
        /// <summary>그 시설이 서 있는 방과 차지한 칸. 어디에도 없는 것으로 치면 null이다.</summary>
        public (Room Room, CellRect Area)? PlaceOf(Structure structure) =>
            structure == Without || structure.IsAway ? null
            : Settled?.Contains(structure) == true && structure.Move!.Target is { } target ? (target.Room, target.Area)
            : (structure.Room, structure.Area);

        /// <summary>지금은 비었어도 막히는 것으로 치는 칸에 걸치는지.</summary>
        public bool Blocks(CellRect area) => Blocked?.Overlaps(area) == true
            || Settled?.Any(s => !s.Definition.IsWalkable && s.Move!.Target is { } target && target.Area.Overlaps(area)) == true;
    }

    /// <summary>
    /// 방 안의 그 칸들을 막아도 문과 계단 사이를 다닐 수 있고, 시설마다 다가설 수 있고, 갇히는 유닛이 없는지.
    /// 시설을 지을 때와 시체를 놓을 때 확인해, 아무도 지나지 못하는 방이 생기지 않게 한다.
    /// 그 방에 옮기기로 한 시설이 있으면, 지금뿐 아니라 그 시설이 새 자리에 선 뒤에도 그런지 본다.
    /// </summary>
    /// <param name="needsAccess">막는 그 자리에도 다가설 수 있어야 하는지</param>
    /// <param name="moving">그 칸들로 옮기려는 시설. 지금 있는 자리는 비는 것으로 친다</param>
    internal bool KeepsOpen(Room room, CellRect blocked, bool needsAccess = false, Structure? moving = null)
    {
        if (!room.Gates.Any())
            return true;
        var layout = new Layout(blocked, moving);
        if (!Holds(layout))
            return false;
        var leaving = dungeon.Structures.Where(s => s != moving && s.Move is { Stage: MoveStage.TakingApart }).ToList();
        return leaving.Count == 0 || Holds(layout with { Settled = leaving });

        bool Holds(Layout layout) => IsJoined(room, layout) && (!needsAccess || IsReachable(blocked)) && !CutsOff(room, layout) && !ShutsInLarge(room, layout);
    }

    /// <summary>지금 그 방의 문과 계단 사이를 다닐 수 있고 시설마다 다가설 수 있는지. 짓기로 한 자리는 이미 막힌 것으로 친다.</summary>
    internal bool IsJoined(Room room) => IsJoined(room, default);

    /// <summary>걸어서 닿는 칸은 <see cref="_reached"/>에 남는다.</summary>
    private bool IsJoined(Room room, Layout layout)
    {
        var gates = room.Gates.Select(g => g.Cells().Where(room.Area.Contains).ToList()).ToList();
        if (gates.Any(gate => !gate.Any(c => IsOpen(c, room, layout))))
            return false;
        Flood(_reached, [gates[0].First(c => IsOpen(c, room, layout))], OneCell, room, layout);
        return gates.All(gate => gate.Any(_reached.Contains))
            && !dungeon.Structures.Any(s => !s.Definition.IsWalkable && s.Definition.Kind != StructureKind.Wall
                && layout.PlaceOf(s) is { } place && place.Room == room && !IsReachable(place.Area));
    }

    /// <summary>방금 센 칸 가운데 그 자리에 맞닿은 것이 있는지.</summary>
    private bool IsReachable(CellRect area) => area.Grow(1).Cells().Any(_reached.Contains);

    /// <summary>지금은 걸어 나갈 수 있는데 그러지 못하게 되는 유닛이 있는지. 막힐 칸 위에 선 유닛은 비켜설 것이므로 세지 않는다.</summary>
    private bool CutsOff(Room room, Layout layout)
    {
        var cutOff = room.Area.Cells()
            .Where(c => dungeon.UnitAt(c) is not null && !layout.Blocks(c.ToRect()) && !_reached.Contains(c)).ToList();
        if (cutOff.Count == 0)
            return false;
        // 그 전부터 갇혀 있던 유닛 때문에 안 된다고 하지는 않는다.
        FloodFromGates(_reached, OneCell, room, default);
        return cutOff.Any(_reached.Contains);
    }

    /// <summary>
    /// 몸이 한 칸보다 큰 아군이 갇히는지. 칸으로만 이어 보면 그 몸이 지나지 못할 좁은 길도 길로 친다. 야생의 유닛은 길을 막은 것을 부수고 나오므로 따지지 않는다.
    /// </summary>
    private bool ShutsInLarge(Room room, Layout layout)
    {
        foreach (var unit in dungeon.UnitsIn(room.Area.Cells()))
        {
            if (unit is not { Side: Side.Dungeon, Definition: { Structure: false, Size.Area: > 1 } }
                || layout.Blocks(unit.Body) || !HasWayOut(unit.Body, room))
                continue;
            FloodFromGates(_reached, unit.Definition.Size, room, layout);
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
            FloodFromGates(_wayOut, body.Size, room, default);
            _counted = (room, body.Size, dungeon.Version);
        }
        return _wayOut.Contains(body.Corner);
    }

    /// <summary>방 안에서 그 칸에 가장 가까운, 걸어 나갈 수 있는 빈자리. 시설과 벽에 둘러싸인 구석은 가까워도 고르지 않는다.</summary>
    internal Cell? NearestWithWayOut(Cell near, CellSize size, Room room) =>
        room.Nearest(near, size, body => dungeon.IsFree(body) && HasWayOut(body, room));

    private bool IsOpen(Cell cell, Room room, Layout layout)
    {
        if (!room.Area.Contains(cell) || layout.Blocks(cell.ToRect()))
            return false;
        if (dungeon.ItemAt(cell) is { } item && (item.Below is not null || item.Packed is null || item.Packed != layout.Without))
            return false;
        return dungeon.StructureAt(cell) is not { Definition.IsWalkable: false } structure
            || layout.PlaceOf(structure) is not { } place || !place.Area.Contains(cell);
    }

    private bool IsOpen(CellRect body, Room room, Layout layout)
    {
        foreach (var cell in body.Cells())
        {
            if (!IsOpen(cell, room, layout))
                return false;
        }
        return true;
    }

    /// <summary>문과 계단 앞에서부터, 그만한 몸을 이끌고 걸어서 닿는 칸을 모두 센다.</summary>
    private void FloodFromGates(HashSet<Cell> reached, CellSize size, Room room, Layout layout)
    {
        var gates = room.Gates.ToList();
        Flood(reached, room.Area.Cells().Where(c => gates.Any(g => g.Overlaps(new CellRect(c, size)))), size, room, layout);
    }

    /// <summary>방 안에서 그 칸들 가운데 몸이 들어가는 곳부터, 몸을 이끌고 걸어서 닿는 칸을 모두 센다.</summary>
    private void Flood(HashSet<Cell> reached, IEnumerable<Cell> starts, CellSize size, Room room, Layout layout)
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
            if (IsOpen(new CellRect(cell, size), room, layout) && reached.Add(cell))
                _open.Enqueue(cell);
        }
    }
}
