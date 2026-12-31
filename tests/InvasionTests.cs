using Grim.Core;
using Grim.Core.Commands;
using Grim.Core.Data;
using Grim.Core.Geometry;
using Grim.Core.Humans;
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
    public void 침공한_파티가_모두_쓰러지거나_떠난_뒤에야_다음_침공까지의_시간이_흐른다()
    {
        var game = Stage.Empty(3, interval: 60.0, longest: 1e9);
        Assert.True(game.RunUntil(() => game.Invasions.Arrived == 1, 61.0));
        game.Run(90.0);
        Assert.True(game.Invasions.IsUnderWay);
        Assert.Equal(60.0, game.Invasions.Countdown, 1);

        game.TakeEvents();
        game.Fighting.HurtBy(game.Units.Single(u => u.IsHuman), 1e9);
        Assert.Contains(game.Run(0.5), e => e is InvasionEnded { Number: 1 });
        Assert.False(game.Invasions.IsUnderWay);
        game.Run(59.0);
        Assert.Equal(1, game.Invasions.Arrived);
        game.Run(1.0);
        Assert.Equal(2, game.Invasions.Arrived);
    }

    [Fact]
    public void 끝없이_길어지는_침공은_다음_침공을_붙들지_못한다()
    {
        var game = Stage.Empty(3, interval: 20.0, longest: 50.0);
        Assert.True(game.RunUntil(() => game.Invasions.Arrived == 1, 21.0));
        game.Run(49.0);
        Assert.True(game.Invasions.IsUnderWay);
        game.Run(21.5);
        Assert.Equal(2, game.Invasions.Arrived);
        Assert.Contains(game.Units, u => u is { IsHuman: true, IsAlive: true, Mind.Party.Wave: 1 });
    }

    [Fact]
    public void 점령_파티는_모두_내려오고_나면_다음_침공을_붙들지_않는다()
    {
        var game = Stage.Empty();
        var plan = new PartyPlan("점령 파티", MissionKind.Occupy, null, [game.Data.Unit("squire"), game.Data.Unit("escort")], HasLeader: true);
        var party = game.Expeditions.Send(plan, wave: 1, line: 0);
        game.Expeditions.Launch(party, game.Time, 1.0, game.Tuning.Humans.Morale);
        Assert.True(party.IsRaiding);
        Assert.True(game.RunUntil(() => party.Members.Count == 2 && party.Members.All(m => !m.Room.IsHall), 40.0));
        Assert.False(party.IsRaiding);
        Assert.All(party.Members, m => Assert.True(m.IsAlive));
    }

    [Fact]
    public void 함께_온_파티는_앞_파티가_내려간_뒤_앞으로_나와_섰다가_내려간다()
    {
        var game = Stage.Empty();
        PartyPlan Plan(string name) => new(name, MissionKind.Explore, null, [game.Data.Unit("squire"), game.Data.Unit("escort")], HasLeader: true);
        var first = game.Expeditions.Send(Plan("앞"), 1, 0);
        var second = game.Expeditions.Send(Plan("뒤"), 1, 1);
        game.Run(12.0);
        int front = first.Members[0].At.X;
        Assert.True(second.Members.All(m => m.At.X < front));

        game.Expeditions.Launch(first, game.Time, 1.0, game.Tuning.Humans.Morale);
        game.Expeditions.Launch(second, game.Time + game.Tuning.Humans.PartyGap, 1.0, game.Tuning.Humans.Morale);
        game.Run(game.Tuning.Humans.PartyGap - 1.0);
        Assert.All(first.Members, m => Assert.False(m.Room.IsHall));
        Assert.All(second.Members, m => Assert.True(m.Room.IsHall && m.At.X == front && !m.Walk.IsMoving));
        Assert.True(game.RunUntil(() => second.Members.All(m => !m.Room.IsHall), 20.0));
    }

    [Fact]
    public void 야생의_방에는_인류가_들어가지_않는다()
    {
        var game = new Game(Stage.Data, 1);
        game.Step();
        Assert.False(game.Territory.IsClosedToHumans(game.Room("start")));
        Assert.False(game.Territory.IsClosedToHumans(game.Dungeon.Hall));
        Assert.All(game.Dungeon.Rooms.Skip(2), r => Assert.True(game.Territory.IsClosedToHumans(r)));
        game.Territory.Clear(game.Room("workyard"));
        Assert.False(game.Territory.IsClosedToHumans(game.Room("workyard")));
        Assert.True(game.Territory.IsClosedToHumans(game.Room("mending")));
    }

    [Fact]
    public void 문이_뚫려_있어도_야생의_방은_지나쳐_확보된_방만_둘러보고_돌아간다()
    {
        var game = Stage.Empty(5);
        foreach (var door in game.Dungeon.Doors)
            door.IsOpen = true;
        var closed = new[] { "mending", "gate", "treasure", "palace" }.Select(game.Room).ToHashSet();
        foreach (var room in closed)
            room.IsCleared = room.Entered = false;
        var party = game.Send(MissionKind.Explore, ("squire", 10, 42), ("escort", 11, 43), ("novice_archer", 11, 41));
        var walked = new HashSet<Room>();
        Assert.True(game.RunUntil(
            () =>
            {
                walked.UnionWith(party.Where(u => u.IsAlive).Select(u => u.Room));
                return party.All(u => u.IsGone);
            },
            150.0));
        Assert.Equal([game.Dungeon.Hall, game.Room("start"), game.Room("workyard")], walked.OrderBy(r => r.Index));
    }

    [Fact]
    public void 야생의_방으로_떠밀린_사람은_무리에게_걸어_돌아온다()
    {
        var game = Stage.Empty(5);
        var workyard = game.Room("workyard");
        game.Dungeon.Doors[0].IsOpen = true;
        workyard.IsCleared = workyard.Entered = false;
        var party = game.Send(MissionKind.Explore, ("squire", 12, 42), ("escort", 13, 41));
        game.Movement.Shift(party[1], new Cell(12, 37), 0.1);
        Assert.Equal(workyard, party[1].Room);
        Assert.True(game.RunUntil(() => party[1].Room == game.Room("start"), 8.0));
    }
}
