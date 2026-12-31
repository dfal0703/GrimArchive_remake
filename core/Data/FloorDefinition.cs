namespace Grim.Core.Data;

/// <param name="Capacity">함께 머물 수 있는 아군의 수</param>
/// <param name="Unlocks">방을 확보하면 지을 수 있게 되는 시설 id. 그 방에 놓인 시설은 적지 않아도 풀린다</param>
public sealed record RoomDefinition(
    string Id, string Name, CellRect Area, int Capacity, bool Core = false, IReadOnlyList<string>? Unlocks = null);

/// <summary>두 방을 잇는 문. 방 사이 벽 한 줄을 뚫은 자리다.</summary>
public sealed record DoorDefinition(CellRect Area, string From, string To);

/// <summary>처음부터 놓인 시설. 방이 확보되기 전에는 야생의 것이다.</summary>
public sealed record StructurePlacement(string Structure, Cell At, Facing Facing = Facing.South, string? Id = null);

/// <summary>처음부터 있는 유닛.</summary>
public sealed record UnitPlacement(string Unit, Cell At, Facing Facing, Side Side = Side.Wild);

/// <summary>야생 생산 시설이 방을 열기 전부터 만들고 있는 유닛.</summary>
public sealed record WildProduction(string Structure, string Unit, double Seconds);

/// <summary>던전 입구. 인류가 1층으로 내려가기 전에 줄을 서는 층이다. 몬스터는 올라가지 못한다.</summary>
/// <param name="Outside">던전 밖으로 치는 왼쪽 끝. 늘 어둠에 덮여 있고, 인류는 여기서 나타나고 여기로 걸어 나간다</param>
/// <param name="Stairs">1층으로 내려가는 계단이 차지한 칸들</param>
public sealed record HallDefinition(CellRect Area, CellRect Outside, CellRect Stairs)
{
    /// <summary>어둠에 덮이지 않은 칸들.</summary>
    public CellRect Inside => new(Outside.Right, Area.Y, Area.Right - Outside.Right, Area.Height);
}

/// <summary>던전 입구로 올라가는 계단. 그 방의 벽 한 줄에 박혀 있다.</summary>
public sealed record EntranceDefinition(string Room, CellRect Area);

public sealed record FloorDefinition(
    string Id,
    string Name,
    int Width,
    int Height,
    HallDefinition Hall,
    EntranceDefinition Entrance,
    IReadOnlyList<RoomDefinition> Rooms,
    IReadOnlyList<DoorDefinition> Doors,
    IReadOnlyList<StructurePlacement> Structures,
    IReadOnlyList<UnitPlacement> Units,
    IReadOnlyList<WildProduction> WildProductions);
