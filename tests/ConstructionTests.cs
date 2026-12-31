using Grim.Core;
using Grim.Core.Commands;
using Grim.Core.Data;
using Grim.Core.Economy;
using Grim.Core.Geometry;
using Grim.Core.World;

namespace Grim.Tests;

/// <summary>짓고 고치고 허무는 일. 기획 문서 '건설'을 따른다.</summary>
public class ConstructionTests
{
    [Fact]
    public void 계획하면_자원을_잡아_두고_일꾼이_도착해야_시작한다()
    {
        var game = Ready();
        var worker = game.Put("tumbler", 10, 42);
        double before = game.Treasury.Stock.Energy;
        var tower = Plan(game, "clock_tower", 13, 44);
        Assert.True(tower.IsPlan);
        Assert.Equal(before, game.Treasury.Stock.Energy);
        Assert.Equal(before - tower.Definition.Cost, game.Treasury.Available.Energy);

        // 가까운 쉬는 유닛이 알아서 맡는다.
        Assert.True(game.RunUntil(() => Construction.IsWorkingAt(worker, tower), 10.0));
        game.Step();
        Assert.Equal(before - tower.Definition.Cost, game.Treasury.Stock.Energy);
        Assert.True(game.RunUntil(() => tower.IsBuilt, 60.0));
        Assert.Equal(tower.MaxHealth, tower.Health);
        Assert.Null(worker.Order);
    }

    [Fact]
    public void 시작하기_전에_그만두면_자원이_풀리고_시작한_뒤에는_돌려받는다()
    {
        var game = Ready();
        double before = game.Treasury.Available.Energy;
        var plan = Plan(game, "clock_tower", 13, 44);
        Assert.Null(game.Do(new CancelJobCommand(SiteId.Of(plan))));
        Assert.Equal(before, game.Treasury.Available.Energy);
        Assert.DoesNotContain(plan, game.Dungeon.Structures);

        game.Put("tumbler", 10, 42);
        plan = Plan(game, "clock_tower", 13, 44);
        Assert.True(game.RunUntil(() => plan.Job!.Started, 10.0));
        Assert.Null(game.Do(new CancelJobCommand(SiteId.Of(plan))));
        Assert.Equal(before, game.Treasury.Available.Energy);
    }

    [Theory]
    [InlineData(12, 40, Refusal.BlocksDoor)]
    [InlineData(13, 33, Refusal.NoSpace)]
    [InlineData(3, 41, Refusal.NotOurRoom)]
    public void 문_앞이나_다른_시설_위나_입구에는_지을_수_없다(int x, int y, Refusal expected)
    {
        var game = Ready();
        Assert.Equal(expected, game.Construction.Check(game.Data.Structure("clock_tower"), new Cell(x, y), Facing.South));
    }

    [Fact]
    public void 방을_가로막는_벽은_세울_수_없다()
    {
        var game = Ready();
        var wall = game.Data.Structure("block_wall");
        // 시작의 방을 입구와 문 사이에서 가로지른다. 마지막 한 칸을 막으려 할 때 거절한다.
        for (int y = 40; y < 45; y++)
        {
            Assert.Null(game.Construction.Check(wall, new Cell(11, y), Facing.South));
            game.Construction.Plan(wall, new Cell(11, y), Facing.South);
        }
        Assert.Equal(Refusal.BlocksWay, game.Construction.Check(wall, new Cell(11, 45), Facing.South));
    }

    [Fact]
    public void 코어를_깨우기_전에는_팝업_설계실을_지을_수_없고_깨운_뒤에도_왕궁에만_짓는다()
    {
        var game = Stage.Empty().Rich();
        var studio = game.Data.Structure("popup_studio");
        Assert.NotNull(game.Construction.Check(studio, new Cell(18, 11), Facing.South));
        Assert.Null(game.Do(new ActivateCoreCommand()));
        Assert.Null(game.Construction.Check(studio, new Cell(18, 11), Facing.South));
        Assert.Equal(Refusal.CoreRoomOnly, game.Construction.Check(studio, new Cell(13, 44), Facing.South));
    }

    [Fact]
    public void 한도를_넘겨_짓지_못한다()
    {
        var game = Stage.Empty().Rich();
        game.Do(new ActivateCoreCommand());
        var studio = game.Data.Structure("popup_studio");
        Assert.Null(game.Do(new PlanCommand("popup_studio", new Cell(18, 11), Facing.South, [])));
        Assert.Null(game.Do(new PlanCommand("popup_studio", new Cell(18, 18), Facing.South, [])));
        Assert.Equal(Refusal.LimitReached, game.Construction.Check(studio, new Cell(26, 19), Facing.South));
    }

    [Fact]
    public void 수리비는_다친_만큼만_든다()
    {
        var game = Ready();
        var tower = game.Dungeon.Structures.First(s => s.Definition.Id == "clock_tower");
        Assert.Equal(Refusal.NotDamaged, game.Construction.Check(tower, JobKind.Repair));
        tower.Health = tower.MaxHealth * 0.25;
        Assert.Equal(Math.Ceiling(game.Tuning.Building.RepairCost * 0.75), game.Construction.CostOf(tower, JobKind.Repair).Energy);
        game.Put("tumbler", 12, 35);
        Assert.Null(game.Do(new JobCommand(SiteId.Of(tower), JobKind.Repair, [])));
        Assert.True(game.RunUntil(() => tower.Health >= tower.MaxHealth, 30.0));
    }

    [Fact]
    public void 허물면_절반을_돌려받고_부서지면_아무것도_받지_못한다()
    {
        var game = Ready();
        game.Put("tumbler", 12, 34);
        var carousel = game.Dungeon.Structures.First(s => s.Definition.Id == "carousel");
        double before = game.Treasury.Available.Energy;
        Assert.Null(game.Do(new JobCommand(SiteId.Of(carousel), JobKind.Dismantle, [])));
        Assert.True(game.RunUntil(() => !game.Dungeon.Structures.Contains(carousel), 30.0));
        Assert.Equal(before + Math.Floor(carousel.Definition.Cost * 0.5), game.Treasury.Available.Energy);
    }

    [Fact]
    public void 두_칸짜리_문은_양쪽으로_넓혀_네_칸이_되고_체력도_는다()
    {
        var game = Ready();
        var door = game.Dungeon.Doors.First(d => !d.IsPassage);
        double health = door.MaxHealth;
        game.Put("tumbler", 11, 37);
        Assert.Null(game.Do(new JobCommand(SiteId.Of(door), JobKind.WidenDoor, [])));
        Assert.True(game.RunUntil(() => door.IsWidened, 40.0));
        Assert.Equal(4, door.Area.Size.Area);
        Assert.Equal(health * 1.5, door.MaxHealth, 6);
        // 작업을 시작하면서 열린 문은 열린 채 남는다.
        Assert.True(door.IsOpen);
        Assert.Equal(Refusal.NotAvailable, game.Construction.Check(door, JobKind.WidenDoor));
    }

    [Fact]
    public void 문_앞뒤로_두_줄_안에_누가_있으면_닫지_못한다()
    {
        var game = Ready();
        var door = game.Dungeon.Doors.First(d => !d.IsPassage);
        Assert.Null(game.Do(new DoorCommand(door.Id, true)));
        var unit = game.Put("tumbler", 12, 37);
        Assert.Equal(Refusal.UnitsNearDoor, game.Do(new DoorCommand(door.Id, false)));
        game.Movement.Shift(unit, new Cell(12, 36), 0.01);
        Assert.Null(game.Do(new DoorCommand(door.Id, false)));
        Assert.True(door.IsShut);
    }

    [Fact]
    public void 확보하지_않은_방의_문은_까닭을_알리고_여닫지_않는다()
    {
        var game = new Game(Stage.Data, 1);
        var far = game.Dungeon.Doors.First(d => !d.IsPassage && !game.Territory.Owns(d));
        Assert.Equal(Refusal.NotOurDoor, game.Do(new DoorCommand(far.Id, true)));
        Assert.True(far.IsShut);
        // 확보한 방에 붙은 문이면 건너편이 남의 방이어도 연다.
        var near = game.Dungeon.Doors.First(d => !d.IsPassage && game.Territory.Owns(d));
        Assert.Null(game.Do(new DoorCommand(near.Id, true)));
    }

    private static Game Ready() => Stage.Empty().Rich();

    private static Structure Plan(Game game, string id, int x, int y)
    {
        Assert.Null(game.Do(new PlanCommand(id, new Cell(x, y), Facing.South, [])));
        return game.Dungeon.StructureAt(new Cell(x, y))!;
    }
}
