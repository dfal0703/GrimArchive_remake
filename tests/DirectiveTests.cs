using Grim.Core;
using Grim.Core.Data;
using Grim.Core.Geometry;
using Grim.Core.Humans;
using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Tests;

/// <summary>리더가 싸움에서 내리는 집중 공격, 강공격, 제압, 보호 명령. 이름의 L 번호는 리더명령 v0.17의 검증 사례다.</summary>
public class DirectiveTests
{
    private const string Adventurers = "adventurers";
    private const string Bandits = "bandits";

    // 누가 명령할 수 있는지

    [Fact]
    public void 이끌고_오는_병종은_모든_명령을_호송병은_집중_공격만_내린다()
    {
        var tuning = Stage.Data.Tuning.Humans.Directives;
        var leaders = Stage.Data.Invasions.Concepts.SelectMany(c => c.Leaders.Keys).Append("little_lord");
        Assert.All(leaders, id => Assert.InRange(Stage.Data.Unit(id).Stats.Leadership, tuning.ActionLeadership, 19.0));
        Assert.InRange(Stage.Data.Unit("escort").Stats.Leadership, tuning.FocusLeadership, tuning.ActionLeadership - 1.0);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void L02_현재_통솔력이_모자라면_새로_명령하지_못한다(bool isShocked, bool expected)
    {
        var (game, people, foes) = Face(Dangers(150, 100), null, "escort", "novice_swordsman");
        if (isShocked)
        {
            people[0].Apply(new Status(StatusKind.Shock, 10.0, 0.2, null));
            game.Units.Refresh(people[0]);
        }
        Command(game, people);
        Assert.Equal(expected ? foes[0] : null, FocusOf(people[1]));
    }

    [Theory]
    [InlineData(3, true)]
    [InlineData(4, false)]
    public void L05_말이_닿는_사람만_명령을_받는다(int gap, bool expected)
    {
        var (game, people, foes) = Face(Dangers(150, 100), null, "squire", "novice_swordsman", "novice_archer");
        game.Movement.Shift(people[2], new Cell(people[0].At.X, people[0].At.Y + gap), 0.01);
        Command(game, people);
        Assert.Equal(foes[0], FocusOf(people[1]));
        Assert.Equal(expected ? foes[0] : null, FocusOf(people[2]));
    }

    [Fact]
    public void 말이_닿는_사람이_없으면_명령하지_않는다()
    {
        var (game, people, _) = Face(Dangers(150, 100), null, "squire", "novice_swordsman");
        game.Movement.Shift(people[1], new Cell(people[0].At.X, people[0].At.Y + 5), 0.01);
        Command(game, people);
        Assert.Null(FocusOf(people[0]));
        Assert.Equal(0.0, people[0].Mind!.Party.NextDirective);
    }

    // 집중 공격

    [Theory]
    [InlineData(150, true)]
    [InlineData(149, false)]
    public void L19_가장_위험한_적이_다음보다_한_배_반_위험해야_함께_친다(int danger, bool expected)
    {
        var (game, people, foes) = Face(Dangers(danger, 100), null, "squire", "novice_swordsman");
        Command(game, people);
        Assert.Equal(expected ? foes[0] : null, FocusOf(people[1]));
        Assert.Equal(expected, game.Expeditions.IsMarked(foes[0]));
        Assert.Equal(expected, game.TakeEvents().OfType<Said>().Any(s => s.Topic == SpeechTopic.FocusFire && s.Speaker == people[0] && s.Subject == foes[0].Name));
    }

    [Fact]
    public void L19_리더가_지금_보고_있는_적만_견준다()
    {
        var (game, people, foes) = Face(Dangers(150, 100), null, "squire", "novice_swordsman");
        people[0].Awareness.Enemies[foes[1]].InSight = false;
        Command(game, people);
        Assert.Null(FocusOf(people[1]));
    }

    [Theory]
    [InlineData(Adventurers, false)]
    [InlineData(Bandits, true)]
    public void 도적은_쏘는_적을_더_위험하게_여긴다(string concept, bool expected)
    {
        // 130 × 1.3은 100의 한 배 반을 넘고, 130은 넘지 않는다.
        var (game, people, foes) = Face(Dangers(100, 130, "ballerina", "nutcracker"), concept, "escort", "novice_swordsman");
        Command(game, people);
        Assert.Equal(expected ? foes[1] : null, FocusOf(people[1]));
    }

    [Theory]
    [InlineData(119, false)]
    [InlineData(120, true)]
    public void L20_함께_치던_적보다_두_할은_더_위험해야_바꾼다(int danger, bool expected)
    {
        var (game, people, foes) = Face(Dangers(100, danger), null, "squire", "novice_swordsman");
        Focus(people, foes[0]);
        Command(game, people);
        Assert.Equal(expected ? foes[1] : foes[0], FocusOf(people[1]));
    }

    [Fact]
    public void L20_함께_치던_적이_쓰러지고_하나만_남으면_새로_명령하지_않는다()
    {
        var (game, people, foes) = Face(Dangers(150, 100), null, "squire", "novice_swordsman");
        Focus(people, foes[0]);
        game.Wounds.Hurt(foes[0], 1e9, null);
        Command(game, people);
        Assert.Null(people[1].Mind!.Squad.Battle!.Focus);
        Assert.Equal(0.0, people[0].Mind!.Party.NextDirective);
    }

    [Fact]
    public void L21_함께_치라는_적에게는_멀어도_옮겨_간다()
    {
        var (game, people, foes) = Face(Dangers(100, 100), null, "squire", "novice_swordsman");
        // 옆의 적을 치던 사람이, 평소에는 옮겨 가지 않을 만큼 먼 적을 노린다.
        game.Movement.Shift(foes[1], people[1].At + new Cell(1, 0), 0.01);
        game.Movement.Shift(foes[0], people[1].At + new Cell(8, 0), 0.01);
        Meet(game, people, foes);
        people[1].Target = foes[1];
        game.Tactics.Fight(people[1], people[1].Room);
        Assert.Equal(foes[1], people[1].Target);
        people[1].Cast = null;
        Focus(people, foes[0]);
        game.Tactics.Fight(people[1], people[1].Room);
        Assert.Equal(foes[0], people[1].Target);
    }

    [Fact]
    public void L21_칠_길이_없는_사람만_명령을_그만_따른다()
    {
        var (game, people, foes) = Face(Dangers(100, 100), null, "squire", "novice_swordsman", "novice_archer");
        var at = foes[0].At;
        game.Barricade([.. at.ToRect().Grow(1).Cells().Where(c => c != at).Select(c => (c.X, c.Y))]);
        Meet(game, people, foes);
        Focus(people, foes[0]);
        foreach (var unit in people)
            game.Tactics.Fight(unit, unit.Room);
        Assert.Equal(foes[1], people[1].Target);
        Assert.Null(FocusOf(people[1]));
        Assert.Equal(foes[0], people[2].Target);
        Assert.Equal(foes[0], FocusOf(people[2]));
    }

    [Fact]
    public void L21_아직_길을_모를_뿐이면_명령을_버리지_않는다()
    {
        var (game, people, foes) = Face(Dangers(100, 100), null, "squire", "novice_swordsman");
        var mind = people[1].Mind!;
        Focus(people, foes[0]);
        mind.Seen.SetAll(false);
        game.Tactics.Fight(people[1], people[1].Room);
        Assert.Equal(foes[0], FocusOf(people[1]));
        mind.Seen.SetAll(true);
        Assert.True(game.RunUntil(() => people[1].Target == foes[0], 1.0));
    }

    [Theory]
    [InlineData(4.9, true)]
    [InlineData(5.1, false)]
    public void L23_놓친_적은_5초까지만_쫓는다(double seconds, bool expected)
    {
        var (game, people, foes) = Face(Dangers(100, 100), null, "squire", "novice_swordsman");
        Focus(people, foes[0]);
        people[1].Awareness.Clear();
        game.Tactics.Fight(people[1], people[1].Room);
        people[1].Mind!.Focus!.LostAt = game.Time - seconds;
        game.Tactics.Fight(people[1], people[1].Room);
        Assert.Equal(expected, FocusOf(people[1]) is not null);
    }

    [Fact]
    public void L23_쫓는_사이에_다른_적과_마주치면_곧바로_그만둔다()
    {
        var (game, people, foes) = Face(Dangers(100, 100), null, "squire", "novice_swordsman");
        Focus(people, foes[0]);
        people[1].Awareness.Forget(foes[0]);
        game.Tactics.Fight(people[1], people[1].Room);
        Assert.Equal(foes[1], people[1].Target);
        Assert.Null(FocusOf(people[1]));
        Assert.NotNull(FocusOf(people[0]));
    }

    // 쿨타임과 강공격

    [Fact]
    public void L13_집중_공격을_명령하고_10초_뒤에_강공격을_한_번만_명령한다()
    {
        var game = Stage.Empty(data: Sturdy(Dangers(150, 100).Data));
        var people = game.Send(MissionKind.Explore, hasLeader: true, Bandits, ("axe_boss", 21, 15), ("novice_swordsman", 20, 14), ("novice_swordsman", 20, 16));
        var foes = new[] { game.Put("tumbler", 24, 14), game.Put("ballerina", 24, 16) };
        people.ForEach(p => p.Facing = Facing.East);
        var said = new List<(double Time, SpeechTopic Topic)>();
        for (int i = 0; i < 45 * 60; i++)
        {
            game.Step();
            said.AddRange(game.TakeEvents().OfType<Said>().Where(s => s.Topic is SpeechTopic.FocusFire or SpeechTopic.StrikeHard).Select(s => (game.Time, s.Topic)));
        }
        Assert.Equal([SpeechTopic.FocusFire, SpeechTopic.StrikeHard], said.Select(s => s.Topic));
        // 쿨타임이 끝나고, 누군가 센 공격을 쓸 수 있게 되었을 때다.
        Assert.InRange(said[1].Time - said[0].Time, 10.0, 20.0);
        Assert.Equal(foes[0], FocusOf(people[1]));
    }

    [Theory]
    [InlineData(0.301, true, false)]
    [InlineData(0.300, true, true)]
    [InlineData(0.299, true, true)]
    [InlineData(0.200, false, false)]
    public void L15_쓰러질_듯한_적에게_강공격을_한_번_명령한다(double health, bool knows, bool expected)
    {
        var (game, people, foes) = Face(Dangers(40, 40), Bandits, knows ? 30.0 : 0.0, "axe_boss", "novice_archer");
        Engage(game, people[1], foes[0]);
        var battle = people[0].Mind!.Squad.Battle = new Battle { IsFresh = false };
        foes[0].Health = foes[0].Base.MaxHealth * health;
        Command(game, people);
        Assert.Equal(expected ? DirectiveKind.Strike : null, KindOf(game, people[1]));
        Assert.Equal(expected, battle.Weakened.Contains(foes[0]));

        // 같은 싸움에서는 쿨타임이 끝나도 같은 적을 두고 다시 명령하지 않는다.
        people[0].Mind!.Party.NextDirective = 0.0;
        people[1].Mind!.Directive = null;
        Command(game, people);
        Assert.Null(people[1].Mind!.Directive);
    }

    [Fact]
    public void 쿨타임이_끝나기_전에는_명령하지_않는다()
    {
        var (game, people, foes) = Face(Dangers(40, 40), Bandits, "axe_boss", "novice_archer");
        Engage(game, people[1], foes[0]);
        people[0].Mind!.Party.NextDirective = game.Time + 0.1;
        Command(game, people);
        Assert.Null(people[1].Mind!.Directive);
        people[0].Mind!.Party.NextDirective = game.Time;
        Command(game, people);
        Assert.Equal(DirectiveKind.Strike, KindOf(game, people[1]));
        Assert.Equal(game.Time + 10.0, people[0].Mind!.Party.NextDirective, 6);
        Assert.Equal(game.Time + 5.0, people[1].Mind!.Directive!.Until, 6);
    }

    // 무리마다의 차례

    [Theory]
    [InlineData(Adventurers, DirectiveKind.Protect)]
    [InlineData(Bandits, DirectiveKind.Strike)]
    [InlineData("mercenaries", DirectiveKind.Strike)]
    [InlineData("retinue", DirectiveKind.Suppress)]
    public void L09_셋_다_할_수_있으면_무리의_차례를_따른다(string concept, DirectiveKind expected)
    {
        var (game, people, foes) = Face(Dangers(40, 40), concept, "squire", "hunting_bandit", "novice_archer");
        Engage(game, people[1], foes[0]);
        Engage(game, people[2], foes[0]);
        Threaten(game, foes[0], people[2]);
        people[2].Health = people[2].Base.MaxHealth * 0.25;
        LookAt(people[0], people[2]);
        Command(game, people);
        Assert.Equal(expected, KindOf(game, people[0]));
        Assert.Equal(expected, KindOf(game, people[1]));
    }

    [Fact]
    public void L11_아무도_쓸_수_있는_기술이_없으면_명령하지_않고_쿨타임도_돌지_않는다()
    {
        var (game, people, foes) = Face(Dangers(40, 40), "retinue", "squire", "hunting_bandit");
        Engage(game, people[1], foes[0]);
        foreach (var unit in people)
            unit.Recovery = 1.0;
        Command(game, people);
        Assert.Null(people[1].Mind!.Directive);
        Assert.Equal(0.0, people[0].Mind!.Party.NextDirective);
    }

    // 제압

    [Fact]
    public void L18_뒤에서_싸우는_아군에게_붙은_적부터_제압한다()
    {
        var (game, people, foes) = Face(Dangers(150, 149), "retinue", "squire", "hunting_bandit", "novice_archer");
        // 리더와 붙은 적이 더 위험하고 지난번에도 그 적을 제압했지만, 궁수에게 붙은 적이 먼저다.
        Threaten(game, foes[0], people[0]);
        Threaten(game, foes[1], people[2]);
        people[0].Mind!.Squad.Battle = new Battle { IsFresh = false, Suppressed = foes[0] };
        Command(game, people);
        Assert.Equal((DirectiveKind.Suppress, foes[1]), (KindOf(game, people[1]), people[1].Mind!.Directive!.Target));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void L18_지난번에_제압한_적을_그대로_두고_없으면_가장_위험한_적을_고른다(bool hasLast)
    {
        var (game, people, foes) = Face(Dangers(100, 120), "retinue", "squire", "hunting_bandit", "novice_archer");
        game.Movement.Shift(foes[0], people[2].At + new Cell(0, 1), 0.01);
        game.Movement.Shift(foes[1], people[2].At + new Cell(1, 0), 0.01);
        Meet(game, people, foes);
        foreach (var foe in foes)
            Engage(game, foe, people[2]);
        people[0].Mind!.Squad.Battle = new Battle { IsFresh = false, Suppressed = hasLast ? foes[0] : null };
        Command(game, people);
        Assert.Equal(hasLast ? foes[0] : foes[1], people[1].Mind!.Directive?.Target);
    }

    [Theory]
    [InlineData("novice_archer", false)]
    [InlineData("novice_swordsman", true)]
    public void L18_북돋울_사람만_있으면_앞에서_싸우는_아군의_적만_제압한다(string prey, bool expected)
    {
        var (game, people, foes) = Face(Dangers(40, 40), "retinue", "little_lord", prey);
        Threaten(game, foes[0], people[1]);
        // 검사는 그 적을 맞서 치고, 궁수는 다른 적을 쏘고 있다.
        Engage(game, people[1], expected ? foes[0] : foes[1]);
        people[0].Mind!.Squad.Battle = new Battle { IsFresh = false };
        Command(game, people);
        Assert.Equal(expected ? foes[0] : null, people[1].Mind!.Directive?.Target);
    }

    [Fact]
    public void L11_상태이상이_걸리지_않는_적은_제압하지_않는다()
    {
        // 망루만 유난히 위험하면 집중 공격을 먼저 명령하므로, 비슷하게 위험한 적들과 둔다.
        var (game, people, foes) = Face(Dangers(60, 60), "retinue", "squire", "hunting_bandit");
        var tower = game.Put("marble_tower", 22, 14);
        Meet(game, people, [tower]);
        Engage(game, people[0], tower);
        people[0].Mind!.Squad.Battle = new Battle { IsFresh = false };
        Command(game, people);
        Assert.Null(people[1].Mind!.Directive);
        Assert.Equal(0.0, people[0].Mind!.Party.NextDirective);
        Threaten(game, foes[0], people[0]);
        Command(game, people);
        Assert.Equal(foes[0], people[1].Mind!.Directive?.Target);
    }

    // 보호

    [Theory]
    [InlineData(0.31, true, false, false)]
    [InlineData(0.30, true, false, true)]
    [InlineData(0.20, false, false, false)]
    [InlineData(0.80, true, true, true)]
    [InlineData(0.80, false, true, false)]
    public void L17_크게_다치거나_붙잡힌_채_공격받는_아군이_있어야_보호를_명령한다(double health, bool isAttacked, bool isCaught, bool expected)
    {
        var (game, people, foes) = Face(Dangers(40, 40), Adventurers, "squire", "shieldbearer", "novice_archer");
        var ally = people[2];
        // 방패잡이가 가려 줄 수 있게 곁에 세운다.
        game.Movement.Shift(ally, people[1].At + new Cell(1, 0), 0.01);
        if (isAttacked)
            Threaten(game, foes[0], ally);
        else
            Engage(game, ally, foes[0]);
        ally.Health = ally.Base.MaxHealth * health;
        if (isCaught)
            ally.Apply(new Status(StatusKind.Caught, 5.0, 0.0, null));
        people[0].Mind!.Squad.Battle = new Battle { IsFresh = false };
        LookAt(people[0], ally);
        Command(game, people);
        Assert.Equal(expected ? DirectiveKind.Protect : null, KindOf(game, people[1]));
    }

    [Fact]
    public void L14_눈에_보이지_않는_아군이_다친_것은_모른다()
    {
        var (game, people, foes) = Face(Dangers(40, 40), Adventurers, "squire", "shieldbearer", "novice_archer");
        game.Movement.Shift(people[2], people[1].At + new Cell(1, 0), 0.01);
        Threaten(game, foes[0], people[2]);
        people[2].Health = people[2].Base.MaxHealth * 0.25;
        people[0].Mind!.Squad.Battle = new Battle { IsFresh = false };
        people[0].Facing = Facing.North;
        Command(game, people);
        Assert.Null(people[1].Mind!.Directive);
    }

    // 명령을 받은 사람

    [Theory]
    [InlineData(null, "bandit_ankle", 0)]
    [InlineData(DirectiveKind.Strike, "bandit_shot", 0)]
    [InlineData(DirectiveKind.Suppress, "bandit_ankle", 1)]
    public void L11_명령을_받으면_이어진_기술부터_쓴다(DirectiveKind? kind, string skill, int target)
    {
        var (game, people, foes) = Face(Dangers(40, 40), Bandits, "axe_boss", "hunting_bandit");
        var archer = people[1];
        Engage(game, archer, foes[0]);
        if (kind is { } given)
            archer.Mind!.Directive = new Directive(given, archer.Mind.Squad, given == DirectiveKind.Suppress ? foes[1] : null, game.Time + 5.0);
        game.Tactics.Fight(archer, archer.Room);
        Assert.Equal((skill, foes[target]), (archer.Cast?.Skill.Id, archer.Cast?.Target));
        // 제압하느라 다른 적을 쏘아도 노리던 적은 그대로다.
        Assert.Equal(foes[0], archer.Target);
    }

    [Fact]
    public void L10_명령은_5초가_지나면_끝난다()
    {
        var (game, people, foes) = Face(Dangers(40, 40), Bandits, "axe_boss", "hunting_bandit");
        var archer = people[1];
        Engage(game, archer, foes[0]);
        archer.Mind!.Directive = new Directive(DirectiveKind.Suppress, archer.Mind.Squad, foes[1], game.Time);
        game.Tactics.Fight(archer, archer.Room);
        Assert.Equal(foes[0], archer.Cast?.Target);
    }

    [Fact]
    public void L12_보호를_받으면_위험한_아군을_노리는_적을_묶는다()
    {
        var (game, people, foes) = Face(Dangers(40, 40), Bandits, "axe_boss", "hunting_bandit", "novice_archer");
        var archer = people[1];
        Engage(game, archer, foes[0]);
        Threaten(game, foes[1], people[2]);
        people[2].Health = people[2].Base.MaxHealth * 0.25;
        archer.Mind!.Directive = new Directive(DirectiveKind.Protect, archer.Mind.Squad, null, game.Time + 5.0);
        game.Tactics.Fight(archer, archer.Room);
        Assert.Equal(("bandit_ankle", foes[1]), (archer.Cast?.Skill.Id, archer.Cast?.Target));
    }

    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 1)]
    public void L12_제압을_받으면_그_적을_치는_아군을_북돋운다(bool isGiven, int expected)
    {
        var (game, people, foes) = Face(Dangers(40, 40), "retinue", "little_lord", "novice_swordsman", "novice_archer");
        var lord = people[0];
        Engage(game, people[1], foes[0]);
        Engage(game, people[2], foes[1]);
        people[2].Health *= 0.9;
        if (isGiven)
            lord.Mind!.Directive = new Directive(DirectiveKind.Suppress, lord.Mind.Squad, foes[0], game.Time + 5.0);
        game.Tactics.Fight(lord, lord.Room);
        Assert.Equal(("lord_hurry", people[expected]), (lord.Cast?.Skill.Id, lord.Cast?.Target));
    }

    // 명령이 끝나는 때

    [Fact]
    public void L26_리더가_죽으면_명령이_끝나고_다음_리더는_남은_쿨타임을_이어받는다()
    {
        var (game, people, foes) = Face(Dangers(150, 100), Bandits, "axe_boss", "squire", "hunting_bandit");
        Focus(people, foes[0]);
        people[2].Mind!.Directive = new Directive(DirectiveKind.Strike, people[2].Mind!.Squad, null, game.Time + 5.0);
        double next = people[0].Mind!.Party.NextDirective = game.Time + 30.0;
        foreach (var foe in foes)
            game.Units.Vanish(foe);
        game.Wounds.Hurt(people[0], 1e9, null);
        Assert.Null(people[2].Mind!.DirectiveAt(game.Time));
        Assert.Empty(people[2].Mind!.DirectivesAt(game.Time));
        Assert.True(game.RunUntil(() => people[1].Mind!.Party.Leader == people[1], 20.0));
        Assert.Equal(next, people[1].Mind!.Party.NextDirective);
    }

    [Fact]
    public void 물러나기_시작하면_명령도_끝난다()
    {
        var (game, people, foes) = Face(Dangers(150, 100), Bandits, "axe_boss", "hunting_bandit");
        Command(game, people);
        Assert.NotNull(FocusOf(people[1]));
        people[1].Mind!.Squad.Stage = SquadStage.Withdraw;
        Command(game, people);
        Assert.Null(FocusOf(people[1]));
        Assert.False(game.Expeditions.IsMarked(foes[0]));
    }

    // 도구

    /// <summary>맞설 두 종과, 그 위험도를 바꾼 데이터.</summary>
    private sealed record Foes(GameData Data, string One, string Other);

    private static Foes Dangers(double first, double second, string one = "tumbler", string other = "ballerina") =>
        new(Change(Stage.Data, (one, u => u with { Danger = first }), (other, u => u with { Danger = second })), one, other);

    private static GameData Change(GameData data, params (string Id, Func<UnitDefinition, UnitDefinition> How)[] changes)
    {
        var units = data.Units.ToDictionary();
        foreach (var (id, how) in changes)
            units[id] = how(units[id]);
        return data with { Units = units };
    }

    /// <summary>오래 싸워도 서로 쓰러지지 않게 한 데이터.</summary>
    private static GameData Sturdy(GameData data) => Change(data, [.. data.Units.Keys.Select(id =>
        (id, (Func<UnitDefinition, UnitDefinition>)(u => u with { Stats = u.Stats with { Health = 1e7 } })))]);

    private static (Game Game, List<Unit> People, Unit[] Foes) Face(Foes kinds, string? concept, params string[] members) =>
        Face(kinds, concept, 0.0, members);

    /// <summary>왕궁에서 마주 선 두 편. 두 적이 오른쪽에 떨어져 서 있고, 첫 사람이 리더이며, 서로 다 보고 있다.</summary>
    /// <param name="understanding">첫 적의 이해도</param>
    private static (Game Game, List<Unit> People, Unit[] Foes) Face(Foes kinds, string? concept, double understanding, params string[] members)
    {
        var game = Stage.Empty(data: kinds.Data);
        game.Archive.Learn(kinds.One, understanding);
        var people = game.Send(MissionKind.Explore, hasLeader: true, concept,
            [.. members.Select((id, i) => (id, 20 + i % 2, 14 + i))]);
        Unit[] foes = [game.Put(kinds.One, 25, 14), game.Put(kinds.Other, 25, 17)];
        foreach (var unit in people)
        {
            unit.Facing = Facing.East;
            foreach (var cell in unit.Room.Area.Cells())
                unit.Mind!.See(game.Dungeon.Index(cell));
        }
        Meet(game, people, foes);
        people[0].Target = foes[0];
        game.TakeEvents();
        return (game, people, foes);
    }

    private static void Meet(Game game, IEnumerable<Unit> people, IReadOnlyList<Unit> foes)
    {
        foreach (var unit in people)
        {
            foreach (var foe in foes)
                unit.Awareness.Note(foe, foe.At, game.Time, inSight: true);
        }
    }

    /// <summary>방금 옮겨 세운 유닛은 아직 미끄러지는 중이라, 선 칸을 보고 돌아선다.</summary>
    private static void LookAt(Unit unit, Unit other) => unit.Turn(other.Body.Center - unit.Body.Center);

    /// <summary>한쪽이 다른 쪽을 치고 있다.</summary>
    private static void Engage(Game game, Unit unit, Unit target)
    {
        unit.Target = target;
        unit.NoteFight(target, game.Time);
    }

    /// <summary>그 적이 그 사람에게 붙어 치고 있다.</summary>
    private static void Threaten(Game game, Unit foe, Unit prey)
    {
        game.Movement.Shift(foe, prey.At + new Cell(1, 0), 0.01);
        Meet(game, prey.Mind!.Party.Members, [foe]);
        Engage(game, foe, prey);
    }

    private static void Focus(IReadOnlyList<Unit> people, Unit target)
    {
        var squad = people[0].Mind!.Squad;
        (squad.Battle ??= new Battle()).Focus = target;
        foreach (var unit in people)
            unit.Mind!.Focus = new FocusOrder(squad, target);
    }

    private static void Command(Game game, IReadOnlyList<Unit> people) => new Captain(game).Command(people[0].Mind!.Squad);

    private static Unit? FocusOf(Unit unit) => unit.Mind!.FocusOn(unit.Mind.Squad);

    private static DirectiveKind? KindOf(Game game, Unit unit) => unit.Mind!.DirectiveAt(game.Time)?.Kind;
}
