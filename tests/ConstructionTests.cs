using Grim.Core;
using Grim.Core.Commands;
using Grim.Core.Data;
using Grim.Core.Economy;
using Grim.Core.Geometry;
using Grim.Core.Units;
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
    public void 지을_자리를_지키던_유닛은_비켜선_곳을_새로_지킨다()
    {
        var game = Ready();
        var guard = game.Put("tumbler", 13, 44);
        var worker = game.Put("tumbler", 10, 42);
        Assert.Null(game.Do(new PlanCommand("clock_tower", new Cell(13, 44), Facing.South, [worker.Id])));
        var tower = game.Dungeon.StructureAt(guard.At)!;
        Assert.True(game.RunUntil(() => tower.IsBuilt, 60.0), $"{guard.At}");
        Assert.False(tower.Area.Contains(guard.At));
        Assert.Equal(guard.At, guard.Home!.Value.Cell);
    }

    [Fact]
    public void 지을_자리에서_비켜설_때는_다_지은_뒤에도_나갈_수_있는_쪽에_선다()
    {
        var (game, corner) = DeadEnd();
        var guard = game.Put("tumbler", corner.X, corner.Y);
        var worker = game.Put("tumbler", 10, 42);
        BuildWall(game, corner, worker);
        AssertFree(game, guard, worker);
    }

    [Fact]
    public void 지을_자리에_서_있던_유닛이_스스로_지어도_벽_안쪽에_갇히지_않는다()
    {
        var (game, corner) = DeadEnd();
        var worker = game.Put("tumbler", corner.X, corner.Y);
        BuildWall(game, corner, worker);
        AssertFree(game, worker);
    }

    [Fact]
    public void 짓기_전에_안쪽으로_들어간_유닛은_나온_뒤에_짓는다()
    {
        var (game, corner) = DeadEnd();
        var unit = game.Put("tumbler", 13, 45);
        var worker = game.Put("tumbler", 9, 41);
        BuildWall(game, corner, worker, () => Assert.Null(game.Do(new MoveCommand([unit.Id], new Cell(14, 44)))));
        AssertFree(game, unit, worker);
    }

    [Fact]
    public void 한_칸짜리_몸은_지나도_두_칸짜리_몸이_갇힐_벽은_세울_수_없다()
    {
        var game = Ready();
        // 아래 두 줄만 남긴 방이다. (10, 44)를 막으면 남는 길은 한 줄뿐이라 세로로 두 칸인 구급차가 지나지 못한다.
        game.Wall((10, 43), (11, 43), (12, 43), (13, 43), (14, 43));
        var wall = game.Data.Structure("block_wall");
        var spot = new Cell(10, 44);
        var small = game.Put("tumbler", 12, 44);
        Assert.Null(game.Construction.Check(wall, spot, Facing.South));
        game.Units.Vanish(small);
        game.Put("ambulance", 12, 44);
        Assert.Equal(Refusal.BlocksWay, game.Construction.Check(wall, spot, Facing.South));
    }

    [Fact]
    public void 곧_시설이_들어설_자리는_지나가기만_하고_멈춰_서지_않는다()
    {
        var game = Ready();
        var wall = Plan(game, "block_wall", 12, 43);
        // 오른쪽 끝의 칸 곁까지 가려면 계획 자리에 서는 것이 가장 가깝다.
        var goal = PathGoal.Within(Stage.At(13, 43), 1);
        var way = game.Routes.Plan(game.Put("tumbler", 9, 43), goal, default)!;
        Assert.NotEqual(wall.Area.Corner, way[^1]);
        var beyond = game.Routes.Plan(game.Put("tumbler", 11, 43), PathGoal.Exactly(new Cell(14, 43)), default)!;
        Assert.Contains(wall.Area.Corner, beyond);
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
    [InlineData(9, 43, Refusal.BlocksDoor)]
    [InlineData(20, 80, Refusal.NotOurRoom)]
    public void 문과_계단_앞이나_다른_시설_위나_던전_입구에는_지을_수_없다(int x, int y, Refusal expected)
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
    public void 벽을_부수던_적도_벽을_세우기로만_한_자리는_두드리지_않는다()
    {
        var game = Stage.Empty().Rich();
        var at = new Cell(12, 43);
        var foe = game.Send(MissionKind.Hide, hasLeader: false, ("fugitive", 11, 43))[0];
        game.Wall((12, 43));
        Assert.True(game.Demolition.CanClear(foe, at));
        game.Dungeon.Remove(game.Dungeon.StructureAt(at)!);
        Assert.Null(game.Do(new PlanCommand("block_wall", at, Facing.South, [])));
        Assert.False(game.Demolition.CanClear(foe, at));
    }

    [Fact]
    public void 고치는_동안에는_방어_건물의_남은_쿨타임이_줄지_않는다()
    {
        var game = Ready();
        var cannon = game.Dungeon.Structures.First(s => s.Definition.Id == "marble_cannon");
        var body = cannon.Turret!;
        body.Health = body.Base.MaxHealth * 0.2;
        body.Cooldowns[0] = 30.0;
        game.Run(1.0);
        Assert.Equal(29.0, body.Cooldowns[0], 6);
        game.Put("tumbler", 29, 27);
        Assert.Null(game.Do(new JobCommand(SiteId.Of(cannon), JobKind.Repair, [])));
        Assert.True(game.RunUntil(() => cannon.IsHalted, 10.0));
        double left = body.Cooldowns[0];
        game.Run(1.0);
        Assert.True(cannon.IsHalted);
        Assert.Equal(left, body.Cooldowns[0]);
    }

    [Fact]
    public void 작업자를_부를_때마다_쉬던_유닛이_하나씩_더_와서_넷까지_붙는다()
    {
        var game = Ready();
        for (int x = 10; x < 15; x++)
            game.Put("tumbler", x, 41);
        var site = Plan(game, "clock_tower", 12, 43);
        // 짓기로 하면 한 명이 저절로 간다.
        for (int hands = 1; hands < Construction.MostHands; hands++)
        {
            Assert.Equal(hands, game.Units.BuildersOf(site).Count());
            Assert.Null(game.Do(new AssistCommand([], SiteId.Of(site))));
        }
        Assert.Equal(Construction.MostHands, game.Units.BuildersOf(site).Count());
        Assert.Equal(Refusal.FacilityFull, game.Do(new AssistCommand([], SiteId.Of(site))));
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
        var door = game.Dungeon.Doors[0];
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
        var door = game.Dungeon.Doors[0];
        Assert.Null(game.Do(new DoorCommand(door.Id, true)));
        var unit = game.Put("tumbler", 12, 37);
        Assert.Equal(Refusal.UnitsNearDoor, game.Do(new DoorCommand(door.Id, false)));
        game.Movement.Shift(unit, new Cell(12, 36), 0.01);
        Assert.Null(game.Do(new DoorCommand(door.Id, false)));
        Assert.True(door.IsShut);
    }

    [Fact]
    public void 처음부터_있던_문은_모두_야생의_것이라_확보한_방에_붙어_있어도_여닫지_못한다()
    {
        var game = new Game(Stage.Data, 1);
        Assert.All(game.Dungeon.Doors, d => Assert.Equal(Side.Wild, d.Owner));
        var near = game.Dungeon.Doors.First(d => d.A.IsCleared || d.B.IsCleared);
        Assert.Equal(Refusal.NotOurDoor, game.Do(new DoorCommand(near.Id, true)));
        Assert.True(near.IsShut);
        // 두 방을 모두 확보해도 문의 주인은 그대로다.
        game.Territory.Clear(near.A);
        game.Territory.Clear(near.B);
        Assert.Equal(Side.Wild, near.Owner);
        Assert.Equal(Refusal.NotOurDoor, game.Do(new DoorCommand(near.Id, true)));
        Assert.Equal(Refusal.NotAvailable, game.Construction.Check(near, JobKind.WidenDoor));
    }

    [Fact]
    public void 남의_문은_유닛에게_시켜_부수고_그_자리에_다시_세우면_우리_문이_된다()
    {
        var game = Ready();
        var door = WildDoor(game);
        var unit = game.Put("tumbler", 12, 43);
        Assert.Equal(Refusal.NotAvailable, game.Construction.Check(door, JobKind.RebuildDoor));
        Assert.Null(game.Do(new BreakCommand([unit.Id], door.Id)));
        // 혼자서는 체력 300을 초당 20으로 깎는다.
        game.Run(10.0);
        Assert.True(door.IsShut);
        Assert.Equal(Intent.Breach, unit.Intent);
        Assert.True(game.RunUntil(() => !door.IsStanding, 10.0));
        Assert.Equal(Side.Wild, door.Owner);
        game.Run(0.5);
        Assert.Null(unit.Order);
        Assert.True(unit.Body.GapTo(door.Area) == 1);

        Assert.Null(game.Do(new JobCommand(SiteId.Of(door), JobKind.RebuildDoor, [])));
        Assert.True(game.RunUntil(() => door.IsStanding, 20.0));
        Assert.Equal(Side.Dungeon, door.Owner);
        Assert.Equal(door.MaxHealth, door.Health);
        // 새 문은 열린 채로 선다. 세운 유닛이 비켜서면 닫을 수 있다.
        Assert.True(door.IsOpen);
        Assert.Equal(Refusal.UnitsNearDoor, game.Do(new DoorCommand(door.Id, false)));
        Assert.Null(game.Do(new MoveCommand([unit.Id], new Cell(10, 45))));
        Assert.True(game.RunUntil(() => game.Do(new DoorCommand(door.Id, false)) is null, 10.0));
        Assert.True(door.IsShut);
    }

    [Fact]
    public void 여럿이_두드리면_붙은_수만큼_빨리_부서지고_우리_문은_두드리지_않는다()
    {
        var game = Ready();
        var door = WildDoor(game);
        int[] units = [.. Enumerable.Range(11, 4).Select(x => game.Put("tumbler", x, 40).Id)];
        Assert.Null(game.Do(new BreakCommand(units, door.Id)));
        Assert.True(game.RunUntil(() => !door.IsStanding, 5.0));
        Assert.Equal(Refusal.NotAvailable, game.Do(new BreakCommand(units, door.Id)));
        Assert.Equal(Refusal.NotAvailable, game.Do(new BreakCommand(units, game.Dungeon.Doors[1].Id)));
    }

    [Fact]
    public void 문을_부수다가도_방에_적이_들어오면_싸우고_마저_부순다()
    {
        var game = Ready();
        var door = WildDoor(game);
        var unit = game.Put("tumbler", 12, 41);
        Assert.Null(game.Do(new BreakCommand([unit.Id], door.Id)));
        game.Run(3.0);
        var foe = game.Send(MissionKind.Explore, hasLeader: false, ("squire", 13, 43))[0];
        Assert.True(game.RunUntil(() => unit.Target == foe, 5.0));
        Assert.True(door.IsShut);
        game.Units.Vanish(foe);
        Assert.True(game.RunUntil(() => !door.IsStanding, 40.0));
    }

    [Fact]
    public void 뚫린_문턱을_누르면_그_너머_방으로_간다()
    {
        var game = Ready();
        var door = WildDoor(game);
        door.Health = 0.0;
        game.Dungeon.NoteChange();
        var unit = game.Put("tumbler", 12, 43);
        Assert.Null(game.Do(new MoveCommand([unit.Id], door.Area.Corner)));
        Assert.True(game.RunUntil(() => unit.Order is null, 10.0));
        Assert.Equal("workyard", unit.Room.Definition.Id);
        Assert.Null(game.Do(new MoveCommand([unit.Id], door.Area.Corner)));
        Assert.True(game.RunUntil(() => unit.Order is null, 10.0));
        Assert.Equal("start", unit.Room.Definition.Id);
    }

    /// <summary>첫 문을 처음처럼 야생의 것으로 되돌린다.</summary>
    private static Door WildDoor(Game game)
    {
        var door = game.Dungeon.Doors[0];
        door.Owner = Side.Wild;
        return door;
    }

    private static Game Ready() => Stage.Empty().Rich();

    /// <summary>막으면 그 위의 (14, 44)를 드나들 수 없게 되는 칸이 있는 던전.</summary>
    private static (Game Game, Cell Corner) DeadEnd()
    {
        var game = Ready();
        game.Wall((14, 43), (13, 44));
        return (game, new Cell(14, 45));
    }

    /// <summary>그 칸에 성벽을 다 세울 때까지 기다린다.</summary>
    /// <param name="meanwhile">짓기로 한 뒤, 작업자가 닿기 전에 할 일</param>
    private static void BuildWall(Game game, Cell cell, Unit worker, Action? meanwhile = null)
    {
        Assert.Null(game.Do(new PlanCommand("block_wall", cell, Facing.South, [worker.Id])));
        meanwhile?.Invoke();
        var wall = game.Dungeon.StructureAt(cell)!;
        Assert.True(game.RunUntil(() => wall.IsBuilt, 60.0), string.Join(", ", game.Units.Where(u => !u.Definition.Structure).Select(u => $"{u.Name} {u.At}")));
    }

    /// <summary>모두 시작의 방 한쪽 끝까지 걸어갈 수 있는지 본다.</summary>
    private static void AssertFree(Game game, params Unit[] units) =>
        Assert.All(units, u => Assert.Null(game.Do(new MoveCommand([u.Id], new Cell(10, 44)))));

    private static Structure Plan(Game game, string id, int x, int y)
    {
        Assert.Null(game.Do(new PlanCommand(id, new Cell(x, y), Facing.South, [])));
        return game.Dungeon.StructureAt(new Cell(x, y))!;
    }
}
