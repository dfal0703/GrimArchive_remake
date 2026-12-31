namespace Grim.Core.World;

/// <summary>벽과 문으로 나뉜 방 하나. 0번은 인류가 드나드는 바깥 통로다.</summary>
public sealed class Room
{
    private readonly List<Door> _doors = [];

    internal Room(int index, RoomDefinition definition, bool isHall = false)
    {
        Index = index;
        Definition = definition;
        IsHall = isHall;
    }

    public int Index { get; }
    public RoomDefinition Definition { get; }
    public string Name => Definition.Name;
    public CellRect Area => Definition.Area;
    public bool IsHall { get; }
    public bool IsCoreRoom => Definition.Core;
    public IReadOnlyList<Door> Doors => _doors;

    /// <summary>던전의 유닛이 한 번이라도 들어왔는지.</summary>
    public bool Entered { get; internal set; }

    /// <summary>적을 모두 몰아내고 확보했는지. 아군이 떠나도 풀리지 않는다.</summary>
    public bool IsCleared { get; internal set; }

    internal void Add(Door door) => _doors.Add(door);

    public override string ToString() => Name;
}
