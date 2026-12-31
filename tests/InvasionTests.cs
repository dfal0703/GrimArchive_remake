using Grim.Core;
using Grim.Core.Commands;
using Grim.Core.Data;
using Grim.Core.Geometry;
using Grim.Core.Humans;
using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Tests;

/// <summary>침공의 차례와 파티를 짜는 일. 기획 문서 '파티 구성'과 '코어·점령'을 따른다.</summary>
public class InvasionTests
{
    [Fact]
    public void 치유사는_세_명에_한_명까지다()
    {
        Assert.Equal([1, 1, 1, 1, 2], new[] { 2, 3, 4, 5, 6 }.Select(Muster.HealerCap));
    }

    [Fact]
    public void 같은_무리가_두_번_이어_오면_비중이_일할씩_줄고_줄어든_만큼_나머지에_돌아간다()
    {
        var concepts = Stage.Data.Invasions.Concepts;
        double[] plain = Muster.ConceptWeights(concepts, 300.0, null, 0);
        string last = concepts[0].Id;
        Assert.Equal(plain, Muster.ConceptWeights(concepts, 300.0, last, 1));
        double[] twice = Muster.ConceptWeights(concepts, 300.0, last, 2);
        double[] thrice = Muster.ConceptWeights(concepts, 300.0, last, 3);
        Assert.Equal(plain[0] * 0.9, twice[0], 6);
        Assert.Equal(plain[0] * 0.81, thrice[0], 6);
        Assert.Equal(plain.Sum(), twice.Sum(), 6);
        Assert.Equal(plain[1] / plain[2], twice[1] / twice[2], 6);
    }

    [Fact]
    public void 위험도_사이의_파티_수_비중은_곧은_선으로_잇는다()
    {
        var plan = Stage.Data.Invasions with { PartyCounts = [new(0.0, [100.0]), new(100.0, [50.0, 50.0])] };
        Assert.Equal([100.0], plan.PartyCountWeights(0.0).Where(w => w > 0.0));
        Assert.Equal([75.0, 25.0], plan.PartyCountWeights(50.0));
        Assert.Equal([50.0, 50.0], plan.PartyCountWeights(900.0));
    }

    [Fact]
    public void 짠_파티는_인원과_리더와_치유사의_규칙을_지킨다()
    {
        var game = Stage.Empty(11);
        var muster = new Muster(game);
        for (int i = 0; i < 300; i++)
        {
            var plan = muster.Compose(danger: i * 3.0);
            var concept = game.Data.Invasions.Concepts.Single(c => c.Name == plan.Name);
            Assert.Contains(plan.Members.Count, concept.Sizes.Keys);
            Assert.True(plan.Members[0].Stats.Leadership >= 10.0);
            Assert.True(plan.Members.Skip(1).Count(m => m.Class == HumanClass.Healer) <= Muster.HealerCap(plan.Members.Count));
            Assert.Contains(plan.Mission, concept.Missions.Keys);
            // 아무도 돌아오지 않아 본 몬스터가 없으므로, 정해진 종을 노리고 오지는 않는다.
            Assert.NotEqual(MissionKind.HuntKind, plan.Mission);
        }
    }

    [Fact]
    public void 멀리서_쏘는_종을_잘_알게_되면_파고드는_병종이_는다()
    {
        static int Warriors(Game game)
        {
            var muster = new Muster(game);
            return Enumerable.Range(0, 400).Sum(_ => muster.Compose(100.0).Members.Skip(1).Count(m => m.Class == HumanClass.Warrior));
        }

        var naive = Stage.Empty(4);
        var taught = Stage.Empty(4);
        taught.Archive.Learn("nutcracker", 80.0);
        Assert.True(Warriors(taught) > Warriors(naive) * 1.05);
    }

    [Fact]
    public void 처음_다섯_번은_정해진_사람들이_오고_그_뒤로는_기록을_보고_짠다()
    {
        var game = Stage.Empty(2, interval: 5.0);
        var names = new List<(int Number, string[] Parties)>();
        for (int i = 0; i < 60 * 60 && names.Count < 7; i++)
        {
            game.Step();
            foreach (var arrival in game.TakeEvents().OfType<InvasionArrived>())
                names.Add((arrival.Number, [.. arrival.Parties.Select(p => p.Name)]));
        }
        Assert.Equal([1, 2, 3, 4, 5, 6, 7], names.Select(n => n.Number));
        Assert.Equal(game.Data.Invasions.Opening.Select(p => p.Name), names.Take(5).Select(n => n.Parties.Single()));
        Assert.All(names.Skip(5), n => Assert.All(n.Parties, p => Assert.Contains(p, game.Data.Invasions.Concepts.Select(c => c.Name))));
    }

    [Fact]
    public void 코어_잔해가_나가면_두_번을_더_보낸_뒤_세_번째에_점령_파티가_온다()
    {
        var game = Stage.Empty(2, interval: 5.0);
        game.RunUntil(() => game.Invasions.Arrived == 6, 60.0);
        game.TakeEvents();
        game.Invasions.NoteShardTaken();
        var plans = new Dictionary<int, bool>();
        for (int i = 0; i < 60 * 60 && game.Invasions.Arrived < 10; i++)
        {
            game.Step();
            foreach (var arrival in game.TakeEvents().OfType<InvasionArrived>())
                plans[arrival.Number] = arrival.Parties.Any(p => p.Mission == MissionKind.Occupy);
        }
        Assert.Equal([(7, false), (8, false), (9, true), (10, false)], plans.OrderBy(p => p.Key).Select(p => (p.Key, p.Value)));
    }

    [Fact]
    public void 연구를_마쳐야_침공을_방해할_수_있고_침공마다_한_번이다()
    {
        var game = Stage.Empty();
        Assert.Equal(Refusal.NeedsResearch, game.Do(new DisruptCommand(HumanInsight.DelayRaid)));
        ResearchTests.Finish(game, "fieldbook", "human_map", "dispatch", "disruption");
        double before = game.Invasions.Countdown;
        Assert.Null(game.Do(new DisruptCommand(HumanInsight.DelayRaid)));
        Assert.Equal(before + game.Tuning.Humans.DelaySeconds, game.Invasions.Countdown, 6);
        Assert.Equal(Refusal.AlreadyWorking, game.Do(new DisruptCommand(HumanInsight.WeakenRaid)));
    }

    [Fact]
    public void 이끄는_이가_쓰러지면_10초_뒤_통솔력이_높은_사람이_잇고_없으면_저마다_움직인다()
    {
        var game = Stage.Empty();
        var party = game.Send(MissionKind.Explore, ("squire", 10, 43), ("escort", 12, 43), ("novice_swordsman", 12, 44));
        game.Fighting.HurtBy(party[0], 1e9);
        Assert.Null(party[1].Mind!.Party.Leader);
        game.Run(9.5);
        Assert.Null(party[1].Mind!.Party.Leader);
        Assert.True(game.RunUntil(() => party[1].Mind!.Party.Leader == party[1], 6.0));
        game.Fighting.HurtBy(party[1], 1e9);
        game.Run(12.0);
        Assert.Null(party[2].Mind!.Party.Leader);
    }

    [Fact]
    public void 보스가_살아_있는_방에는_인류가_들어가지_않는다()
    {
        var game = new Game(Stage.Data, 1);
        game.Step();
        Assert.True(game.Territory.IsClosedToHumans(game.Room("palace")));
        var king = game.Units.Single(u => u.Definition.Boss);
        game.Fighting.HurtBy(king, 1e9);
        Assert.False(king.IsAlive);
        game.Run(0.5);
        Assert.False(game.Territory.IsClosedToHumans(game.Room("palace")));
    }
}
