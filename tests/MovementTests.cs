using Grim.Core;
using Grim.Core.Commands;
using Grim.Core.Data;
using Grim.Core.Geometry;
using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Tests;

/// <summary>걷고, 비켜서고, 자리를 잡는 일.</summary>
public class MovementTests
{
    [Fact]
    public void 누른_칸으로_걸어가_그_자리를_지킨다()
    {
        var game = Stage.Empty();
        var unit = game.Put("tumbler", 10, 44);
        Assert.Null(game.Do(new MoveCommand([unit.Id], new Cell(14, 41))));
        Assert.True(game.RunUntil(() => unit.Order is null, 10.0));
        Assert.Equal(new Cell(14, 41), unit.At);
        game.Run(5.0);
        Assert.Equal(new Cell(14, 41), unit.At);
    }

    [Fact]
    public void 닫힌_문_너머로는_까닭을_알리고_보내지_않는다()
    {
        var game = Stage.Empty();
        var unit = game.Put("tumbler", 12, 42);
        var inside = new Cell(12, 36);
        Assert.Equal(Refusal.DoorShut, game.Do(new MoveCommand([unit.Id], inside)));
        Assert.Null(unit.Order);
        Assert.Null(game.Do(new DoorCommand(FirstDoor(game).Id, true)));
        Assert.Null(game.Do(new MoveCommand([unit.Id], inside)));
        Assert.True(game.RunUntil(() => unit.At == inside && !unit.Walk.IsStepping, 10.0));
    }

    [Fact]
    public void 방의_정원을_넘겨_보내면_아무도_가지_않는다()
    {
        var game = Stage.Empty();
        game.Do(new DoorCommand(FirstDoor(game).Id, true));
        for (int i = 0; i < 4; i++)
            game.Put("tumbler", 10 + i, 36);
        int[] two = [game.Put("tumbler", 12, 42).Id, game.Put("tumbler", 13, 42).Id];
        Assert.Equal(Refusal.RoomFull, game.Do(new MoveCommand(two, new Cell(12, 37))));
        Assert.All(two, id => Assert.Null(game.Units.Find(id)!.Order));
        Assert.Null(game.Do(new MoveCommand([two[0]], new Cell(12, 37))));
        // 이미 정원만큼 가고 있으면 더 보낼 수 없다.
        Assert.Equal(Refusal.RoomFull, game.Do(new MoveCommand([two[1]], new Cell(12, 37))));
    }

    [Fact]
    public void 좁은_길에서_마주친_두_유닛이_서로_지나간다()
    {
        var game = Stage.Empty();
        // 방 한가운데에 위아래가 벽인 한 줄짜리 길을 만든다.
        var wall = game.Data.Structure("block_wall");
        for (int x = 10; x <= 13; x++)
        {
            foreach (int y in new[] { 40, 41, 42, 44, 45 })
            {
                if (game.Dungeon.IsFree(Stage.At(x, y)))
                    game.Facilities.Create(wall, Stage.At(x, y), Facing.South, game.Room("start"), Side.Dungeon);
            }
        }
        var left = game.Put("tumbler", 9, 43);
        var right = game.Put("tumbler", 14, 43);
        Assert.Null(game.Do(new MoveCommand([left.Id], new Cell(14, 44))));
        Assert.Null(game.Do(new MoveCommand([right.Id], new Cell(9, 44))));
        Assert.True(game.RunUntil(() => left.At == new Cell(14, 44) && right.At == new Cell(9, 44), 30.0), $"{left.At} {right.At}");
    }

    [Fact]
    public void 한_줄_길에_마주_오는_아군이_먼저_들어섰으면_앞에서_기다린다()
    {
        var game = Stage.Empty();
        foreach (int y in new[] { 42, 44 })
        {
            for (int x = 10; x <= 13; x++)
                game.Facilities.Create(game.Data.Structure("block_wall"), Stage.At(x, y), Facing.South, game.Room("start"), Side.Dungeon);
        }
        // 바깥으로 돌아가지는 못하게 위아래도 막는다.
        game.Barricade((11, 40), (11, 41), (11, 45));
        var first = game.Put("tumbler", 13, 43);
        var second = game.Put("tumbler", 9, 42);
        Assert.Null(game.Do(new MoveCommand([first.Id], new Cell(9, 45))));
        Assert.Null(game.Do(new MoveCommand([second.Id], new Cell(14, 41))));
        while (first.At.X >= 10)
        {
            game.Step();
            Assert.True(second.At.X == 9, $"{game.Time:0.0}초 {first.At} {second.At}");
            Assert.True(game.Time < 10.0, $"{first.At} {second.At}");
        }
        Assert.True(game.RunUntil(() => first.At == new Cell(9, 45) && second.At == new Cell(14, 41), 10.0), $"{first.At} {second.At}");
    }

    [Fact]
    public void 두_칸_문에서는_저마다_오른쪽으로_지난다()
    {
        var game = Stage.Empty();
        var door = FirstDoor(game);
        Assert.Null(game.Do(new DoorCommand(door.Id, true)));
        var unit = game.Put("tumbler", 13, 42);
        Cell PassTo(int x, int y)
        {
            Assert.Null(game.Do(new MoveCommand([unit.Id], new Cell(x, y))));
            Assert.True(game.RunUntil(() => door.Area.Contains(unit.At), 10.0));
            var passed = unit.At;
            Assert.True(game.RunUntil(() => unit.At == new Cell(x, y), 10.0));
            return passed;
        }

        // 비스듬히 건너가서, 어느 줄로 지나도 걷는 거리는 같다.
        Assert.Equal((new Cell(13, 39), new Cell(12, 39)), (PassTo(12, 35), PassTo(13, 42)));
    }

    [Fact]
    public void 길이_막혀_서_있으면_가려던_쪽을_보아_막아선_적을_알아챈다()
    {
        var game = Stage.Empty();
        game.Do(new DoorCommand(FirstDoor(game).Id, true));
        // 한 줄짜리 길에서 등지고 선 두 유닛이다. 앞을 막은 적을 보지 못하면 언제까지고 서 있게 된다.
        foreach (int y in new[] { 42, 44 })
        {
            for (int x = 9; x <= 12; x++)
                game.Facilities.Create(game.Data.Structure("block_wall"), Stage.At(x, y), Facing.South, game.Room("start"), Side.Dungeon);
        }
        var enemy = game.Send(MissionKind.Explore, hasLeader: false, ("novice_swordsman", 11, 43))[0].Freeze();
        enemy.Facing = Facing.East;
        var unit = game.Put("tumbler", 10, 43, facing: Facing.West);
        Assert.Null(game.Do(new MoveCommand([unit.Id], new Cell(12, 36))));
        Assert.True(game.RunUntil(() => enemy.Health < enemy.Base.MaxHealth, 5.0));
    }

    [Fact]
    public void 길을_내줄_때는_지나갈_길에서_완전히_벗어난다()
    {
        var game = Stage.Empty();
        // 두 칸 높이의 틈을 사이에 두고, 몸이 두 칸인 유닛은 나와서 문으로 가려 하고 다른 유닛은 들어가려 한다.
        // 틈의 바로 앞 칸들은 모두 나오는 길 위라서, 한 걸음만 비켜서는 끝나지 않는다.
        foreach (var (x, y) in new[] { (11, 40), (11, 43), (11, 44), (11, 45), (12, 43) })
            game.Facilities.Create(game.Data.Structure("block_wall"), Stage.At(x, y), Facing.South, game.Room("start"), Side.Dungeon);
        Assert.Null(game.Do(new DoorCommand(FirstDoor(game).Id, true)));
        var leaving = game.Put("ambulance", 10, 41);
        var entering = game.Put("tumbler", 11, 42);
        Assert.Null(game.Do(new MoveCommand([leaving.Id], new Cell(12, 36))));
        Assert.Null(game.Do(new MoveCommand([entering.Id], new Cell(9, 44))));
        Assert.True(game.RunUntil(() => leaving.Order is null && entering.Order is null, 15.0), $"{leaving.At} {entering.At}");
        Assert.Equal((game.Room("workyard"), new Cell(9, 44)), (leaving.Room, entering.At));
    }

    [Fact]
    public void 한데_몰려_다녀도_몸이_겹치지_않는다()
    {
        var game = Stage.Empty(7);
        var units = new List<Unit>();
        for (int i = 0; i < 11; i++)
            units.Add(game.Put(i % 3 == 0 ? "ambulance" : "tumbler", 18 + i, 23));
        var dice = new Dice(3);
        for (int i = 0; i < 60 * 40; i++)
        {
            if (i % 40 == 0)
            {
                var group = units.Where(_ => dice.Chance(40.0)).Select(u => u.Id).ToArray();
                game.Do(new MoveCommand(group, new Cell(17 + dice.Below(14), 10 + dice.Below(14))));
            }
            game.Step();
            AssertApart(game);
        }
    }

    [Fact]
    public void 꽉_찬_방에서_비켜_달라고_해도_게임이_멈추지_않는다()
    {
        var game = Stage.Empty();
        foreach (var cell in game.Room("start").Area.Cells().Where(c => game.Dungeon.IsFree(c.ToRect())).ToList())
            game.Put("tumbler", cell.X, cell.Y);
        // 어디에도 빈칸이 없으니 모두 거절한다. 거절한 유닛에게 되묻기를 되풀이하면 이 1초가 끝나지 않는다.
        var units = game.Units.Where(u => u.Room == game.Room("start")).ToList();
        var (mover, goal) = (units[0], units[^1].At);
        mover.Home = mover.Post = new Post(goal, Facing.South);
        game.Run(1.0);
        Assert.True(mover.Walk.Blocked > 0.0);
        Assert.NotEqual(goal, mover.At);
    }

    [Fact]
    public void 자리가_찬_칸을_누르면_가장_가까운_빈자리로_간다()
    {
        var game = Stage.Empty();
        game.Put("tumbler", 13, 42).Freeze();
        var unit = game.Put("tumbler", 10, 44);
        Assert.Null(game.Do(new MoveCommand([unit.Id], new Cell(13, 42))));
        Assert.True(game.RunUntil(() => unit.Order is null, 10.0));
        Assert.Equal(1, unit.Body.GapTo(new Cell(13, 42)));
    }

    [Fact]
    public void 물건은_문_앞을_비우고_길을_남겨_놓는다()
    {
        var game = Stage.Empty();
        var room = game.Room("start");
        for (int i = 0; i < 12; i++)
            Assert.True(game.Goods.Drop(game.Corpse(), new Cell(12, 40), room));
        Assert.DoesNotContain(game.Dungeon.Items, i => room.Doors.Any(d => d.Threshold(1).Contains(i.At!.Value)));
        var walker = game.Put("tumbler", 9, 43);
        Assert.NotNull(game.Movement.Plan(walker, PathGoal.Exactly(new Cell(12, 40))));
    }

    [Fact]
    public void 시체가_방의_십분의_일을_차지하면_더미_위에_겹쳐_쌓는다()
    {
        var game = Stage.Empty();
        var room = game.Room("start");
        for (int i = 0; i < 9; i++)
            game.Goods.Drop(game.Corpse(), new Cell(12, 43), room);
        int cells = game.Dungeon.Items.Select(i => i.At).Distinct().Count();
        Assert.Equal(4, cells);
        Assert.Equal(9, game.Dungeon.Items.Count);
    }

    [Fact]
    public void 자리를_맞바꾸다_함정에_밀려나도_몸이_겹치지_않는다()
    {
        // 앞서 옮긴 쪽이 깜짝 상자에 밀려 제자리로 돌아온 뒤, 남은 쪽이 그 칸에 놓이던 결함이다.
        var game = Stage.Empty();
        var box = game.Data.Structure("trap_box");
        game.Facilities.Create(box, Stage.At(12, 43), Facing.West, game.Room("start"), Side.Dungeon);
        var party = game.Send(MissionKind.Hide, ("squire", 11, 43), ("novice_swordsman", 13, 45));
        var (knight, mate) = (party[0].Freeze(), party[1].Freeze());
        // 함정이 있는 칸의 동료와 자리를 바꾼다.
        game.Dungeon.Release(mate.Body, mate);
        mate.At = new Cell(12, 43);
        game.Dungeon.Occupy(mate.Body, mate);
        game.Movement.Swap(knight, mate, 0.2);
        AssertApart(game);
    }

    [Fact]
    public void 걷다가_함정에_쓰러진_유닛은_다시_일어나지_않는다()
    {
        var game = Stage.Empty();
        var lego = game.Data.Structure("trap_lego");
        game.Facilities.Create(lego, Stage.At(12, 43), Facing.South, game.Room("start"), Side.Dungeon);
        var unit = game.Send(MissionKind.Hide, hasLeader: false, ("fugitive", 11, 43))[0].Freeze();
        unit.Health = 1.0;
        game.Movement.Go(unit, PathGoal.Exactly(new Cell(13, 43)), new Movement.Rules(Blind: true));
        Assert.True(game.RunUntil(() => !unit.IsAlive, 5.0));
        game.Run(1.0);
        Assert.False(unit.IsAlive);
        Assert.DoesNotContain(unit, game.Units);
    }

    internal static void AssertApart(Game game)
    {
        foreach (var unit in game.Units)
        {
            if (!unit.IsPresent || unit.Inside is not null)
                continue;
            foreach (var cell in unit.Body.Cells())
                Assert.True(game.Dungeon.UnitAt(cell) == unit, $"{game.Time:0.0}초 {cell}: {unit}의 자리에 {game.Dungeon.UnitAt(cell)?.ToString() ?? "아무도 없다"}");
        }
    }

    private static Door FirstDoor(Game game) => game.Dungeon.Doors[0];
}
