using Grim.Core.Units;

namespace Grim.Core.Economy;

/// <summary>몬스터가 안에 들어가 일하는 곳. 들어간 몬스터는 모습이 보이지 않는다.</summary>
public sealed class Workplace(int capacity)
{
    /// <summary>함께 일할 때 두 번째 사람부터 덜 보태는 정도.</summary>
    private static readonly double[] Share = [1.0, 0.7, 0.5, 0.3];

    public int Capacity { get; } = capacity;

    internal List<Unit> Crew { get; } = [];

    public IReadOnlyList<Unit> Workers => Crew;

    /// <summary>지금 하는 일의 진행도(0~1).</summary>
    public double Progress { get; internal set; }

    /// <summary>여럿이 함께 일하는 빠르기. 한 명이면 1이다.</summary>
    public static double TeamSpeed(IEnumerable<double> speeds) =>
        speeds.OrderDescending().Take(Share.Length).Select((speed, i) => speed * Share[i]).Sum();
}

/// <summary>시체를 보관하고 하나씩 정제하는 곳.</summary>
public sealed class Refinery(int capacity)
{
    public int Capacity { get; } = capacity;

    internal List<World.Item> Bodies { get; } = [];

    /// <summary>보관 중인 시체. 맨 앞이 지금 정제하는 것이다.</summary>
    public IReadOnlyList<World.Item> Stored => Bodies;

    /// <summary>보관 중인 양(구). 나눠 든 몫은 그 비율만큼만 센다.</summary>
    public double Used => Bodies.Sum(b => b.Share);

    public double Progress { get; internal set; }
}
