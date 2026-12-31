using Grim.Core.Geometry;
using Raylib_cs;

namespace Grim.Adapter.View;

/// <summary>성벽 한 칸에 놓을 조각을 고른다. 이웃한 성벽과 이어져 하나의 벽으로 보이게 한다. 조각 그림은 art/wall/assemble.py가 만든다.</summary>
internal static class WallLook
{
    // 조각 그림의 치수(픽셀). assemble.py와 맞춘다.
    private const float Side = 192f;
    private const float Rise = 48f;
    private const float Lift = 3f;
    private const float Sink = 16f;
    private const float Gutter = 16f;

    /// <summary>블록의 색을 달리한 줄의 수. 2의 거듭제곱이다.</summary>
    private const int Palettes = 4;

    /// <summary>칸 위로 솟은 만큼을 더한 높이(칸).</summary>
    public const float Height = (Side + Rise) / Side;

    /// <summary>그림에서 잘라 올 곳과 던전에 놓일 네모.</summary>
    /// <param name="isWall">그 칸에도 이어질 성벽이 있는지</param>
    public static (Rectangle Source, Rectangle Target) PartAt(Cell cell, Func<Cell, bool> isWall)
    {
        bool goesDown = isWall(cell + Facing.South.Step());
        int left = Joint(Facing.West), right = Joint(Facing.East);
        int column = goesDown ? 4 + left + right * 3 : left + right * 2;
        // 지을 곳을 고를 때는 던전 밖의 칸도 온다. 음수에서도 0부터 센다.
        int row = (cell.X * 3 + cell.Y * 5) & (Palettes - 1);
        // 아래로 이어지는 조각은 솟은 블록이 칸 안에 있어 위가 비었다. 대신 다음 칸을 조금 덮어 틈이 비치지 않게 한다.
        float above = goesDown ? Lift : Rise;
        float height = above + Side + (goesDown ? Sink : 0f);
        return (
            new Rectangle(column * (Side + Gutter * 2f) + Gutter, row * (Rise + Side + Sink + Gutter * 2f) + Gutter + Rise - above, Side, height),
            new Rectangle(cell.X, cell.Y - above / Side, 1f, height / Side));

        // 0이면 벽의 끝, 1이면 옆 칸과 이어짐, 2면 옆 칸도 아래로 이어져 윗면이 나란하다.
        int Joint(Facing side)
        {
            var beside = cell + side.Step();
            return !isWall(beside) ? 0 : goesDown && isWall(beside + Facing.South.Step()) ? 2 : 1;
        }
    }
}
