using System.Numerics;
using Grim.Core.Combat;
using Grim.Core.Units;

namespace Grim.Core.World;

/// <summary>유닛이 걷는 일. 길을 찾고, 앞이 막히면 기다리거나 돌아간다.</summary>
public sealed class Movement
{
    /// <summary>멈춰 있는 아군 옆으로 돌아가게 하는 값(칸).</summary>
    private const double StandingAllyCost = 4.0;

    private const double WalkingAllyCost = 0.5;

    /// <summary>아는 함정은 이만큼 돌아서라도 피한다(칸).</summary>
    private const double TrapCost = 40.0;

    /// <summary>길을 막은 것을 부수고 지나가는 값(칸). 부수는 동안 걸었을 거리에 가깝다.</summary>
    private const double BreachCost = 8.0;

    private const double Diagonal = 1.4142135f;

    /// <summary>길이 없던 목표는 던전이 그대로인 동안 이만큼 지나야 다시 찾아본다(초).</summary>
    private const double RetrySeconds = 0.5;

    /// <summary>기억해 두는 막다른 목표의 수.</summary>
    private const int DeadEndMemory = 8;

    /// <summary>길을 내주고 기다리는 시간(초).</summary>
    private const double YieldSeconds = 0.9;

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

    /// <summary>두 칸 넓이의 문에서 왼쪽 줄로 지나는 값(칸). 마주 오는 줄끼리 저마다 오른쪽으로 비켜 지나게 한다.</summary>
    private const double WrongSideCost = 0.7;

    /// <summary>방금 떠난 칸으로 되돌아가는 값(칸)과, 방금으로 치는 시간(초). 비슷한 두 길을 두고 앞뒤로 오가지 않게 한다.</summary>
    private const double TurnBackCost = 1.5;

    private const double TurnBackSeconds = 1.0;

    /// <summary>계단을 건너와 설 수 있는 가장 먼 거리(칸).</summary>
    private const int FarthestLanding = 3;

    private readonly Game _game;
    private readonly Pathfinder _pathfinder;
    private readonly List<Vector2> _shunned = [];

    /// <summary>길을 내 달라고 이번에 이미 부탁해 본 유닛들.</summary>
    private readonly HashSet<Unit> _asked = [];

    internal Movement(Game game)
    {
        _game = game;
        _pathfinder = new Pathfinder(game.Dungeon);
    }

    /// <summary>길을 찾을 때의 규칙.</summary>
    /// <param name="Within">이 방을 벗어나지 않는다</param>
    /// <param name="AvoidUnits">서 있는 유닛을 벽처럼 돌아간다</param>
    /// <param name="OpenDoors">닫힌 문도 열린 것처럼 지나는 길을 찾는다. 갈 수 있는 길이 있는지 물을 때만 쓴다</param>
    /// <param name="Blind">인류가 본 적 없는 칸도 지난다</param>
    /// <param name="PastEnemies">적이 메운 길로도 간다. 실제로는 적 앞에서 멈춰 선다</param>
    /// <param name="Quarry">이 적을 치러 스스로 가는 길이다. 쏘는 유닛은 그 밖의 근접 적 곁을 지나지 않는다</param>
    /// <param name="Breaching">부수고 지나갈 수 있는 것이 막은 길도 찾는다. 어디를 부술지 고를 때만 쓴다</param>
    public readonly record struct Rules(
        Room? Within = null, bool AvoidUnits = false, bool OpenDoors = false, bool Blind = false, bool PastEnemies = false,
        Unit? Quarry = null, bool Breaching = false);

    /// <summary>이미 그 목표에 와 서 있는지.</summary>
    public bool IsAt(Unit unit, PathGoal goal)
    {
        if (unit.Walk.IsStepping)
            return false;
        if (goal.IsExact)
            return unit.At == goal.Target.Corner;
        int gap = unit.Body.GapTo(goal.Target);
        return gap >= goal.Near && gap <= goal.Far && _game.Dungeon.IsOpen(unit.Body, goal.Target, goal.Opening);
    }

    /// <summary>
    /// 길이 있는지와 그 길. 유닛을 움직이지는 않는다. 방금 막다른 길로 드러난 목표는 잠시 다시 찾지 않는다.
    /// </summary>
    public List<Cell>? Plan(Unit unit, PathGoal goal, Rules rules = default, double limit = double.MaxValue)
    {
        var dead = unit.Walk.DeadEnds;
        dead.RemoveAll(d => d.Version != _game.Dungeon.Version || _game.Time >= d.Until);
        foreach (var end in dead)
        {
            if (end.Goal == goal && end.Rules == rules)
                return null;
        }
        var start = unit.Walk.IsStepping ? unit.Walk.Next : unit.At;
        Shun(unit, rules.Quarry);
        var path = _pathfinder.Find(new CellRect(start, unit.Definition.Size), goal, new UnitPath(_game, unit, rules), limit);
        if (path is null && limit == double.MaxValue)
        {
            if (dead.Count == DeadEndMemory)
                dead.RemoveAt(0);
            dead.Add((goal, rules, _game.Dungeon.Version, _game.Time + RetrySeconds));
            unit.Walk.LostAt = _game.Time;
        }
        return path;
    }

    /// <summary>다가갈 길이 있는지. 이미 그리로 가는 중이면 다시 찾지 않는다.</summary>
    internal bool CanReach(Unit unit, PathGoal goal, Rules rules)
    {
        var walk = unit.Walk;
        return IsOnWay(walk, goal, rules) || Plan(unit, goal, rules) is not null;
    }

    private bool IsOnWay(Walk walk, PathGoal goal, Rules rules) =>
        walk.Path.Count > 0 && walk.Goal == goal && walk.Rules == rules && walk.Version == _game.Dungeon.Version;

    /// <summary>쏘는 유닛이 곁을 지나지 않으려는 적들의 자리를 적어 둔다. 노리는 적은 뺀다.</summary>
    private void Shun(Unit unit, Unit? quarry)
    {
        _shunned.Clear();
        if (quarry is null || unit.Definition.Role != UnitRole.RangedAttacker)
            return;
        foreach (var (enemy, sighting) in unit.Awareness.Enemies)
        {
            if (enemy != quarry && enemy.IsTargetable && !enemy.Definition.IsRanged)
                _shunned.Add(new CellRect(sighting.Cell, enemy.Definition.Size).Center);
        }
    }

    private bool IsShunned(Cell cell)
    {
        float berth = (float)_game.Tuning.Combat.ShooterBerth;
        foreach (var at in _shunned)
        {
            if (Vector2.DistanceSquared(at, cell.Center) < berth * berth)
                return true;
        }
        return false;
    }

    /// <summary>그 방에서 닿을 수 있는 빈자리 가운데 <paramref name="near"/>에 가장 가까운 칸.</summary>
    internal Cell? NearestOpen(Unit unit, Cell near, Room room)
    {
        var start = unit.Walk.IsStepping ? unit.Walk.Next : unit.At;
        Shun(unit, null);
        return _pathfinder.Nearest(new CellRect(start, unit.Definition.Size), near, new UnitPath(_game, unit, default),
            body => room.Area.Contains(body) && _game.Dungeon.IsFree(body, unit));
    }

    /// <summary>그 목표로 걷게 한다. 이미 가는 중이면 가던 길을 잇는다. 갈 길이 없으면 거짓이다.</summary>
    public bool Go(Unit unit, PathGoal goal, Rules rules = default, double haste = 1.0)
    {
        var walk = unit.Walk;
        // 마주 오는 아군에게 길을 내주는 동안에는 가던 길을 잠시 미룬다.
        if (_game.Time < walk.YieldUntil)
            return true;
        walk.Haste = haste;
        if (IsAt(unit, goal))
        {
            Stop(unit);
            return true;
        }
        if (IsOnWay(walk, goal, rules))
            return true;
        if (Plan(unit, goal, rules) is not { } path)
        {
            walk.Halt();
            return false;
        }
        Follow(unit, goal, rules, path);
        return true;
    }

    /// <summary>그 옆에 붙는다. 빈 옆자리가 있으면 그리로 가고, 없으면 자리가 날 때까지 뒤에 선다.</summary>
    public bool GoBeside(Unit unit, CellRect area)
    {
        var goal = PathGoal.Within(area, 1);
        if (unit.Walk is { Path.Count: > 0 } walk && walk.Goal == goal)
            return Go(unit, goal, walk.Rules);
        return Go(unit, goal, new Rules(AvoidUnits: true)) || Go(unit, goal);
    }

    /// <summary>걸음을 마치면 멈춘다.</summary>
    public void Stop(Unit unit) => unit.Walk.Halt();

    /// <summary>몸을 곧바로 다른 칸으로 옮긴다. 회피하거나 밀려날 때다.</summary>
    internal void Shift(Unit unit, Cell cell, double seconds)
    {
        var start = unit.Position;
        Leave(unit);
        Place(unit, cell, start, seconds);
        _game.OnArrived(unit);
    }

    /// <summary>
    /// 두 유닛의 자리를 맞바꾼다. 둘 다 자리를 잡은 뒤에야 그 칸의 함정을 따진다. 먼저 옮긴 쪽이 함정에 밀려나 남의 자리에 겹치지 않게 한다.
    /// </summary>
    internal void Swap(Unit one, Unit other, double seconds)
    {
        var (oneAt, otherAt) = (one.At, other.At);
        var (oneStart, otherStart) = (one.Position, other.Position);
        Leave(one);
        Leave(other);
        Place(one, otherAt, oneStart, seconds);
        Place(other, oneAt, otherStart, seconds);
        _game.OnArrived(one);
        if (other.IsAlive)
            _game.OnArrived(other);
    }

    /// <summary>
    /// 계단을 건너 다른 층에 나타난다. 계단에 맞닿아 서 있지 않거나 건너편에 설 자리가 없으면 거짓이다. 자리가 날 때까지 다시 해 보면 된다.
    /// </summary>
    internal bool Climb(Unit unit, Stairway stairway)
    {
        var floor = unit.Room.Floor;
        if (!unit.CanMove || unit.Walk.IsStepping || unit.Body.GapTo(stairway.On(floor).Area) > 1)
            return false;
        var end = stairway.Beyond(floor);
        if (LandingAt(unit, end) is not { } cell)
            return false;
        var from = unit.Position;
        Leave(unit);
        unit.Walk.Halt();
        unit.Walk.Slide = null;
        unit.Walk.Speed = 0.0;
        unit.At = cell;
        unit.Facing = Facings.Of(end.Room.Area.Center - end.Area.Center) ?? unit.Facing;
        _game.Dungeon.Occupy(unit.Body, unit);
        _game.Fighting.LoseAim(unit);
        _game.Senses.LoseTrack(unit);
        _game.Emit(new Climbed(unit, from));
        _game.OnArrived(unit);
        return true;
    }

    /// <summary>계단에서 바로 보이는 빈자리 가운데 가장 가까운 곳. 아는 함정은 다른 자리가 없을 때만 밟는다.</summary>
    private Cell? LandingAt(Unit unit, StairEnd end) => end.Area.Grow(FarthestLanding).Cells()
        .Select(c => new CellRect(c, unit.Definition.Size))
        .Where(b => end.Room.Area.Contains(b) && _game.Dungeon.IsFree(b, unit) && _game.Dungeon.HasSight(b, end.Area))
        .OrderBy(b => _game.Traps.IsKnownAt(unit, b)).ThenBy(b => Vector2.DistanceSquared(b.Center, end.Area.Center))
        .Select(b => (Cell?)b.Corner)
        .FirstOrDefault();

    private void Place(Unit unit, Cell cell, Vector2 start, double seconds)
    {
        var walk = unit.Walk;
        walk.Halt();
        walk.From = null;
        walk.Slide = start;
        walk.SlideSeconds = Math.Max(0.01, seconds);
        walk.SlideElapsed = 0.0;
        unit.At = cell;
        _game.Dungeon.Occupy(unit.Body, unit);
    }

    /// <summary>유닛이 차지하던 칸을 모두 비운다.</summary>
    internal void Leave(Unit unit)
    {
        _game.Dungeon.Release(unit.Body, unit);
        if (unit.Walk.From is { } from)
        {
            _game.Dungeon.Release(new CellRect(from, unit.Definition.Size), unit);
            _game.Dungeon.Release(new CellRect(unit.Walk.Next, unit.Definition.Size), unit);
        }
        unit.Walk.From = null;
    }

    internal void Step(Unit unit, double dt)
    {
        var walk = unit.Walk;
        if (walk.Slide is not null)
        {
            walk.SlideElapsed += dt;
            if (walk.SlideElapsed >= walk.SlideSeconds)
                walk.Slide = null;
        }

        if (unit.IsHelpless)
        {
            walk.Speed = 0.0;
            return;
        }

        double spare = dt;
        if (walk.IsStepping)
            spare = Advance(unit, dt);
        if (!walk.IsStepping && spare > 0.0)
        {
            if (walk.Path.Count == 0 || !unit.CanMove)
            {
                walk.Speed = 0.0;
                walk.Blocked = 0.0;
                return;
            }
            if (TryBegin(unit, dt))
                Advance(unit, spare);
        }
    }

    /// <summary>걸음을 나아가고, 걸음을 마치고 남은 시간을 돌려준다.</summary>
    private double Advance(Unit unit, double dt)
    {
        var walk = unit.Walk;
        double top = Math.Max(0.1, unit.Stats.MoveSpeed * walk.Haste);
        walk.Speed = Math.Min(top, Math.Max(walk.Speed, top * 0.4) + top * dt / _game.Tuning.Movement.AccelerationSeconds);
        double left = (1.0 - walk.Progress) * walk.Length / walk.Speed;
        if (left > dt)
        {
            walk.Progress += walk.Speed * dt / walk.Length;
            if (walk.Progress >= 0.5 && unit.At != walk.Next)
                unit.At = walk.Next;
            return 0.0;
        }

        unit.At = walk.Next;
        _game.Dungeon.Release(new CellRect(walk.From!.Value, unit.Definition.Size), unit, unit.Body);
        walk.From = null;
        walk.Progress = 0.0;
        _game.OnArrived(unit);
        return dt - left;
    }

    private bool TryBegin(Unit unit, double dt)
    {
        var walk = unit.Walk;
        var dungeon = _game.Dungeon;
        if (walk.Version != dungeon.Version && !Reroute(unit))
            return false;

        var next = walk.Path[0];
        var body = new CellRect(next, unit.Definition.Size);
        if (dungeon.IsBlocked(body))
        {
            walk.Halt();
            return false;
        }
        // 막혀 서 있는 동안에도 가려던 쪽을 본다. 그래야 앞을 막아선 적을 알아챈다. 싸우다 물러나거나 비켜설 때는 상대를 보며 걷는다.
        var step = next - unit.At;
        bool facesFoe = unit.Target is not null && (unit.Intent.Kind == IntentKind.KeepDistance || _game.Time < walk.YieldUntil);
        unit.Facing = Facings.Of(facesFoe ? unit.Target!.Position - unit.Position : new Vector2(step.X, step.Y)) ?? unit.Facing;
        if (Occupant(body, unit) is { } other)
        {
            WaitFor(unit, other, dt);
            return false;
        }
        if (Oncoming(unit) is { } first)
        {
            // 나올 길을 막고 서 있으면 비켜서고, 아니면 그 자리에서 기다린다.
            walk.Speed = 0.0;
            if (!first.Walk.Path.Contains(unit.At) || !Yield(unit, first))
                walk.Blocked += dt;
            return false;
        }

        walk.Path.RemoveAt(0);
        walk.Steps++;
        walk.Blocked = 0.0;
        walk.From = unit.At;
        walk.Left = (unit.At, _game.Time);
        walk.Next = next;
        walk.Progress = 0.0;
        walk.Length = step.X != 0 && step.Y != 0 ? Diagonal : 1.0;
        // 비켜 있는 시간은 비켜선 자리에 닿은 뒤부터 센다. 걷는 동안 다 써 버리면 곧바로 되돌아와 길을 다시 막는다.
        if (_game.Time < walk.YieldUntil)
            walk.YieldUntil = _game.Time + walk.Length / Math.Max(0.1, unit.Stats.MoveSpeed * walk.Haste) + YieldSeconds;
        dungeon.Occupy(body, unit);
        return true;
    }

    /// <summary>앞이 막혔다. 비켜 달라고 하고, 잠시 기다리다가 돌아갈 길을 찾는다.</summary>
    private void WaitFor(Unit unit, Unit other, double dt)
    {
        var walk = unit.Walk;
        walk.Speed = 0.0;
        walk.Blocked += dt;
        var tuning = _game.Tuning.Movement;
        if (unit.IsEnemyOf(other))
        {
            // 적은 비켜 주지 않는다. 바로 다른 길을 찾고, 없으면 멈춰서 싸울지 정하게 한다. 적이 있는 줄 알고 온 길이면 그 앞에 선다.
            if (!walk.Rules.PastEnemies)
                Reroute(unit);
            return;
        }
        if (_game.IsIdle(other))
        {
            if (Yield(other, unit))
                other.AsideUntil = _game.Time + 1.5;
        }
        else if (IsFacing(other, unit))
        {
            // 마주 막혔다. 통로를 빠져나오는 쪽이 먼저고, 물러날 수 있는 쪽이 양보한다.
            bool otherYields = YieldRank(other).CompareTo(YieldRank(unit)) >= 0;
            if (!Yield(otherYields ? other : unit, otherYields ? unit : other))
                Yield(otherYields ? unit : other, otherYields ? other : unit);
            return;
        }
        else if (other is { Target: { } prey, Cast: null, CanMove: true, Recovery: <= 0.0, Walk.IsMoving: false })
        {
            // 싸우는 아군을 붙들지는 않는다. 상대를 놓치지 않고 비킬 자리가 있을 때만 한 걸음 비켜선다.
            if (AsideFrom(other, unit, body => _game.Tactics.CanHitFrom(other, body, prey.Body)) is { } aside)
                Withdraw(other, aside);
        }
        else if (walk.Blocked > JamSeconds && other.Walk is { IsStepping: false, Blocked: > JamSeconds } && YieldRank(other).CompareTo(YieldRank(unit)) > 0)
        {
            // 셋 넘게 꼬리를 물고 막혔다. 차례가 늦은 쪽이 비켜서야 풀린다.
            Yield(other, unit);
        }
        if (walk.Blocked < tuning.DetourAfter)
            return;

        // 한 번에 몰아서 찾지 않도록, 못 찾으면 그만큼 더 기다렸다가 다시 찾는다.
        double waited = walk.Blocked;
        if (Math.Floor(waited / tuning.DetourAfter) == Math.Floor((waited - dt) / tuning.DetourAfter))
            return;
        double limit = Length(unit.At, walk.Path) + tuning.DetourCells;
        if (walk.Goal is { } goal && Plan(unit, goal, walk.Rules with { AvoidUnits = true }, limit) is { Count: > 0 } detour)
        {
            Follow(unit, goal, walk.Rules, detour);
            return;
        }
        if (waited >= tuning.GiveUpAfter)
            walk.Halt();
    }

    /// <summary>
    /// 한 줄로만 지나는 길목에 곧 들어서려는데, 반대쪽에서 이미 들어섰거나 더 가까이 온 아군. 그쪽이 먼저 지난다.
    /// 길목 안에서 마주치면 한쪽이 되돌아 나와야 하므로, 들어서기 전에 기다린다.
    /// </summary>
    private Unit? Oncoming(Unit unit)
    {
        var dungeon = _game.Dungeon;
        var path = unit.Walk.Path;
        int mouth = 0;
        while (mouth < Math.Min(path.Count, MouthRange) && !dungeon.IsStrait(Before(mouth), path[mouth]))
            mouth++;
        if (mouth >= Math.Min(path.Count, MouthRange) || (mouth == 0 && dungeon.IsNarrow(unit.At)))
            return null;
        int end = mouth;
        while (end + 1 < path.Count && end - mouth < LongestStrait && dungeon.IsStrait(path[end], path[end + 1]))
            end++;

        foreach (var other in _game.Units)
        {
            if (other == unit || other.Side != unit.Side || !other.IsPresent || !other.Walk.IsMoving)
                continue;
            int steps = StepsThrough(other, path[mouth], Before(mouth));
            if (steps < 0)
                continue;
            bool isInside = path.FindIndex(mouth, end - mouth, c => c == other.At) >= 0;
            if (isInside || steps < mouth || (steps == mouth && YieldRank(other).CompareTo(YieldRank(unit)) < 0))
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
        var previous = walk.IsStepping ? walk.Next : unit.At;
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
        unit.Walk is { IsStepping: false, Path.Count: > 0 } walk && new CellRect(walk.Path[0], unit.Definition.Size).Overlaps(other.Body);

    /// <summary>
    /// 클수록 먼저 양보한다. 달아나거나 물러나는 쪽이 먼저 지나고, 문턱이나 한 줄로만 지나는 길에 선 쪽, 앞에서 싸우는 쪽, 먼저 있던 쪽 순이다.
    /// </summary>
    private (int, int, int, int) YieldRank(Unit unit) => (
        unit.Intent.Kind is IntentKind.Flee or IntentKind.Retreat or IntentKind.Leave ? 0 : 1,
        _game.Dungeon.DoorAt(unit.At) is not null || _game.Dungeon.IsNarrow(unit.At) ? 0 : 1,
        unit.Definition.IsRanged ? 1 : 0, unit.Id);

    /// <summary>
    /// 길을 내주고 잠시 기다린다. 비켜설 자리가 없으면 뒤로 물러나고, 뒤에 선 아군이 있으면 그 줄도 함께 물러난다.
    /// 그래도 자리가 없으면 거짓이다.
    /// </summary>
    private bool Yield(Unit unit, Unit passer)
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
        if (_game.Time < walk.YieldUntil && walk.Path.Count > 0 && _game.Dungeon.IsFree(new CellRect(walk.Path[0], unit.Definition.Size), unit))
            return true;
        if (AsideFrom(unit, passer) is { } aside)
        {
            Withdraw(unit, aside);
            return true;
        }

        var room = _game.Dungeon.RoomAt(unit.At);
        for (var side = Facing.North; side <= Facing.NorthWest; side++)
        {
            var cell = unit.At + side.Step();
            if (_game.Dungeon.UnitAt(cell) is not { } behind || behind == passer || behind.IsEnemyOf(unit) || behind.Target is not null
                || (room is not null && _game.Dungeon.RoomAt(cell) is { } other && other != room) || _game.Time < behind.Walk.YieldUntil
                || !MakeWay(behind, unit, line + 1))
                continue;
            Withdraw(unit, [cell]);
            return true;
        }
        return false;
    }

    private void Withdraw(Unit unit, List<Cell> path)
    {
        Follow(unit, PathGoal.Exactly(path[^1]), default, path);
        unit.Walk.YieldUntil = _game.Time + YieldSeconds;
    }

    /// <summary>
    /// 지나갈 아군의 길에서 벗어나는 걸음. 몇 걸음 안에 그럴 자리가 없으면 그 길에서 더 나중에 지날 옆 칸으로 물러서고, 그런 칸도 없으면 null이다.
    /// </summary>
    /// <param name="fits">선 자리를 크게 벗어나면 안 될 때의 조건. 이때는 옆 칸만 본다</param>
    private List<Cell>? AsideFrom(Unit idle, Unit passer, Func<CellRect, bool>? fits = null)
    {
        var room = _game.Dungeon.RoomAt(idle.At);
        var way = passer.Walk.Path.Take(ClearedSteps).Select(c => new CellRect(c, passer.Definition.Size)).ToList();
        var free = new FreePath(_game, idle, room);
        if (_pathfinder.FindAny(idle.Body, IsClear, free, fits is null ? FarthestAside : Diagonal) is { } path)
            return path;

        Cell? best = null;
        double bestScore = double.MaxValue;
        for (var side = Facing.North; side <= Facing.NorthWest; side++)
        {
            var cell = idle.At + side.Step();
            var body = new CellRect(cell, idle.Definition.Size);
            if (!CanStep(idle, side) || (room is not null && _game.Dungeon.RoomAt(cell) != room) || fits?.Invoke(body) == false
                || StepsUntil(body) <= StepsUntil(idle.Body))
                continue;
            double score = StepsUntil(body) * -10.0 + (side.IsDiagonal() ? 0.5 : 0.0) + (_game.Dungeon.DoorAt(cell) is null ? 0.0 : 5.0);
            if (score < bestScore)
                (best, bestScore) = (cell, score);
        }
        return best is { } beside ? [beside] : null;

        bool IsClear(CellRect body) =>
            body != idle.Body && !way.Any(body.Overlaps) && _game.Dungeon.DoorAt(body.Corner) is null && fits?.Invoke(body) != false;

        // 지나갈 아군이 몇 걸음 만에 그 자리를 밟는지. 밟지 않으면 아주 먼 것으로 친다.
        int StepsUntil(CellRect body) => way.FindIndex(body.Overlaps) is >= 0 and var steps ? steps : int.MaxValue / 100;
    }

    /// <summary>그쪽 옆 칸으로 바로 한 걸음 옮길 수 있는지. 비스듬히는 모서리에 걸리지 않아야 한다.</summary>
    private bool CanStep(Unit unit, Facing side)
    {
        var step = side.Step();
        if (!_game.Dungeon.IsFree(new CellRect(unit.At + step, unit.Definition.Size), unit))
            return false;
        return !side.IsDiagonal()
            || !(_game.Dungeon.IsSolid(new CellRect(unit.At + new Cell(step.X, 0), unit.Definition.Size))
                || _game.Dungeon.IsSolid(new CellRect(unit.At + new Cell(0, step.Y), unit.Definition.Size)));
    }

    private bool Reroute(Unit unit)
    {
        var rules = unit.Walk.Rules;
        if (unit.Walk.Goal is not { } goal || Plan(unit, goal, rules) is not { } path)
        {
            unit.Walk.Halt();
            return false;
        }
        Follow(unit, goal, rules, path);
        return path.Count > 0;
    }

    private void Follow(Unit unit, PathGoal goal, Rules rules, List<Cell> path)
    {
        var walk = unit.Walk;
        walk.Goal = goal;
        walk.Rules = rules;
        walk.Version = _game.Dungeon.Version;
        walk.Path.Clear();
        walk.Path.AddRange(path);
    }

    private Unit? Occupant(CellRect body, Unit self)
    {
        for (int y = body.Y; y < body.Bottom; y++)
        {
            for (int x = body.X; x < body.Right; x++)
            {
                if (_game.Dungeon.UnitAt(new Cell(x, y)) is { } unit && unit != self)
                    return unit;
            }
        }
        return null;
    }

    /// <summary>그 길의 길이(칸).</summary>
    public static double Length(Cell start, IReadOnlyList<Cell> path)
    {
        double length = 0.0;
        var previous = start;
        foreach (var cell in path)
        {
            length += cell.X != previous.X && cell.Y != previous.Y ? Diagonal : 1.0;
            previous = cell;
        }
        return length;
    }

    /// <summary>길을 내줄 때의 규칙. 지금 비어 있는 같은 방의 칸으로만 걷는다.</summary>
    private readonly struct FreePath(Game game, Unit unit, Room? room) : IPathRules
    {
        public double Enter(Cell cell) =>
            (room is null || room.Area.Contains(cell)) && !game.Dungeon.IsBlocked(cell) && (game.Dungeon.UnitAt(cell) ?? unit) == unit
            && !game.Traps.IsKnownAt(unit, new CellRect(cell, new CellSize(1, 1))) ? 0.0 : -1.0;

        public bool IsSolid(Cell cell) => game.Dungeon.IsSolid(cell);

        public bool CanStop(CellRect body) => CanRest(game.Dungeon, unit, body);
    }

    /// <summary>던전의 유닛은 곧 시설이 들어설 자리에 멈춰 서지 않는다. 지나가기만 한다.</summary>
    private static bool CanRest(Dungeon dungeon, Unit unit, CellRect body)
    {
        if (unit.Side != Side.Dungeon)
            return true;
        for (int y = body.Y; y < body.Bottom; y++)
        {
            for (int x = body.X; x < body.Right; x++)
            {
                if (dungeon.StructureAt(new Cell(x, y)) is { IsPlan: true, Definition.IsWalkable: false })
                    return false;
            }
        }
        return true;
    }

    /// <summary>한 유닛이 지날 수 있는 칸을 정하는 규칙.</summary>
    private readonly struct UnitPath(Game game, Unit unit, Rules rules) : IPathRules
    {
        private readonly Dungeon _dungeon = game.Dungeon;
        private readonly Door? _standingIn = game.Dungeon.DoorAt(unit.At);
        private readonly Cell? _left = unit.Walk.Left is { } left && game.Time - left.Time < TurnBackSeconds ? left.Cell : null;

        public double Enter(Cell cell)
        {
            bool isBreach = rules.Breaching && game.Demolition.CanClear(unit, cell);
            if ((!isBreach && (IsClosed(cell) || _dungeon.ItemAt(cell) is not null)) || game.Movement.IsShunned(cell))
                return -1.0;
            if (!rules.Blind && unit.Mind is { } mind && !mind.HasSeen(_dungeon.Index(cell)))
                return -1.0;

            var room = _dungeon.RoomAt(cell);
            if (room is null)
            {
                // 방을 벗어나지 않는 동안에는 문턱에도 들어서지 않는다. 이미 문턱에 서 있으면 그 문은 지난다.
                if (rules.Within is not null && _dungeon.DoorAt(cell) != _standingIn)
                    return -1.0;
            }
            else if (rules.Within is not null && room != rules.Within && _standingIn?.Joins(room) != true)
            {
                return -1.0;
            }
            else if (unit.IsHuman && room != unit.Room && game.Territory.IsClosedToHumans(room))
            {
                // 들어가지 않는 방이라도 떠밀려 들어갔으면 걸어 나올 수는 있다.
                return -1.0;
            }

            double cost = _dungeon.DoorAt(cell) is { } door && IsOnWrongSide(door, cell) ? WrongSideCost : 0.0;
            if (cell == _left)
                cost += TurnBackCost;
            if (isBreach)
                cost += BreachCost;
            if (_dungeon.StructureAt(cell) is { Definition.IsTrap: true } trap && trap.Owner != unit.Side && game.Traps.Knows(unit, trap))
                cost += TrapCost;
            if (_dungeon.UnitAt(cell) is { } other && other != unit)
            {
                if (other.IsEnemyOf(unit) && !rules.PastEnemies)
                    return -1.0;
                if (other.Walk.IsMoving)
                    cost += WalkingAllyCost;
                else if (rules.AvoidUnits)
                    return -1.0;
                else
                    cost += StandingAllyCost;
            }
            return cost;
        }

        public bool IsSolid(Cell cell) => IsClosed(cell);

        public bool CanStop(CellRect body) => CanRest(_dungeon, unit, body);

        /// <summary>지나는 쪽에서 볼 때 문의 왼쪽 줄인지.</summary>
        private bool IsOnWrongSide(Door door, Cell cell)
        {
            var area = door.Area;
            if (door.IsVertical)
                return unit.At.Y < area.Y ? cell.X * 2 >= area.X + area.Right : cell.X * 2 < area.X + area.Right - 1;
            return unit.At.X < area.X ? cell.Y * 2 < area.Y + area.Bottom - 1 : cell.Y * 2 >= area.Y + area.Bottom;
        }

        private bool IsClosed(Cell cell) => _dungeon.IsSolid(cell, rules.OpenDoors);
    }
}
