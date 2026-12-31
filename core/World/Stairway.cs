namespace Grim.Core.World;

/// <summary>계단의 한쪽 끝.</summary>
/// <param name="Area">계단이 차지한 칸들. 벽처럼 단단해서 밟을 수도, 너머를 볼 수도 없다</param>
public readonly record struct StairEnd(Room Room, CellRect Area);

/// <summary>두 층을 잇는 계단. 한쪽 끝에 맞닿아 선 사람이 다른 쪽 끝의 곁에 나타난다. 인류만 쓴다.</summary>
public sealed class Stairway
{
    internal Stairway(StairEnd upper, StairEnd lower)
    {
        Upper = upper;
        Lower = lower;
    }

    /// <summary>위층에서 내려가는 쪽.</summary>
    public StairEnd Upper { get; }

    /// <summary>아래층에서 올라가는 쪽.</summary>
    public StairEnd Lower { get; }

    /// <summary>그 층에 있는 쪽.</summary>
    public StairEnd On(Floor floor) => floor == Upper.Room.Floor ? Upper : Lower;

    /// <summary>그 층에서 건너가면 나오는 쪽.</summary>
    public StairEnd Beyond(Floor floor) => floor == Upper.Room.Floor ? Lower : Upper;
}
