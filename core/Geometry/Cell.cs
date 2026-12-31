using System.Collections;
using System.Numerics;

namespace Grim.Core.Geometry;

/// <summary>타일 한 칸의 자리. y는 아래로 갈수록 커진다.</summary>
public readonly record struct Cell(int X, int Y)
{
    /// <summary>그 점이 들어 있는 칸.</summary>
    public static Cell At(Vector2 point) => new((int)MathF.Floor(point.X), (int)MathF.Floor(point.Y));

    public Vector2 Center => new(X + 0.5f, Y + 0.5f);

    public Vector2 ToVector() => new(X, Y);

    /// <summary>이 칸 하나로 된 네모.</summary>
    public CellRect ToRect() => new(X, Y, 1, 1);

    public static Cell operator +(Cell a, Cell b) => new(a.X + b.X, a.Y + b.Y);
    public static Cell operator -(Cell a, Cell b) => new(a.X - b.X, a.Y - b.Y);
    public static Cell operator *(Cell a, int times) => new(a.X * times, a.Y * times);
}

/// <summary>몸이나 시설이 차지하는 칸 수.</summary>
public readonly record struct CellSize(int Width, int Height)
{
    public int Area => Width * Height;

    /// <summary>90도 돌린 크기. 속성으로 두면 이 값을 글자로 찍을 때 자신을 끝없이 다시 찍는다.</summary>
    public CellSize Turn() => new(Height, Width);
}

/// <summary>칸으로 된 네모. 오른쪽과 아래의 끝은 네모에 들지 않는다.</summary>
public readonly record struct CellRect(int X, int Y, int Width, int Height)
{
    public CellRect(Cell corner, CellSize size) : this(corner.X, corner.Y, size.Width, size.Height)
    {
    }

    public int Right => X + Width;
    public int Bottom => Y + Height;
    public Cell Corner => new(X, Y);
    public CellSize Size => new(Width, Height);
    public Vector2 Center => new(X + Width / 2f, Y + Height / 2f);

    public bool Contains(Cell cell) => cell.X >= X && cell.X < Right && cell.Y >= Y && cell.Y < Bottom;

    public bool Contains(CellRect other) =>
        other.X >= X && other.Right <= Right && other.Y >= Y && other.Bottom <= Bottom;

    public bool Overlaps(CellRect other) =>
        other.X < Right && other.Right > X && other.Y < Bottom && other.Bottom > Y;

    public CellRect Grow(int cells) => new(X - cells, Y - cells, Width + cells * 2, Height + cells * 2);

    /// <summary>납작한 네모의 앞뒤로 그만큼의 줄을 더한다. 벽에 난 문과 계단의 앞자리를 셀 때 쓴다.</summary>
    public CellRect Thicken(int rows) => Width >= Height
        ? new(X, Y - rows, Width, Height + rows * 2)
        : new(X - rows, Y, Width + rows * 2, Height);

    /// <summary>대각선도 한 칸으로 센 거리. 겹치면 0, 맞닿으면 1이다.</summary>
    public int GapTo(CellRect other)
    {
        int dx = Math.Max(0, Math.Max(other.X - Right + 1, X - other.Right + 1));
        int dy = Math.Max(0, Math.Max(other.Y - Bottom + 1, Y - other.Bottom + 1));
        return Math.Max(dx, dy);
    }

    public int GapTo(Cell cell) => GapTo(cell.ToRect());

    public CellGrid Cells() => new(this);
}

/// <summary>
/// 네모 안의 칸들. 윗줄부터 왼쪽에서 오른쪽으로 돈다. 길 찾기처럼 쉴 새 없이 도는 곳에서도 쓰도록, foreach로 돌 때는 메모리를 새로 쓰지 않는다.
/// </summary>
public readonly struct CellGrid(CellRect area) : IEnumerable<Cell>
{
    public Walker GetEnumerator() => new(area);

    IEnumerator<Cell> IEnumerable<Cell>.GetEnumerator() => GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public struct Walker(CellRect area) : IEnumerator<Cell>
    {
        private int _x = area.X - 1;
        private int _y = area.Width > 0 ? area.Y : area.Bottom;

        public readonly Cell Current => new(_x, _y);

        readonly object IEnumerator.Current => Current;

        public bool MoveNext()
        {
            if (++_x >= area.Right)
            {
                _x = area.X;
                _y++;
            }
            return _y < area.Bottom;
        }

        public readonly void Reset() => throw new NotSupportedException();

        public readonly void Dispose()
        {
        }
    }
}
