using Grim.Core;
using Grim.Core.Data;
using Grim.Core.Geometry;
using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Tests;

/// <summary>함정 셋과, 함정을 알아채고 기억하는 일.</summary>
public class TrapTests
{
    [Theory]
    [InlineData(0.5, 4.9, Notice.Suspicious)]
    [InlineData(0.5, 5.0, Notice.Missed)]
    [InlineData(19.9, 9.9, Notice.Exact)]
    [InlineData(19.9, 29.9, Notice.Suspicious)]
    [InlineData(40.0, 49.9, Notice.Exact)]
    [InlineData(80.0, 97.9, Notice.Suspicious)]
    [InlineData(80.0, 98.0, Notice.Missed)]
    [InlineData(100.0, 99.9, Notice.Exact)]
    public void 알아채는_확률은_인지_판정표를_따른다(double visibility, double roll, Notice expected) =>
        Assert.Equal(expected, Traps.Judge(visibility, roll));

    [Fact]
    public void 내_함정은_내_유닛에게_움직이지_않는다()
    {
        var game = Stage.Empty();
        Set(game, "trap_lego", 12, 43);
        var mine = game.Put("tumbler", 11, 43).Freeze();
        game.Movement.Shift(mine, new Cell(12, 43), 0.01);
        Assert.DoesNotContain(game.Run(1.0), e => e is TrapSprung);
    }

    [Fact]
    public void 덮이는_그림책은_붙잡아_꼼짝_못하게_한다()
    {
        var game = Stage.Empty();
        Set(game, "trap_book", 12, 43);
        var human = Step(game, new Cell(12, 43));
        Assert.True(human.Has(StatusKind.Caught));
        Assert.False(human.CanAct);
        Assert.False(human.CanMove);
    }

    [Fact]
    public void 깜짝_상자는_때리고_보는_쪽으로_한_칸_민다()
    {
        var game = Stage.Empty();
        Set(game, "trap_box", 12, 43, Facing.East);
        var human = Step(game, new Cell(12, 43));
        Assert.Equal(new Cell(13, 43), human.At);
        Assert.True(human.Health < human.Base.MaxHealth);
    }

    [Fact]
    public void 뒤가_막혔으면_맞기만_하고_밀리지_않는다()
    {
        var game = Stage.Empty();
        Set(game, "trap_box", 14, 43, Facing.East);
        Assert.Equal(new Cell(14, 43), Step(game, new Cell(14, 43)).At);
    }

    [Fact]
    public void 맞닿은_폭발_레고는_이어_터지지만_한_번만_아프고_사라진다()
    {
        var game = Stage.Empty();
        for (int x = 11; x <= 13; x++)
            Set(game, "trap_lego", x, 43);
        var human = Step(game, new Cell(12, 43));
        double after = human.Health;
        var events = game.Run(1.0);
        Assert.Equal(3, events.OfType<TrapSprung>().Count());
        Assert.True(human.Health >= after);
        Assert.DoesNotContain(game.Dungeon.Structures, s => s.Definition.Id == "trap_lego" && s.Room == human.Room);
    }

    [Fact]
    public void 살아_나간_사람이_알린_함정은_다음_파티가_돌아간다()
    {
        var game = Stage.Empty();
        Set(game, "trap_box", 12, 43, Facing.West);
        var first = Step(game, new Cell(12, 43));
        Assert.True(first.Mind!.Traps.Has(new Cell(12, 43)));
        game.Expeditions.Leave(first);
        Assert.Contains(new Cell(12, 43), game.Archive.Traps.Select(t => t.Key));

        var next = game.Send(MissionKind.Explore, hasLeader: false, ("squire", 10, 43))[0].Freeze();
        var path = game.Routes.Plan(next, PathGoal.Exactly(new Cell(14, 43)), new WalkRules(Blind: true));
        Assert.DoesNotContain(new Cell(12, 43), path!);
    }

    [Fact]
    public void 코어가_부서지면_함정도_멈춘다()
    {
        var game = Stage.Empty();
        Set(game, "trap_lego", 12, 43);
        game.Do(new Core.Commands.ActivateCoreCommand());
        game.Core.Break();
        Assert.Equal(1.0, Step(game, new Cell(12, 43)).HealthRatio);
    }

    [Fact]
    public void 걷다가_함정에_죽은_몸은_다음_걸음을_떼지_않아_길을_막지_않는다()
    {
        var game = Stage.Empty();
        Set(game, "trap_box", 12, 43);
        var human = game.Send(MissionKind.Explore, hasLeader: false, ("squire", 10, 43))[0].Freeze();
        human.Health = 1.0;
        Assert.True(game.Movement.Go(human, PathGoal.Exactly(new Cell(14, 43)), new WalkRules(Blind: true)));
        Assert.True(game.RunUntil(() => !human.IsAlive, 10.0));
        Assert.Null(game.Dungeon.UnitAt(new Cell(12, 43)));
        Assert.Null(game.Dungeon.UnitAt(new Cell(13, 43)));
    }

    private static void Set(Game game, string trap, int x, int y, Facing facing = Facing.South)
    {
        var definition = game.Data.Structure(trap);
        var structure = game.Facilities.Create(
            definition, Core.Economy.Construction.AreaOf(definition, new Cell(x, y), facing), facing, game.Dungeon.RoomAt(new Cell(x, y))!, Side.Dungeon);
        Assert.True(structure.IsBuilt);
    }

    /// <summary>한 사람을 그 칸에 올려놓는다.</summary>
    private static Unit Step(Game game, Cell at)
    {
        var human = game.Send(MissionKind.Explore, hasLeader: false, ("squire", 10, 45))[0].Freeze();
        game.Movement.Shift(human, at, 0.01);
        return human;
    }
}
