using Grim.Core.Units;

namespace Grim.Core.World;

/// <summary>시설이 차지하는 칸과 바라보는 쪽, 그 칸이 있는 방.</summary>
public readonly record struct Spot(CellRect Area, Facing Facing, Room Room);

/// <summary>시설을 옮기는 일의 단계.</summary>
public enum MoveStage
{
    /// <summary>제자리에 선 시설을 분해한다. 작업자가 아직 오는 중일 때도 든다</summary>
    TakingApart,

    /// <summary>분해한 것을 누가 들고 가거나 바닥에 내려놓았다. 시설은 아무 칸도 막지 않는다</summary>
    Packed,

    /// <summary>새 자리에 다시 세운다. 그 자리를 모두 차지하고, 부서질 수 있다</summary>
    Raising,
}

/// <summary>시설을 옮기는 일. 옮기기로 한 때부터 새 자리에 다 세울 때까지 남는다.</summary>
public sealed class Relocation
{
    internal Relocation(Spot target, Job? building)
    {
        Target = target;
        Building = building;
    }

    public MoveStage Stage { get; internal set; }

    /// <summary>새로 설 자리. 분해한 뒤에 옮기기를 그만두어 갈 곳이 없으면 null이다.</summary>
    public Spot? Target { get; internal set; }

    /// <summary>다 짓지 않은 시설을 옮기는 것이면, 다시 세운 뒤에 이어서 할 건설. 낸 자원과 지은 만큼이 그대로 남아 있다.</summary>
    public Job? Building { get; }

    /// <summary>분해해 둔 물건. 분해하기 전이나 다시 세우는 동안에는 없다.</summary>
    public Item? Pack { get; internal set; }

    /// <summary>방어 건물이면 분해하기 전에 싸우던 몸. 남은 쿨타임과 마나를 새로 세운 몸에 물려준다.</summary>
    internal Unit? Turret { get; set; }
}
