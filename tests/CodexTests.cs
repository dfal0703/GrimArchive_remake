using Grim.Core;
using Grim.Core.Codex;
using Grim.Core.Combat;
using Grim.Core.Commands;
using Grim.Core.Data;
using Grim.Core.Geometry;
using Grim.Core.Humans;
using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Tests;

/// <summary>플레이어의 인류 도감과 인류의 야전도감. 기획 문서 '도감 설계명세서'를 따른다.</summary>
public class CodexTests
{
    // 인류 도감

    [Fact]
    public void 싸운_인류는_전투가_끝난_뒤에_도감에_실린다()
    {
        var (game, codex) = Begin();
        var (ours, squire) = Face(game);
        codex.Observe([Hit(ours, squire)]);
        Pass(game, codex, 4.0);
        Assert.Null(codex.Find(squire.Definition));
        // 다시 치고받으면 전투가 이어진 것이다.
        codex.Observe([Hit(squire, ours)]);
        Pass(game, codex, 4.0);
        Assert.Null(codex.Find(squire.Definition));
        Pass(game, codex, 2.0);
        Assert.Equal(1, codex.Find(squire.Definition)!.Battles);
        Assert.Contains("squire", codex.Fresh);
        // 만나지 않은 병종은 여전히 없다.
        Assert.Null(codex.Find(game.Data.Unit("novice_archer")));
    }

    [Fact]
    public void 야생과_싸우는_인류를_보기만_해서는_도감에_실리지_않는다()
    {
        var (game, codex) = Begin();
        var wild = game.Put("tumbler", 12, 42, Side.Wild).Freeze();
        var squire = game.Send(MissionKind.Explore, hasLeader: false, ("squire", 11, 42))[0].Freeze();
        codex.Observe([Hit(wild, squire), Hit(squire, wild), new Died(squire, wild)]);
        Pass(game, codex, 10.0);
        Assert.Null(codex.Find(squire.Definition));
    }

    [Fact]
    public void 능력치는_전투_두_번이나_처치_한_번으로_열린다()
    {
        var (game, codex) = Begin();
        var (ours, squire) = Face(game);
        Fight(game, codex, Hit(ours, squire));
        Assert.False(codex.Find(squire.Definition)!.ShowsStats());
        Fight(game, codex, Hit(squire, ours));
        Assert.True(codex.Find(squire.Definition)!.ShowsStats());

        var (other, second) = Begin();
        var (killer, victim) = Face(other);
        Fight(other, second, Hit(killer, victim), new Died(victim, killer));
        Assert.True(second.Find(victim.Definition)!.ShowsStats());
    }

    [Fact]
    public void 기술은_다섯_번_쓰는_것을_보면_열린다()
    {
        var (game, codex) = Begin();
        var (ours, squire) = Face(game);
        var slash = squire.Definition.Skills[0];
        for (int i = 0; i < 4; i++)
            codex.Observe([Release(squire, 0), Release(squire, 1, strike: 1)]);
        Fight(game, codex, Hit(squire, ours));
        Assert.False(codex.Find(squire.Definition)!.Shows(slash));
        Fight(game, codex, Release(squire, 0), Hit(squire, ours));
        var record = codex.Find(squire.Definition)!;
        Assert.True(record.Shows(slash));
        // 여러 번 때리는 기술도 한 번 쓰면 한 번으로 센다.
        Assert.Equal(0, record.Uses.GetValueOrDefault(squire.Definition.Skills[1].Id));
    }

    [Fact]
    public void 한_기술에_아군_둘이_쓰러지면_덜_보았어도_열린다()
    {
        var (game, codex) = Begin();
        var (ours, squire) = Face(game);
        var friend = game.Put("nutcracker", 11, 44).Freeze();
        var pierce = squire.Definition.Skills[2];
        Fight(game, codex, Hit(squire, ours, pierce), new Died(ours, squire));
        Assert.False(codex.Find(squire.Definition)!.Shows(pierce));
        Fight(game, codex, Hit(squire, friend, pierce), new Died(friend, squire));
        Assert.True(codex.Find(squire.Definition)!.Shows(pierce));
        Assert.False(codex.Find(squire.Definition)!.Shows(squire.Definition.Skills[0]));
    }

    [Fact]
    public void 새_판에서도_이어_세지만_이어_한_판은_두_번_세지_않는다()
    {
        var book = new CodexBook();
        var first = Play(book, seed: 7);
        book.Write(first.Game, first.Codex);
        // 하던 판을 이어 하면 처음부터 다시 돌리므로 같은 전투를 다시 겪는다.
        book = CodexBook.Parse(book.ToJson());
        var resumed = Play(book, seed: 7);
        Assert.Equal(1, resumed.Codex.Find(first.Squire)!.Battles);
        book.Write(resumed.Game, resumed.Codex);
        Assert.Equal(1, book.Everything().Find(first.Squire)!.Battles);
        // 새 판은 지난 판에 이어서 센다.
        var next = Play(book, seed: 8);
        Assert.Equal(2, next.Codex.Find(first.Squire)!.Battles);
        book.Write(next.Game, next.Codex);
        Assert.Equal(2, CodexBook.Parse(book.ToJson()).Everything().Find(first.Squire)!.Battles);
    }

    [Fact]
    public void 야전도감은_연구를_마친_판의_것만_도감에_옮긴다()
    {
        var game = Stage.Empty();
        game.Archive.Learn("tumbler", 45.0);
        Report(game, new Experience(1, ExperienceKind.MonsterKilled, "tumbler", Witness.Direct));
        var codex = new HumanCodex(game, new HumanTally());
        var book = new CodexBook();
        book.Write(game, codex);
        Assert.Empty(book.Field);
        game.Laboratory.Finish(game.Data.Research["fieldbook"]);
        book.Write(game, codex);
        Assert.Equal(new FieldEntry(true, 2), book.Field["tumbler"]);
        // 새 판의 인류는 처음부터 배우지만, 옮겨 적은 글은 줄지 않는다.
        var fresh = Stage.Empty(2);
        fresh.Laboratory.Finish(fresh.Data.Research["fieldbook"]);
        book.Write(fresh, new HumanCodex(fresh, new HumanTally()));
        Assert.Equal(new FieldEntry(true, 2), CodexBook.Parse(book.ToJson()).Field["tumbler"]);
    }

    // 야전도감

    [Fact]
    public void 본_사람이_돌아오면_그림이_실리고_쓰러뜨린_일이_전해져야_이름이_실린다()
    {
        var game = Stage.Empty();
        var monster = game.Put("tumbler", 13, 43, Side.Wild).Freeze();
        var scout = game.Send(MissionKind.Explore, hasLeader: false, ("squire", 10, 43))[0].Freeze();
        scout.Mind!.NoteMonster(game.Room("start"), monster, game.Time);
        Assert.False(game.Archive.IsRegistered("tumbler"));
        game.Expeditions.Leave(scout);
        Assert.True(game.Archive.IsRegistered("tumbler"));
        Assert.False(game.Archive.IsNamed("tumbler"));
        Report(game, new Experience(1, ExperienceKind.MonsterKilled, "tumbler", Witness.Seen));
        Assert.True(game.Archive.IsNamed("tumbler"));
        // 다른 종의 이름까지 열리지는 않는다.
        Assert.False(game.Archive.IsRegistered("nutcracker"));
    }

    [Fact]
    public void 본_사람이_돌아오지_못하면_야전도감에도_실리지_않는다()
    {
        var game = Stage.Empty();
        var monster = game.Put("tumbler", 13, 43, Side.Wild).Freeze();
        var scout = game.Send(MissionKind.Explore, hasLeader: false, ("squire", 10, 43))[0].Freeze();
        scout.Mind!.NoteMonster(game.Room("start"), monster, game.Time);
        scout.Mind.Note(new Experience(1, ExperienceKind.MonsterKilled, "tumbler", Witness.Direct));
        game.Fighting.HurtBy(scout, 1e9);
        game.Run(1.0);
        Assert.False(game.Archive.IsRegistered("tumbler"));
        Assert.False(game.Archive.IsNamed("tumbler"));
    }

    [Fact]
    public void 야전도감의_글은_이해도_20과_40과_60에서_열리고_다시_잠기지_않는다()
    {
        var game = Stage.Empty();
        game.Archive.Learn("tumbler", 45.0);
        // 생김새가 전해지기 전에는 글도 보이지 않는다.
        Assert.Equal(0, game.Archive.PagesOf("tumbler"));
        Report(game, new Experience(1, ExperienceKind.MonsterKilled, "tumbler", Witness.Direct));
        Assert.Equal(2, game.Archive.PagesOf("tumbler"));
        game.Archive.Learn("tumbler", -40.0);
        Assert.Equal(2, game.Archive.PagesOf("tumbler"));
        game.Archive.Learn("tumbler", 60.0);
        Assert.Equal(3, game.Archive.PagesOf("tumbler"));
    }

    [Fact]
    public void 구슬_망루는_한_이름으로만_적힌다()
    {
        var game = Stage.Empty();
        var tower = Assert.IsType<Unit>(game.Dungeon.Structures.First(s => s.Turret is not null).Turret);
        var scout = game.Send(MissionKind.Explore, hasLeader: false, ("squire", 10, 43))[0].Freeze();
        scout.Mind!.NoteMonster(tower.Room, tower, game.Time);
        game.Fighting.Hurt(tower, 1e9, scout);
        scout.Mind.Note(new Experience(1, ExperienceKind.TowerBroken, tower.Definition.Id, Witness.Direct));
        game.Expeditions.Leave(scout);
        string[] names = ["marble_tower", "marble_cannon"];
        Assert.Equal(["marble_tower"], names.Where(game.Archive.IsRegistered));
        Assert.Equal(["marble_tower"], names.Where(game.Archive.IsNamed));
    }

    // 인류의 지도에 오르는 시설

    [Fact]
    public void 시설을_본_말이_엇갈리면_나중에_본_쪽을_믿는다()
    {
        var game = Stage.Empty();
        var corner = new Cell(11, 41);
        var scouts = game.Send(MissionKind.Explore, hasLeader: false, ("squire", 10, 43), ("squire", 12, 43), ("squire", 13, 43));
        foreach (var scout in scouts)
            scout.Freeze();
        scouts[0].Mind!.NoteBuilding(corner, "carousel", 10.0);
        scouts[1].Mind!.NoteBuilding(corner, null, 20.0);
        scouts[2].Mind!.NoteBuilding(corner, "carousel", 15.0);
        game.Expeditions.Leave(scouts[0]);
        Assert.Contains(KeyValuePair.Create(corner, "carousel"), game.Archive.Buildings);
        game.Expeditions.Leave(scouts[1]);
        Assert.DoesNotContain(game.Archive.Buildings, b => b.Key == corner);
        // 늦게 도착했어도 먼저 본 말이면 지금 아는 것을 바꾸지 못한다.
        game.Expeditions.Leave(scouts[2]);
        Assert.DoesNotContain(game.Archive.Buildings, b => b.Key == corner);
    }

    [Fact]
    public void 인류는_눈으로_본_시설을_지도에_적고_사라진_것을_보면_지운다()
    {
        var game = Stage.Empty().Rich();
        game.Put("signalman", 10, 41);
        Assert.Null(game.Do(new PlanCommand("carousel", new Cell(11, 41), Facing.South, [])));
        var site = game.Dungeon.StructureAt(new Cell(11, 41))!;
        Assert.True(game.RunUntil(() => site.IsBuilt, 60.0));
        foreach (var unit in game.Units.Where(u => !u.Definition.Structure).ToList())
            game.Vanish(unit);
        Visit();
        Assert.Contains(KeyValuePair.Create(site.Area.Corner, "carousel"), game.Archive.Buildings);
        game.Dismantle(site);
        Visit();
        Assert.DoesNotContain(game.Archive.Buildings, b => b.Key == site.Area.Corner);

        void Visit()
        {
            var scout = game.Send(MissionKind.Explore, hasLeader: false, ("squire", 9, 43))[0].Freeze();
            game.Run(1.0);
            game.Expeditions.Leave(scout);
        }
    }

    // 배우는 빠르기와 판의 셈

    [Fact]
    public void 배우는_빠르기는_싸움에만_걸리고_시설_조사에는_걸리지_않는다()
    {
        var game = new Game(Stage.Data with { Tuning = Stage.Data.Tuning with { Humans = Stage.Data.Tuning.Humans with { LearningScale = 3.0 } } }, 1);
        Report(game, new Experience(1, ExperienceKind.MonsterKilled, "tumbler", Witness.Direct), new Experience(2, ExperienceKind.Investigated, "carousel", Witness.Direct));
        Assert.Equal(3.0, game.Archive.UnderstandingOf("tumbler"), 6);
        Assert.Equal(20.0, game.Archive.UnderstandingOf("carousel"), 6);
    }

    [Fact]
    public void 판의_셈에는_불러낸_인형과_방어_건물이_들어가지_않는다()
    {
        var game = Stage.Empty();
        var (ours, squire) = Face(game);
        var toy = game.Spawn(game.Data.Unit("tumbler"), Side.Dungeon, new Cell(12, 44), Facing.South, summoner: ours).Freeze();
        var tower = game.Dungeon.Structures.First(s => s.Turret is not null);
        var chronicle = new Chronicle();
        chronicle.Observe(
        [
            new Died(ours, squire), new Died(toy, squire), new Died(tower.Turret!, squire), new Died(squire, ours),
            new Vanished(squire, squire.Position), new Vanished(toy, toy.Position), new UnitProduced(ours, tower),
        ]);
        Assert.Equal((1, 1, 1, 1), (chronicle.Slain, chronicle.Escaped, chronicle.Produced, chronicle.Lost));
    }

    private static (Game Game, HumanCodex Codex) Begin()
    {
        var game = Stage.Empty();
        return (game, new HumanCodex(game, new HumanTally()));
    }

    /// <summary>던전의 유닛 하나와 인류 하나를 마주 세운다.</summary>
    private static (Unit Ours, Unit Squire) Face(Game game) =>
        (game.Put("tumbler", 12, 42).Freeze(), game.Send(MissionKind.Explore, hasLeader: false, ("squire", 11, 42))[0].Freeze());

    /// <summary>한 판을 시작해 수습 기사와 한 번 싸운다.</summary>
    private static (Game Game, HumanCodex Codex, UnitDefinition Squire) Play(CodexBook book, ulong seed)
    {
        var game = Stage.Empty(seed);
        var codex = new HumanCodex(game, book.Open(seed));
        var (ours, squire) = Face(game);
        Fight(game, codex, Hit(ours, squire));
        return (game, codex, squire.Definition);
    }

    /// <summary>그런 일이 있었던 전투 하나를 끝까지 치른다.</summary>
    private static void Fight(Game game, HumanCodex codex, params GameEvent[] events)
    {
        codex.Observe(events);
        Pass(game, codex, 5.5);
    }

    private static void Pass(Game game, HumanCodex codex, double seconds)
    {
        for (int i = 0; i < seconds / Game.StepSeconds; i++)
        {
            game.Step();
            game.TakeEvents();
            codex.Observe([]);
        }
    }

    private static Struck Hit(Unit attacker, Unit target, SkillDefinition? skill = null) =>
        new(attacker, target, skill ?? attacker.Definition.Skills[0], StrikeResult.Hit, 5.0, Critical: false, Ambush: false);

    private static CastReleased Release(Unit caster, int slot, int strike = 0) =>
        new(new Cast(caster, slot, null, Facing.South, [caster.At], 0.1, critical: false), strike);

    /// <summary>한 사람이 살아 나가 그 일들을 전한다.</summary>
    private static void Report(Game game, params Experience[] experiences)
    {
        var scout = game.Send(MissionKind.Explore, hasLeader: false, ("squire", 10, 43))[0].Freeze();
        foreach (var experience in experiences)
            scout.Mind!.Note(experience);
        game.Expeditions.Leave(scout);
    }
}
