using System.Numerics;

namespace Grim.Core.Geometry;

/// <summary>여덟 방향. 북쪽에서 시작해 시계 방향으로 돈다.</summary>
public enum Facing
{
    North,
    NorthEast,
    East,
    SouthEast,
    South,
    SouthWest,
    West,
    NorthWest,
}

public static class Facings
{
    private static readonly Cell[] Steps =
        [new(0, -1), new(1, -1), new(1, 0), new(1, 1), new(0, 1), new(-1, 1), new(-1, 0), new(-1, -1)];

    /// <summary>북쪽부터 시계 방향으로 여덟 방향.</summary>
    public static ReadOnlySpan<Facing> All =>
        [Facing.North, Facing.NorthEast, Facing.East, Facing.SouthEast, Facing.South, Facing.SouthWest, Facing.West, Facing.NorthWest];

    /// <summary>그쪽으로 한 칸 움직이는 걸음.</summary>
    public static Cell Step(this Facing facing) => Steps[(int)facing];

    public static bool IsDiagonal(this Facing facing) => ((int)facing & 1) == 1;

    public static Facing Turn(this Facing facing, int eighths) => (Facing)(((int)facing + eighths % 8 + 8) % 8);

    /// <summary>방향을 라디안으로. 동쪽이 0이고 시계 방향(화면에서 아래쪽)으로 커진다.</summary>
    public static float Angle(this Facing facing) => ((int)facing - 2) * MathF.PI / 4f;

    /// <summary>벡터에 가장 가까운 방향. 길이가 0이면 null이다.</summary>
    public static Facing? Of(Vector2 delta)
    {
        if (delta.LengthSquared() < 1e-6f)
            return null;
        int eighths = (int)MathF.Round(MathF.Atan2(delta.Y, delta.X) / (MathF.PI / 4f));
        return Facing.East.Turn(eighths);
    }

    /// <summary>두 각도의 차이(0~π).</summary>
    public static float AngleBetween(float a, float b)
    {
        float gap = MathF.Abs(a - b) % MathF.Tau;
        return gap > MathF.PI ? MathF.Tau - gap : gap;
    }
}
