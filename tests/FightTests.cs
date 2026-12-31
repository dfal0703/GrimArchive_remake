using System.Numerics;
using Grim.Core;
using Grim.Core.Combat;
using Grim.Core.Commands;
using Grim.Core.Data;
using Grim.Core.Geometry;
using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Tests;

/// <summary>누구를 치고 어떻게 다가가는지, 쏜 것이 어디에 맞는지.</summary>
public class FightTests
{
    [Fact]
    public void 돌아가는_길에서_등을_져_놓친_적도_끝까지_쫓는다()
    {
        var game = Stage.Empty();
        // 바로 앞의 적과 사이가 막혀 있어, 왼쪽 끝으로 돌아서 가야 한다.
        game.Barricade((10, 42), (11, 42), (12, 42), (13, 42), (14, 42));
        var enemy = game.Send(MissionKind.Explore, ("clubman", 14, 41))[0].Freeze();
        var unit = game.Put("tumbler", 14, 43, facing: Facing.North);
        Assert.True(game.RunUntil(() => enemy.HealthRatio < 1.0, 12.0), $"{unit.At} {unit.Intent}");
    }

    [Fact]
    public void 갈_길이_없는_적만_바라보지_않고_옆의_적을_친다()
    {
        var game = Stage.Empty();
        game.Barricade((9, 42), (10, 42), (11, 42), (11, 41), (11, 40));
        var party = game.Send(MissionKind.Explore, ("novice_archer", 9, 40), ("shieldbearer", 12, 43));
        var (penned, near) = (party[0].Freeze(), party[1].Freeze());
        var unit = game.Put("tumbler", 13, 44, facing: Facing.NorthWest);
        unit.Awareness.Note(penned, penned.At, game.Time, inSight: true);
        unit.Target = penned;
        Assert.True(game.RunUntil(() => near.HealthRatio < 1.0, 6.0), $"{unit.At} {unit.Intent}");
    }

    [Fact]
    public void 아군이_길을_메우고_있으면_닿는_적으로_바꾼다()
    {
        var game = Stage.Empty();
        // 한 줄짜리 길의 앞을 아군이 막고 있다. 앞의 적에게는 아군이 비키지 않는 한 갈 수 없다.
        for (int x = 10; x <= 14; x++)
            game.Barricade((x, 42), (x, 44));
        game.Put("tumbler", 11, 43).Freeze();
        var party = game.Send(MissionKind.Explore, ("novice_archer", 12, 43), ("shieldbearer", 9, 44));
        var (far, near) = (party[0].Freeze(), party[1].Freeze());
        var unit = game.Put("tumbler", 10, 43, facing: Facing.East);
        unit.Awareness.Note(far, far.At, game.Time, inSight: true);
        unit.Awareness.Note(near, near.At, game.Time, inSight: true);
        unit.Target = far;
        Assert.True(game.RunUntil(() => near.HealthRatio < 1.0, 6.0), $"{unit.At} {unit.Intent}");
    }

    [Fact]
    public void 적이_길목을_메워도_뒤따르던_유닛이_그_앞까지_간다()
    {
        var game = Stage.Empty();
        var door = game.Dungeon.Doors.Single(d => d.Joins(game.Room("gate")) && d.Joins(game.Room("treasure")));
        Assert.Null(game.Do(new DoorCommand(door.Id, true)));
        // 문 안쪽의 두 칸을 적이 모두 차지해, 안으로 이어지는 길이 하나도 없다.
        game.Put("tumbler", 32, 27, Side.Wild).Freeze();
        game.Put("tumbler", 32, 28, Side.Wild).Freeze();
        var unit = game.Put("tumbler", 20, 27, facing: Facing.East);
        Assert.Null(game.Do(new MoveCommand([unit.Id], new Cell(35, 28))));
        Assert.True(game.RunUntil(() => unit.Body.GapTo(door.Area) <= 1, 12.0), $"{unit.At} {unit.Intent}");
    }

    [Fact]
    public void 노린_적에게_가는_길을_다른_적이_막으면_막은_적부터_친다()
    {
        var game = Stage.Empty();
        var door = game.Dungeon.Doors.Single(d => d.Joins(game.Room("gate")) && d.Joins(game.Room("treasure")));
        Assert.Null(game.Do(new DoorCommand(door.Id, true)));
        var guards = new[] { game.Put("tumbler", 32, 27, Side.Wild).Freeze(), game.Put("tumbler", 32, 28, Side.Wild).Freeze() };
        var prey = game.Put("signalman", 35, 28, Side.Wild).Freeze();
        var unit = game.Put("tumbler", 26, 27, facing: Facing.East);
        Assert.Null(game.Do(new AttackCommand([unit.Id], prey.Id)));
        Assert.True(game.RunUntil(() => guards.Any(g => g.HealthRatio < 1.0), 12.0), $"{unit.At} {unit.Intent}");
    }

    [Fact]
    public void 문틀_너머로_일부만_보이는_큰_적도_맞힌다()
    {
        var game = Stage.Empty();
        var door = game.Dungeon.Doors.Single(d => d.Joins(game.Room("gate")) && d.Joins(game.Room("palace")));
        Assert.Null(game.Do(new DoorCommand(door.Id, true)));
        var golem = game.Put("rag_golem", 22, 21, Side.Wild).Freeze();
        var unit = game.Put("nutcracker", 26, 26, facing: Facing.NorthWest);
        Assert.True(game.RunUntil(() => golem.HealthRatio < 1.0, 8.0), $"{unit.At} {unit.Intent}");
    }

    [Fact]
    public void 날아가는_사이에_벽이_가로막으면_맞지_않는다()
    {
        var game = Stage.Empty();
        var target = game.Put("tumbler", 10, 41, Side.Wild, Facing.NorthWest).Freeze();
        game.Put("nutcracker", 14, 45, facing: Facing.NorthWest);
        Assert.True(game.RunUntil(() => game.Fighting.Projectiles.Count > 0, 5.0));
        Wall(game, (11, 41), (11, 42), (10, 42));
        var events = game.Run(3.0);
        Assert.Equal(1.0, target.HealthRatio);
        Assert.Empty(game.Fighting.Projectiles);
        Assert.Contains(events, e => e is ShotSpent);
    }

    [Fact]
    public void 모서리_너머로_보여도_곧게_쏠_수_없으면_트인_자리로_옮겨서_쏜다()
    {
        var game = Stage.Empty();
        Wall(game, (11, 42));
        var enemy = game.Send(MissionKind.Explore, ("shieldbearer", 13, 42))[0].Freeze();
        var unit = game.Put("nutcracker", 9, 43, facing: Facing.East);
        Assert.True(game.Dungeon.HasSight(unit.At, enemy.At));
        Assert.False(game.Dungeon.HasShot(unit.Position, enemy.Position));

        var events = new List<GameEvent>();
        while (game.Time < 10.0 && enemy.HealthRatio == 1.0)
            events.AddRange(game.Run(Game.StepSeconds));
        Assert.True(enemy.HealthRatio < 1.0, $"{unit.At} {unit.Intent}");
        Assert.DoesNotContain(events, e => e is ShotSpent);
        Assert.NotEqual(new Cell(9, 43), events.OfType<CastReleased>().First(e => e.Cast.Caster == unit).Cast.Caster.At);
    }

    [Fact]
    public void 쏘려는_순간_상대가_벽_뒤로_숨으면_무기를_내려_아무것도_잃지_않는다()
    {
        var game = Stage.Empty();
        var healer = game.Send(MissionKind.Explore, ("healer_mercenary", 9, 41))[0];
        var prey = game.Put("tumbler", 13, 41).Freeze();
        Wall(game, (12, 43), (12, 44), (12, 45));
        healer.Facing = Facing.East;
        double mana = healer.Mana;
        Assert.True(game.RunUntil(() => healer.Cast is { Skill.Projectile: true }, 5.0));
        int slot = healer.Cast!.Slot;
        Assert.True(healer.Mana < mana);
        game.Movement.Shift(prey, new Cell(14, 45), 0.01);
        Assert.True(game.RunUntil(() => healer.Cast is null, 3.0));
        Assert.Empty(game.Fighting.Projectiles);
        Assert.Equal(0.0, healer.Cooldowns[slot]);
        Assert.Equal(mana, healer.Mana, 1);
    }

    [Fact]
    public void 치려던_상대가_먼저_쓰러지면_허공을_치지_않고_무기를_내린다()
    {
        var game = Stage.Empty();
        var enemy = game.Send(MissionKind.Explore, ("shieldbearer", 12, 42))[0].Freeze();
        var unit = game.Put("tumbler", 11, 42, facing: Facing.East);
        Assert.True(game.RunUntil(() => unit.Cast is not null, 5.0));
        int slot = unit.Cast!.Slot;
        game.Units.Vanish(enemy);
        var events = game.Run(2.0);
        Assert.DoesNotContain(events, e => e is CastReleased released && released.Cast.Caster == unit);
        Assert.Equal((null, 0.0), (unit.Cast, unit.Cooldowns[slot]));
    }

    [Fact]
    public void 더_나은_적이_보여도_고른_상대를_한_번은_치고_나서_바꾼다()
    {
        var game = Stage.Empty();
        var party = game.Send(MissionKind.Explore, hasLeader: false, ("shieldbearer", 11, 43), ("healer_mercenary", 12, 43));
        var unit = game.Put("tumbler", 11, 42, facing: Facing.South);
        foreach (var enemy in party)
            unit.Awareness.Note(enemy.Freeze(), enemy.At, game.Time, inSight: true);
        // 근위병은 막는 적보다 떨어져 치료하는 적을 먼저 노린다.
        unit.Target = party[0];
        var struck = game.Run(8.0).OfType<Struck>().Where(s => s.Attacker == unit).Select(s => s.Target).ToList();
        Assert.Equal(party[0], struck[0]);
        Assert.Contains(party[1], struck);
    }

    [Theory]
    [InlineData(24, true)]
    [InlineData(28, false)]
    public void 더_나은_적이라도_여섯_칸_안에서_닿아야_싸우던_상대를_두고_간다(int x, bool changes)
    {
        var game = Stage.Empty();
        var unit = game.Put("tumbler", 18, 12, facing: Facing.East);
        var party = game.Send(MissionKind.Explore, hasLeader: false, ("shieldbearer", 18, 13), ("healer_mercenary", x, 12));
        var (tank, healer) = (party[0], party[1]);
        unit.Awareness.Note(tank, tank.At, game.Time, inSight: true);
        unit.Target = tank;
        bool hasStruck = false, hasChanged = false;
        for (int i = 0; i < 6.0 / Game.StepSeconds; i++)
        {
            // 맞서 싸우는 적은 언제나 먼저이므로, 둘 다 가만히 있게 한다.
            tank.Freeze();
            healer.Freeze();
            unit.Awareness.Note(healer, healer.At, game.Time, inSight: true);
            game.Step();
            hasStruck |= game.TakeEvents().Any(e => e is Struck struck && struck.Target == tank);
            hasChanged |= unit.Target == healer;
            Assert.True(hasStruck || !hasChanged);
        }
        Assert.Equal((true, changes), (hasStruck, hasChanged));
    }

    [Fact]
    public void 골렘은_모서리에_비스듬히_선_적을_앞면에_두도록_옮겨_서서_휩쓴다()
    {
        var game = Stage.Empty();
        var enemy = game.Put("tumbler", 21, 14).Freeze();
        var golem = game.Put("rag_golem", 22, 15, Side.Wild, Facing.NorthWest);
        Assert.True(game.RunUntil(() => enemy.HealthRatio < 1.0, 6.0), $"{golem.At} {golem.Intent}");
        Assert.NotEqual(new Cell(22, 15), golem.At);
    }

    [Fact]
    public void 시체에_길이_막힌_골렘은_짓밟고_나아가지만_우리_유닛은_자원을_부수지_않는다()
    {
        // 넓은 방을 시체로 가로질러 막아, 건너편의 적에게 갈 길이 하나도 없다.
        List<GameEvent> Cross(string id, int x, int y, Side side, Side other)
        {
            var game = Stage.Empty();
            game.Barricade([.. new[] { 17, 18, 20, 21, 22, 23, 24, 25, 26, 27, 29, 30 }.Select(column => (column, 16))]);
            var enemy = game.Put("tumbler", 23, 18, other).Freeze();
            game.Put(id, x, y, side);
            var events = game.Run(12.0);
            Assert.Equal(side == Side.Wild, enemy.HealthRatio < 1.0);
            return events;
        }

        Assert.Contains(Cross("rag_golem", 22, 12, Side.Wild, Side.Dungeon), e => e is ItemRuined);
        Assert.DoesNotContain(Cross("tumbler", 23, 14, Side.Dungeon, Side.Wild), e => e is ItemRuined);
    }

    [Fact]
    public void 쏘는_유닛은_노린_적이_아닌_근접_적의_곁을_지나_다가가지_않는다()
    {
        var game = Stage.Empty();
        var party = game.Send(MissionKind.Explore, ("healer_mercenary", 29, 17), ("shieldbearer", 21, 17));
        var (prey, guard) = (party[0].Freeze(), party[1].Freeze());
        game.Run(0.1);
        List<Cell> WayOf(string id)
        {
            var unit = game.Put(id, 18, 17, facing: Facing.East).Freeze();
            foreach (var enemy in party)
                unit.Awareness.Note(enemy, enemy.At, game.Time, inSight: true);
            var way = game.Movement.Plan(unit, Tactics.StanceAgainst(unit, prey.Body), new Movement.Rules(Quarry: prey));
            game.Units.Vanish(unit);
            return way!;
        }

        Assert.Contains(WayOf("tumbler"), c => Vector2.Distance(c.Center, guard.Position) < 2f);
        Assert.All(WayOf("nutcracker"), c => Assert.True(Vector2.Distance(c.Center, guard.Position) >= 2f, $"{c}"));
    }

    [Fact]
    public void 쏘는_유닛은_한_번_쏠_때마다_한_걸음만_물러난다()
    {
        var game = Stage.Empty();
        var unit = game.Put("nutcracker", 24, 17, facing: Facing.West);
        var enemy = game.Send(MissionKind.Explore, hasLeader: false, ("shieldbearer", 23, 17))[0];
        int backed = 0;
        bool wasBacking = false, hasBacked = false;
        while (game.Time < 15.0 && unit.IsAlive && enemy.IsAlive)
        {
            game.Step();
            if (game.TakeEvents().Any(e => e is CastStarted started && started.Cast.Caster == unit))
                backed = 0;
            bool isBacking = unit.Intent == Intent.KeepDistance;
            if (isBacking && !wasBacking)
            {
                hasBacked = true;
                Assert.Equal(1, ++backed);
            }
            wasBacking = isBacking;
        }
        Assert.True(hasBacked);
    }

    private static void Wall(Game game, params (int X, int Y)[] cells)
    {
        foreach (var (x, y) in cells)
            game.Facilities.Create(game.Data.Structure("block_wall"), Stage.At(x, y), Facing.South, game.Dungeon.RoomAt(new Cell(x, y))!, Side.Dungeon);
    }
}
