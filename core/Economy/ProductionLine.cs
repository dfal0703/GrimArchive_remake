using Grim.Core.World;

namespace Grim.Core.Economy;

/// <summary>만들기로 한 유닛 한 줄.</summary>
public sealed class ProductionOrder(UnitDefinition unit, int count, Cost each)
{
    public UnitDefinition Unit { get; } = unit;

    /// <summary>아직 시작하지 않은 수.</summary>
    public int Left { get; internal set; } = count;

    /// <summary>한 기에 드는 자원. 예약할 때의 값을 끝까지 쓴다.</summary>
    public Cost Each { get; } = each;
}

/// <summary>생산 시설 하나가 유닛을 한 기씩 차례로 만드는 줄.</summary>
public sealed class ProductionLine
{
    internal List<ProductionOrder> Waiting { get; } = [];

    public IReadOnlyList<ProductionOrder> Orders => Waiting;

    /// <summary>지금 만드는 유닛.</summary>
    public UnitDefinition? Current { get; internal set; }

    /// <summary>지금 만드는 유닛에 낸 자원. 그만두면 돌려받는다.</summary>
    internal Cost Paid { get; set; }

    internal double Seconds { get; set; }

    internal double Elapsed { get; set; }

    public double Progress => Current is null || Seconds <= 0.0 ? 0.0 : Math.Clamp(Elapsed / Seconds, 0.0, 1.0);

    /// <summary>다 만들었는데 나올 자리나 정원이 없어 기다리는지.</summary>
    public bool IsStuck { get; internal set; }

    internal void Clear()
    {
        Current = null;
        Paid = Cost.Free;
        Elapsed = 0.0;
        Seconds = 0.0;
        IsStuck = false;
    }
}
