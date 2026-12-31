using Grim.Core;
using Grim.Core.Commands;
using Grim.Core.Data;
using Grim.Core.Dev;
using Grim.Core.Geometry;
using Grim.Core.Humans;
using Grim.Core.World;

namespace Grim.Tests;

/// <summary>디버그 메뉴. 규칙을 건너뛰어도 그 뒤의 판은 여느 판처럼 흘러야 한다.</summary>
public class DebugTests
{
    [Fact]
    public void 일층을_모두_확보하면_부수며_나아간_것처럼_야생과_문이_사라진다()
    {
        var game = new Game(Stage.Data, 1);
        Assert.Null(Do(game, DebugAction.SecureFloor));
        var events = game.TakeEvents();
        Assert.Contains(events, e => e is IllusionLifted);
        Assert.Equal(5, events.Count(e => e is RoomCleared));
        game.Step();
        Assert.All(game.Dungeon.Rooms.Skip(1), r => Assert.True(r.IsCleared));
        Assert.DoesNotContain(game.Units, u => u.Side == Side.Wild);
        // 문의 주인은 바뀌지 않는다. 다시 세워야 우리 것이 된다.
        Assert.All(game.Dungeon.Doors, d => Assert.True(d is { IsStanding: false, Owner: Side.Wild }));
        // 그 층에 살던 종류는 나온 적 없는 신호수까지 모두 만들 수 있다.
        var wild = Stage.Data.Floor.Units.Select(u => u.Unit).Append("signalman").Distinct();
        Assert.All(wild, id => Assert.True(game.Industry.IsUnlocked(game.Data.Unit(id))));
        Assert.Equal(Refusal.NotAvailable, Do(game, DebugAction.SecureFloor));
    }

    [Fact]
    public void 점령_파티는_차례를_기다리지_않고_들어와_코어를_부수고_던전을_빼앗는다()
    {
        var game = new Game(Stage.Data, 1);
        Do(game, DebugAction.SecureFloor);
        Do(game, DebugAction.ActivateCore);
        Assert.Null(Do(game, DebugAction.SendOccupiers));
        var party = Assert.Single(game.Expeditions.Parties, p => p.Mission == MissionKind.Occupy);
        Assert.True(game.RunUntil(() => party.Members.Count == 6 && party.Present.All(u => !u.Room.IsHall), 10.0));
        Assert.True(game.RunUntil(() => game.Core.State == CoreState.Broken, 180.0));
        Assert.True(game.RunUntil(() => game.Defeat is not null, 60.0));
        Assert.Equal(Outcome.Captured, game.Defeat);
    }

    [Fact]
    public void 다음_침공은_와_있는_침공이_끝나기를_기다리지_않고_온다()
    {
        var game = new Game(Stage.Data, 1);
        Assert.True(game.RunUntil(() => game.Invasions.Arrived == 1, 5.0));
        Assert.True(game.Invasions.IsUnderWay);
        Assert.Null(Do(game, DebugAction.HurryInvasion));
        game.Step();
        Assert.Equal(2, game.Invasions.Arrived);
        // 걸어 들어올 시간이 지나면 1층에 내려와 있다.
        var party = game.Invasions.Raiding[0];
        Assert.True(game.RunUntil(() => party.Present.Any(u => !u.Room.IsHall), 30.0));
        // 그다음 침공은 평소처럼 이번 침공이 끝난 뒤에 센다.
        Assert.Equal(Stage.Data.Invasions.Interval, game.Invasions.Countdown, 0.1);
    }

    [Fact]
    public void 코어는_확보하지_않아도_깨우고_부수고_값없이_되살린다()
    {
        var game = new Game(Stage.Data, 1);
        Assert.Equal(Refusal.NeedsCore, Do(game, DebugAction.BreakCore));
        Assert.Equal(Refusal.NotAvailable, Do(game, DebugAction.RestoreCore));
        Assert.Null(Do(game, DebugAction.ActivateCore));
        Assert.Equal(CoreState.Active, game.Core.State);
        Assert.Equal(Refusal.NotAvailable, Do(game, DebugAction.ActivateCore));

        Assert.Null(Do(game, DebugAction.BreakCore));
        Assert.NotNull(game.Core.Shard);
        double before = game.Treasury.Stock.Energy;
        Assert.Null(Do(game, DebugAction.RestoreCore));
        Assert.Equal(CoreState.Active, game.Core.State);
        Assert.Equal(1.0, game.Core.Heart.Health / game.Core.Heart.MaxHealth, 6);
        Assert.Null(game.Core.Shard);
        Assert.Equal(before, game.Treasury.Stock.Energy, 6);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void 되살리던_일이_있으면_들인_자원을_돌려받고_곧바로_되살린다(bool isStarted)
    {
        var game = Stage.Empty().Rich();
        var worker = game.Put("tumbler", 26, 14);
        Do(game, DebugAction.ActivateCore);
        Do(game, DebugAction.BreakCore);
        double before = game.Treasury.Available.Energy;
        Assert.Null(game.Do(new JobCommand(SiteId.Of(game.Core.Heart), JobKind.Restore, [])));
        if (isStarted)
            Assert.True(game.RunUntil(() => game.Core.IsRestoring, 20.0));
        Assert.Null(Do(game, DebugAction.RestoreCore));
        Assert.Equal(before, game.Treasury.Available.Energy, 6);
        Assert.Null(game.Core.Heart.Job);
        Assert.Null(worker.Order);
        Assert.True(game.Core.LetsFacilitiesRun);
    }

    [Fact]
    public void 인류_창을_열면_걸어_둔_연구의_자원은_돌려받는다()
    {
        var game = Stage.Empty().Rich();
        Do(game, DebugAction.ActivateCore);
        var studio = game.CreateStructure(game.Data.Structure("popup_studio"), Stage.At(18, 11, 2, 2), Facing.South, game.Room("palace"), Side.Dungeon);
        double before = game.Treasury.Available.Energy;
        Assert.Null(game.Do(new ResearchCommand(studio.Id, "fieldbook")));
        Assert.Null(Do(game, DebugAction.RevealHumans));
        Assert.All(Enum.GetValues<HumanInsight>(), i => Assert.True(game.Laboratory.Has(i)));
        Assert.Empty(studio.Queue);
        Assert.Equal(before, game.Treasury.Available.Energy, 6);
        Assert.Equal(Refusal.NotAvailable, Do(game, DebugAction.RevealHumans));
    }

    [Fact]
    public void 자원을_바꾸면_쓸_수_있는_양이_그만큼이_되고_걸어_둔_일은_이어진다()
    {
        var game = Stage.Empty().Rich();
        Assert.Null(game.Do(new PlanCommand("block_wall", new Cell(13, 44), Facing.South, [])));
        double held = game.Treasury.Held.Energy;
        Assert.True(held > 0.0);
        Assert.Null(game.Do(new DebugStockCommand(0.0, 40.0)));
        Assert.Equal(new Cost(0.0, 40.0), game.Treasury.Available);
        Assert.Equal(held, game.Treasury.Held.Energy);

        game.Put("tumbler", 12, 43);
        game.Do(new AssistCommand([], SiteId.Of(game.Dungeon.StructureAt(new Cell(13, 44))!)));
        Assert.True(game.RunUntil(() => game.Dungeon.StructureAt(new Cell(13, 44)) is { IsBuilt: true }, 20.0));
        Assert.Equal(0.0, game.Treasury.Stock.Energy, 6);
    }

    [Fact]
    public void 디버그_메뉴를_쓴_판도_저장했다가_똑같이_이어_한다()
    {
        var session = new Session(Stage.Data, 7);
        var pilot = new AutoPilot(session.Game, session.Do);
        var actions = new Queue<Command>([
            new DebugCommand(DebugAction.HurryInvasion), new DebugStockCommand(5000.0, 300.5), new DebugCommand(DebugAction.ActivateCore),
            new DebugCommand(DebugAction.SecureFloor), new DebugCommand(DebugAction.RevealHumans), new DebugCommand(DebugAction.SendOccupiers),
            new DebugCommand(DebugAction.BreakCore), new DebugCommand(DebugAction.RestoreCore), new DebugCommand(DebugAction.HurryInvasion),
        ]);
        for (int i = 0; i < 60 * 200; i++)
        {
            if (i % 900 == 600 && actions.TryDequeue(out var action))
                Assert.Null(session.Do(action));
            pilot.Step();
            session.Step();
        }
        Assert.Empty(actions);
        var replay = new Replay(Stage.Data, GameRecord.Parse(session.Record().ToJson()));
        while (!replay.Advance(1000))
        {
        }
        Assert.True(replay.IsFaithful);
    }

    private static Refusal? Do(Game game, DebugAction action) => game.Do(new DebugCommand(action));
}
