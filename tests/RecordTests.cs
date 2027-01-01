using Grim.Core;
using Grim.Core.Commands;
using Grim.Core.Data;
using Grim.Core.Dev;
using Grim.Core.Geometry;
using Grim.Core.World;

namespace Grim.Tests;

/// <summary>저장하고 이어 하기. 내린 명령을 처음부터 다시 돌려 같은 판이 되는지.</summary>
public class RecordTests
{
    [Fact]
    public void 모든_명령은_적었다가_읽어도_그대로다()
    {
        Command[] commands =
        [
            new MoveCommand([1, 2], new Cell(3, 4)), new AttackCommand([1], 9), new StopCommand([1]), new WorkCommand([1], 5),
            new AssistCommand([1], new SiteId(true, 2)), new CollectCommand([1], 7), new DoorCommand(2, true), new BreakCommand([1, 2], 2),
            new PlanCommand("trap_box", new Cell(5, 6), Facing.NorthEast, []), new JobCommand(new SiteId(false, 3), JobKind.WidenDoor, [4]),
            new CancelJobCommand(new SiteId(false, 3), Scrap: true), new MoveStructureCommand(3, new Cell(5, 6), Facing.West, [4]),
            new QueueUnitCommand(3, "tumbler", 5), new DequeueUnitCommand(3, -1),
            new SetPostCommand(1, new Cell(1, 2), Facing.West), new ClearPostCommand(1), new ApplyPostsCommand([1, 2]),
            new ActivateCoreCommand(), new ResearchCommand(8, "shell_1"), new CancelResearchCommand("shell_1"), new ReorderResearchCommand("shell_1", 1),
            new DisruptCommand(HumanInsight.DelayRaid), new DebugCommand(DebugAction.SecureFloor), new DebugStockCommand(600.0, 12.5),
        ];
        // 명령을 새로 만들면 여기에도 적는다.
        Assert.Equal(typeof(Command).Assembly.GetTypes().Count(t => t.IsSubclassOf(typeof(Command))), commands.Length);

        var record = new GameRecord("규칙", "데이터", ulong.MaxValue, 10, 1, [.. commands.Select((c, i) => new GivenCommand(i, c))]);
        var read = GameRecord.Parse(record.ToJson());
        Assert.Equal(record.ToJson(), read.ToJson());
        Assert.Equal(commands.Select(c => c.GetType()), read.Commands.Select(c => c.Command.GetType()));
    }

    [Fact]
    public void 기록을_다시_돌리면_똑같은_판이_된다()
    {
        var session = new Session(Stage.Data, 5);
        var pilot = new AutoPilot(session.Game, session.Do);
        for (int i = 0; i < 60 * 240; i++)
        {
            pilot.Step();
            session.Game.Step();
            session.Game.TakeEvents();
        }
        var record = GameRecord.Parse(session.Record().ToJson());
        Assert.True(record.Fits(Stage.Data));
        Assert.True(record.Commands.Count > 30);

        var replay = new Replay(Stage.Data, record);
        while (!replay.Advance(1000))
        {
        }
        Assert.Equal(1.0, replay.Progress);
        Assert.True(replay.IsFaithful);
        // 이어서 돌려도 갈라지지 않는다.
        for (int i = 0; i < 600; i++)
        {
            session.Game.Step();
            replay.Session.Game.Step();
        }
        Assert.Equal(session.Game.Digest(), replay.Session.Game.Digest());
    }

    [Fact]
    public void 규칙이나_데이터가_바뀌었으면_이어_할_수_없다고_안다()
    {
        var record = new Session(Stage.Data, 1).Record();
        Assert.True(record.Fits(Stage.Data));
        Assert.False(record.Fits(Stage.Data with { Stamp = "다른 데이터" }));
        Assert.False((record with { Rules = "다른 규칙" }).Fits(Stage.Data));
    }

    [Fact]
    public void 화면에서_묻기만_하는_것들은_게임을_바꾸지_않는다()
    {
        var game = new Game(Stage.Data, 3);
        for (int i = 0; i < 300; i++)
            game.Step();
        ulong before = game.Digest();
        foreach (var structure in game.Data.Structures.Values)
        {
            foreach (var cell in game.Room("start").Area.Cells())
                game.Construction.Check(structure, cell, Facing.South);
        }
        foreach (var research in game.Data.Research.Values)
            game.Laboratory.Check(research);
        foreach (var unit in game.Units)
            game.Territory.CanSee(unit);
        var twin = new Game(Stage.Data, 3);
        for (int i = 0; i < 300; i++)
            twin.Step();
        Assert.Equal(before, game.Digest());
        for (int i = 0; i < 600; i++)
        {
            game.Step();
            twin.Step();
        }
        Assert.Equal(twin.Digest(), game.Digest());
    }
}
