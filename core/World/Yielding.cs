using Grim.Core.Combat;
using Grim.Core.Units;

namespace Grim.Core.World;

/// <summary>좁은 길에서 마주친 아군끼리 길을 내주는 일.</summary>
internal sealed class Yielding(Game game)
{
    /// <summary>길을 내주고 기다리는 시간(초).</summary>
    private const double YieldSeconds = 0.9;

    /// <summary>서 있다가 비켜 준 유닛이 제자리로 돌아가기까지의 시간(초).</summary>
    private const double AsideSeconds = 1.5;

    /// <summary>앞선 아군도 막혀 이만큼 함께 서 있었으면 서로 꼬리를 문 것으로 본다(초).</summary>
    private const double JamSeconds = 0.6;

    /// <summary>길을 내주려고 함께 물러나는 줄의 최대 길이.</summary>
    private const int LongestRetreat = 10;

    /// <summary>길을 내줄 때 상대가 지나갈 길을 몇 칸 앞까지 비워 주는지.</summary>
    private const int ClearedSteps = 6;

    /// <summary>길을 내주려고 비켜서는 가장 먼 거리(칸).</summary>
    private const int FarthestAside = 5;

    /// <summary>한 줄로만 지나는 길목을 몇 걸음 앞에 두고 마주 오는 아군을 살피는지와, 살피는 길목의 길이(칸).</summary>
    private const int MouthRange = 3;

    private const int LongestStrait = 10;

    /// <summary>길을 내 달라고 이번에 이미 부탁해 본 유닛들.</summary>
    private readonly HashSet<Unit> _asked = [];

    /// <summary>앞을 막은 아군에게 비켜 달라고 한다.</summary>
    /// <returns>서로 마주 막혀 있었으면 참. 한쪽이 물러나기를 기다리면 되므로 돌아갈 길은 찾지 않는다</returns>
    internal bool Ask(Unit unit, Unit other)
    {
        if (other.IsIdle)
        {
            if (GiveWay(other, unit))
                other.AsideUntil = game.Time + AsideSeconds;
        }
        else if (other is { Target: null, Cast: null, Walk.IsMoving: false, Order: BuildOrder { Site: Structure { IsPlan: true } } })
        {
            // 지을 자리가 비기를 기다리는 작업자다. 거기서 나올 길목에 붙어 섰으면 서로 기다리느라 끝나지 않는다.
            GiveWay(other, unit);
        }
        else if (IsFacing(other, unit))
        {
            // 통로를 빠져나오는 쪽이 먼저고, 물러날 수 있는 쪽이 양보한다.
            var (first, second) = IsFirstToYield(other, unit) ? (other, unit) : (unit, other);
            if (!GiveWay(first, second))
                GiveWay(second, first);
            return true;
        }
        else if (other is { Target: { } prey, Cast: null, CanMove: true, Recovery: <= 0.0, Walk.IsMoving: false })
        {
            // 싸우는 아군을 붙들지는 않는다. 상대를 놓치지 않고 비킬 자리가 있을 때만 한 걸음 비켜선다.
            if (AsideFrom(other, unit, body => Stance.CanHitFrom(game.Dungeon, other, body, prey.Body)) is { } aside)
                Withdraw(other, aside);
        }
        else if (unit.Walk.Blocked > JamSeconds && other.Walk is { IsStepping: false, Blocked: > JamSeconds } && IsFirstToYield(other, unit))
        {
            // 셋 넘게 꼬리를 물고 막혔다. 차례가 늦은 쪽이 비켜서야 풀린다.
            GiveWay(other, unit);
        }
        return false;
    }

    /// <summary>비켜서느라 걸음을 뗐다. 비켜 있는 시간은 그 자리에 닿은 뒤부터 센다. 걷는 동안 다 써 버리면 곧바로 되돌아와 길을 다시 막는다.</summary>
    internal void OnStep(Unit unit)
    {
        var walk = unit.Walk;
        if (walk.IsYielding(game.Time))
            walk.YieldUntil = game.Time + walk.Length / unit.Pace + YieldSeconds;
    }

    /// <summary>
    /// 한 줄로만 지나는 길목에 곧 들어서려는데, 반대쪽에서 이미 들어섰거나 더 가까이 온 아군. 그쪽이 먼저 지난다.
    /// 길목 안에서 마주치면 한쪽이 되돌아 나와야 하므로, 들어서기 전에 기다린다.
    /// </summary>
    internal Unit? Oncoming(Unit unit)
    {
        var dungeon = game.Dungeon;
        var path = unit.Walk.Path;
        int mouth = 0;
        while (mouth < Math.Min(path.Count, MouthRange) && !dungeon.IsStrait(Before(mouth), path[mouth]))
            mouth++;
        if (mouth >= Math.Min(path.Count, MouthRange) || (mouth == 0 && dungeon.IsNarrow(unit.At)))
            return null;
        int end = mouth;
        while (end + 1 < path.Count && end - mouth < LongestStrait && dungeon.IsStrait(path[end], path[end + 1]))
            end++;

        foreach (var other in game.Units)
        {
            if (other == unit || other.Side != unit.Side || !other.IsPresent || !other.Walk.IsMoving)
                continue;
            int steps = StepsThrough(other, path[mouth], Before(mouth));
            if (steps < 0)
                continue;
            bool isInside = path.FindIndex(mouth, end - mouth, c => c == other.At) >= 0;
            if (isInside || steps < mouth || (steps == mouth && IsFirstToYield(unit, other)))
                return other;
        }
        return null;

        Cell Before(int step) => step == 0 ? unit.At : path[step - 1];
    }

    /// <summary>몇 걸음 뒤에 그 칸에서 그 옆 칸으로 옮겨 가는지. 그리로 지나지 않으면 음수다.</summary>
    private static int StepsThrough(Unit unit, Cell from, Cell to)
    {
        var walk = unit.Walk;
        if (walk.From == from && walk.Next == to)
            return 0;
        var previous = unit.Footing;
        for (int i = 0; i < Math.Min(walk.Path.Count, LongestStrait); i++)
        {
            if (previous == from && walk.Path[i] == to)
                return i;
            previous = walk.Path[i];
        }
        return -1;
    }

    /// <summary>멈춰 선 유닛이 상대가 있는 칸으로 가려던 참인지.</summary>
    private static bool IsFacing(Unit unit, Unit other) =>
        unit.Walk is { IsStepping: false, Path.Count: > 0 } walk && unit.BodyAt(walk.Path[0]).Overlaps(other.Body);

    /// <summary>둘 가운데 먼저 양보할 쪽인지.</summary>
    private bool IsFirstToYield(Unit unit, Unit other) => Rank(unit).CompareTo(Rank(other)) > 0;

    /// <summary>
    /// 클수록 먼저 양보한다. 달아나거나 물러나는 쪽이 먼저 지나고, 문턱이나 한 줄로만 지나는 길에 선 쪽, 앞에서 싸우는 쪽, 먼저 있던 쪽 순이다.
    /// </summary>
    private (int, int, int, int) Rank(Unit unit) => (
        unit.Intent is Intent.Flee or Intent.Retreat or Intent.Leave ? 0 : 1,
        game.Dungeon.DoorAt(unit.At) is not null || game.Dungeon.IsNarrow(unit.At) ? 0 : 1,
        unit.Definition.IsRanged ? 1 : 0, unit.Id);

    /// <summary>
    /// 길을 내주고 잠시 기다린다. 비켜설 자리가 없으면 뒤로 물러나고, 뒤에 선 아군이 있으면 그 줄도 함께 물러난다.
    /// 그래도 자리가 없으면 거짓이다.
    /// </summary>
    internal bool GiveWay(Unit unit, Unit passer)
    {
        _asked.Clear();
        return MakeWay(unit, passer, 0);
    }

    /// <param name="line">이미 물러나기로 한 유닛 수</param>
    private bool MakeWay(Unit unit, Unit passer, int line)
    {
        var walk = unit.Walk;
        if (walk.IsStepping)
            return true;
        // 한 번 거절한 유닛에게 다시 묻지 않는다. 붐비는 곳에서 서로 되물으면 끝이 없다.
        if (!_asked.Add(unit) || !unit.CanMove || unit.Cast is not null || line >= LongestRetreat)
            return false;
        if (walk.IsYielding(game.Time) && walk.Path.Count > 0 && game.Dungeon.IsFree(unit.BodyAt(walk.Path[0]), unit))
            return true;
        if (AsideFrom(unit, passer) is { } aside)
        {
            Withdraw(unit, aside);
            return true;
        }

        var room = game.Dungeon.RoomAt(unit.At);
        foreach (var side in Facings.All)
        {
            var cell = unit.At + side.Step();
            if (game.Dungeon.UnitAt(cell) is not { } behind || behind == passer || behind.IsEnemyOf(unit) || behind.Target is not null
                || (room is not null && game.Dungeon.RoomAt(cell) is { } other && other != room) || behind.Walk.IsYielding(game.Time)
                || !MakeWay(behind, unit, line + 1))
                continue;
            Withdraw(unit, [cell]);
            return true;
        }
        return false;
    }

    /// <summary>그 길로 물러나 잠시 기다리게 한다.</summary>
    private void Withdraw(Unit unit, List<Cell> path)
    {
        unit.Walk.Follow(PathGoal.Exactly(path[^1]), default, path, game.Dungeon.Version);
        unit.Walk.YieldUntil = game.Time + YieldSeconds;
    }

    /// <summary>
    /// 지나갈 아군의 길에서 벗어나는 걸음. 몇 걸음 안에 그럴 자리가 없으면 그 길에서 더 나중에 지날 옆 칸으로 물러서고, 그런 칸도 없으면 null이다.
    /// </summary>
    /// <param name="fits">선 자리를 크게 벗어나면 안 될 때의 조건. 이때는 한 걸음만 옮긴다</param>
    private List<Cell>? AsideFrom(Unit idle, Unit passer, Func<CellRect, bool>? fits = null)
    {
        var way = passer.Walk.Path.Take(ClearedSteps).Select(passer.BodyAt).ToList();
        if (game.Routes.Nearby(idle, IsClear, fits is null ? FarthestAside : 1.0) is { } path)
            return path;

        var room = game.Dungeon.RoomAt(idle.At);
        Cell? best = null;
        double bestScore = double.MaxValue;
        foreach (var side in Facings.All)
        {
            var cell = idle.At + side.Step();
            var body = idle.BodyAt(cell);
            if (!CanStep(idle, side) || (room is not null && game.Dungeon.RoomAt(cell) != room) || fits?.Invoke(body) == false
                || StepsUntil(body) <= StepsUntil(idle.Body))
                continue;
            double score = StepsUntil(body) * -10.0 + (side.IsDiagonal() ? 0.5 : 0.0) + (game.Dungeon.DoorAt(cell) is null ? 0.0 : 5.0);
            if (score < bestScore)
                (best, bestScore) = (cell, score);
        }
        return best is { } beside ? [beside] : null;

        bool IsClear(CellRect body) =>
            body != idle.Body && !way.Any(body.Overlaps) && game.Dungeon.DoorAt(body.Corner) is null && fits?.Invoke(body) != false;

        // 지나갈 아군이 몇 걸음 만에 그 자리를 밟는지. 밟지 않으면 아주 먼 것으로 친다.
        int StepsUntil(CellRect body) => way.FindIndex(body.Overlaps) is >= 0 and var steps ? steps : int.MaxValue / 100;
    }

    /// <summary>그쪽 옆 칸으로 바로 한 걸음 옮길 수 있는지. 비스듬히는 모서리에 걸리지 않아야 한다.</summary>
    private bool CanStep(Unit unit, Facing side)
    {
        var step = side.Step();
        if (!game.Dungeon.IsFree(unit.BodyAt(unit.At + step), unit))
            return false;
        return !side.IsDiagonal()
            || !(game.Dungeon.IsSolid(unit.BodyAt(unit.At + new Cell(step.X, 0)))
                || game.Dungeon.IsSolid(unit.BodyAt(unit.At + new Cell(0, step.Y))));
    }
}
