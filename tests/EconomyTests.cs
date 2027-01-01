using Grim.Core;
using Grim.Core.Commands;
using Grim.Core.Data;
using Grim.Core.Economy;
using Grim.Core.Geometry;
using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Tests;

/// <summary>자원과 생산과 정제. 기획 문서 '자원·경제'를 따른다.</summary>
public class EconomyTests
{
    [Fact]
    public void 예약하면_자원을_잡아_두고_만들기_시작할_때_낸다()
    {
        var game = Stage.Empty();
        var tower = Tower(game);
        Assert.Null(game.Do(new QueueUnitCommand(tower.Id, "tumbler", 2)));
        Assert.Equal((600.0, 200.0, 400.0), (game.Treasury.Stock.Energy, game.Treasury.Held.Energy, game.Treasury.Available.Energy));
        game.Step();
        Assert.Equal((500.0, 100.0, 400.0), (game.Treasury.Stock.Energy, game.Treasury.Held.Energy, game.Treasury.Available.Energy));
    }

    [Fact]
    public void 줄에서_빼면_잡아_둔_만큼_풀리고_만들던_것을_그만두면_돌려받는다()
    {
        var game = Stage.Empty();
        var tower = Tower(game);
        game.Do(new QueueUnitCommand(tower.Id, "tumbler", 2));
        game.Step();
        Assert.Null(game.Do(new DequeueUnitCommand(tower.Id, 0)));
        Assert.Equal(500.0, game.Treasury.Available.Energy);
        Assert.Null(game.Do(new DequeueUnitCommand(tower.Id, -1)));
        Assert.Equal(600.0, game.Treasury.Available.Energy);
        // 돌려받은 것은 벌어들인 것으로 세지 않는다.
        Assert.Equal(0.0, game.Treasury.Earned.Energy);
    }

    [Fact]
    public void 자원이_모자라면_예약을_받지_않는다()
    {
        var game = Stage.Empty();
        Assert.Equal(Refusal.NotEnoughEnergy, game.Do(new QueueUnitCommand(Tower(game).Id, "tumbler", 7)));
        Assert.Equal(0.0, game.Treasury.Held.Energy);
    }

    [Fact]
    public void 만든_유닛은_5초_뒤_시계탑_앞에_나온다()
    {
        var game = Stage.Empty();
        var tower = Tower(game);
        game.Do(new QueueUnitCommand(tower.Id, "tumbler", 1));
        Assert.True(game.RunUntil(() => Mine(game).Any(), 5.1));
        var unit = Mine(game).Single();
        Assert.Equal(tower.Room, unit.Room);
        Assert.InRange(unit.Body.GapTo(tower.Area), 1, 2);
    }

    [Fact]
    public void 방이_꽉_차면_다_만든_유닛은_자리가_날_때까지_기다린다()
    {
        var game = Stage.Empty().Rich();
        var tower = Tower(game);
        for (int i = 0; i < 5; i++)
            game.Put("tumbler", 9 + i, 38).Freeze();
        game.Do(new QueueUnitCommand(tower.Id, "tumbler", 1));
        game.Run(8.0);
        Assert.True(tower.Line!.IsStuck);
        Assert.Equal(5, Mine(game).Count());
        game.Units.Vanish(Mine(game).First());
        Assert.True(game.RunUntil(() => Mine(game).Count() == 5, 1.0));
    }

    [Fact]
    public void 태엽_왕은_온_던전에_하나만_만든다()
    {
        var game = Stage.Empty().Rich();
        var tower = Tower(game);
        var king = game.Data.Unit("toy_king");
        game.Industry.Unlock(king);
        Activate(game);
        Assert.Equal(Refusal.AlreadyExists, game.Do(new QueueUnitCommand(tower.Id, king.Id, 2)));
        Assert.Null(game.Do(new QueueUnitCommand(tower.Id, king.Id, 1)));
        Assert.Equal(Refusal.AlreadyExists, game.Do(new QueueUnitCommand(tower.Id, king.Id, 1)));
    }

    [Fact]
    public void 시체는_생산비의_이할이_되고_아군의_시체는_번_것으로_세지_않는다()
    {
        var game = Stage.Empty();
        var kind = game.Data.Unit("tumbler");
        Assert.Equal(20.0, game.Industry.ValueOf(new Item(1, ItemKind.Corpse, 1.0) { Of = kind, Side = Side.Wild }).Energy);
        Assert.Equal(10.0, game.Industry.ValueOf(new Item(1, ItemKind.Corpse, 1.0) { Of = kind, Side = Side.Wild, Share = 0.5 }).Energy);
        // 아군의 시체에서는 영혼 파편이 나오지 않는다.
        Assert.Equal(0.0, game.Industry.ValueOf(new Item(1, ItemKind.Corpse, 1.0) { Of = kind, Side = Side.Dungeon }).Shards);
    }

    [Fact]
    public void 시체를_정제_시설로_나르면_자원이_된다()
    {
        var game = Stage.Empty();
        var worker = game.Put("tumbler", 18, 36);
        var corpse = new Item(game.NextId(), ItemKind.Corpse, 1.0) { Of = game.Data.Unit("novice_swordsman"), Side = Side.Human };
        game.Goods.Drop(corpse, new Cell(21, 36), game.Room("mending"));
        Assert.Null(game.Do(new CollectCommand([worker.Id], corpse.Id)));
        Assert.True(game.RunUntil(() => game.Treasury.Earned.Shards > 0.0, 40.0));
        Assert.Equal((40.0, 15.0), (game.Treasury.Earned.Energy, game.Treasury.Earned.Shards));
        Assert.Empty(game.Dungeon.Items);
    }

    [Fact]
    public void 자리가_모자란_정제_시설에는_더_넣지_않는다()
    {
        var game = Stage.Empty();
        var worker = game.Put("tumbler", 18, 36);
        var refinery = game.Dungeon.Structures.First(s => s.Refinery is not null).Refinery!;
        while (refinery.Used + 1.0 <= refinery.Capacity)
            refinery.Bodies.Add(new Item(game.NextId(), ItemKind.Corpse, 1.0) { Of = game.Data.Unit("tumbler"), Side = Side.Wild });
        var corpse = new Item(game.NextId(), ItemKind.Corpse, 1.0) { Of = game.Data.Unit("tumbler"), Side = Side.Wild };
        game.Goods.Drop(corpse, new Cell(21, 36), game.Room("mending"));
        Assert.Equal(Refusal.FacilityFull, game.Do(new CollectCommand([worker.Id], corpse.Id)));
    }

    [Fact]
    public void 함께_일하면_둘째부터는_덜_보탠다()
    {
        Assert.Equal(1.0, Workplace.TeamSpeed([1.0]), 6);
        Assert.Equal(1.7, Workplace.TeamSpeed([1.0, 1.0]), 6);
        Assert.Equal(2.5, Workplace.TeamSpeed([1.0, 1.0, 1.0, 1.0]), 6);
        // 빠른 사람부터 센다.
        Assert.Equal(1.7, Workplace.TeamSpeed([1.0, 1.0]), 6);
        Assert.Equal(1.2 + 0.7, Workplace.TeamSpeed([1.0, 1.2]), 6);
    }

    [Fact]
    public void 회전목마에_들어가면_모습을_감추고_10초마다_생명_에너지를_만든다()
    {
        var game = Stage.Empty();
        var carousel = game.Dungeon.Structures.First(s => s.Definition.Id == "carousel");
        var worker = game.Put("tumbler", 12, 34);
        Assert.Null(game.Do(new WorkCommand([worker.Id], carousel.Id)));
        Assert.True(game.RunUntil(() => worker.Inside == carousel, 10.0));
        Assert.False(worker.IsPresent);
        game.Run(10.1);
        Assert.Equal(carousel.Definition.Resource!.Amount, game.Treasury.Earned.Energy);
    }

    [Fact]
    public void 시설에서_나올_때는_가까워도_막힌_구석이_아니라_나갈_수_있는_자리로_나온다()
    {
        var game = Stage.Empty();
        var carousel = game.Dungeon.Structures.First(s => s.Definition.Id == "carousel");
        // 왼쪽 벽 아래의 (9, 36)으로 들어간 뒤, 그 칸이 시설과 벽에 둘러싸인다.
        var worker = game.Put("tumbler", 9, 36);
        Assert.Null(game.Do(new WorkCommand([worker.Id], carousel.Id)));
        Assert.True(game.RunUntil(() => worker.Inside == carousel, 5.0));
        Assert.Equal(new Cell(9, 36), worker.At);
        game.Wall((10, 36), (10, 37));
        Assert.Null(game.Do(new StopCommand([worker.Id])));
        Assert.Null(worker.Inside);
        Assert.NotEqual(new Cell(9, 36), worker.At);
        Assert.Null(game.Do(new MoveCommand([worker.Id], new Cell(13, 37))));
    }

    [Fact]
    public void 나갈_수_있는_자리가_없으면_시설_안에서_기다리고_시설이_허물려도_나온다()
    {
        var game = Stage.Empty();
        var carousel = game.Dungeon.Structures.First(s => s.Definition.Id == "carousel");
        var worker = game.Put("tumbler", 9, 36);
        Assert.Null(game.Do(new WorkCommand([worker.Id], carousel.Id)));
        Assert.True(game.RunUntil(() => worker.Inside == carousel, 5.0));
        game.Wall((10, 36), (10, 37));
        // 막힌 구석 하나만 빼고 방을 메운다.
        foreach (var cell in game.Room("workyard").Area.Cells().Where(c => c != new Cell(9, 36) && game.Dungeon.IsFree(c.ToRect())))
            game.Put("tumbler", cell.X, cell.Y).Freeze();
        game.Facilities.Dismantle(carousel);
        Assert.Equal(carousel, worker.Inside);
        Assert.True(game.RunUntil(() => worker.Inside is null, 1.0));
        Assert.True(worker.IsPresent);
    }

    [Fact]
    public void 만든_유닛도_막힌_구석으로는_나오지_않는다()
    {
        var game = Stage.Empty();
        var tower = game.Facilities.Create(game.Data.Structure("clock_tower"), Stage.At(13, 42, 2, 2), Facing.South, game.Room("start"), Side.Dungeon);
        // 시계탑 바로 앞의 두 칸을 벽으로 둘러싼다.
        game.Wall((13, 44), (13, 45));
        Assert.Null(game.Do(new QueueUnitCommand(tower.Id, "tumbler", 1)));
        Assert.True(game.RunUntil(() => Mine(game).Any(), 6.0));
        Assert.Null(game.Do(new MoveCommand([Mine(game).Single().Id], new Cell(10, 44))));
    }

    [Fact]
    public void 부서져_가는_시설은_절반까지_느려진다()
    {
        var game = Stage.Empty();
        var tower = Tower(game);
        Assert.Equal(1.0, tower.Efficiency, 6);
        tower.Health = tower.MaxHealth * 0.5;
        Assert.Equal(0.75, tower.Efficiency, 6);
        tower.Health = 0.0;
        Assert.Equal(0.5, tower.Efficiency, 6);
    }

    [Fact]
    public void 코어가_부서지면_만들던_것이_멈추고_되살리면_이어서_만든다()
    {
        var game = Activate(Stage.Empty().Rich());
        var tower = Tower(game);
        game.Do(new QueueUnitCommand(tower.Id, "tumbler", 1));
        game.Run(2.0);
        double done = tower.Line!.Elapsed;
        game.Core.Break();
        game.Run(10.0);
        Assert.Equal(done, tower.Line.Elapsed);
        Assert.NotNull(tower.Line.Current);
    }

    private static Structure Tower(Game game) => game.Dungeon.Structures.First(s => s.Line is not null);

    private static IEnumerable<Unit> Mine(Game game) => game.Units.Where(u => u is { Side: Side.Dungeon, IsAlive: true, Definition.Structure: false });

    private static Game Activate(Game game)
    {
        Assert.Null(game.Do(new ActivateCoreCommand()));
        return game;
    }
}
