using System.Numerics;
using Grim.Core.Units;

namespace Grim.Core.World;

/// <summary>유닛이 걷는 일. 앞이 막히면 기다리거나 돌아간다.</summary>
public sealed class Movement
{
    /// <summary>계단을 건너와 설 수 있는 가장 먼 거리(칸).</summary>
    private const int FarthestLanding = 3;

    private readonly Game _game;
    private readonly Yielding _yielding;

    internal Movement(Game game)
    {
        _game = game;
        _yielding = new Yielding(game);
    }

    /// <summary>이미 그 목표에 와 서 있는지.</summary>
    public bool IsAt(Unit unit, PathGoal goal) => !unit.Walk.IsStepping && goal.IsMet(_game.Dungeon, unit.Body);

    /// <summary>발을 디뎌도 되는 빈자리인지. 알고 피할 함정이 있어도 안 된다.</summary>
    internal bool CanStand(Unit unit, CellRect body) => _game.Dungeon.IsFree(body, unit) && !_game.Traps.IsKnownAt(unit, body);

    /// <summary>그 목표로 걷게 한다. 이미 가는 중이면 가던 길을 잇는다. 갈 길이 없으면 거짓이다.</summary>
    public bool Go(Unit unit, PathGoal goal, WalkRules rules = default, double haste = 1.0)
    {
        var walk = unit.Walk;
        // 마주 오는 아군에게 길을 내주는 동안에는 가던 길을 잠시 미룬다.
        if (walk.IsYielding(_game.Time))
            return true;
        walk.Haste = haste;
        if (IsAt(unit, goal))
        {
            Stop(unit);
            return true;
        }
        if (_game.Routes.IsOnWay(unit, goal, rules))
            return true;
        if (_game.Routes.Plan(unit, goal, rules) is not { } path)
        {
            walk.Halt();
            return false;
        }
        walk.Follow(goal, rules, path, _game.Dungeon.Version);
        return true;
    }

    /// <summary>그 옆에 붙는다. 빈 옆자리가 있으면 그리로 가고, 없으면 자리가 날 때까지 뒤에 선다.</summary>
    public bool GoBeside(Unit unit, CellRect area)
    {
        var goal = PathGoal.Within(area, 1);
        if (unit.Walk is { Path.Count: > 0 } walk && walk.Goal == goal)
            return Go(unit, goal, walk.Rules);
        return Go(unit, goal, new WalkRules(AvoidUnits: true)) || Go(unit, goal);
    }

    /// <summary>걸음을 마치면 멈춘다.</summary>
    public void Stop(Unit unit) => unit.Walk.Halt();

    /// <summary>몸을 곧바로 다른 칸으로 옮긴다. 회피하거나 밀려날 때다.</summary>
    internal void Shift(Unit unit, Cell cell, double seconds)
    {
        var start = unit.Position;
        Leave(unit);
        Place(unit, cell, start, seconds);
        Arrive(unit);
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
        Arrive(one);
        if (other.IsAlive)
            Arrive(other);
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
        Leave(unit);
        unit.Walk.Halt();
        unit.Walk.Slide = null;
        unit.Walk.Speed = 0.0;
        unit.At = cell;
        unit.Turn(end.Room.Area.Center - end.Area.Center);
        _game.Dungeon.Occupy(unit.Body, unit);
        _game.Fighting.LoseAim(unit);
        _game.Senses.LoseTrack(unit);
        _game.Emit(new Climbed(unit));
        Arrive(unit);
        return true;
    }

    /// <summary>계단에서 바로 보이는 빈자리 가운데 가장 가까운 곳. 아는 함정은 다른 자리가 없을 때만 밟는다.</summary>
    private Cell? LandingAt(Unit unit, StairEnd end) => end.Area.Grow(FarthestLanding).Cells()
        .Select(unit.BodyAt)
        .Where(b => end.Room.Area.Contains(b) && _game.Dungeon.IsFree(b, unit) && _game.Dungeon.HasSight(b, end.Area))
        .OrderBy(b => _game.Traps.IsKnownAt(unit, b)).ThenBy(b => Vector2.DistanceSquared(b.Center, end.Area.Center))
        .Select(b => (Cell?)b.Corner)
        .FirstOrDefault();

    /// <summary>한 걸음을 마쳤거나, 밀리거나 뛰어 새 칸에 섰다.</summary>
    private void Arrive(Unit unit)
    {
        _game.Senses.Noise(unit.Eye, NoiseKind.Step, unit);
        if (_game.Dungeon.RoomAt(unit.At) is { } room && room != unit.Room)
        {
            unit.Room = room;
            _game.Territory.OnEntered(unit, room);
        }
        _game.Traps.OnStep(unit);
    }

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
            _game.Dungeon.Release(unit.BodyAt(from), unit);
            _game.Dungeon.Release(unit.BodyAt(unit.Walk.Next), unit);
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
        // 방금 들어선 칸의 함정에 죽었으면 거기서 끝이다. 다음 걸음을 떼면 죽은 몸이 그 앞 칸을 차지해 길을 막는다.
        if (!unit.IsAlive)
            return;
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
        double top = unit.Pace;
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
        _game.Dungeon.Release(unit.BodyAt(walk.From!.Value), unit, unit.Body);
        walk.From = null;
        walk.Progress = 0.0;
        Arrive(unit);
        return dt - left;
    }

    private bool TryBegin(Unit unit, double dt)
    {
        var walk = unit.Walk;
        var dungeon = _game.Dungeon;
        if (walk.Version != dungeon.Version && !Reroute(unit))
            return false;

        var next = walk.Path[0];
        var body = unit.BodyAt(next);
        if (dungeon.IsBlocked(body))
        {
            walk.Halt();
            return false;
        }
        // 막혀 서 있는 동안에도 가려던 쪽을 본다. 그래야 앞을 막아선 적을 알아챈다. 싸우다 물러나거나 비켜설 때는 상대를 보며 걷는다.
        var step = next - unit.At;
        bool facesFoe = unit.Target is not null && (unit.Intent == Intent.KeepDistance || walk.IsYielding(_game.Time));
        unit.Turn(facesFoe ? unit.Target!.Position - unit.Position : step.ToVector());
        if (dungeon.Occupant(body, unit) is { } other)
        {
            WaitFor(unit, other, dt);
            return false;
        }
        if (_yielding.Oncoming(unit) is { } first)
        {
            // 나올 길을 막고 서 있으면 비켜서고, 아니면 그 자리에서 기다린다.
            walk.Speed = 0.0;
            if (!first.Walk.Path.Contains(unit.At) || !_yielding.GiveWay(unit, first))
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
        walk.Length = Walk.LengthOf(step);
        _yielding.OnStep(unit);
        dungeon.Occupy(body, unit);
        return true;
    }

    /// <summary>앞이 막혔다. 비켜 달라고 하고, 잠시 기다리다가 돌아갈 길을 찾는다.</summary>
    private void WaitFor(Unit unit, Unit other, double dt)
    {
        var walk = unit.Walk;
        walk.Speed = 0.0;
        walk.Blocked += dt;
        if (unit.IsEnemyOf(other))
        {
            // 적은 비켜 주지 않는다. 바로 다른 길을 찾고, 없으면 멈춰서 싸울지 정하게 한다. 적이 있는 줄 알고 온 길이면 그 앞에 선다.
            if (!walk.Rules.PastEnemies)
                Reroute(unit);
            return;
        }
        if (_yielding.Ask(unit, other))
            return;
        var tuning = _game.Tuning.Movement;
        if (walk.Blocked < tuning.DetourAfter)
            return;

        // 한 번에 몰아서 찾지 않도록, 못 찾으면 그만큼 더 기다렸다가 다시 찾는다.
        double waited = walk.Blocked;
        if (Math.Floor(waited / tuning.DetourAfter) == Math.Floor((waited - dt) / tuning.DetourAfter))
            return;
        double limit = Routes.Length(unit.At, walk.Path) + tuning.DetourCells;
        if (walk.Goal is { } goal && _game.Routes.Plan(unit, goal, walk.Rules with { AvoidUnits = true }, limit) is { Count: > 0 } detour)
        {
            walk.Follow(goal, walk.Rules, detour, _game.Dungeon.Version);
            return;
        }
        if (waited >= tuning.GiveUpAfter)
            walk.Halt();
    }

    /// <summary>가던 목표까지 길을 다시 찾는다. 갈 길이 없으면 멈춰 선다.</summary>
    private bool Reroute(Unit unit)
    {
        var walk = unit.Walk;
        if (walk.Goal is not { } goal || _game.Routes.Plan(unit, goal, walk.Rules) is not { } path)
        {
            walk.Halt();
            return false;
        }
        walk.Follow(goal, walk.Rules, path, _game.Dungeon.Version);
        return path.Count > 0;
    }
}
