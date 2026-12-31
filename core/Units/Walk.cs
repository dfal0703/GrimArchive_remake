using System.Numerics;
using Grim.Core.World;

namespace Grim.Core.Units;

/// <summary>칸에서 칸으로 걷는 상태. 걷는 동안에는 떠나는 칸과 들어서는 칸을 함께 차지한다.</summary>
public sealed class Walk
{
    /// <summary>비스듬한 걸음의 길이(칸).</summary>
    internal const double Diagonal = 1.4142135f;

    /// <summary>아군에게 막혀 이만큼 서 있었으면 다른 적을 찾거나 다른 길을 뚫는다(초).</summary>
    private const double StuckSeconds = 1.0;

    /// <summary>앞으로 밟을 칸들.</summary>
    internal List<Cell> Path { get; } = [];

    /// <summary>지금 향하는 목표. 길을 다시 찾을 때 쓴다.</summary>
    internal PathGoal? Goal { get; set; }

    /// <summary>길을 찾을 때 지킨 규칙.</summary>
    internal WalkRules Rules { get; set; }

    /// <summary>길을 찾던 때의 던전. 그 뒤 벽이나 문이 바뀌었으면 다시 찾는다.</summary>
    internal int Version { get; set; }

    /// <summary>지금 걸음을 떼는 중이면 떠나는 칸.</summary>
    public Cell? From { get; internal set; }

    /// <summary>지금 걸음을 떼는 중이면 들어서는 칸.</summary>
    public Cell Next { get; internal set; }

    /// <summary>마지막으로 떠난 칸과 그때.</summary>
    internal (Cell Cell, double Time)? Left { get; set; }

    /// <summary>지금 걸음에서 나아간 비율(0~1).</summary>
    public double Progress { get; internal set; }

    /// <summary>지금 걸음의 길이(칸).</summary>
    internal double Length { get; set; } = 1.0;

    /// <summary>지금까지 뗀 걸음 수.</summary>
    internal int Steps { get; set; }

    /// <summary>지금 걷는 빠르기(칸/초). 멈춰 있다가 걷기 시작하면 조금씩 붙는다.</summary>
    public double Speed { get; internal set; }

    /// <summary>앞이 막혀 서 있는 시간(초).</summary>
    public double Blocked { get; internal set; }

    internal bool IsStuck => Blocked > StuckSeconds;

    /// <summary>길을 찾지 못한 목표들과, 다시 찾아볼 때.</summary>
    internal List<(PathGoal Goal, WalkRules Rules, int Version, double Until)> DeadEnds { get; } = [];

    /// <summary>찾아 보니 길이 없던 마지막 때.</summary>
    internal double LostAt { get; set; } = double.NegativeInfinity;

    /// <summary>마주 오는 아군에게 길을 내주고 기다리는 때까지.</summary>
    internal double YieldUntil { get; set; }

    /// <summary>이 걸음을 빠르게 하는 배율. 추격이나 도주에 쓴다.</summary>
    internal double Haste { get; set; } = 1.0;

    /// <summary>미끄러지듯 한 번에 옮겨지는 중이면 그 시작 자리. 회피와 밀려남에 쓴다.</summary>
    internal Vector2? Slide { get; set; }

    internal double SlideSeconds { get; set; }

    internal double SlideElapsed { get; set; }

    public bool IsStepping => From is not null;

    /// <summary>걷는 중이거나 아직 밟을 칸이 남았는지.</summary>
    public bool IsMoving => IsStepping || Path.Count > 0;

    /// <summary>한 걸음의 길이(칸).</summary>
    internal static double LengthOf(Cell step) => step.X != 0 && step.Y != 0 ? Diagonal : 1.0;

    /// <summary>마주 오는 아군에게 길을 내주는 중인지.</summary>
    internal bool IsYielding(double time) => time < YieldUntil;

    /// <summary>찾은 길을 따라 걷기 시작한다.</summary>
    /// <param name="version">길을 찾던 때의 던전</param>
    internal void Follow(PathGoal goal, WalkRules rules, List<Cell> path, int version)
    {
        Goal = goal;
        Rules = rules;
        Version = version;
        Path.Clear();
        Path.AddRange(path);
    }

    /// <summary>걸음을 마치면 멈춘다.</summary>
    internal void Halt()
    {
        Path.Clear();
        Goal = null;
        Blocked = 0.0;
    }
}
