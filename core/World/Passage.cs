namespace Grim.Core.World;

/// <summary>무언가를 놓아도 방 안의 길이 끊기지 않는지 따지는 일.</summary>
internal sealed class Passage(Dungeon dungeon)
{
    private readonly Queue<Cell> _open = new();
    private readonly HashSet<Cell> _reached = [];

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
        Flood(start, room, blocked);
        bool IsReachable(CellRect area) => area.Grow(1).Cells().Any(_reached.Contains);
        if (!gates.All(gate => gate.Any(_reached.Contains))
            || (needsAccess && !IsReachable(blocked))
            || dungeon.Structures.Any(s => s.Room == room && !s.Definition.IsWalkable && s.Definition.Kind != StructureKind.Wall && !IsReachable(s.Area)))
            return false;

        var cutOff = room.Area.Cells().Where(c => dungeon.UnitAt(c) is not null && !blocked.Contains(c) && !_reached.Contains(c)).ToList();
        if (cutOff.Count == 0)
            return true;
        // 그 전부터 갇혀 있던 유닛 때문에 안 된다고 하지는 않는다.
        Flood(start, room, null);
        return !cutOff.Any(_reached.Contains);
    }

    private bool IsOpen(Cell cell, Room room, CellRect? blocked) =>
        room.Area.Contains(cell) && blocked?.Contains(cell) != true
        && dungeon.StructureAt(cell) is not { Definition.IsWalkable: false } && dungeon.ItemAt(cell) is null;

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
}
