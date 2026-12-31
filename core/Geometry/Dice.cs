namespace Grim.Core.Geometry;

/// <summary>
/// 난수. 같은 씨앗이면 .NET의 판이 바뀌어도 늘 같은 순서로 나온다.
/// 봇으로 같은 판을 되풀이해 확인하려면 순서가 바뀌면 안 된다.
/// </summary>
public sealed class Dice(ulong seed)
{
    private ulong _state = seed;

    /// <summary>지금까지 몇 번 굴렸는지를 담은 값. 두 판이 똑같이 흘렀는지 견줄 때 쓴다.</summary>
    internal ulong State => _state;

    /// <summary>0 이상 1 미만.</summary>
    public double Next()
    {
        _state += 0x9E3779B97F4A7C15UL;
        ulong z = _state;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return ((z ^ (z >> 31)) >> 11) * (1.0 / (1UL << 53));
    }

    /// <summary>0 이상 count 미만의 정수.</summary>
    public int Below(int count) => (int)(Next() * count);

    /// <summary>백분율로 적은 확률로 참이 된다.</summary>
    public bool Chance(double percent) => Next() * 100.0 < percent;

    public T Pick<T>(IReadOnlyList<T> items) => items[Below(items.Count)];

    /// <summary>비중에 비례해 하나를 고른 번호. 비중이 모두 0이면 -1이다.</summary>
    public int Weighted(IReadOnlyList<double> weights)
    {
        double total = weights.Sum();
        if (total <= 0.0)
            return -1;
        double roll = Next() * total;
        int last = -1;
        for (int i = 0; i < weights.Count; i++)
        {
            if (weights[i] <= 0.0)
                continue;
            last = i;
            roll -= weights[i];
            if (roll < 0.0)
                return i;
        }
        return last;
    }
}
