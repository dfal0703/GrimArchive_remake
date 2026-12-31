namespace Grim.Core.World;

/// <summary>두 방 사이의 문. 부서져도 뚫린 자리는 남아, 같은 자리에 다시 세울 수 있다.</summary>
public sealed class Door : IWorkSite
{
    internal Door(int id, CellRect area, Room a, Room b, double health, Side owner)
    {
        Id = id;
        Area = area;
        A = a;
        B = b;
        MaxHealth = health;
        Health = health;
        Owner = owner;
    }

    public int Id { get; }
    public CellRect Area { get; private set; }
    public Room A { get; }
    public Room B { get; }

    /// <summary>
    /// 이 문을 여닫는 쪽. 양쪽 방을 누가 차지하든 바뀌지 않는다. 남의 문은 부순 뒤 그 자리에 다시 세워야 제 것이 된다.
    /// </summary>
    public Side Owner { get; internal set; }

    /// <summary>위아래로 지나는 문인지. 거짓이면 왼쪽과 오른쪽을 잇는다.</summary>
    public bool IsVertical => Area.Width >= Area.Height;

    public double Health { get; internal set; }
    public double MaxHealth { get; internal set; }
    public bool IsStanding => Health > 0.0;
    public bool IsOpen { get; internal set; }

    public bool IsWidened { get; private set; }
    public Job? Job { get; set; }

    /// <summary>마지막으로 맞은 때.</summary>
    public double LastStruck { get; internal set; } = double.NegativeInfinity;

    /// <summary>길과 시야와 소리를 막는지.</summary>
    public bool IsShut => IsStanding && !IsOpen;

    public Room Other(Room room) => room == A ? B : A;

    public bool Joins(Room room) => room == A || room == B;

    /// <summary>문의 앞뒤로 그만큼의 줄. 여기에 몸이 있으면 문을 닫지 못한다.</summary>
    public CellRect Threshold(int rows) => Area.Thicken(rows);

    internal void Widen(CellRect area, double healthScale)
    {
        Area = area;
        IsWidened = true;
        MaxHealth *= healthScale;
        Health *= healthScale;
    }
}
