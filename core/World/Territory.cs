using Grim.Core.Units;

namespace Grim.Core.World;

/// <summary>방의 주인과 문. 방을 언제 확보하는지, 플레이어에게 어디까지 보이는지를 정한다.</summary>
public sealed class Territory
{
    /// <summary>방을 살피는 간격(초).</summary>
    private const double Interval = 0.2;

    private readonly Game _game;
    private readonly HashSet<Room> _lit = [];
    private readonly HashSet<Room> _known = [];
    private double _next;

    internal Territory(Game game) => _game = game;

    /// <summary>문 앞뒤 두 줄에 누군가의 몸이 있는지. 그러면 문을 닫지 못한다.</summary>
    public bool HasBodiesNear(Door door)
    {
        foreach (var cell in door.Threshold(2).Cells())
        {
            if (_game.Dungeon.UnitAt(cell) is not null)
                return true;
        }
        return false;
    }

    /// <summary>인류가 들어가지 않는 방인지. 플레이어가 아직 확보하지 않은 야생의 방에는 발을 들이지 않는다.</summary>
    public bool IsClosedToHumans(Room room) => room is { IsHall: false, IsCleared: false };

    /// <summary>지금 화면에 보이는 방. 아군이 있는 방과 문으로 이어진 방, 확보한 방, 그리고 던전 입구다.</summary>
    public bool IsLit(Room room) => _lit.Contains(room);

    /// <summary>한 번이라도 보아 지형을 아는 방.</summary>
    public bool IsKnown(Room room) => _known.Contains(room);

    /// <summary>양쪽 방 가운데 하나라도 알면 그 사이의 문도 안다.</summary>
    public bool IsKnown(Door door) => IsKnown(door.A) || IsKnown(door.B);

    /// <summary>플레이어의 화면에 그 유닛이 보이는지. 던전 밖의 어둠 속에 있는 인류는 보이지 않는다.</summary>
    public bool CanSee(Unit unit)
    {
        if (unit.Side == Side.Dungeon)
            return true;
        if (!unit.IsPresent || _game.Dungeon.Definition.Hall.Outside.Contains(unit.At))
            return false;
        bool lit = _game.Dungeon.DoorAt(unit.At) is { } door ? IsLit(door.A) || IsLit(door.B) : IsLit(unit.Room);
        return lit && (unit.Stats.Stealth < 50.0 || _game.Units.Any(u => u.Side == Side.Dungeon && u.Awareness.Sees(unit)));
    }

    /// <summary>그 방에서 플레이어의 화면에 보이는 적의 수. 방어 건물은 세지 않는다.</summary>
    public int CountFoes(Room room) =>
        _game.Units.Count(u => u.Side != Side.Dungeon && u.Room == room && !u.Definition.Structure && CanSee(u));

    /// <summary>유닛이 다른 방에 들어섰다.</summary>
    internal void OnEntered(Unit unit, Room room)
    {
        if (unit.Side != Side.Dungeon || room.Entered || unit.Definition.Structure)
            return;
        room.Entered = true;
        _next = 0.0;
        // 만들던 야생 유닛은 침입자가 들어서는 순간 서둘러 완성되어 나온다.
        foreach (var structure in _game.Dungeon.Structures)
        {
            if (structure.Room == room && structure is { Owner: Side.Wild, Line: { Current: not null } line })
                line.Elapsed = line.Seconds;
        }
    }

    internal void Step(double dt)
    {
        StepDoors(dt);
        _next -= dt;
        if (_next > 0.0)
            return;
        _next = Interval;
        foreach (var room in _game.Dungeon.Rooms)
        {
            if (!room.IsCleared && room.Entered && IsEmptyOfEnemies(room))
                Clear(room);
        }
        Light();
    }

    /// <summary>방 안에 살아 있는 적이 없는지. 방어 건물은 세지 않는다.</summary>
    public bool IsEmptyOfEnemies(Room room)
    {
        foreach (var unit in _game.Units)
        {
            if (unit.IsAlive && unit.Side != Side.Dungeon && !unit.Definition.Structure
                && (unit.Room == room || unit.Body.Overlaps(room.Area)))
                return false;
        }
        // 나올 때가 된 야생 유닛이 아직 시설 안에 있으면 기다린다.
        return !_game.Dungeon.Structures.Any(s => s.Room == room && s is { Owner: Side.Wild, IsBuilt: true, Line.Current: not null });
    }

    /// <summary>방을 확보한다. 남은 시설은 던전의 것이 되고, 그 방에 있던 종류를 지을 수 있게 된다.</summary>
    internal void Clear(Room room)
    {
        room.IsCleared = true;
        foreach (var structure in _game.Dungeon.Structures)
        {
            if (structure.Room != room || structure.Owner != Side.Wild)
                continue;
            structure.Owner = Side.Dungeon;
            structure.Line?.Clear();
            if (structure.Turret is { } turret)
                _game.Units.TakeOver(turret);
        }
        var floor = _game.Dungeon.Definition;
        foreach (var placement in floor.Structures)
        {
            if (room.Area.Contains(placement.At))
                _game.Industry.Unlock(_game.Data.Structure(placement.Structure));
        }
        foreach (string id in room.Definition.Unlocks ?? [])
            _game.Industry.Unlock(_game.Data.Structure(id));
        // 문 너머에서 인류가 먼저 쓰러뜨린 야생 유닛도 있을 수 있다. 그 방에 살던 종류는 확보할 때 함께 풀어 준다.
        foreach (var placement in floor.Units)
        {
            if (placement.Side == Side.Wild && room.Area.Contains(placement.At))
                _game.Industry.Unlock(_game.Data.Unit(placement.Unit));
        }
        _game.Emit(new RoomCleared(room));
        _game.Dungeon.NoteChange();
        Light();
    }

    internal void Light()
    {
        _lit.Clear();
        _lit.Add(_game.Dungeon.Hall);
        foreach (var room in _game.Dungeon.Rooms)
        {
            if (room.IsCleared)
                _lit.Add(room);
        }
        foreach (var unit in _game.Units)
        {
            if (unit.Side != Side.Dungeon || !unit.IsAlive)
                continue;
            _lit.Add(unit.Room);
            foreach (var door in unit.Room.Doors)
                _lit.Add(door.Other(unit.Room));
        }
        _known.UnionWith(_lit);
    }

    /// <summary>부수던 손이 멈춘 문은 조금씩 제 모습을 되찾는다.</summary>
    private void StepDoors(double dt)
    {
        var tuning = _game.Tuning.Building;
        foreach (var door in _game.Dungeon.Doors)
        {
            if (door.IsStanding && door.Health < door.MaxHealth && _game.Time - door.LastStruck > tuning.DoorHealthDelay)
                door.Health = Math.Min(door.MaxHealth, door.Health + tuning.DoorHealthReturn * dt);
        }
    }
}
