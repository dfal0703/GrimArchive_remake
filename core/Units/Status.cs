namespace Grim.Core.Units;

/// <summary>걸려 있는 상태 하나. 같은 종류를 다시 걸면 남은 시간과 세기가 새 값으로 바뀐다.</summary>
public sealed class Status(StatusKind kind, double seconds, double value, Unit? source)
{
    public StatusKind Kind { get; } = kind;
    public double Remaining { get; internal set; } = seconds;
    public double Duration { get; internal set; } = seconds;
    public double Value { get; internal set; } = value;

    /// <summary>건 유닛. 도발이면 이 유닛만 공격하게 된다.</summary>
    public Unit? Source { get; internal set; } = source;

    /// <summary>다음 피해까지 쌓인 시간(초). 독에만 쓴다.</summary>
    internal double Tick { get; set; }
}
