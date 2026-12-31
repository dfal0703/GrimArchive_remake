using Grim.Core;
using Grim.Core.Commands;
using Grim.Core.Data;
using Grim.Core.Geometry;
using Grim.Core.Units;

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
        foreach (var (x, y) in new[] { (11, 41), (11, 42), (10, 42) })
            game.CreateStructure(game.Data.Structure("block_wall"), Stage.At(x, y), Facing.South, game.Room("start"), Side.Dungeon);
        game.Run(3.0);
        Assert.Equal(1.0, target.HealthRatio);
        Assert.Empty(game.Fighting.Projectiles);
    }
}
