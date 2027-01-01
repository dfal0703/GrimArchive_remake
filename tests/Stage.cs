using Grim.Core;
using Grim.Core.Data;
using Grim.Core.Geometry;
using Grim.Core.Humans;
using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Tests;

/// <summary>시험할 판을 꾸민다. 필요한 것만 놓을 수 있게 야생과 침공을 뺀 던전에서 시작한다.</summary>
internal static class Stage
{
    public static GameData Data { get; } = Files.Load();

    /// <summary>모든 방을 확보하고 문도 모두 새로 세운, 아무도 없는 던전. 따로 정하지 않으면 침공도 오지 않는다.</summary>
    /// <param name="interval">침공이 오는 간격(초)</param>
    /// <param name="longest">앞선 침공이 끝나지 않아도 다음을 세기 시작하는 때(초). 따로 정하지 않으면 기다리지 않는다</param>
    /// <param name="data">유닛의 값을 바꾼 데이터. 따로 정하지 않으면 게임의 것이다</param>
    public static Game Empty(ulong seed = 1, double interval = 1e9, double longest = 0.1, GameData? data = null)
    {
        data ??= Data;
        var plan = data.Invasions with { FirstDelay = interval, Interval = interval, Longest = longest };
        var game = new Game(data with { Invasions = plan }, seed);
        foreach (var unit in game.Units.Where(u => !u.Definition.Structure).ToList())
            game.Units.Vanish(unit);
        foreach (var structure in game.Dungeon.Structures)
            structure.Line?.Clear();
        foreach (var door in game.Dungeon.Doors)
            door.Owner = Side.Dungeon;
        foreach (var room in game.Dungeon.Rooms.Skip(1))
        {
            room.Entered = true;
            if (!room.IsCleared)
                game.Territory.Clear(room);
        }
        game.Step();
        game.TakeEvents();
        return game;
    }

    /// <summary>자원을 넉넉히 준다.</summary>
    public static Game Rich(this Game game, double energy = 10000.0, double shards = 1000.0)
    {
        game.Treasury.Refund(new Cost(energy, shards));
        return game;
    }

    public static Room Room(this Game game, string id) => game.Dungeon.Room(id);

    /// <summary>던전이나 야생의 유닛을 그 칸에 세운다.</summary>
    public static Unit Put(this Game game, string unit, int x, int y, Side side = Side.Dungeon, Facing facing = Facing.South)
    {
        var put = game.Units.Spawn(game.Data.Unit(unit), side, new Cell(x, y), facing);
        put.Home = new Post(put.At, facing);
        return put;
    }

    /// <summary>파티를 만들어 그 칸들에 세운다. 첫 사람이 리더다.</summary>
    public static List<Unit> Send(this Game game, MissionKind mission, params (string Unit, int X, int Y)[] members) =>
        game.Send(mission, hasLeader: true, members);

    public static List<Unit> Send(this Game game, MissionKind mission, bool hasLeader, params (string Unit, int X, int Y)[] members) =>
        game.Send(mission, hasLeader, null, members);

    /// <param name="concept">무리의 성격. 정하지 않으면 리더가 강공격, 제압, 보호를 명령하지 않는다</param>
    public static List<Unit> Send(this Game game, MissionKind mission, bool hasLeader, string? concept, params (string Unit, int X, int Y)[] members)
    {
        var plan = new PartyPlan("시험 파티", mission, null, [.. members.Select(m => game.Data.Unit(m.Unit))], hasLeader,
            Concept: game.Data.Invasions.Concepts.FirstOrDefault(c => c.Id == concept));
        var party = game.Expeditions.Send(plan, wave: 1, line: 0);
        while (party.Coming.Count > 0)
            game.Step();
        for (int i = 0; i < members.Length; i++)
        {
            var unit = party.Members[i];
            game.Movement.Shift(unit, new Cell(members[i].X, members[i].Y), 0.01);
            unit.Mind!.Squad.Room = unit.Room;
            unit.Mind.Squad.Stage = SquadStage.Act;
            unit.Mind.Squad.Elapsed = 0.0;
            unit.Mind.Slot = null;
        }
        return party.Members;
    }

    /// <summary>아직 아무 데도 놓지 않은 시체.</summary>
    public static Item Corpse(this Game game) =>
        new(game.NextId(), ItemKind.Corpse, 3.0) { Of = game.Data.Unit("tumbler"), Side = Side.Wild };

    /// <summary>그 칸들을 시체로 막는다. 지나갈 수는 없지만 너머가 보인다.</summary>
    public static void Barricade(this Game game, params (int X, int Y)[] cells)
    {
        foreach (var (x, y) in cells)
            game.Dungeon.Put(game.Corpse(), new Cell(x, y));
    }

    /// <summary>그 칸들에 우리 성벽을 세운다.</summary>
    public static void Wall(this Game game, params (int X, int Y)[] cells)
    {
        foreach (var (x, y) in cells)
            game.Facilities.Create(game.Data.Structure("block_wall"), At(x, y), Facing.South, game.Dungeon.RoomAt(new Cell(x, y))!, Side.Dungeon);
    }

    /// <summary>시간을 흘려보내며 일어난 일을 모은다.</summary>
    public static List<GameEvent> Run(this Game game, double seconds)
    {
        var events = new List<GameEvent>();
        for (int i = 0; i < seconds / Game.StepSeconds; i++)
        {
            game.Step();
            events.AddRange(game.TakeEvents());
        }
        return events;
    }

    /// <summary>그렇게 될 때까지 시간을 흘려보낸다. 끝내 안 되면 거짓이다.</summary>
    public static bool RunUntil(this Game game, Func<bool> done, double seconds = 60.0)
    {
        for (int i = 0; i < seconds / Game.StepSeconds; i++)
        {
            if (done())
                return true;
            game.Step();
        }
        return done();
    }

    /// <summary>생각하지 않고 가만히 있게 한다. 적을 새로 보거나 맞으면 깨어난다.</summary>
    public static Unit Freeze(this Unit unit)
    {
        unit.Think = 1e9;
        return unit;
    }

    public static CellRect At(int x, int y, int width = 1, int height = 1) => new(x, y, width, height);
}
