using System.Numerics;
using Grim.Core.Commands;
using Grim.Core.Humans;
using Grim.Core.Units;

namespace Grim.Core.World;

/// <summary>문과 시설을 두드려 부수는 일. 공격력과 상관없이 한 명이 정해진 빠르기로 부순다.</summary>
public sealed class Demolition
{
    /// <summary>한 번 내려치는 간격(초).</summary>
    private const double SwingSeconds = 0.6;

    private readonly Game _game;

    internal Demolition(Game game) => _game = game;

    /// <summary>길을 막은 시체를 짓밟는다. 다 상해 사라졌으면 참이다.</summary>
    internal bool Trample(Unit unit, Item corpse, double dt)
    {
        if (corpse.At is not { } at || !Swing(unit, at.Center, dt))
            return false;
        corpse.Ruin += SwingSeconds / _game.Tuning.Building.CorpseSeconds;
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

    private void BreakDoor(Door door)
    {
        door.IsOpen = false;
        if (door.Job is { Started: false } job)
            _game.Treasury.Free(job.Cost);
        door.Job = null;
        _game.Dungeon.NoteChange();
        _game.Emit(new DoorBroken(door));
    }
}
