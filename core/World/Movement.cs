using System.Numerics;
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

    private const double Diagonal = 1.4142135f;

    private readonly Game _game;
    private readonly Pathfinder _pathfinder;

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
    public readonly record struct Rules(Room? Within = null, bool AvoidUnits = false, bool OpenDoors = false, bool Blind = false);

    /// <summary>이미 그 목표에 와 서 있는지.</summary>
    public bool IsAt(Unit unit, PathGoal goal)
    {
        if (unit.Walk.IsStepping)
            return false;
        if (goal.IsExact)
            return unit.At == goal.Target.Corner;
        int gap = unit.Body.GapTo(goal.Target);
        return gap >= goal.Near && gap <= goal.Far && (!goal.NeedsSight || _game.Dungeon.HasSight(unit.Body, goal.Target));
    }

    /// <summary>길이 있는지와 그 길. 유닛을 움직이지는 않는다.</summary>
    public List<Cell>? Plan(Unit unit, PathGoal goal, Rules rules = default, double limit = double.MaxValue)
    {
        var start = unit.Walk.IsStepping ? unit.Walk.Next : unit.At;
        return _pathfinder.Find(new CellRect(start, unit.Definition.Size), goal, new UnitPath(_game, unit, rules), limit);
    }

    /// <summary>그 목표로 걷게 한다. 이미 가는 중이면 가던 길을 잇는다. 갈 길이 없으면 거짓이다.</summary>
    public bool Go(Unit unit, PathGoal goal, Rules rules = default, double haste = 1.0)
    {
        var walk = unit.Walk;
        walk.Haste = haste;
        if (IsAt(unit, goal))
        {
            Stop(unit);
            return true;
        }
        if (walk.Goal == goal && walk.Rules == rules && walk.Version == _game.Dungeon.Version && walk.Path.Count > 0)
            return true;
        if (Plan(unit, goal, rules) is not { } path)
        {
            walk.Halt();
            return false;
        }
        Follow(unit, goal, rules, path);
        return true;
    }

    /// <summary>걸음을 마치면 멈춘다.</summary>
    public void Stop(Unit unit) => unit.Walk.Halt();

    /// <summary>몸을 곧바로 다른 칸으로 옮긴다. 회피하거나 밀려날 때다.</summary>
    internal void Shift(Unit unit, Cell cell, double seconds)
    {
        var walk = unit.Walk;
        var start = unit.Position;
        Leave(unit);
        walk.Halt();
        walk.From = null;
        walk.Slide = start;
        walk.SlideSeconds = Math.Max(0.01, seconds);
        walk.SlideElapsed = 0.0;
        unit.At = cell;
        _game.Dungeon.Occupy(unit.Body, unit);
        _game.OnArrived(unit);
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
        if (Occupant(body, unit) is { } other)
        {
            WaitFor(unit, other, dt);
            return false;
        }

        walk.Path.RemoveAt(0);
        walk.Blocked = 0.0;
        walk.From = unit.At;
        walk.Next = next;
        walk.Progress = 0.0;
        var step = next - unit.At;
        walk.Length = step.X != 0 && step.Y != 0 ? Diagonal : 1.0;
        unit.Facing = Facings.Of(new Vector2(step.X, step.Y)) ?? unit.Facing;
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
            // 적은 비켜 주지 않는다. 바로 다른 길을 찾고, 없으면 멈춰서 싸울지 정하게 한다.
            Reroute(unit);
            return;
        }
        if (_game.IsIdle(other))
            StepAside(other, unit);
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

    /// <summary>할 일 없이 서 있는 아군이 지나갈 아군에게 길을 내준다.</summary>
    private void StepAside(Unit idle, Unit passer)
    {
        if (idle.Walk.IsMoving || !idle.CanMove)
            return;
        var room = _game.Dungeon.RoomAt(idle.At);
        Cell? best = null;
        double bestScore = double.MaxValue;
        for (var side = Facing.North; side <= Facing.NorthWest; side++)
        {
            var cell = idle.At + side.Step();
            var body = new CellRect(cell, idle.Definition.Size);
            if (!_game.Dungeon.IsFree(body, idle) || (room is not null && _game.Dungeon.RoomAt(cell) != room))
                continue;
            double score = passer.Walk.Path.Take(6).Count(c => body.Overlaps(new CellRect(c, passer.Definition.Size))) * 10.0
                + (side.IsDiagonal() ? 0.5 : 0.0) + (_game.Dungeon.DoorAt(cell) is null ? 0.0 : 5.0);
            if (score < bestScore)
                (best, bestScore) = (cell, score);
        }
        if (best is not { } aside)
            return;
        idle.AsideUntil = _game.Time + 1.5;
        Go(idle, PathGoal.Exactly(aside));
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

    /// <summary>한 유닛이 지날 수 있는 칸을 정하는 규칙.</summary>
    private readonly struct UnitPath(Game game, Unit unit, Rules rules) : IPathRules
    {
        private readonly Dungeon _dungeon = game.Dungeon;
        private readonly Door? _standingIn = game.Dungeon.DoorAt(unit.At);

        public double Enter(Cell cell)
        {
            if (IsClosed(cell) || _dungeon.ItemAt(cell) is not null)
                return -1.0;
            if (!rules.Blind && unit.Mind is { } mind && !mind.HasSeen(_dungeon.Index(cell)))
                return -1.0;

            var room = _dungeon.RoomAt(cell);
            if (room is null)
            {
                // 방을 벗어나지 않는 동안에는 문턱에도 들어서지 않는다. 이미 문턱에 서 있으면 그 문은 지난다.
                var door = _dungeon.DoorAt(cell);
                if (rules.Within is not null && door != _standingIn)
                    return -1.0;
                if (door is { IsPassage: true } && !unit.IsHuman)
                    return -1.0;
            }
            else if ((rules.Within is not null && room != rules.Within && _standingIn?.Joins(room) != true)
                || (room.IsHall && !unit.IsHuman)
                || (unit.IsHuman && game.Territory.IsClosedToHumans(room)))
            {
                return -1.0;
            }

            double cost = 0.0;
            if (_dungeon.StructureAt(cell) is { Definition.IsTrap: true } trap && trap.Owner != unit.Side && game.Traps.Knows(unit, trap))
                cost += TrapCost;
            if (_dungeon.UnitAt(cell) is { } other && other != unit)
            {
                if (other.IsEnemyOf(unit))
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

        private bool IsClosed(Cell cell) =>
            _dungeon.IsRock(cell)
            || (!rules.OpenDoors && _dungeon.DoorAt(cell) is { IsShut: true })
            || _dungeon.StructureAt(cell) is { IsSolid: true, Definition.IsWalkable: false };
    }
}
