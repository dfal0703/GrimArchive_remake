namespace Grim.Core.World;

/// <summary>어떤 칸을 지나갈 수 있는지와, 지나는 데 드는 추가 값.</summary>
public interface IPathRules
{
    /// <summary>들어갈 수 없는 칸이면 음수, 들어갈 수 있으면 걸음 말고 더 드는 값(칸).</summary>
    double Enter(Cell cell);

    /// <summary>모서리를 비스듬히 스칠 수 없는 칸인지.</summary>
    bool IsSolid(Cell cell);

    /// <summary>길을 마치고 서 있어도 되는 자리인지.</summary>
    bool CanStop(CellRect body);
}

/// <summary>두 자리 사이가 얼마나 트여 있어야 하는지.</summary>
public enum Opening
{
    /// <summary>막혀 있어도 된다</summary>
    Any,

    /// <summary>서로 보여야 한다</summary>
    Sight,

    /// <summary>서로 보이고, 모서리끼리 비스듬히가 아니라 한 면이 마주 보아야 한다</summary>
    Face,

    /// <summary>곧게 쏜 것이 벽에 걸리지 않고 닿아야 한다</summary>
    Shot,
}

/// <summary>어디까지 가면 되는지.</summary>
/// <param name="Target">향하는 칸들</param>
/// <param name="Near">이만큼보다 가까우면 안 된다</param>
/// <param name="Far">이만큼 안에 들면 된다</param>
/// <param name="Opening">대상과의 사이가 얼마나 트여 있어야 하는지</param>
public readonly record struct PathGoal(CellRect Target, int Near, int Far, Opening Opening)
{
    /// <summary>몸의 왼쪽 위가 정확히 그 칸에 온다.</summary>
    public static PathGoal Exactly(Cell cell) => new(new CellRect(cell.X, cell.Y, 1, 1), 0, 0, Opening.Any);

    /// <summary>대상에 닿을 만큼 다가간다.</summary>
    public static PathGoal Within(CellRect target, int range, Opening opening = Opening.Sight) => new(target, 1, range, opening);

    public bool IsExact => Far == 0;
}

/// <summary>칸 위의 길 찾기(A*). 곧은 걸음은 1, 비스듬한 걸음은 √2로 센다.</summary>
public sealed class Pathfinder(Dungeon dungeon)
{
    private const double Diagonal = 1.4142135623730951;

    private readonly double[] _cost = new double[dungeon.Width * dungeon.Height];
    private readonly int[] _from = new int[dungeon.Width * dungeon.Height];
    private readonly int[] _seen = new int[dungeon.Width * dungeon.Height];
    private readonly bool[] _closed = new bool[dungeon.Width * dungeon.Height];
    private readonly PriorityQueue<int, double> _frontier = new();
    private int _search;

    /// <summary>
    /// 몸을 이끌고 목표까지 가는 길. 서 있는 칸은 빼고, 걸을 칸을 차례로 돌려준다.
    /// 이미 와 있으면 빈 목록, 갈 수 없으면 null이다.
    /// </summary>
    /// <param name="limit">드는 값이 이보다 크면 포기한다</param>
    public List<Cell>? Find<TRules>(CellRect body, PathGoal goal, TRules rules, double limit = double.MaxValue)
        where TRules : IPathRules => Search(body, new Destination(dungeon, goal), rules, limit);

    /// <summary>조건에 맞는 자리 가운데 걸어서 가장 가까운 곳까지 가는 길.</summary>
    public List<Cell>? FindAny<TRules>(CellRect body, Func<CellRect, bool> fits, TRules rules, double limit)
        where TRules : IPathRules => Search(body, new Anywhere(fits), rules, limit);

    private List<Cell>? Search<TRules, TEnd>(CellRect body, TEnd end, TRules rules, double limit)
        where TRules : IPathRules
        where TEnd : IPathEnd
    {
        _search++;
        _frontier.Clear();
        int start = dungeon.Index(body.Corner);
        Visit(start, 0.0, -1);
        _frontier.Enqueue(start, 0.0);

        while (_frontier.TryDequeue(out int current, out _))
        {
            if (_closed[current])
                continue;
            _closed[current] = true;
            var cell = dungeon.CellAt(current);
            var here = new CellRect(cell, body.Size);
            if (end.IsReached(here) && (end.IsExact || rules.CanStop(here)))
                return Trace(current, start);

            for (var side = Facing.North; side <= Facing.NorthWest; side++)
            {
                var step = side.Step();
                var next = new CellRect(cell + step, body.Size);
                double extra = Enter(next, rules);
                if (extra < 0.0)
                    continue;
                if (side.IsDiagonal()
                    && (IsSolid(new CellRect(new Cell(cell.X + step.X, cell.Y), body.Size), rules)
                        || IsSolid(new CellRect(new Cell(cell.X, cell.Y + step.Y), body.Size), rules)))
                    continue;
                double cost = _cost[current] + (side.IsDiagonal() ? Diagonal : 1.0) + extra;
                int index = dungeon.Index(next.Corner);
                if (cost > limit || (_seen[index] == _search && _cost[index] <= cost))
                    continue;
                Visit(index, cost, current);
                _frontier.Enqueue(index, cost + end.Remaining(next));
            }
        }
        return null;
    }

    /// <summary>몸을 이끌고 닿을 수 있으면서 조건에 맞는 자리 가운데 <paramref name="near"/>에 가장 가까운 곳.</summary>
    public Cell? Nearest<TRules>(CellRect body, Cell near, TRules rules, Func<CellRect, bool> fits)
        where TRules : IPathRules
    {
        _search++;
        _frontier.Clear();
        int start = dungeon.Index(body.Corner);
        Visit(start, 0.0, -1);
        _frontier.Enqueue(start, 0.0);
        Cell? best = null;
        int bestDistance = int.MaxValue;
        while (_frontier.TryDequeue(out int current, out _))
        {
            var cell = dungeon.CellAt(current);
            var here = new CellRect(cell, body.Size);
            var away = cell - near;
            int distance = away.X * away.X + away.Y * away.Y;
            if (distance < bestDistance && fits(here))
                (best, bestDistance) = (cell, distance);
            for (var side = Facing.North; side <= Facing.NorthWest; side++)
            {
                var step = side.Step();
                var next = new CellRect(cell + step, body.Size);
                if (!dungeon.Contains(next.Corner) || _seen[dungeon.Index(next.Corner)] == _search || Enter(next, rules) < 0.0
                    || (side.IsDiagonal()
                        && (IsSolid(new CellRect(new Cell(cell.X + step.X, cell.Y), body.Size), rules)
                            || IsSolid(new CellRect(new Cell(cell.X, cell.Y + step.Y), body.Size), rules))))
                    continue;
                int index = dungeon.Index(next.Corner);
                Visit(index, 0.0, current);
                _frontier.Enqueue(index, 0.0);
            }
        }
        return best;
    }

    private void Visit(int index, double cost, int from)
    {
        _seen[index] = _search;
        _cost[index] = cost;
        _from[index] = from;
        _closed[index] = false;
    }

    private double Enter<TRules>(CellRect body, TRules rules)
        where TRules : IPathRules
    {
        double most = 0.0;
        for (int y = body.Y; y < body.Bottom; y++)
        {
            for (int x = body.X; x < body.Right; x++)
            {
                var cell = new Cell(x, y);
                double extra = dungeon.Contains(cell) ? rules.Enter(cell) : -1.0;
                if (extra < 0.0)
                    return -1.0;
                most = Math.Max(most, extra);
            }
        }
        return most;
    }

    private bool IsSolid<TRules>(CellRect body, TRules rules)
        where TRules : IPathRules
    {
        for (int y = body.Y; y < body.Bottom; y++)
        {
            for (int x = body.X; x < body.Right; x++)
            {
                var cell = new Cell(x, y);
                if (!dungeon.Contains(cell) || rules.IsSolid(cell))
                    return true;
            }
        }
        return false;
    }

    private List<Cell> Trace(int goal, int start)
    {
        var path = new List<Cell>();
        for (int index = goal; index != start; index = _from[index])
            path.Add(dungeon.CellAt(index));
        path.Reverse();
        return path;
    }

    /// <summary>찾는 일이 끝나는 자리.</summary>
    private interface IPathEnd
    {
        /// <summary>꼭 그 칸이어야 하는지.</summary>
        bool IsExact { get; }

        bool IsReached(CellRect body);

        /// <summary>거기까지 적어도 더 걸어야 하는 거리(칸). 실제보다 크면 안 된다.</summary>
        double Remaining(CellRect body);
    }

    private readonly struct Destination(Dungeon dungeon, PathGoal goal) : IPathEnd
    {
        public bool IsExact => goal.IsExact;

        public bool IsReached(CellRect body)
        {
            if (goal.IsExact)
                return body.Corner == goal.Target.Corner;
            int gap = body.GapTo(goal.Target);
            return gap >= goal.Near && gap <= goal.Far && dungeon.IsOpen(body, goal.Target, goal.Opening);
        }

        public double Remaining(CellRect body)
        {
            int dx = Math.Max(0, Math.Max(goal.Target.X - body.Right + 1, body.X - goal.Target.Right + 1));
            int dy = Math.Max(0, Math.Max(goal.Target.Y - body.Bottom + 1, body.Y - goal.Target.Bottom + 1));
            double distance = Math.Max(dx, dy) + (Diagonal - 1.0) * Math.Min(dx, dy);
            return Math.Max(0.0, distance - goal.Far * Diagonal);
        }
    }

    private readonly struct Anywhere(Func<CellRect, bool> fits) : IPathEnd
    {
        public bool IsExact => false;

        public bool IsReached(CellRect body) => fits(body);

        public double Remaining(CellRect body) => 0.0;
    }
}
