using Grim.Core;
using Grim.Core.Commands;
using Grim.Core.Data;
using Grim.Core.Economy;
using Grim.Core.Geometry;
using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Tests;

/// <summary>방마다 머무는 유닛의 수와 정원. 옮겨 가면 그 방의 인원이 되고, 잠깐 다녀오면 떠나온 방의 인원으로 남는다.</summary>
public class PopulationTests
{
    [Fact]
    public void 떠나기로_한_유닛의_자리는_곧바로_비고_그사이_차면_되돌릴_수_없다()
    {
        var game = Opened();
        var (from, to) = (game.Room("workyard"), game.Room("mending"));
        var crowd = Fill(game, from, 11, 36);
        Assert.Null(game.Do(new MoveCommand([crowd[0].Id], new Cell(20, 37))));
        Assert.Equal(new Headcount(4, 0, 0), game.Population.Of(from));
        Assert.Equal(new Headcount(0, 1, 0), game.Population.Of(to));

        var next = game.Put("tumbler", 12, 42);
        Assert.Null(game.Do(new MoveCommand([next.Id], new Cell(12, 34))));
        Assert.Equal(new Headcount(4, 1, 0), game.Population.Of(from));
        // 아직 떠나지 않았어도 그 자리는 이미 다른 유닛의 것이다.
        Assert.Equal(from, crowd[0].Room);
        Assert.Equal(Refusal.RoomFull, game.Do(new StopCommand([crowd[0].Id])));
        Assert.Equal(from, game.Population.LastFull);
        Assert.IsType<MoveOrder>(crowd[0].Order);
        Assert.True(game.RunUntil(() => crowd[0].Order is null && next.Order is null, 30.0));
        Assert.Equal(new Headcount(5, 0, 0), game.Population.Of(from));
        Assert.Equal(new Headcount(1, 0, 0), game.Population.Of(to));
    }

    [Fact]
    public void 꽉_찬_방에도_시체를_나르러_들를_수_있고_마치면_떠나온_자리로_돌아온다()
    {
        var game = Opened();
        var (home, visited) = (game.Room("workyard"), game.Room("mending"));
        var worker = game.Put("tumbler", 13, 36);
        Fill(game, visited, 18, 37);
        var corpse = game.Corpse();
        game.Goods.Drop(corpse, new Cell(22, 34), visited);
        Assert.Null(game.Do(new CollectCommand([worker.Id], corpse.Id)));
        Assert.True(game.RunUntil(() => worker.Room == visited, 20.0));
        Assert.Equal(new Headcount(0, 0, 1), game.Population.Of(home));
        Assert.Equal(new Headcount(7, 0, 0), game.Population.Of(visited));
        Assert.True(game.RunUntil(() => worker.Order is null, 60.0));
        Assert.True(game.RunUntil(() => worker.At == new Cell(13, 36) && !worker.Walk.IsMoving, 20.0), $"{worker.Room.Name} {worker.At}");
        Assert.Equal(new Headcount(1, 0, 0), game.Population.Of(home));
    }

    [Fact]
    public void 지으러_다녀오는_사이에_떠나온_자리가_막혔으면_그_곁으로_돌아온다()
    {
        var game = Opened().Rich();
        var home = game.Room("workyard");
        var worker = game.Put("tumbler", 13, 36);
        Assert.Null(game.Do(new PlanCommand("block_wall", new Cell(22, 34), Facing.South, [worker.Id])));
        Assert.True(game.RunUntil(() => worker.Room == game.Room("mending"), 20.0));
        game.Facilities.Create(game.Data.Structure("block_wall"), Stage.At(13, 36), Facing.South, home, Side.Dungeon);
        Assert.True(game.RunUntil(() => worker.Order is null, 60.0));
        Assert.True(game.RunUntil(() => worker.Room == home && !worker.Walk.IsMoving, 20.0), $"{worker.Room.Name} {worker.At}");
        Assert.InRange(worker.Body.GapTo(new Cell(13, 36)), 1, 2);
    }

    [Fact]
    public void 다른_방으로_가던_길에_지으면_다_짓고_나서_가려던_자리로_간다()
    {
        var game = Opened().Rich();
        var worker = game.Put("tumbler", 13, 36);
        var goal = new Cell(20, 29);
        Assert.Null(game.Do(new MoveCommand([worker.Id], goal)));
        Assert.Null(game.Do(new PlanCommand("block_wall", new Cell(22, 34), Facing.South, [worker.Id])));
        Assert.Equal(new Headcount(0, 0, 1), game.Population.Of(game.Room("gate")));
        Assert.True(game.RunUntil(() => worker.Order is null, 60.0));
        Assert.True(game.RunUntil(() => worker.At == goal && !worker.Walk.IsMoving, 20.0), $"{worker.Room.Name} {worker.At}");
    }

    [Fact]
    public void 정원이_찬_방의_적은_밖에서_치러_갈_수_없고_안에_있던_유닛은_칠_수_있다()
    {
        var game = Opened();
        var room = game.Room("workyard");
        var inside = Fill(game, room, 11, 36);
        var outside = game.Put("tumbler", 12, 42);
        var enemy = game.Put("signalman", 12, 34, Side.Wild).Freeze();
        Assert.Equal(Refusal.RoomFull, game.Do(new AttackCommand([outside.Id, inside[0].Id], enemy.Id)));
        Assert.Equal(room, game.Population.LastFull);
        Assert.All(new[] { outside, inside[0] }, u => Assert.Null(u.Order));
        Assert.Null(game.Do(new AttackCommand([inside[0].Id], enemy.Id)));
        Assert.IsType<AttackOrder>(inside[0].Order);
    }

    [Fact]
    public void 시설에_일하러_가면_그_방의_인원이_되고_정원이_찼으면_갈_수_없다()
    {
        var game = Opened();
        var (from, to) = (game.Room("start"), game.Room("workyard"));
        var carousel = game.Dungeon.Structures.Single(s => s.Definition.Id == "carousel");
        var workers = new[] { game.Put("tumbler", 12, 42), game.Put("tumbler", 13, 42) };
        var crowd = Fill(game, to, 11, 36, except: 1);
        Assert.Null(game.Do(new WorkCommand([workers[0].Id], carousel.Id)));
        Assert.Equal(new Headcount(1, 0, 0), game.Population.Of(from));
        Assert.Equal(new Headcount(4, 1, 0), game.Population.Of(to));
        Assert.Equal(Refusal.RoomFull, game.Do(new WorkCommand([workers[1].Id], carousel.Id)));
        // 그 방에 머물던 유닛은 자리를 더 차지하지 않는다.
        Assert.Null(game.Do(new WorkCommand([crowd[0].Id], carousel.Id)));
        Assert.True(game.RunUntil(() => workers[0].Inside == carousel && crowd[0].Inside == carousel, 20.0));
        Assert.Equal(new Headcount(5, 0, 0), game.Population.Of(to));
    }

    [Fact]
    public void 문을_부수러_가면_두드리는_쪽_방의_인원이_된다()
    {
        var game = Opened();
        var door = game.Dungeon.Doors.Single(d => d.A == game.Room("gate") && d.B == game.Room("palace"));
        (door.Owner, door.IsOpen) = (Side.Wild, false);
        game.Dungeon.NoteChange();
        var unit = game.Put("tumbler", 17, 37);
        Assert.Null(game.Do(new BreakCommand([unit.Id], door.Id)));
        Assert.Equal(game.Room("gate"), unit.Station);
        Assert.True(game.RunUntil(() => !door.IsStanding, 90.0));
        game.Run(3.0);
        Assert.Equal(game.Room("gate"), unit.Room);
    }

    [Fact]
    public void 지킬_자리가_있는_방이_찼으면_일을_마치고_머물던_방에_남는다()
    {
        var game = Opened().Rich();
        var home = game.Room("workyard");
        var unit = game.Put("tumbler", 13, 36);
        Assert.Null(game.Do(new SetPostCommand(unit.Id, new Cell(24, 37), Facing.West)));
        var crowd = Fill(game, game.Room("mending"), 17, 37);
        Assert.Null(game.Do(new PlanCommand("block_wall", new Cell(11, 36), Facing.South, [unit.Id])));
        Assert.True(game.RunUntil(() => unit.Order is null, 40.0));
        game.Run(3.0);
        Assert.Equal((home, home), (unit.Room, unit.Station));

        game.Units.Vanish(crowd[0]);
        Assert.Null(game.Do(new PlanCommand("block_wall", new Cell(14, 38), Facing.South, [unit.Id])));
        Assert.True(game.RunUntil(() => unit.At == new Cell(24, 37), 60.0));
        Assert.Equal(game.Room("mending"), unit.Station);
    }

    /// <summary>모든 문을 열어 둔 던전.</summary>
    private static Game Opened()
    {
        var game = Stage.Empty();
        foreach (var door in game.Dungeon.Doors)
            Assert.Null(game.Do(new DoorCommand(door.Id, true)));
        return game;
    }

    /// <summary>그 칸부터 오른쪽으로 늘어세워 방의 정원을 채운다.</summary>
    /// <param name="except">비워 둘 자리의 수</param>
    private static List<Unit> Fill(Game game, Room room, int x, int y, int except = 0) =>
        [.. Enumerable.Range(0, room.Definition.Capacity - except).Select(i => i < 4 ? game.Put("tumbler", x + i, y) : game.Put("tumbler", x + i - 4, y - 1))];
}
