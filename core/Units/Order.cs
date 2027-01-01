using Grim.Core.World;

namespace Grim.Core.Units;

/// <summary>플레이어가 내린 명령. 끝나거나 새 명령이 올 때까지 남는다.</summary>
public abstract record Order
{
    /// <summary>잠깐 다녀오는 일인지. 머무는 방은 그대로이고, 마치면 그 방으로 돌아온다.</summary>
    public bool IsErrand => this is BuildOrder or CollectOrder;
}

/// <summary>그 자리로 간다. 가는 길에 맞아도 멈추지 않는다.</summary>
/// <param name="Room">가려는 방</param>
/// <param name="Facing">다 가서 바라볼 쪽</param>
/// <param name="PlaceFirst">가려는 방에서 싸움이 나도 자리부터 잡는다</param>
public sealed record MoveOrder(Cell Cell, Room Room, Facing? Facing = null, bool PlaceFirst = false) : Order;

/// <summary>적 하나를 쫓아가 공격한다.</summary>
public sealed record AttackOrder(Unit Target) : Order;

/// <summary>남의 문에 붙어 부서질 때까지 두드린다.</summary>
public sealed record BreakOrder(Door Door) : Order;

/// <summary>찾아가 짓거나 고치거나 허문다.</summary>
public sealed record BuildOrder(IWorkSite Site) : Order;

/// <summary>시설 안에 들어가 일한다.</summary>
public sealed record WorkOrder(Structure Structure) : Order;

/// <summary>바닥의 물건을 거둔다. 시체는 정제 시설로 나르고, 그 방에 남은 시체가 있으면 이어서 거둔다.</summary>
/// <param name="Room">물건을 처음 거두러 간 방</param>
public sealed record CollectOrder(Item Item, Room Room) : Order;

/// <summary>지켜야 할 자리와 바라볼 방향.</summary>
public readonly record struct Post(Cell Cell, Facing Facing);
