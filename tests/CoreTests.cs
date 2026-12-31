using Grim.Core;
using Grim.Core.Commands;
using Grim.Core.Data;
using Grim.Core.Geometry;
using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Tests;

/// <summary>코어를 깨우고, 잃고, 되살리는 일. 기획 문서 '코어·점령'을 따른다.</summary>
public class CoreTests
{
    [Fact]
    public void 왕궁을_확보해야_코어를_깨울_수_있고_깨우면_이겼다고_알린_뒤_게임은_이어진다()
    {
        var fresh = new Game(Stage.Data, 1);
        Assert.Equal(Refusal.NotOurRoom, fresh.Do(new ActivateCoreCommand()));

        var game = Stage.Empty();
        Assert.Null(game.Do(new ActivateCoreCommand()));
        Assert.Contains(game.TakeEvents(), e => e is GameFinished { Outcome: Outcome.Awakened });
        Assert.Null(game.Defeat);
        int steps = game.Steps;
        game.Step();
        Assert.Equal(steps + 1, game.Steps);
        Assert.Equal(Refusal.NotAvailable, game.Do(new ActivateCoreCommand()));
    }

    [Fact]
    public void 깨우기_전의_코어는_인류가_부술_수_없다()
    {
        var game = Stage.Empty();
        Assert.False(game.Core.IsVulnerable);
        game.Do(new ActivateCoreCommand());
        Assert.True(game.Core.IsVulnerable);
    }

    [Fact]
    public void 부서진_코어는_잔해가_남아_있으면_절반_값으로_되살린다()
    {
        var game = Broken();
        Assert.NotNull(game.Core.Shard);
        Assert.Equal(150.0, game.Construction.CostOf(game.Core.Heart, JobKind.Restore).Energy);
        game.Dungeon.Take(game.Core.Shard!);
        Assert.Equal(300.0, game.Construction.CostOf(game.Core.Heart, JobKind.Restore).Energy);
    }

    [Fact]
    public void 되살리면_시설이_다시_돌고_잔해는_사라진다()
    {
        var game = Broken();
        game.Put("tumbler", 26, 14);
        double before = game.Treasury.Available.Energy;
        Assert.Null(game.Do(new JobCommand(SiteId.Of(game.Core.Heart), JobKind.Restore, [])));
        Assert.True(game.RunUntil(() => game.Core.IsRestoring, 20.0));
        Assert.Null(game.Core.Shard);
        Assert.Equal(before - 150.0, game.Treasury.Stock.Energy, 6);
        Assert.Equal(0.5, game.Core.Heart.Health / game.Core.Heart.MaxHealth, 6);
        Assert.True(game.Core.IsVulnerable);
        Assert.False(game.Core.LetsFacilitiesRun);
        Assert.True(game.RunUntil(() => game.Core.State == CoreState.Active, 40.0));
        Assert.True(game.Core.LetsFacilitiesRun);
    }

    [Fact]
    public void 되살리던_중에_다시_부서지면_들인_자원을_잃고_잔해는_또_나오지_않는다()
    {
        var game = Broken();
        game.Put("tumbler", 26, 14);
        game.Do(new JobCommand(SiteId.Of(game.Core.Heart), JobKind.Restore, []));
        Assert.True(game.RunUntil(() => game.Core.IsRestoring, 20.0));
        double after = game.Treasury.Available.Energy;
        game.Core.Break();
        Assert.Equal(after, game.Treasury.Available.Energy);
        Assert.Null(game.Core.Shard);
        Assert.Equal(300.0, game.Construction.CostOf(game.Core.Heart, JobKind.Restore).Energy);
    }

    [Fact]
    public void 코어방에_적이_있으면_되살릴_수_없다()
    {
        var game = Broken();
        game.Send(MissionKind.Explore, hasLeader: false, ("squire", 18, 22))[0].Freeze();
        Assert.Equal(Refusal.EnemiesNear, game.Do(new JobCommand(SiteId.Of(game.Core.Heart), JobKind.Restore, [])));
    }

    [Fact]
    public void 코어가_부서지면_문과_배치와_생산은_막히지만_짓는_일은_할_수_있다()
    {
        var game = Broken();
        var unit = game.Put("tumbler", 12, 43);
        var door = game.Dungeon.Doors.First(d => !d.IsPassage);
        Assert.Equal(Refusal.CoreBroken, game.Do(new DoorCommand(door.Id, true)));
        Assert.Equal(Refusal.CoreBroken, game.Do(new SetPostCommand(unit.Id, new Cell(12, 44), Facing.South)));
        Assert.Null(game.Do(new PlanCommand("block_wall", new Cell(13, 44), Facing.South, [])));
        Assert.True(game.RunUntil(() => game.Dungeon.StructureAt(new Cell(13, 44)) is { IsBuilt: true }, 20.0));
    }

    [Fact]
    public void 장치를_다_결합하면_던전을_빼앗긴다()
    {
        var game = Broken();
        var bearer = game.Send(MissionKind.Occupy, ("squire", 26, 14), ("escort", 25, 14))[0].Freeze();
        game.Core.Attach(bearer, game.Tuning.Core.AttachSeconds * 0.5);
        Assert.Equal(0.5, game.Core.Attached, 6);
        Assert.Null(game.Defeat);
        game.Core.Attach(bearer, game.Tuning.Core.AttachSeconds);
        Assert.Equal(Outcome.Captured, game.Defeat);
        Assert.Equal(Refusal.NotAvailable, game.Do(new StopCommand([1])));
    }

    [Fact]
    public void 유닛도_없고_만들_길도_없으면_진다()
    {
        var game = Stage.Empty();
        var unit = game.Put("tumbler", 12, 43);
        // 아직 만들 자원이 있으면 끝나지 않는다.
        game.Fighting.HurtBy(unit, 1e9);
        game.Run(0.1);
        Assert.Null(game.Defeat);

        game.Treasury.Hold(game.Treasury.Available);
        game.Fighting.HurtBy(game.Put("tumbler", 12, 44), 1e9);
        game.Run(0.1);
        Assert.Equal(Outcome.Annihilated, game.Defeat);
    }

    private static Game Broken()
    {
        var game = Stage.Empty().Rich();
        game.Do(new ActivateCoreCommand());
        game.Core.Break();
        game.TakeEvents();
        return game;
    }
}
