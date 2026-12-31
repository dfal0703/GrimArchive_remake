namespace Grim.Core.World;

/// <summary>한 층. 층끼리는 계단으로만 이어지고, 화면에는 한 번에 한 층만 보인다.</summary>
public sealed class Floor
{
    internal Floor(int number, string name, CellRect area, IReadOnlyList<Room> rooms)
    {
        Number = number;
        Name = name;
        Area = area;
        Rooms = rooms;
    }

    /// <summary>던전 입구가 0이고, 아래로 갈수록 커진다.</summary>
    public int Number { get; }

    public string Name { get; }

    /// <summary>방이 모두 들어가는 네모. 던전 입구의 늘 어두운 바깥은 들지 않는다.</summary>
    public CellRect Area { get; }

    public IReadOnlyList<Room> Rooms { get; }

    public override string ToString() => Name;
}
