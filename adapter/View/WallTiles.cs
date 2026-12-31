using Raylib_cs;

namespace Grim.Adapter.View;

/// <summary>
/// 벽 그림에서 이웃한 벽의 모양에 맞는 조각을 고른다. 그림은 한 줄에 열두 칸씩 네 줄이고,
/// 칸마다 어느 쪽으로 벽이 이어지는지를 아홉 자리 비트로 적은 것이 Masks다.
/// </summary>
internal static class WallTiles
{
    private const int Columns = 12;

    /// <summary>한 칸은 36픽셀이다. 그림 32픽셀 둘레에 번짐을 막는 여백이 2픽셀씩 있다.</summary>
    private const int Cell = 36;

    /// <summary>그림의 맨 바깥 한 줄은 흰 선이라, 여백과 함께 잘라 낸다.</summary>
    private const int Trim = 3;

    private static readonly int[] Masks =
    [
        50, 58, 26, 18, 504, 248, 190, 191, 187, 62, 59, 440,
        178, 186, 154, 146, 27, 0, 434, 510, 255, 443, 254, 63,
        176, 184, 152, 144, 218, 54, 155, 438, 511, 251, 446, 507,
        48, 56, 24, 16, 182, 447, 219, 432, 506, 250, 442, 216,
    ];

    private static readonly Dictionary<int, int> Index = Masks.Select((mask, i) => (mask, i)).ToDictionary(p => p.mask, p => p.i);

    /// <param name="isWall">그 칸 기준으로 (dx, dy)만큼 떨어진 곳이 벽인지</param>
    public static int Pick(Func<int, int, bool> isWall)
    {
        bool south = isWall(0, 1);
        bool west = isWall(-1, 0);
        bool east = isWall(1, 0);
        bool north = isWall(0, -1);
        int mask = 16;
        mask |= south ? 2 : 0;
        mask |= west ? 8 : 0;
        mask |= east ? 32 : 0;
        mask |= north ? 128 : 0;
        // 모서리는 그 양옆이 모두 벽일 때만 이어진다.
        mask |= south && west && isWall(-1, 1) ? 1 : 0;
        mask |= south && east && isWall(1, 1) ? 4 : 0;
        mask |= north && west && isWall(-1, -1) ? 64 : 0;
        mask |= north && east && isWall(1, -1) ? 256 : 0;
        return Index[mask];
    }

    public static Rectangle Source(int tile) =>
        new(tile % Columns * Cell + Trim, tile / Columns * Cell + Trim, Cell - Trim * 2, Cell - Trim * 2);
}
