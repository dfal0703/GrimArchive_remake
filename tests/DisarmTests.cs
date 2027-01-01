using Grim.Core;
using Grim.Core.Commands;
using Grim.Core.Data;
using Grim.Core.Economy;
using Grim.Core.Geometry;
using Grim.Core.Humans;
using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Tests;

/// <summary>인류가 알아본 함정을 풀거나, 돌아가거나, 부수는 일.</summary>
public class DisarmTests
{
    private const string Box = "trap_box";

    [Theory]
    [InlineData("squire", 0.0, 30.0)]
    [InlineData("novice_archer", 0.0, 55.0)]
    [InlineData("herbalist", 0.0, 40.0)]
    [InlineData("squire", 50.0, 45.0)]
    [InlineData("novice_archer", 100.0, 85.0)]
    public void 성공할_확률은_클래스와_이해도로_정해진다(string unit, double understanding, double expected)
    {
        var game = Stage.Empty();
        game.Archive.Learn(Box, understanding);
        var human = game.Send(MissionKind.Explore, hasLeader: false, (unit, 10, 45))[0];
        Assert.Equal(expected, game.Disarming.ChanceOf(human, game.Data.Structure(Box)), 6);
    }

    [Fact]
    public void 혼자_온_사람은_처음_보는_함정을_다가가_5초_동안_푼다()
    {
        var game = Stage.Empty(SeedOf(isDone: true));
        var trap = Set(game, Box, 12, 43);
        var human = game.Send(MissionKind.Explore, hasLeader: false, ("squire", 10, 43))[0];
        Tell(game, human, trap);
        Assert.True(game.RunUntil(() => human.Intent == Intent.Disarm && !human.Walk.IsMoving, 5.0));
        double start = game.Time;
        var events = RunUntilOver(game, trap);
        Assert.InRange(game.Time - start, 4.8, 5.3);
        Assert.Contains(events, e => e is TrapDisarmed done && done.Trap == trap && done.By == human);
        Assert.DoesNotContain(events, e => e is TrapSprung);
        Assert.Null(game.Dungeon.StructureAt(new Cell(12, 43)));
    }

    [Fact]
    public void 풀다가_실패하면_걸리고_정신력도_준다()
    {
        var game = Stage.Empty(SeedOf(isDone: false));
        var trap = Set(game, Box, 12, 43);
        var human = game.Send(MissionKind.Explore, hasLeader: false, ("squire", 10, 43))[0];
        Tell(game, human, trap);
        double morale = human.Morale;
        var events = RunUntilOver(game, trap);
        Assert.Contains(events, e => e is TrapFumbled);
        Assert.Contains(events, e => e is TrapSprung);
        Assert.True(human.HealthRatio < 1.0);
        Assert.True(human.Morale <= morale - game.Tuning.Humans.Disarm.FumbleDread * 0.9);
        Assert.False(trap.IsGone);
        // 이제 겪어 본 종류라, 성공할 확률이 절반을 넘지 않는 사람은 다시 풀지 않는다.
        Assert.DoesNotContain(game.Run(15.0), e => e is TrapFumbled or TrapDisarmed);
    }

    [Theory]
    [InlineData("trap_book")]
    [InlineData("trap_box")]
    [InlineData("trap_lego")]
    public void 비스듬히_서서_풀던_사람도_건드리면_걸린다(string kind)
    {
        var game = Stage.Empty();
        var trap = Set(game, kind, 12, 43);
        var human = game.Send(MissionKind.Explore, hasLeader: false, ("squire", 11, 42))[0].Freeze();
        game.Traps.Fumble(trap, human);
        Assert.True(human.Has(StatusKind.Caught) || human.HealthRatio < 1.0);
    }

    [Fact]
    public void 코어가_부서져_멈춘_함정은_건드려도_움직이지_않는다()
    {
        var game = Stage.Empty();
        var trap = Set(game, Box, 12, 43);
        game.Do(new ActivateCoreCommand());
        game.Core.Break();
        var human = game.Send(MissionKind.Explore, hasLeader: false, ("squire", 11, 43))[0].Freeze();
        game.Traps.Fumble(trap, human);
        Assert.Equal(1.0, human.HealthRatio);
    }

    [Fact]
    public void 찾은_사람은_2초_기다리고_가장_잘_푸는_동료가_와서_푼다()
    {
        var game = Stage.Empty();
        var trap = Set(game, Box, 13, 41);
        var party = game.Send(MissionKind.Explore, ("squire", 12, 43), ("novice_archer", 9, 45));
        var (finder, archer) = (party[0], party[1]);
        Tell(game, finder, trap);
        Tell(game, archer, trap);
        archer.Freeze();
        Assert.True(game.RunUntil(() => finder.Mind!.Chore is AwaitChore, 1.0));
        double start = game.Time;
        archer.Think = 0.0;
        Assert.True(game.RunUntil(() => archer.Mind!.Chore is DisarmChore, 4.0));
        Assert.InRange(game.Time - start, 1.8, 2.3);
        Assert.IsType<AwaitChore>(finder.Mind!.Chore);
        Assert.True(game.RunUntil(() => game.Disarming.ProgressOn(trap) is > 0.0, 8.0));
        Assert.Equal(Intent.Disarm, archer.Intent);
        // 손을 대기 시작하면 더 기다리지 않는다.
        game.Run(0.3);
        Assert.IsNotType<AwaitChore>(finder.Mind.Chore);
    }

    [Fact]
    public void 가장_잘_푸는_사람이_찾았으면_기다리지_않고_바로_푼다()
    {
        var game = Stage.Empty();
        var trap = Set(game, Box, 12, 43);
        var party = game.Send(MissionKind.Explore, ("squire", 9, 45), ("novice_archer", 10, 43));
        Tell(game, party[1], trap);
        Assert.True(game.RunUntil(() => party[1].Mind!.Chore is DisarmChore, 0.5));
    }

    [Fact]
    public void 오기로_한_사람이_늦으면_빼고_다시_정한다()
    {
        var game = Stage.Empty(SeedOf(isDone: true));
        var trap = Set(game, Box, 12, 43);
        var party = game.Send(MissionKind.Explore, ("squire", 10, 43), ("novice_archer", 9, 45));
        Tell(game, party[0], trap);
        Tell(game, party[1], trap);
        party[1].Freeze();
        Assert.True(game.RunUntil(() => party[1].Mind!.Chore is DisarmChore, 4.0));
        party[1].Freeze();
        Assert.True(game.RunUntil(() => party[0].Mind!.Chore is DisarmChore, 6.0));
        Assert.Null(party[1].Mind!.Chore);
    }

    [Fact]
    public void 겪어_본_종류인데_풀_만한_사람이_없으면_기다리지도_않고_돌아간다()
    {
        var game = Stage.Empty();
        Tackle(game, Box);
        var trap = Set(game, Box, 12, 43);
        var party = game.Send(MissionKind.Explore, ("squire", 10, 43), ("clubman", 9, 45));
        Tell(game, party[0], trap);
        Tell(game, party[1], trap);
        for (int i = 0; i < 100; i++)
        {
            game.Step();
            Assert.All(party, m => Assert.False(m.Mind!.Chore is AwaitChore or DisarmChore));
        }
        Assert.False(trap.IsGone);
    }

    [Fact]
    public void 적이_나타나면_손을_떼고_들인_시간의_절반을_잃는다()
    {
        var game = Stage.Empty();
        var trap = Set(game, Box, 12, 43);
        var human = game.Send(MissionKind.Explore, hasLeader: false, ("squire", 10, 43))[0];
        Tell(game, human, trap);
        Assert.True(game.RunUntil(() => game.Disarming.ProgressOn(trap) is > 0.5, 10.0));
        double before = ((DisarmChore)human.Mind!.Chore!).Done;
        var foe = game.Put("tumbler", 13, 44).Freeze();
        Assert.True(game.RunUntil(() => human.Target == foe, 3.0));
        Assert.InRange(((DisarmChore)human.Mind.Chore!).Done, before * 0.45, before * 0.5 + 0.6);
        Assert.Null(game.Disarming.ProgressOn(trap));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void 모이라고_하면_손댄_사람만_마치고_간다(bool hasBegun)
    {
        var game = Stage.Empty();
        var trap = Set(game, Box, 12, 43);
        var human = game.Send(MissionKind.Explore, hasLeader: false, ("squire", 10, 43))[0];
        Tell(game, human, trap);
        Assert.True(game.RunUntil(() => human.Mind!.Chore is DisarmChore work && (!hasBegun || work.Done > 0.0), 10.0));
        human.Mind!.Squad.Door = game.Dungeon.DoorAt(new Cell(12, 39));
        human.Mind.Squad.Stage = SquadStage.Gather;
        game.Run(0.3);
        Assert.Equal(hasBegun, human.Mind.Chore is DisarmChore);
    }

    [Fact]
    public void 싸우지_않는_사람은_아는_함정의_옆_칸도_피해_간다()
    {
        var game = Stage.Empty();
        var trap = Set(game, Box, 12, 43);
        var human = game.Send(MissionKind.Explore, hasLeader: false, ("squire", 10, 43))[0].Freeze();
        var goal = PathGoal.Exactly(new Cell(14, 43));
        Assert.Contains(game.Routes.Plan(human, goal, new WalkRules(Blind: true))!, c => c.ToRect().GapTo(trap.Area) <= 1);
        Tell(game, human, trap);
        Assert.DoesNotContain(game.Routes.Plan(human, goal, new WalkRules(Blind: true))!, c => c.ToRect().GapTo(trap.Area) <= 1);
    }

    [Fact]
    public void 푸는_동안에는_보이는_거리가_절반이다()
    {
        var game = Stage.Empty();
        var trap = Set(game, Box, 12, 43);
        var human = game.Send(MissionKind.Explore, hasLeader: false, ("squire", 10, 43))[0];
        Tell(game, human, trap);
        double before = Senses.SightOf(human);
        Assert.True(game.RunUntil(() => game.Disarming.ProgressOn(trap) is > 0.0, 10.0));
        Assert.Equal(before / 2.0, Senses.SightOf(human));
    }

    [Fact]
    public void 조사하는_동안에도_보이는_거리가_절반이다()
    {
        var game = Stage.Empty();
        var place = game.Facilities.Create(
            game.Data.Structure("carousel"), new CellRect(11, 42, 3, 3), Facing.South, game.Dungeon.RoomAt(new Cell(12, 43))!, Side.Dungeon);
        var human = game.Send(MissionKind.Explore, hasLeader: false, ("squire", 10, 43))[0];
        double before = Senses.SightOf(human);
        human.Mind!.Chore = new InvestigateChore(place);
        Assert.True(game.RunUntil(() => human.Mind.Chore is InvestigateChore { Done: > 0.0 }, 5.0));
        Assert.Equal(before / 2.0, Senses.SightOf(human));
    }

    [Fact]
    public void 돌아갈_길이_없는데_풀_만하지_않으면_밟지_않고_부순다()
    {
        var (game, trap, human) = Corridor();
        var events = new List<GameEvent>();
        for (int i = 0; i < 30.0 / Game.StepSeconds && !trap.IsGone; i++)
        {
            game.Step();
            events.AddRange(game.TakeEvents());
        }
        Assert.True(trap.IsGone);
        Assert.DoesNotContain(events, e => e is TrapSprung or TrapDisarmed or TrapFumbled);
        Assert.Contains(events, e => e is SiteStruck struck && struck.Site == trap && struck.Attacker == human);
        Assert.Contains(human.Mind!.Experiences, e => e is { Kind: ExperienceKind.TrapBroken, Witness: Witness.Direct });
    }

    [Fact]
    public void 길을_막은_함정을_풀고_나면_하던_일을_잇는다()
    {
        var (game, trap, human) = Corridor();
        human.Mind!.Party.Tackled.Clear();
        var item = game.Corpse();
        game.Dungeon.Put(item, new Cell(14, 43));
        var pick = new PickUpChore(item);
        item.ClaimedBy = human;
        human.Mind.Chore = pick;
        game.Movement.Shift(human, new Cell(11, 43), 0.01);
        human.Mind.Barrier = new DisarmChore(trap);
        Assert.Contains(RunUntilOver(game, trap), e => e is TrapDisarmed or TrapFumbled);
        Assert.Same(pick, human.Mind.Chore);
    }

    [Fact]
    public void 달아나는_사람은_함정을_치우느라_멈추지_않는다()
    {
        var (game, trap, human) = Corridor();
        human.Mind!.Squad.Stage = SquadStage.Withdraw;
        Assert.True(game.RunUntil(() => human.Mind.Barrier is not null || human.Intent == Intent.Retreat, 5.0));
        game.Run(3.0);
        Assert.Null(human.Mind.Barrier);
        Assert.False(trap.IsGone);
    }

    [Fact]
    public void 살아_나간_사람이_알린_종류는_다음_파티도_겪어_본_것으로_안다()
    {
        var game = Stage.Empty();
        var human = game.Send(MissionKind.Explore, hasLeader: false, ("squire", 10, 45))[0].Freeze();
        game.Scouting.Record(ExperienceKind.TrapDisarmed, Box, human, human.At);
        Assert.DoesNotContain(Box, game.Archive.Brief().Tackled);
        game.Expeditions.Leave(human);
        Assert.Contains(Box, game.Archive.Brief().Tackled);
        Assert.True(game.Archive.IsNamed(Box));
        Assert.Equal(0.3 * game.Tuning.Humans.LearningScale, game.Archive.UnderstandingOf(Box), 6);
    }

    /// <summary>그 결과가 처음 나오는 씨앗.</summary>
    private static ulong SeedOf(bool isDone)
    {
        for (ulong seed = 1; ; seed++)
        {
            var game = Stage.Empty(seed);
            var trap = Set(game, Box, 12, 43);
            Tell(game, game.Send(MissionKind.Explore, hasLeader: false, ("squire", 10, 43))[0], trap);
            if (RunUntilOver(game, trap).Any(e => e is TrapDisarmed) == isDone)
                return seed;
        }
    }

    private static List<GameEvent> RunUntilOver(Game game, Structure trap)
    {
        var events = new List<GameEvent>();
        for (int i = 0; i < 20.0 / Game.StepSeconds && !events.Any(e => e is TrapDisarmed or TrapFumbled); i++)
        {
            game.Step();
            events.AddRange(game.TakeEvents());
        }
        Assert.Contains(events, e => (e is TrapDisarmed done && done.Trap == trap) || (e is TrapFumbled missed && missed.Trap == trap));
        return events;
    }

    /// <summary>한 칸 너비의 길에 놓인, 풀 만하지 않은 함정과 그 너머로 가려는 사람.</summary>
    private static (Game Game, Structure Trap, Unit Human) Corridor()
    {
        var game = Stage.Empty();
        Tackle(game, Box);
        var room = game.Dungeon.RoomAt(new Cell(12, 43))!.Area;
        game.Wall([.. Enumerable.Range(room.Y, room.Height).Where(y => y != 43).Select(y => (12, y))]);
        var trap = Set(game, Box, 12, 43);
        var human = game.Send(MissionKind.Explore, hasLeader: false, ("squire", 10, 43))[0];
        Tell(game, human, trap);
        return (game, trap, human);
    }

    private static Structure Set(Game game, string trap, int x, int y)
    {
        var definition = game.Data.Structure(trap);
        return game.Facilities.Create(
            definition, Construction.AreaOf(definition, new Cell(x, y), Facing.South), Facing.South, game.Dungeon.RoomAt(new Cell(x, y))!, Side.Dungeon);
    }

    /// <summary>함정을 방금 알아본 것으로 한다.</summary>
    private static void Tell(Game game, Unit unit, Structure trap)
    {
        game.Movement.Stop(unit);
        unit.Turn(trap.Area.Center - unit.At.Center);
        unit.Think = 0.0;
        foreach (var cell in trap.Area.Cells())
            unit.Mind!.Traps.Note(cell, trap.Definition.Id, 0.0);
    }

    /// <summary>그 종류의 함정을 누군가 풀어 보고 알린 것으로 한다.</summary>
    private static void Tackle(Game game, string trap)
    {
        var human = game.Send(MissionKind.Explore, hasLeader: false, ("squire", 10, 45))[0].Freeze();
        game.Scouting.Record(ExperienceKind.TrapFumbled, trap, human, human.At);
        game.Expeditions.Leave(human);
    }
}
