using Grim.Core;
using Grim.Core.Commands;
using Grim.Core.Data;
using Grim.Core.Dev;
using Grim.Core.Economy;
using Grim.Core.Geometry;
using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Tests;

/// <summary>시설을 분해해 옮기는 일. 기획 문서 '건설' 2-6과 2-7, 4장의 검증 사례를 따른다.</summary>
public class HaulingTests
{
    /// <summary>시작의 방에서 시설을 옮겨 놓아 볼 자리.</summary>
    private static readonly Cell There = new(11, 43);

    [Fact]
    public void 시설을_옮기면_분해하고_날라서_다시_세우며_값이_들지_않고_내내_한_채로_센다()
    {
        var (game, tower) = Ready("clock_tower");
        var worker = game.Put("tumbler", 12, 34);
        double energy = game.Treasury.Available.Energy;
        int count = game.Construction.CountOf(tower.Definition);
        var old = tower.Area;
        Move(game, tower, There, worker);

        // 혼자서 분해에 5초, 다시 세우는 데 5초가 든다.
        Assert.True(game.RunUntil(() => tower.IsBeingMoved, 5.0));
        game.Run(4.8);
        Assert.Equal(MoveStage.TakingApart, tower.Move!.Stage);
        Assert.Same(tower, game.Dungeon.StructureAt(old.Corner));
        game.Run(0.4);
        Assert.Equal(MoveStage.Packed, tower.Move!.Stage);
        Assert.Contains(tower.Move.Pack!, worker.Load);
        Assert.Null(game.Dungeon.StructureAt(old.Corner));
        Assert.Equal(count, game.Construction.CountOf(tower.Definition));

        Assert.True(game.RunUntil(() => tower.Move!.Stage == MoveStage.Raising, 20.0));
        Assert.Empty(worker.Load);
        Assert.True(game.Dungeon.IsSolid(There));
        Assert.Equal(count, game.Construction.CountOf(tower.Definition));
        game.Run(4.8);
        Assert.NotNull(tower.Move);
        game.Run(0.4);
        Assert.Null(tower.Move);
        Assert.Equal(Construction.AreaOf(tower.Definition, There, Facing.South), tower.Area);
        Assert.Equal("start", tower.Room.Definition.Id);
        Assert.Equal(tower.MaxHealth, tower.Health, 6);
        Assert.Equal(energy, game.Treasury.Available.Energy);
        Assert.Null(worker.Order);
    }

    [Fact]
    public void 분해를_시작하기_전에는_계속_돌고_시작하면_예약과_진행이_그대로_멈춘다()
    {
        var (game, tower) = Ready("clock_tower");
        Assert.Null(game.Do(new QueueUnitCommand(tower.Id, "tumbler", 2)));
        game.Run(1.0);
        var line = tower.Line!;
        Move(game, tower, There);
        // 아직 아무도 오지 않았다.
        double before = line.Progress;
        game.Run(0.5);
        Assert.True(line.Progress > before);
        Assert.Null(game.Do(new QueueUnitCommand(tower.Id, "tumbler", 1)));

        Assist(game, tower, game.Put("tumbler", 12, 34));
        Assert.True(game.RunUntil(() => tower.IsBeingMoved, 5.0));
        var (stock, held, progress) = (game.Treasury.Stock, game.Treasury.Held, line.Progress);
        while (tower.Move is not null)
        {
            Assert.Equal(Refusal.BeingMoved, game.Do(new QueueUnitCommand(tower.Id, "tumbler", 1)));
            Assert.Equal(Refusal.BeingMoved, game.Do(new DequeueUnitCommand(tower.Id, -1)));
            Assert.Equal(progress, line.Progress);
            game.Run(1.0);
        }
        Assert.Equal(stock, game.Treasury.Stock);
        Assert.Equal(held, game.Treasury.Held);
        // 이미 낸 생산비를 다시 내지 않고, 남은 만큼만 더 만든다.
        Assert.Contains(game.Run(line.Seconds * (1.0 - progress) + 0.5), e => e is UnitProduced);
    }

    [Fact]
    public void 다시_세우는_동안의_피해까지_더해_체력의_비율이_남는다()
    {
        var (game, tower) = Ready("clock_tower");
        var worker = game.Put("tumbler", 12, 34);
        tower.Health = tower.MaxHealth * 0.6;
        Move(game, tower, There, worker);
        Assert.True(game.RunUntil(() => tower.Move!.Stage == MoveStage.Raising, 30.0));
        double most = tower.MaxHealth * game.Tuning.Building.UnfinishedHealth;
        Assert.Equal(most * 0.6, tower.Health, 6);
        tower.Health -= most * 0.2;
        // 작업자가 떠나도 현장은 남고, 작업자가 다친 것은 시설과 상관없다.
        game.Wounds.HurtBy(worker, 1.0);
        Assert.True(game.RunUntil(() => tower.Move is null, 20.0));
        Assert.Equal(tower.MaxHealth * 0.4, tower.Health, 6);
    }

    [Fact]
    public void 다시_세우다_부서지면_분해물을_남기지_않는다()
    {
        var (game, tower) = Ready("clock_tower");
        Move(game, tower, There, game.Put("tumbler", 12, 34));
        Assert.True(game.RunUntil(() => tower.Move!.Stage == MoveStage.Raising, 30.0));
        game.Facilities.Collapse(tower);
        Assert.DoesNotContain(tower, game.Dungeon.Structures);
        Assert.DoesNotContain(game.Dungeon.Items, i => i.Kind == ItemKind.Pack);
    }

    [Fact]
    public void 나르다_바로_맞으면_떨어뜨리고_싸운_뒤에_다시_주워_나른다()
    {
        var (game, tower) = Ready("clock_tower");
        var worker = game.Put("tumbler", 12, 34);
        Move(game, tower, There, worker);
        Carry(game, tower, worker);
        // 독이 갉아먹는 피해로는 놓치지 않는다.
        game.Wounds.HurtBy(worker, 1.0, StatusKind.Poison);
        Assert.Contains(tower.Move!.Pack!, worker.Load);

        var foe = game.Send(MissionKind.Hide, hasLeader: false, ("fugitive", 11, 37))[0].Freeze();
        game.Wounds.Hurt(worker, 1.0, foe);
        Assert.Empty(worker.Load);
        Assert.NotNull(tower.Move.Pack!.At);
        Assert.True(game.RunUntil(() => !foe.IsAlive, 30.0));
        double over = game.Time;
        Assert.True(game.RunUntil(() => worker.Load.Count > 0, 30.0));
        Assert.True(game.Time - over >= game.Tuning.Monsters.AlertSeconds, $"{game.Time - over}");
        Assert.True(game.RunUntil(() => tower.Move is null, 30.0));
    }

    [Fact]
    public void 나르던_유닛에게_다른_곳으로_가라고_하면_내려놓고_간다()
    {
        var (game, tower) = Ready("clock_tower");
        var worker = game.Put("tumbler", 12, 34);
        Move(game, tower, There, worker);
        Carry(game, tower, worker);
        // 갈 수 없는 곳이면 명령이 먹히지 않고, 나르던 것도 그대로다.
        Assert.NotNull(game.Do(new MoveCommand([worker.Id], new Cell(10, 80))));
        Assert.Single(worker.Load);
        Assert.Null(game.Do(new MoveCommand([worker.Id], new Cell(18, 36))));
        Assert.Empty(worker.Load);
        var pack = tower.Move!.Pack!;
        Assert.NotNull(pack.At);
        game.Put("tumbler", 14, 45);
        game.Run(15.0);
        // 맡지 않은 유닛이 저절로 나서지는 않는다.
        Assert.NotNull(pack.At);
        Assert.Equal("mending", worker.Room.Definition.Id);

        var other = game.Put("tumbler", 10, 41);
        Assist(game, tower, other);
        Assert.True(game.RunUntil(() => tower.Move is null, 40.0));
    }

    [Fact]
    public void 다시_세우던_유닛이_떠나도_현장이_남아_다른_유닛이_이어서_세운다()
    {
        var (game, tower) = Ready("clock_tower");
        var worker = game.Put("tumbler", 12, 34);
        double energy = game.Treasury.Available.Energy;
        Move(game, tower, There, worker);
        Assert.True(game.RunUntil(() => tower.Move!.Stage == MoveStage.Raising, 30.0));
        game.Run(2.0);
        Assert.Null(game.Do(new MoveCommand([worker.Id], new Cell(18, 36))));
        double done = tower.Job!.Done;
        Assert.True(done > 1.5);
        game.Run(5.0);
        Assert.Equal(done, tower.Job.Done);
        Assert.Equal(MoveStage.Raising, tower.Move!.Stage);

        Assist(game, tower, game.Put("tumbler", 14, 42));
        Assert.True(game.RunUntil(() => tower.Move is null, 6.0));
        Assert.Equal(energy, game.Treasury.Available.Energy);
    }

    [Fact]
    public void 정제_시설은_보관하던_시체와_진행을_지닌_채_옮기고_그동안_시체를_받지_않는다()
    {
        var (game, workshop) = Ready("workshop");
        workshop.Refinery!.Bodies.Add(game.Corpse());
        workshop.Refinery.Bodies.Add(game.Corpse());
        game.Run(1.0);
        var worker = game.Put("tumbler", 19, 34);
        var porter = game.Put("tumbler", 24, 35);
        game.Dungeon.Put(game.Corpse(), new Cell(25, 36));
        Assert.Null(game.Do(new CollectCommand([porter.Id], game.Dungeon.Items[0].Id)));
        Move(game, workshop, new Cell(21, 33), worker);
        Assert.True(game.RunUntil(() => workshop.IsBeingMoved, 10.0));
        double progress = workshop.Refinery.Progress;
        int stored = workshop.Refinery.Stored.Count;
        Assert.True(progress > 0.0);

        // 들고 오던 시체는 넣을 곳이 없으면 내려놓는다.
        Assert.True(game.RunUntil(() => porter.Order is null, 5.0));
        Assert.Empty(porter.Load);
        Assert.Equal(Refusal.NoRefinery, game.Do(new CollectCommand([porter.Id], game.Dungeon.Items.First(i => i.Kind == ItemKind.Corpse).Id)));
        Assert.True(game.RunUntil(() => workshop.Job is { Progress: > 0.9, Kind: JobKind.Reinstall }, 40.0));
        Assert.Equal(progress, workshop.Refinery.Progress);
        Assert.Equal(stored, workshop.Refinery.Stored.Count);
        Assert.True(game.RunUntil(() => workshop.Refinery.Progress > progress, 5.0));
    }

    [Fact]
    public void 짓던_시설을_옮겨도_지은_만큼과_낸_값이_남고_다시_세운_뒤에_이어서_짓는다()
    {
        var (game, _) = Ready("clock_tower");
        var worker = game.Put("tumbler", 10, 41);
        Assert.Null(game.Do(new PlanCommand("clock_tower", There, Facing.South, [worker.Id])));
        var site = game.Dungeon.StructureAt(There)!;
        Assert.True(game.RunUntil(() => site.Job!.Progress >= 0.6, 30.0));
        var build = site.Job!;
        double energy = game.Treasury.Available.Energy;
        site.Health *= 0.5;
        double health = site.Health;
        Move(game, site, new Cell(13, 44));
        Assert.Same(build, site.Move!.Building);
        Assert.False(site.IsPlan);
        // 다시 세우다가 목적지를 바꾸면 다시 세우던 것만 처음부터 한다.
        Assert.True(game.RunUntil(() => site.Job is { Kind: JobKind.Reinstall, Progress: >= 0.5 }, 40.0));
        double done = build.Done;
        Move(game, site, new Cell(10, 44));
        Assert.Equal((MoveStage.Packed, 0.0), (site.Move!.Stage, site.Job!.Progress));
        Assert.Single(worker.Load);
        Assert.True(game.RunUntil(() => site.Move is null, 40.0));
        Assert.Same(build, site.Job);
        Assert.Equal(done, build.Done, 1);
        Assert.Equal(health, site.Health, 6);
        Assert.Equal(energy, game.Treasury.Available.Energy);
        Assert.True(game.RunUntil(() => site.IsBuilt, 20.0));
        Assert.Equal(new Cell(10, 44), site.Area.Corner);
    }

    [Fact]
    public void 옮기던_짓다_만_시설은_건설까지_그만두면_낸_값을_돌려받고_사라진다()
    {
        var (game, _) = Ready("clock_tower");
        var worker = game.Put("tumbler", 10, 41);
        double energy = game.Treasury.Available.Energy;
        Assert.Null(game.Do(new PlanCommand("clock_tower", There, Facing.South, [worker.Id])));
        var site = game.Dungeon.StructureAt(There)!;
        Assert.True(game.RunUntil(() => site.Job!.Started, 10.0));
        Move(game, site, new Cell(13, 44));
        Assert.True(game.RunUntil(() => worker.Load.Count > 0, 20.0));
        Assert.Null(game.Do(new CancelJobCommand(SiteId.Of(site), Scrap: true)));
        Assert.Equal(energy, game.Treasury.Available.Energy);
        Assert.Empty(worker.Load);
        Assert.Null(worker.Order);
        Assert.DoesNotContain(site, game.Dungeon.Structures);
        Assert.Null(game.Dungeon.StructureAt(new Cell(13, 44)));
    }

    [Fact]
    public void 여럿이_분해해도_한_명만_나르고_운반자가_쓰러지면_맡은_유닛_가운데_하나가_줍는다()
    {
        var (game, tower) = Ready("clock_tower");
        Unit[] crew = [game.Put("tumbler", 12, 33), game.Put("tumbler", 12, 34), game.Put("tumbler", 13, 35), game.Put("tumbler", 14, 35)];
        var idle = game.Put("tumbler", 14, 45);
        Move(game, tower, There, crew);
        Assert.True(game.RunUntil(() => tower.Move!.Stage == MoveStage.Packed, 5.0));
        var carrier = Assert.Single(crew, u => u.Load.Count > 0);
        game.Run(1.0);
        game.Wounds.HurtBy(carrier, 1e9);
        Assert.NotNull(tower.Move!.Pack!.At);
        Assert.True(game.RunUntil(() => crew.Any(u => u.IsAlive && u.Load.Count > 0), 20.0));
        Assert.Single(game.Units, u => u.Load.Count > 0);
        Assert.Null(idle.Order);
        Assert.True(game.RunUntil(() => tower.Move is null, 30.0));
    }

    [Fact]
    public void 제자리에서_돌리는_것도_작업자가_하고_다른_층으로는_옮길_수_없다()
    {
        var (game, workshop) = Ready("workshop");
        Assert.Equal(new CellSize(3, 2), workshop.Area.Size);
        Assert.Equal(Refusal.NotAvailable, game.Hauling.Check(workshop, workshop.Area.Corner, workshop.Facing));
        Assert.Equal(Refusal.NotOurRoom, game.Do(new MoveStructureCommand(workshop.Id, new Cell(20, 80), Facing.South, [])));
        Assert.Null(workshop.Move);
        var at = workshop.Area.Corner;
        Assert.Null(game.Do(new MoveStructureCommand(workshop.Id, at, Facing.East, [game.Put("tumbler", 19, 34).Id])));
        Assert.Equal(Facing.South, workshop.Facing);
        Assert.True(game.RunUntil(() => workshop.Move is null, 30.0));
        Assert.Equal((Facing.East, new CellRect(at, new CellSize(2, 3))), (workshop.Facing, workshop.Area));
        for (int x = 16; x < 19; x++)
        {
            for (int y = 32; y < 35; y++)
                Assert.Equal(x < 18 ? workshop : null, game.Dungeon.StructureAt(new Cell(x, y)));
        }
    }

    [Fact]
    public void 분해하기_전에_그만두면_제자리에서_그대로_돌고_분해한_뒤면_분해물이_남는다()
    {
        var (game, tower) = Ready("clock_tower");
        var worker = game.Put("tumbler", 12, 34);
        int count = game.Construction.CountOf(tower.Definition);
        var old = tower.Area;
        Move(game, tower, There, worker);
        Assert.True(game.RunUntil(() => tower.Job!.Progress > 0.5, 10.0));
        Assert.Null(game.Do(new CancelJobCommand(SiteId.Of(tower))));
        Assert.Null(tower.Job);
        Assert.Null(worker.Order);
        Assert.False(tower.IsHalted);
        Assert.Equal(old, tower.Area);
        Assert.False(game.Dungeon.IsReserved(There));

        // 분해하던 것은 사라져 처음부터 다시 한다.
        Move(game, tower, There, worker);
        Assert.Equal(0.0, tower.Job!.Progress);
        Carry(game, tower, worker);
        Assert.Null(game.Do(new CancelJobCommand(SiteId.Of(tower))));
        Assert.True(tower.IsAway);
        Assert.Empty(worker.Load);
        Assert.Null(game.Dungeon.StructureAt(There));
        Assert.Equal(count, game.Construction.CountOf(tower.Definition));
        Assert.Equal(Refusal.NotAvailable, game.Do(new CancelJobCommand(SiteId.Of(tower))));
        Assert.Equal(Refusal.NotAvailable, game.Do(new JobCommand(SiteId.Of(tower), JobKind.Dismantle, [])));
        game.Run(5.0);
        Assert.True(tower.IsAway);

        // 나중에 자리를 다시 정하면 주워서 세운다. 분해물이 놓인 바로 그 칸이어도 된다.
        var at = tower.Move!.Pack!.At!.Value;
        Move(game, tower, game.Hauling.Check(tower, at, Facing.South) is null ? at : There, worker);
        Assert.True(game.RunUntil(() => tower.Move is null, 40.0));
        Assert.Equal(count, game.Construction.CountOf(tower.Definition));
    }

    [Fact]
    public void 다시_세우던_중에_그만두면_작업자만_물러나고_현장은_남는다()
    {
        var (game, tower) = Ready("clock_tower");
        var worker = game.Put("tumbler", 12, 34);
        Move(game, tower, There, worker);
        Assert.True(game.RunUntil(() => tower.Job is { Kind: JobKind.Reinstall, Progress: > 0.5 }, 40.0));
        double done = tower.Job!.Done;
        Assert.Null(game.Do(new CancelJobCommand(SiteId.Of(tower))));
        game.Run(3.0);
        Assert.Null(worker.Order);
        Assert.Equal((MoveStage.Raising, done), (tower.Move!.Stage, tower.Job.Done));
    }

    [Fact]
    public void 방어_건물은_남은_체력과_쿨타임을_지닌_채_옮긴다()
    {
        var (game, cannon) = Ready("marble_cannon");
        var body = cannon.Turret!;
        body.Health = body.Base.MaxHealth * 0.5;
        body.Cooldowns[0] = 30.0;
        var worker = game.Put("tumbler", 29, 27);
        Move(game, cannon, new Cell(27, 26), worker);
        Assert.True(game.RunUntil(() => cannon.IsBeingMoved, 5.0));
        double cooldown = body.Cooldowns[0];
        Assert.True(game.RunUntil(() => cannon.Turret is null, 10.0));
        Assert.Null(game.Dungeon.UnitAt(new Cell(30, 25)));
        Assert.True(game.RunUntil(() => cannon.Move is null, 30.0));
        Assert.NotSame(body, cannon.Turret);
        Assert.Equal(cooldown, cannon.Turret!.Cooldowns[0], 1);
        Assert.Equal(0.5, cannon.Turret.HealthRatio, 6);
        Assert.Equal(new Cell(27, 26), cannon.Turret.At);
    }

    [Fact]
    public void 안에서_일하던_유닛은_밖에서_기다렸다가_새_자리로_걸어가_이어서_일한다()
    {
        var (game, carousel) = Ready("carousel");
        var miner = game.Put("tumbler", 12, 36);
        Assert.Null(game.Do(new WorkCommand([miner.Id], carousel.Id)));
        Assert.True(game.RunUntil(() => miner.Inside == carousel, 10.0));
        game.Run(1.0);
        Move(game, carousel, new Cell(12, 43), game.Put("tumbler", 12, 35));
        Assert.Same(carousel, miner.Inside);
        Assert.True(game.RunUntil(() => carousel.IsBeingMoved, 5.0));
        double progress = carousel.Workplace!.Progress;
        Assert.Null(miner.Inside);
        Assert.IsType<WorkOrder>(miner.Order);
        Assert.Equal(Refusal.BeingMoved, game.Do(new WorkCommand([game.Put("tumbler", 14, 36).Id], carousel.Id)));
        Assert.True(game.RunUntil(() => carousel.Move is null, 60.0));
        Assert.Equal(progress, carousel.Workplace.Progress);
        Assert.True(game.RunUntil(() => miner.Inside == carousel, 30.0));
        Assert.Equal("start", miner.Station.Definition.Id);
    }

    [Fact]
    public void 옮겨_갈_자리는_미리_잡아_두어_다른_시설도_지킬_자리도_시체도_놓이지_않는다()
    {
        var (game, tower) = Ready("clock_tower");
        Move(game, tower, There);
        Assert.Equal(Refusal.NoSpace, game.Construction.Check(game.Data.Structure("trap_box"), There, Facing.South));
        Assert.Equal(Refusal.NoSpace, game.Do(new SetPostCommand(game.Put("tumbler", 9, 41).Id, There, Facing.South)));
        game.Goods.Drop(game.Corpse(), There, game.Room("start"));
        Assert.Null(game.Dungeon.ItemAt(There));
        // 떠날 자리도 아직 비지 않았다.
        Assert.Equal(Refusal.NoSpace, game.Construction.Check(game.Data.Structure("trap_box"), tower.Area.Corner, Facing.South));
    }

    [Fact]
    public void 옮겨_간_뒤에_막힐_길은_미리_막을_수_없고_아직_떠나지_않은_자리는_길로_치지_않는다()
    {
        var game = Stage.Empty().Rich();
        // 정제의 방을 세로로 가르고 (20, 36)과 (20, 37)의 두 칸만 틔운다.
        game.Wall((20, 32), (20, 33), (25, 37));
        var wall = game.Data.Structure("block_wall");
        var spare = game.Dungeon.StructureAt(new Cell(25, 37))!;
        var gap = new Cell(20, 37);
        Assert.Null(game.Construction.Check(wall, gap, Facing.South));
        Move(game, spare, new Cell(20, 36));
        Assert.Equal(Refusal.BlocksWay, game.Construction.Check(wall, gap, Facing.South));
        game.Put("tumbler", 24, 36);
        Assist(game, spare, game.Units.Last());
        Assert.True(game.RunUntil(() => spare.Move is null, 30.0));
        Assert.Equal(Refusal.BlocksWay, game.Construction.Check(wall, gap, Facing.South));

        Move(game, spare, new Cell(25, 37));
        Assert.Equal(Refusal.BlocksWay, game.Construction.Check(wall, gap, Facing.South));
        Assert.True(game.RunUntil(() => spare.Move is null, 30.0));
        Assert.Null(game.Construction.Check(wall, gap, Facing.South));
    }

    [Fact]
    public void 나르는_길의_문이_닫히면_내려놓고_까닭을_알리며_그만둔다()
    {
        var (game, tower) = Ready("clock_tower");
        foreach (var gate in game.Dungeon.Doors)
            gate.IsOpen = true;
        game.Dungeon.NoteChange();
        var worker = game.Put("tumbler", 12, 34);
        Move(game, tower, There, worker);
        Carry(game, tower, worker);
        var door = game.Dungeon.Doors[0];
        door.IsOpen = false;
        game.Dungeon.NoteChange();
        var events = game.Run(1.0);
        var abandoned = Assert.Single(events.OfType<MoveAbandoned>());
        Assert.Equal((tower, Refusal.DoorShut), (abandoned.Structure, abandoned.Why));
        Assert.True(tower.IsAway);
        Assert.Null(worker.Order);
        Assert.Equal(Refusal.DoorShut, game.Do(new MoveStructureCommand(tower.Id, There, Facing.South, [])));
    }

    [Fact]
    public void 떨어뜨린_분해물까지_아무도_갈_수_없으면_기다리지_않고_그만둔다()
    {
        var (game, tower) = Ready("clock_tower");
        var worker = game.Put("tumbler", 12, 34);
        Move(game, tower, There, worker);
        Carry(game, tower, worker);
        game.Goods.PutDownLoad(worker);
        // 맡은 유닛은 정제의 방에 있고, 그 사이의 문은 닫혀 있다.
        game.Movement.Shift(worker, new Cell(24, 36), 0.01);
        game.Run(0.1);
        foreach (var door in game.Dungeon.Doors)
            door.IsOpen = false;
        game.Dungeon.NoteChange();
        Assert.Equal(Refusal.DoorShut, Assert.Single(game.Run(2.0).OfType<MoveAbandoned>()).Why);
        Assert.True(tower.IsAway);
        Assert.Null(worker.Order);
    }

    [Fact]
    public void 몸이_커서_길이_막힌_운반자는_내려놓고_지나갈_수_있는_동료가_이어서_나른다()
    {
        var (game, tower) = Ready("clock_tower");
        // 문까지 가는 길이 한 칸 너비로 꺾여, 세로로 두 칸인 몸은 지나지 못한다.
        game.Wall((9, 36), (10, 36), (11, 36), (12, 36), (13, 36), (11, 38), (13, 38), (14, 38));
        var large = game.Put("ambulance", 12, 33);
        var small = game.Put("tumbler", 10, 45);
        Assert.Equal(Refusal.NoWay, game.Do(new MoveStructureCommand(tower.Id, There, Facing.South, [large.Id])));
        Assert.Null(tower.Move);
        Move(game, tower, There, large, small);
        small.Freeze();
        Assert.True(game.RunUntil(() => tower.Move!.Stage == MoveStage.Packed, 15.0));
        Assert.Single(large.Load);
        small.Think = 0.0;
        Assert.Empty(game.Run(1.0).OfType<MoveAbandoned>());
        Assert.Empty(large.Load);
        Assert.True(game.RunUntil(() => small.Load.Contains(tower.Move!.Pack!), 15.0));
        Assert.True(game.RunUntil(() => tower.Move is null, 30.0));
    }

    [Fact]
    public void 아직_짓기_시작하지_않은_계획은_곧바로_자리를_바꾼다()
    {
        var (game, _) = Ready("clock_tower");
        double energy = game.Treasury.Available.Energy;
        Assert.Null(game.Do(new PlanCommand("clock_tower", There, Facing.South, [])));
        var plan = game.Dungeon.StructureAt(There)!;
        Move(game, plan, new Cell(13, 44));
        Assert.Null(plan.Move);
        Assert.Null(game.Dungeon.StructureAt(There));
        Assert.Same(plan, game.Dungeon.StructureAt(new Cell(13, 44)));
        Assert.Equal(energy - plan.Definition.Cost, game.Treasury.Available.Energy);
    }

    [Fact]
    public void 수리가_걸린_시설은_먼저_그만두어야_옮길_수_있고_코어와_유물은_옮길_수_없다()
    {
        var (game, tower) = Ready("clock_tower");
        tower.Health *= 0.5;
        Assert.Null(game.Do(new JobCommand(SiteId.Of(tower), JobKind.Repair, [])));
        Assert.Equal(Refusal.AlreadyWorking, game.Hauling.Check(tower, There, Facing.South));
        Assert.Equal(Refusal.NotAvailable, game.Hauling.Check(game.Core.Heart, new Cell(20, 13), Facing.South));
        Assert.Equal(Refusal.NotAvailable, game.Hauling.Check(game.Dungeon.Structures.First(s => s.Definition.Kind == StructureKind.Relic), There, Facing.South));
    }

    [Fact]
    public void 분해해_둔_생산_시설만_남기고_모두_쓰러지면_진다()
    {
        var (game, tower) = Ready("clock_tower");
        var worker = game.Put("tumbler", 12, 34);
        Move(game, tower, There, worker);
        Carry(game, tower, worker);
        game.Wounds.HurtBy(worker, 1e9);
        game.Run(0.1);
        Assert.Equal(Outcome.Annihilated, game.Defeat);
    }

    [Fact]
    public void 어느_단계에서_저장해도_이어서_하면_똑같이_옮긴다()
    {
        var session = new Session(Stage.Data, 3);
        var game = session.Game;
        Assert.Null(session.Do(new DebugCommand(DebugAction.SecureFloor)));
        foreach (var door in game.Dungeon.Doors.Where(d => !d.IsOpen))
            session.Do(new DoorCommand(door.Id, true));
        session.Step();
        var tower = game.Dungeon.Structures.First(s => s.Definition.Id == "clock_tower");
        Assert.Null(session.Do(new MoveStructureCommand(tower.Id, There, Facing.South, [])));

        var saved = new Dictionary<MoveStage, GameRecord>();
        while (tower.Move is { } move)
        {
            Assert.True(game.Time < 120.0);
            session.Step();
            if (tower.Move is not null && (move.Stage == MoveStage.Packed || tower.Job!.Progress > 0.3))
                saved.TryAdd(move.Stage, GameRecord.Parse(session.Record().ToJson()));
        }
        Assert.Equal(3, saved.Count);
        foreach (var (stage, record) in saved)
        {
            var replay = new Replay(Stage.Data, record);
            Assert.True(replay.Advance(int.MaxValue));
            Assert.True(replay.IsFaithful);
            var again = replay.Session.Game;
            Assert.Equal(stage, again.Dungeon.FindStructure(tower.Id)!.Move!.Stage);
            while (again.Steps < game.Steps)
                replay.Session.Step();
            Assert.Null(again.Dungeon.FindStructure(tower.Id)!.Move);
            Assert.Equal(game.Digest(), again.Digest());
        }
    }

    /// <summary>문이 모두 열린 던전과, 거기 있던 그 종류의 시설 하나.</summary>
    private static (Game Game, Structure Structure) Ready(string id)
    {
        var game = Stage.Empty().Rich();
        foreach (var door in game.Dungeon.Doors)
            door.IsOpen = true;
        game.Dungeon.NoteChange();
        return (game, game.Dungeon.Structures.First(s => s.Definition.Id == id));
    }

    private static void Move(Game game, Structure structure, Cell to, params Unit[] workers) =>
        Assert.Null(game.Do(new MoveStructureCommand(structure.Id, to, Facing.South, [.. workers.Select(u => u.Id)])));

    private static void Assist(Game game, Structure structure, Unit unit) =>
        Assert.Null(game.Do(new AssistCommand([unit.Id], SiteId.Of(structure))));

    /// <summary>분해를 마치고 나르기 시작할 때까지 기다린다.</summary>
    private static void Carry(Game game, Structure structure, Unit carrier)
    {
        Assert.True(game.RunUntil(() => structure.Move!.Stage == MoveStage.Packed, 15.0));
        Assert.Contains(structure.Move!.Pack!, carrier.Load);
        game.Run(0.5);
    }
}
