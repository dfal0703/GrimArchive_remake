using Grim.Core;
using Grim.Core.Commands;
using Grim.Core.Data;
using Grim.Core.Geometry;
using Grim.Core.Humans;
using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Tests;

/// <summary>던전 입구와 1층을 오가는 일. 층의 짜임과 침공의 차례는 원본 게임을 따른다.</summary>
public class FloorTests
{
    /// <summary>화면을 가장 멀리 물렸을 때 한 칸의 크기와 화면의 높이. adapter의 CameraRig와 Canvas가 정한 값이다.</summary>
    private const double FarthestZoom = 28.0;

    private const double ScreenHeight = 1080.0;

    [Fact]
    public void 두_층은_가장_멀리서_보아도_한_화면에_들어오지_않게_떨어져_있다()
    {
        var floors = Stage.Empty().Dungeon.Floors;
        Assert.Equal(["던전 입구", "1층"], floors.Select(f => f.Name));
        // 화면의 한가운데는 층의 가장자리에서 한 칸까지만 벗어난다.
        double seen = ScreenHeight / FarthestZoom / 2.0 + 1.0;
        Assert.True(floors[0].Area.Y - floors[1].Area.Bottom > seen);
    }

    [Fact]
    public void 계단과_방의_칸은_저마다_제_층의_것이다()
    {
        var game = Stage.Empty();
        var dungeon = game.Dungeon;
        Assert.All(dungeon.Rooms, r => Assert.All(r.Area.Cells(), c => Assert.Equal(r.Floor, dungeon.FloorAt(c))));
        Assert.All(dungeon.Entrance.Upper.Area.Cells(), c => Assert.Equal(0, dungeon.FloorAt(c).Number));
        Assert.All(dungeon.Entrance.Lower.Area.Cells(), c => Assert.Equal(1, dungeon.FloorAt(c).Number));
        Assert.All(dungeon.Entrance.Upper.Area.Cells().Concat(dungeon.Entrance.Lower.Area.Cells()), c => Assert.True(dungeon.IsSolid(c)));
    }

    [Fact]
    public void 첫_침입자는_줄을_서지_않고_시작하자마자_1층에_들어선다()
    {
        var game = new Game(Stage.Data, 1);
        var events = game.Run(1.5);
        Assert.DoesNotContain(events, e => e is InvasionGathered);
        var fugitive = Assert.Single(game.Units, u => u.IsHuman);
        Assert.Equal(game.Room("start"), fugitive.Room);
    }

    [Fact]
    public void 파티는_먼저_던전_입구에서_줄을_서고_침공할_때가_되어야_내려간다()
    {
        var game = Stage.Empty(interval: 40.0);
        InvasionGathered? gathered = null;
        for (int i = 0; i < 60 * 80 && gathered is null; i++)
        {
            game.Step();
            gathered = game.TakeEvents().OfType<InvasionGathered>().SingleOrDefault();
        }
        Assert.Equal(2, gathered!.Number);
        Assert.Equal(game.Tuning.Humans.HallSeconds, game.Invasions.Countdown, 1);

        // 어둠 속에서 나타나 걸어 나온 뒤, 계단을 보고 선다.
        game.Run(0.5);
        var party = gathered.Parties.Single().Members;
        Assert.Equal(2, party.Count);
        Assert.All(party, u => Assert.False(game.Territory.CanSee(u)));
        game.Run(game.Invasions.Countdown - 0.1);
        Assert.All(party, u => Assert.True(game.Territory.CanSee(u)));
        Assert.All(party, u => Assert.True(u.Room.IsHall && !u.Walk.IsMoving && u.Facing == Facing.East, $"{u} {u.At}"));
        Assert.Equal(1, game.Invasions.Arrived);

        game.Run(0.2);
        Assert.Equal(2, game.Invasions.Arrived);
        Assert.True(game.RunUntil(() => party.All(u => u.Room == game.Room("start")), 10.0));
    }

    [Fact]
    public void 앞에서_싸우는_사람은_앞줄에_서고_한_명씩_먼저_내려간다()
    {
        var game = Stage.Empty();
        var party = Gather(game, "squire", "novice_archer", "novice_swordsman", "healer_mercenary");
        Assert.Equal([true, false, true, false], party.Members.Select(u => u.At.X == party.Members.Max(m => m.At.X)));

        game.Expeditions.Launch(party, game.Time, 1.0, game.Tuning.Humans.Morale);
        var climbs = new List<(Unit Unit, double Time)>();
        for (int i = 0; i < 60 * 12 && climbs.Count < 4; i++)
        {
            game.Step();
            climbs.AddRange(game.TakeEvents().OfType<Climbed>().Select(c => (c.Unit, game.Time)));
        }
        Assert.Equal(4, climbs.Count);
        Assert.All(climbs.Take(2), c => Assert.False(c.Unit.Definition.IsRanged));
        Assert.All(climbs.Skip(2), c => Assert.True(c.Unit.Definition.IsRanged));
        Assert.Equal(climbs.Count, climbs.Select(c => c.Time).Distinct().Count());
    }

    [Fact]
    public void 계단_아래에_설_자리가_없으면_날_때까지_기다린다()
    {
        var game = Stage.Empty();
        var party = Gather(game, "novice_swordsman");
        game.Barricade([.. Stage.At(9, 40, 3, 6).Cells().Select(c => (c.X, c.Y))]);
        game.Expeditions.Launch(party, game.Time, 1.0, game.Tuning.Humans.Morale);
        game.Run(8.0);
        var unit = party.Members.Single();
        Assert.True(unit.Room.IsHall);
        Assert.Equal(1, unit.Body.GapTo(game.Dungeon.Entrance.Upper.Area));

        game.Dungeon.Take(game.Dungeon.ItemAt(new Cell(10, 42))!);
        game.Run(0.5);
        Assert.Equal(new Cell(10, 42), unit.At);
    }

    [Fact]
    public void 아는_함정이_놓인_칸에는_내려서지_않는다()
    {
        var game = Stage.Empty();
        var party = Gather(game, "novice_swordsman");
        var trap = game.CreateStructure(game.Data.Structure("trap_box"), Stage.At(9, 43), Facing.South, game.Room("start"), Side.Dungeon);
        party.Members[0].Mind!.NoteTrap(trap.Area.Corner, trap.Definition.Id, game.Time);
        game.Expeditions.Launch(party, game.Time, 1.0, game.Tuning.Humans.Morale);
        Assert.True(game.RunUntil(() => !party.Members[0].Room.IsHall, 10.0));
        Assert.NotEqual(trap.Area.Corner, party.Members[0].At);
        Assert.Equal(1, party.Members[0].Body.GapTo(game.Dungeon.Entrance.Lower.Area));
    }

    [Fact]
    public void 몬스터에게_던전_입구로_가거나_거기_선_인류를_치라고_할_수_없다()
    {
        var game = Stage.Empty();
        var mine = game.Put("tumbler", 10, 43);
        var human = game.Send(MissionKind.Explore, ("escort", 40, 79))[0].Freeze();
        Assert.True(game.Territory.CanSee(human));
        Assert.Equal(Refusal.NoWay, game.Do(new MoveCommand([mine.Id], new Cell(30, 80))));
        Assert.Equal(Refusal.NoWay, game.Do(new AttackCommand([mine.Id], human.Id)));
    }

    [Fact]
    public void 쫓던_상대가_계단을_올라가_버리면_그_자리에_선다()
    {
        var game = Stage.Empty();
        var human = game.Send(MissionKind.Explore, hasLeader: false, ("novice_swordsman", 10, 43))[0];
        human.Mind!.IsWithdrawing = true;
        var mine = game.Put("tumbler", 14, 43, facing: Facing.West);
        Assert.Null(game.Do(new AttackCommand([mine.Id], human.Id)));
        Assert.True(game.RunUntil(() => human.Room.IsHall, 5.0));
        Assert.NotNull(mine.Order);
        game.Run(0.2);
        Assert.Null(mine.Order);
        Assert.Null(mine.Target);
        Assert.Equal(game.Room("start"), mine.Room);
        // 다른 층으로 간 적은 서로 잊는다.
        Assert.False(mine.Awareness.Enemies.ContainsKey(human));
        Assert.False(human.Awareness.Enemies.ContainsKey(mine));
    }

    [Fact]
    public void 날아가던_것은_계단을_건넌_상대를_쫓아가지_않는다()
    {
        var game = Stage.Empty();
        var human = game.Send(MissionKind.Explore, hasLeader: false, ("novice_swordsman", 9, 43))[0].Freeze();
        var mine = game.Put("nutcracker", 13, 43, facing: Facing.West);
        game.Do(new AttackCommand([mine.Id], human.Id));
        Assert.True(game.RunUntil(() => game.Fighting.Projectiles.Count > 0, 5.0));
        // 맞서 다가가던 몸을 계단 앞으로 되돌려 바로 올라가게 한다.
        game.Fighting.Cancel(human);
        human.Recovery = 0.0;
        game.Movement.Shift(human, new Cell(9, 43), 0.01);
        double health = human.Health;
        Assert.True(game.Movement.Climb(human, game.Dungeon.Entrance));
        human.Freeze();
        Assert.True(game.RunUntil(() => game.Fighting.Projectiles.Count == 0, 1.0));
        game.Run(3.0);
        Assert.True(human.Health >= health);
    }

    [Fact]
    public void 던전_입구의_어둠_속까지_걸어_나가야_기록이_전해진다()
    {
        var game = Stage.Empty();
        var unit = game.Send(MissionKind.Explore, hasLeader: false, ("novice_swordsman", 10, 43))[0];
        unit.Health = unit.Base.MaxHealth * 0.1;
        int start = game.Dungeon.Index(new Cell(10, 43));
        Assert.True(game.RunUntil(() => unit.Room.IsHall, 10.0));
        Assert.False(game.Archive.HasSeen(start));
        double climbed = game.Time;
        Assert.True(game.RunUntil(() => unit.IsGone, 30.0));
        Assert.True(game.Time - climbed > 8.0);
        Assert.True(game.Archive.HasSeen(start));
        Assert.True(game.Dungeon.Definition.Hall.Outside.Contains(unit.At));
    }

    [Fact]
    public void 던전_입구를_걷는_것은_탐색으로_치지_않는다()
    {
        var game = Stage.Empty();
        var party = Gather(game, "escort", "escort");
        Assert.Equal(0.0, party.Done);
        Assert.All(game.Dungeon.Hall.Area.Cells(), c => Assert.True(party.Briefing.Seen[game.Dungeon.Index(c)]));
    }

    [Fact]
    public void 줄을_선_뒤에_건_방해도_듣는다()
    {
        var game = Stage.Empty(interval: 40.0);
        ResearchTests.Finish(game, "fieldbook", "human_map", "dispatch", "disruption");
        Assert.True(game.RunUntil(() => game.Invasions is { Arrived: 1, Countdown: < 10.0 }, 90.0));
        var party = game.Expeditions.Parties.Single(p => p.Wave == 2);
        Assert.All(party.Members, u => Assert.True(u.Room.IsHall));

        double before = game.Invasions.Countdown;
        Assert.Null(game.Do(new DisruptCommand(HumanInsight.WeakenRaid)));
        double health = party.Members[0].Base.MaxHealth;
        game.Run(before + 0.1);
        Assert.Equal(2, game.Invasions.Arrived);
        Assert.Equal(health * (1.0 - game.Tuning.Humans.WeakenRatio), party.Members[0].Base.MaxHealth, 6);
        Assert.Equal(party.Members[0].Base.MaxHealth, party.Members[0].Health, 6);
    }

    [Fact]
    public void 침공을_늦추면_줄을_선_채로_그만큼_더_기다린다()
    {
        var game = Stage.Empty(interval: 40.0);
        ResearchTests.Finish(game, "fieldbook", "human_map", "dispatch", "disruption");
        Assert.True(game.RunUntil(() => game.Invasions is { Arrived: 1, Countdown: < 2.0 }, 90.0));
        var party = game.Expeditions.Parties.Single(p => p.Wave == 2);
        Assert.Null(game.Do(new DisruptCommand(HumanInsight.DelayRaid)));
        game.Run(game.Tuning.Humans.DelaySeconds);
        Assert.Equal(1, game.Invasions.Arrived);
        Assert.All(party.Members, u => Assert.True(u.Room.IsHall && !u.Walk.IsMoving));
        Assert.True(game.RunUntil(() => party.Members.All(u => !u.Room.IsHall), 12.0));
    }

    [Fact]
    public void 던전_입구에서_쓰러진_몸은_계단_아래에_놓여_거둘_수_있다()
    {
        var game = Stage.Empty();
        var human = game.Send(MissionKind.Explore, ("escort", 30, 80))[0];
        game.Fighting.HurtBy(human, 1e9);
        var corpse = Assert.Single(game.Dungeon.Items);
        Assert.Equal(game.Room("start"), game.Dungeon.RoomAt(corpse.At!.Value));
        Assert.Equal(2, new CellRect(corpse.At.Value, new CellSize(1, 1)).GapTo(game.Dungeon.Entrance.Lower.Area));
    }

    [Fact]
    public void 돌아_나오던_길에_이끄는_사람을_잃으면_다시_내려가지_않고_떠난다()
    {
        var game = Stage.Empty();
        var party = game.Send(MissionKind.Explore, ("squire", 30, 80), ("escort", 31, 80));
        game.Fighting.HurtBy(party[0], 1e9);
        Assert.True(game.RunUntil(() => party[1].IsGone, 40.0));
        Assert.True(game.Dungeon.Definition.Hall.Outside.Contains(party[1].At));
    }

    /// <summary>파티를 던전 입구에 불러 줄을 다 설 때까지 기다린다.</summary>
    private static Party Gather(Game game, params string[] members)
    {
        var plan = new PartyPlan("시험 파티", MissionKind.Explore, null, [.. members.Select(game.Data.Unit)], HasLeader: true);
        var party = game.Expeditions.Send(plan, wave: 1, line: 0);
        Assert.True(game.RunUntil(() => party.Members.Count == members.Length && party.Members.All(u => !u.Walk.IsMoving && u.At == u.Mind!.Slot), 14.0));
        return party;
    }
}
