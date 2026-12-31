using System.Numerics;
using Grim.Core.Units;

namespace Grim.Core.World;

/// <summary>문과 시설을 두드려 부수는 일. 진영이나 공격력과 상관없이 한 명이 정해진 빠르기로 부순다.</summary>
public sealed class Demolition
{
    /// <summary>한 번 내려치는 간격(초).</summary>
    private const double SwingSeconds = 0.6;

    private readonly Game _game;

    internal Demolition(Game game) => _game = game;

    /// <summary>싸우러 갈 길을 내려고 그 칸을 막은 것을 치울 수 있는지. 시체와 남의 벽이다.</summary>
    internal bool CanClear(Unit unit, Cell cell) => _game.Dungeon.ItemAt(cell) is { Kind: ItemKind.Corpse }
        || (_game.Dungeon.StructureAt(cell) is { Definition.Kind: StructureKind.Wall } wall && wall.Owner != unit.Side);

    /// <summary>길을 막은 시체를 짓밟는다. 몸이 크면 그만큼 빨리 뭉갠다. 다 상해 사라졌으면 참이다.</summary>
    internal bool Trample(Unit unit, Item corpse, double dt)
    {
        if (corpse.At is not { } at || !Swing(unit, at.Center, dt))
            return false;
        corpse.Ruin += SwingSeconds / _game.Tuning.Building.CorpseSeconds * unit.Definition.Size.Area;
        if (corpse.Ruin < 1.0)
            return false;
        _game.Dungeon.Take(corpse);
        _game.Emit(new ItemRuined(corpse, at, unit));
        return true;
    }

    /// <summary>한 번 내려칠 때가 되었는지. 되었으면 소리를 낸다.</summary>
    private bool Swing(Unit unit, Vector2 at, double dt)
    {
        unit.Facing = Facings.Of(at - unit.Position) ?? unit.Facing;
        unit.Swing += dt;
        if (unit.Swing < SwingSeconds)
            return false;
        unit.Swing -= SwingSeconds;
        _game.Senses.Noise(unit.Eye, NoiseKind.Blow, unit);
        return true;
    }

    /// <summary>
    /// 맞닿을 자리를 찾아가 두드린다. 문은 바로 앞에 먼저 서고, 앞이 다 찼으면 모서리에 선다. 붙을 자리가 없으면 뒤에서 기다린다.
    /// </summary>
    /// <param name="within">이 방을 벗어나지 않는다</param>
    internal void Assault(Unit unit, IWorkSite site, Room? within, double haste, double dt)
    {
        var beside = new Movement.Rules(within, AvoidUnits: true);
        if (site is Door door && FrontOf(unit, door) is { } front && _game.Movement.Go(unit, PathGoal.Exactly(front), beside, haste))
            return;
        if (!unit.Walk.IsStepping && _game.Dungeon.Reaches(unit.Body, site.Area, 1))
        {
            _game.Movement.Stop(unit);
            Strike(unit, site, dt);
            return;
        }
        var goal = PathGoal.Within(site.Area, 1);
        if (!_game.Movement.Go(unit, goal, beside, haste) && unit.Body.GapTo(site.Area) > 3)
            _game.Movement.Go(unit, goal, new Movement.Rules(within), haste);
    }

    /// <summary>문 바로 앞의 빈자리 가운데 가장 가까운 곳. 이미 앞에 서 있거나 빈자리가 없으면 null이다.</summary>
    private Cell? FrontOf(Unit unit, Door door)
    {
        bool IsBefore(CellRect body) => body.GapTo(door.Area) == 1
            && (door.IsVertical ? body.X < door.Area.Right && body.Right > door.Area.X : body.Y < door.Area.Bottom && body.Bottom > door.Area.Y);

        var size = unit.Definition.Size;
        if (IsBefore(unit.Body) && !unit.Walk.IsStepping)
            return null;
        Cell? best = null;
        float bestAway = float.MaxValue;
        foreach (var cell in door.Area.Grow(Math.Max(size.Width, size.Height)).Cells())
        {
            var body = new CellRect(cell, size);
            float away = Vector2.DistanceSquared(body.Center, unit.Position);
            if (away < bestAway && IsBefore(body) && _game.Dungeon.RoomAt(cell) == unit.Room && _game.Dungeon.IsFree(body, unit))
                (best, bestAway) = (cell, away);
        }
        return best;
    }

    /// <summary>맞닿아 선 유닛이 두드린다. 부서졌으면 참이다.</summary>
    internal bool Strike(Unit unit, IWorkSite site, double dt)
    {
        if (!Swing(unit, site.Area.Center, dt))
            return false;
        double damage = _game.Tuning.Building.StrikePower * SwingSeconds;
        _game.Emit(new SiteStruck(site, unit));
        switch (site)
        {
            case Door door:
                door.LastStruck = _game.Time;
                door.Health = Math.Max(0.0, door.Health - damage);
                if (door.Health > 0.0)
                    return false;
                BreakDoor(door);
                return true;
            case Structure structure:
                structure.LastStruck = _game.Time;
                structure.Health = Math.Max(0.0, structure.Health - damage);
                if (structure.Health > 0.0)
                    return false;
                if (structure.Definition.Kind == StructureKind.Core)
                    _game.Core.Break();
                else
                    _game.Collapse(structure);
                return true;
            default:
                return false;
        }
    }

    internal void BreakDoor(Door door)
    {
        door.Health = 0.0;
        door.IsOpen = false;
        if (door.Job is { Started: false } job)
            _game.Treasury.Free(job.Cost);
        door.Job = null;
        _game.Dungeon.NoteChange();
        _game.Emit(new DoorBroken(door));
    }
}
