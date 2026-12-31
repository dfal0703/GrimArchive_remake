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

/// <param name="Hall">인류가 드나드는 바깥 통로. 몬스터는 들어가지 못한다</param>
/// <param name="Entrance">통로와 첫 방을 잇는, 문이 없는 입구</param>
/// <param name="Exit">인류가 나타나고 사라지는 칸들</param>
public sealed record FloorDefinition(
    string Id,
    string Name,
    int Width,
    int Height,
    CellRect Hall,
    CellRect Exit,
    DoorDefinition Entrance,
    IReadOnlyList<RoomDefinition> Rooms,
    IReadOnlyList<DoorDefinition> Doors,
    IReadOnlyList<StructurePlacement> Structures,
    IReadOnlyList<UnitPlacement> Units,
    IReadOnlyList<WildProduction> WildProductions);
