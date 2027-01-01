using System.Numerics;

namespace Grim.Core.World;

/// <summary>벽과 문으로 나뉜 방 하나. 0번은 층 하나를 통째로 쓰는 던전 입구다.</summary>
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
    public Floor Floor { get; internal set; } = null!;

    /// <summary>인류가 줄을 서는 던전 입구인지. 몬스터는 들어가지 못하고, 확보하거나 지을 수도 없다.</summary>
    public bool IsHall { get; }

    public bool IsCoreRoom => Definition.Core;
    public IReadOnlyList<Door> Doors => _doors;

    /// <summary>다른 층으로 이어지는 계단이 차지한 칸들. 계단이 없으면 null이다.</summary>
    public CellRect? Stairs { get; internal set; }

    /// <summary>문과 계단의 바로 앞뒤 한 줄. 여기를 막으면 방을 드나들 수 없다.</summary>
    public IEnumerable<CellRect> Gates
    {
        get
        {
            foreach (var door in _doors)
                yield return door.Threshold(1);
            if (Stairs is { } stairs)
                yield return stairs.Thicken(1);
        }
    }

    /// <summary>던전의 유닛이 한 번이라도 들어왔는지.</summary>
    public bool Entered { get; internal set; }

    /// <summary>적을 모두 몰아내고 확보했는지. 아군이 떠나도 풀리지 않는다.</summary>
    public bool IsCleared { get; internal set; }

    /// <summary>방의 주인. 적을 몰아내기 전에는 야생의 것이고, 던전 입구는 인류의 것이다.</summary>
    public Side Owner => IsHall ? Side.Human : IsCleared ? Side.Dungeon : Side.Wild;

    /// <summary>방 안에서 그 칸에 가장 가까운, 조건에 맞는 자리.</summary>
    internal Cell? Nearest(Cell near, CellSize size, Func<CellRect, bool> fits)
    {
        Cell? best = null;
        float bestDistance = float.MaxValue;
        var center = new CellRect(near, size).Center;
        for (int y = Area.Y; y + size.Height <= Area.Bottom; y++)
        {
            for (int x = Area.X; x + size.Width <= Area.Right; x++)
            {
                var body = new CellRect(new Cell(x, y), size);
                float distance = Vector2.DistanceSquared(body.Center, center);
                if (distance < bestDistance && fits(body))
                    (best, bestDistance) = (body.Corner, distance);
            }
        }
        return best;
    }

    internal void Add(Door door) => _doors.Add(door);

    public override string ToString() => Name;
}
