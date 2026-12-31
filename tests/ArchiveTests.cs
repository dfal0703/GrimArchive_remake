using Grim.Core;
using Grim.Core.Data;
using Grim.Core.Geometry;
using Grim.Core.Humans;
using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Tests;

/// <summary>인류가 던전 밖에 쌓는 기록. 기획 문서 '대표 가중치 연산공식'과 '파티 임무 – 달성 결과'를 따른다.</summary>
public class ArchiveTests
{
    [Fact]
    public void 겪은_말과_본_말과_들은_말을_5대_3대_2로_섞는다()
    {
        Assert.Equal(0.21, ExperienceMath.Combine(ExperienceKind.HeavyHit, [Witness.Direct, Witness.Seen, Witness.Told]).Danger, 6);
        Assert.Equal(2.4, ExperienceMath.Combine(ExperienceKind.HumanKilled, [Witness.Seen, Witness.Told]).Danger, 6);
        // 같은 방식으로 여럿이 전해도 한 번만 센다.
        Assert.Equal(3.0, ExperienceMath.Combine(ExperienceKind.HumanKilled, [Witness.Seen, Witness.Seen, Witness.Seen]).Danger, 6);
    }

    [Fact]
    public void 살아_나간_사람이_전한_것만_기록에_남는다()
    {
        var game = Stage.Empty();
        var party = game.Send(MissionKind.Explore, hasLeader: false, ("squire", 10, 43), ("squire", 12, 43));
        foreach (var unit in party)
        {
            unit.Freeze();
            unit.Mind!.Note(new Experience(unit.Id, ExperienceKind.MonsterKilled, "tumbler", Witness.Direct));
        }
        game.Run(0.5);
        game.Fighting.HurtBy(party[0], 1e9);
        Assert.Equal(0.0, game.Archive.UnderstandingOf("tumbler"));
        game.Expeditions.Leave(party[1]);
        Assert.Equal(1.0, game.Archive.UnderstandingOf("tumbler"), 6);
        Assert.True(game.Archive.KnownRatio(game.Room("start")) > 0.0);
    }

    [Fact]
    public void 같은_일을_둘이_전하면_한_번으로_센다()
    {
        var game = Stage.Empty();
        var party = game.Send(MissionKind.Explore, hasLeader: false, ("squire", 10, 43), ("squire", 12, 43));
        party[0].Freeze().Mind!.Note(new Experience(1, ExperienceKind.MonsterKilled, "tumbler", Witness.Direct));
        party[1].Freeze().Mind!.Note(new Experience(1, ExperienceKind.MonsterKilled, "tumbler", Witness.Seen));
        game.Expeditions.Leave(party[0]);
        game.Expeditions.Leave(party[1]);
        // (1 × 5 + 0.5 × 3) ÷ 8.
        Assert.Equal(6.5 / 8.0, game.Archive.UnderstandingOf("tumbler"), 6);
    }

    [Fact]
    public void 한_사람도_돌아오지_못하면_위험도만_30_오른다()
    {
        var game = Stage.Empty();
        var party = game.Send(MissionKind.Explore, ("squire", 10, 43), ("novice_swordsman", 12, 43));
        double before = game.Archive.DungeonDanger;
        foreach (var unit in party)
            game.Fighting.HurtBy(unit, 1e9);
        game.Run(1.0);
        Assert.Equal(30.0, game.Archive.WipeDanger);
        Assert.Equal(before + 30.0, game.Archive.DungeonDanger, 6);
        Assert.Empty(game.Archive.Traps);
        Assert.Equal(0.0, game.Archive.KnownRatio(game.Room("start")));
    }

    [Fact]
    public void 시설은_종류마다_처음_조사했을_때만_20을_안다()
    {
        var game = Stage.Empty();
        for (int i = 0; i < 2; i++)
        {
            var unit = game.Send(MissionKind.Explore, hasLeader: false, ("squire", 10, 43))[0].Freeze();
            unit.Mind!.Note(new Experience(100 + i, ExperienceKind.Investigated, "carousel", Witness.Direct));
            game.Expeditions.Leave(unit);
        }
        Assert.Equal(20.0, game.Archive.UnderstandingOf("carousel"), 6);
    }

    [Fact]
    public void 몬스터의_시체는_일부만_가져가면_절반_다_가져가면_온전히_안다()
    {
        var game = Stage.Empty();
        var body = game.Put("matryoshka", 12, 43, Side.Wild);
        Item Share(double share) => new(game.NextId(), ItemKind.Corpse, 3.0) { Of = body.Definition, Side = Side.Wild, Body = body, Share = share };
        game.Archive.StudyCorpse(Share(0.25));
        Assert.Equal(0.5, game.Archive.UnderstandingOf("matryoshka"), 6);
        game.Archive.StudyCorpse(Share(0.25));
        Assert.Equal(0.5, game.Archive.UnderstandingOf("matryoshka"), 6);
        game.Archive.StudyCorpse(Share(0.5));
        Assert.Equal(1.0, game.Archive.UnderstandingOf("matryoshka"), 6);
    }

    [Fact]
    public void 이해도는_100을_넘지_않고_위험도는_최저_아래로_내려가지_않는다()
    {
        var game = Stage.Empty();
        game.Archive.Learn("tumbler", 500.0);
        Assert.Equal(100.0, game.Archive.UnderstandingOf("tumbler"));
        var unit = game.Send(MissionKind.Explore, hasLeader: false, ("squire", 10, 43))[0].Freeze();
        for (int i = 0; i < 2000; i++)
            unit.Mind!.Note(new Experience(i, ExperienceKind.MonsterKilled, "tumbler", Witness.Direct));
        game.Expeditions.Leave(unit);
        Assert.Equal(3.0, game.Archive.DangerOf(game.Data.Unit("tumbler")));
    }

    [Theory]
    [InlineData(0, 60.0)]
    [InlineData(1, 70.0)]
    [InlineData(5, 110.0)]
    [InlineData(9, 110.0)]
    public void 탐색_목표는_60칸에서_110칸까지_커진다(int successes, double expected) =>
        Assert.Equal(expected, MissionMath.GoalOf(MissionKind.Explore, successes));

    [Fact]
    public void 소탕과_회수의_목표도_성공할_때마다_커진다()
    {
        Assert.Equal([5.0, 6.0, 10.0, 10.0], new[] { 0, 1, 5, 6 }.Select(n => MissionMath.GoalOf(MissionKind.Hunt, n)));
        Assert.Equal([3.0, 4.0, 8.0, 8.0], new[] { 0, 1, 5, 6 }.Select(n => MissionMath.GoalOf(MissionKind.HuntKind, n)));
        Assert.Equal([5.0, 6.0, 7.0, 7.0], new[] { 0, 1, 2, 6 }.Select(n => MissionMath.GoalOf(MissionKind.Salvage, n)));
    }

    [Fact]
    public void 탐색을_거듭하면_시야와_전파와_걸음이_차례로_좋아진다()
    {
        Assert.Equal(new ScoutPerks(0, 0, 0.0), MissionMath.PerksOf(0));
        Assert.Equal(new ScoutPerks(1, 0, 0.0), MissionMath.PerksOf(1));
        Assert.Equal(new ScoutPerks(1, 1, 0.05), MissionMath.PerksOf(3));
        var most = MissionMath.PerksOf(30);
        Assert.Equal((3, 4, 0.2), (most.Sight, most.Talk, Math.Round(most.Haste, 6)));
    }

    [Fact]
    public void 소탕을_마치고_돌아오면_쓰러뜨린_종을_더_안다()
    {
        Assert.Equal([5.0, 6.0, 7.0, 7.0, 7.0, 8.0, 8.0], Enumerable.Range(0, 7).Select(MissionMath.HuntLesson));

        var game = Stage.Empty();
        var party = game.Send(MissionKind.Hunt, ("squire", 10, 43), ("novice_swordsman", 11, 43));
        foreach (var unit in party)
            unit.Freeze();
        for (int i = 0; i < 5; i++)
            game.Fighting.Hurt(game.Put(i < 4 ? "tumbler" : "nutcracker", 13, 42, Side.Wild).Freeze(), 1e9, party[0]);
        Assert.True(party[0].Mind!.Party.IsGoalMet);
        game.Expeditions.Leave(party[0]);
        Assert.Equal(1, game.Archive.Successes(MissionKind.Hunt));
        // 직접 쓰러뜨린 4와, 완료 추가분 5를 쓰러뜨린 비율로 나눈 4.
        Assert.Equal(8.0, game.Archive.UnderstandingOf("tumbler"), 6);
        Assert.Equal(2.0, game.Archive.UnderstandingOf("nutcracker"), 6);
        // 두 번째 사람이 나가도 성공은 한 번이다.
        game.Expeditions.Leave(party[1]);
        Assert.Equal(1, game.Archive.Successes(MissionKind.Hunt));
    }

    [Fact]
    public void 떠난_파티는_나중에_들어온_보고를_모른다()
    {
        var game = Stage.Empty();
        var early = game.Send(MissionKind.Explore, hasLeader: false, ("squire", 10, 43))[0].Freeze();
        game.Archive.Learn("tumbler", 80.0);
        Assert.False(early.Mind!.Briefing.Knows(game.Data.Unit("tumbler"), Insight.Role));
        var late = game.Send(MissionKind.Explore, hasLeader: false, ("squire", 11, 43))[0].Freeze();
        Assert.True(late.Mind!.Briefing.Knows(game.Data.Unit("tumbler"), Insight.Counter));
    }
}
