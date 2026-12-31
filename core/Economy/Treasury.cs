using Grim.Core.World;

namespace Grim.Core.Economy;

/// <summary>
/// 생명 에너지와 영혼 파편. 예약한 일에 쓸 자원은 미리 잡아 두고, 그 일을 실제로 시작할 때 낸다.
/// </summary>
public sealed class Treasury(Cost initial)
{
    public Cost Stock { get; private set; } = initial;

    /// <summary>아직 시작하지 않은 일을 위해 잡아 둔 양.</summary>
    public Cost Held { get; private set; }

    public Cost Available => new(Stock.Energy - Held.Energy, Stock.Shards - Held.Shards);

    /// <summary>지금까지 벌어들인 양. 돌려받은 것은 세지 않는다.</summary>
    public Cost Earned { get; private set; }

    public bool CanAfford(Cost cost) => Check(cost) is null;

    /// <summary>그만큼 쓸 수 없으면 무엇이 모자란지. 쓸 수 있으면 null이다.</summary>
    public Refusal? Check(Cost cost) =>
        Available.Energy < cost.Energy - 1e-6 ? Refusal.NotEnoughEnergy
        : Available.Shards < cost.Shards - 1e-6 ? Refusal.NotEnoughShards
        : null;

    internal void Hold(Cost cost) => Held = new(Held.Energy + cost.Energy, Held.Shards + cost.Shards);

    internal void Free(Cost cost) => Held = new(Math.Max(0.0, Held.Energy - cost.Energy), Math.Max(0.0, Held.Shards - cost.Shards));

    /// <summary>잡아 둔 자원을 낸다.</summary>
    internal void PayHeld(Cost cost)
    {
        Free(cost);
        Stock = new(Stock.Energy - cost.Energy, Stock.Shards - cost.Shards);
    }

    /// <summary>쓸 수 있는 양을 그만큼으로 맞춘다. 잡아 둔 것은 그대로 두어, 걸어 둔 일이 어긋나지 않는다.</summary>
    internal void SetAvailable(Cost amount) =>
        Stock = new(Held.Energy + Math.Max(0.0, amount.Energy), Held.Shards + Math.Max(0.0, amount.Shards));

    internal void Refund(Cost cost) => Stock = new(Stock.Energy + cost.Energy, Stock.Shards + cost.Shards);

    internal void Earn(Cost cost)
    {
        Refund(cost);
        Earned = new(Earned.Energy + cost.Energy, Earned.Shards + cost.Shards);
    }
}
