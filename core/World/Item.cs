using Grim.Core.Units;

namespace Grim.Core.World;

public enum ItemKind
{
    /// <summary>시체. 1×1칸보다 큰 몬스터는 몫으로 나눠 든다</summary>
    Corpse,

    /// <summary>부서진 시설에서 나온 조각</summary>
    Salvage,

    /// <summary>인류가 노리는 유물</summary>
    Relic,

    /// <summary>파괴된 코어의 잔해</summary>
    CoreShard,

    /// <summary>파괴된 코어에 결합해 던전의 제어를 빼앗는 인류의 장치. 던전 밖에서 들고 온다</summary>
    Device,

    /// <summary>옮기려고 분해한 시설</summary>
    Pack,
}

/// <summary>바닥에 놓이거나 누군가 든 물건. 바닥에 있으면 그 칸을 막고, 한 칸에 여럿이 겹쳐 쌓일 수 있다.</summary>
public sealed class Item
{
    private Unit? _claimedBy;

    internal Item(int id, ItemKind kind, double load)
    {
        Id = id;
        Kind = kind;
        Load = load;
    }

    public int Id { get; }
    public ItemKind Kind { get; }

    /// <summary>드는 데 필요한 몫. 인류 한 명은 셋까지 든다.</summary>
    public double Load { get; }

    /// <summary>시체의 주인.</summary>
    public UnitDefinition? Of { get; init; }

    /// <summary>시체의 주인이 살아서 속했던 진영.</summary>
    public Side Side { get; init; }

    /// <summary>조각이 나온 시설.</summary>
    public StructureDefinition? From { get; init; }

    /// <summary>분해해 둔 시설.</summary>
    public Structure? Packed { get; init; }

    /// <summary>시체 한 구 가운데 이 물건이 차지하는 비율. 정제할 때 이만큼만 얻는다.</summary>
    public double Share { get; init; } = 1.0;

    /// <summary>누구의 시체였는지. 같은 파티원의 시체를 알아보는 데 쓴다.</summary>
    public Unit? Body { get; init; }

    /// <summary>놓인 칸. 누가 들고 있거나 시설에 들어 있으면 null이다.</summary>
    public Cell? At { get; internal set; }

    /// <summary>시체가 짓밟혀 상한 정도(0~1). 다 상하면 사라져 거둘 수 없다. 시설의 조각이나 유물은 상하지 않는다.</summary>
    public double Ruin { get; internal set; }

    /// <summary>같은 칸에서 이 물건 바로 밑에 깔린 물건.</summary>
    internal Item? Below { get; set; }

    /// <summary>가지러 오는 중인 유닛. 둘이 같은 것을 가지러 가지 않게 한다. 그 유닛이 다른 일을 하러 갔으면 null이다.</summary>
    public Unit? ClaimedBy
    {
        get => _claimedBy is { IsAlive: true } unit && unit.IsFetching(this) ? unit : null;
        internal set => _claimedBy = value;
    }
}
