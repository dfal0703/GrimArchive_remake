namespace Grim.Core.World;

public enum JobKind
{
    Build,
    Repair,
    Upgrade,
    Dismantle,
    WidenDoor,
    RebuildDoor,

    /// <summary>부서진 코어를 되살린다</summary>
    Restore,

    /// <summary>다른 곳으로 옮기려고 분해한다</summary>
    TakeApart,

    /// <summary>옮겨 온 시설을 다시 세운다</summary>
    Reinstall,
}

/// <summary>작업자가 찾아가서 하는 일이 걸리는 것. 시설과 문이다.</summary>
public interface IWorkSite
{
    CellRect Area { get; }
    Job? Job { get; set; }
}

/// <summary>한 곳에 걸린 현장 작업 하나.</summary>
/// <param name="kind">일의 종류</param>
/// <param name="work">한 명이 할 때 걸리는 시간(초)</param>
/// <param name="cost">시작할 때 낼 자원. 그때까지는 잡아 두기만 한다</param>
public sealed class Job(JobKind kind, double work, Cost cost)
{
    public JobKind Kind { get; } = kind;
    public double Work { get; } = work;
    public Cost Cost { get; } = cost;
    public double Done { get; internal set; }

    /// <summary>작업자가 도착해 실제로 시작했는지.</summary>
    public bool Started { get; internal set; }

    public double Progress => Work <= 0.0 ? 1.0 : Math.Clamp(Done / Work, 0.0, 1.0);
}

/// <summary>생명 에너지와 영혼 파편으로 적은 값.</summary>
public readonly record struct Cost(double Energy, double Shards = 0.0)
{
    public static readonly Cost Free = new(0.0);

    public static Cost operator *(Cost cost, double times) => new(cost.Energy * times, cost.Shards * times);
}
