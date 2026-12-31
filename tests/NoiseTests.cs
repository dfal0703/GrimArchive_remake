using Grim.Core;
using Grim.Core.Data;
using Grim.Core.Geometry;
using Grim.Core.Humans;
using Grim.Core.Units;

namespace Grim.Tests;

/// <summary>들려오는 소리에 어떻게 반응하는지.</summary>
public class NoiseTests
{
    [Fact]
    public void 보이는_곳에서_난_소리는_제자리에서_잠시_바라본다()
    {
        var game = Stage.Empty();
        var unit = game.Put("tumbler", 9, 40, facing: Facing.North);
        game.Run(0.3);
        game.Senses.Noise(new Cell(12, 43), NoiseKind.Blow, null);
        game.Run(1.0);
        Assert.Equal((new Cell(9, 40), Facing.SouthEast, IntentKind.Listen), (unit.At, unit.Facing, unit.Intent.Kind));
        game.Run(2.0);
        // 아무 일도 없으면 지키던 쪽으로 돌아선다.
        Assert.Equal((new Cell(9, 40), Facing.North, IntentKind.Guard), (unit.At, unit.Facing, unit.Intent.Kind));
    }

    [Fact]
    public void 가려져_보이지_않는_곳의_싸움_소리는_다가가_확인하고_제자리로_돌아온다()
    {
        var game = Stage.Empty();
        for (int y = 40; y <= 44; y++)
            game.CreateStructure(game.Data.Structure("block_wall"), Stage.At(11, y), Facing.South, game.Room("start"), Side.Dungeon);
        var unit = game.Put("tumbler", 10, 40, facing: Facing.South);
        var source = new Cell(13, 40);
        game.Senses.Noise(source, NoiseKind.Cry, null);
        Assert.True(game.RunUntil(() => unit.Awareness.Heard is null, 5.0));
        Assert.True(game.Dungeon.HasSight(unit.At, source), $"{unit.At}");
        Assert.True(game.RunUntil(() => unit.At == new Cell(10, 40) && !unit.Walk.IsStepping, 8.0), $"{unit.At}");
    }

    [Fact]
    public void 옆방에서_난_소리에는_방을_떠나지_않고_돌아보기만_한다()
    {
        var game = Stage.Empty();
        var door = game.Dungeon.Doors.Single(d => d.Joins(game.Room("start")) && d.Joins(game.Room("workyard")));
        door.IsOpen = true;
        var unit = game.Put("tumbler", 12, 42, facing: Facing.South);
        game.Run(0.3);
        game.Senses.Noise(new Cell(13, 37), NoiseKind.Death, null);
        game.Run(1.0);
        Assert.Equal((new Cell(12, 42), Facing.North), (unit.At, unit.Facing));
    }

    [Fact]
    public void 한쪽을_바라보는_동안에는_더_급한_소리에만_고개를_돌린다()
    {
        var game = Stage.Empty();
        var unit = game.Put("tumbler", 12, 42, facing: Facing.South);
        game.Run(0.3);
        game.Senses.Noise(new Cell(12, 40), NoiseKind.Blow, null);
        game.Run(0.5);
        Assert.Equal(Facing.North, unit.Facing);
        game.Senses.Noise(new Cell(14, 42), NoiseKind.Blow, null);
        game.Run(0.5);
        Assert.Equal(Facing.North, unit.Facing);
        game.Senses.Noise(new Cell(10, 42), NoiseKind.Death, null);
        game.Run(0.5);
        Assert.Equal(Facing.West, unit.Facing);
    }

    [Fact]
    public void 방_밖에서_쏘는_적을_피해_숨은_동안에는_소리가_나도_나가지_않는다()
    {
        var game = Stage.Empty();
        for (int y = 40; y <= 44; y++)
            game.CreateStructure(game.Data.Structure("block_wall"), Stage.At(11, y), Facing.South, game.Room("start"), Side.Dungeon);
        var unit = game.Put("tumbler", 10, 40, facing: Facing.South);
        unit.LastAttacker = game.Put("nutcracker", 12, 36, Side.Wild).Freeze();
        unit.LastHurt = game.Time;
        unit.Alert = 10.0;
        game.Senses.Noise(new Cell(13, 40), NoiseKind.Cry, null);
        game.Run(1.5);
        Assert.Equal((new Cell(10, 40), Facing.East), (unit.At, unit.Facing));
    }

    [Fact]
    public void 침입자는_소리에_하던_조사를_멈추고_한_사람만_말한다()
    {
        var game = Stage.Empty();
        // 한눈에 다 볼 수 없는 넓은 방이라 한동안 살펴야 한다.
        var party = game.Send(MissionKind.Explore, ("fugitive", 18, 22), ("clubman", 19, 22));
        game.Run(0.4);
        game.Senses.Noise(new Cell(21, 20), NoiseKind.Cry, null);
        var events = game.Run(0.8);
        Assert.All(party, u => Assert.Equal(IntentKind.Listen, u.Intent.Kind));
        Assert.Single(events.OfType<Said>(), s => s.Topic == SpeechTopic.HeardNoise);
        // 다 들었으면 하던 일로 돌아가고, 곧바로 이어지는 소리는 흘려듣는다.
        game.Run(2.0);
        Assert.All(party, u => Assert.NotEqual(IntentKind.Listen, u.Intent.Kind));
        game.Senses.Noise(new Cell(21, 20), NoiseKind.Cry, null);
        game.Run(0.3);
        Assert.All(party, u => Assert.NotEqual(IntentKind.Listen, u.Intent.Kind));
    }

    [Fact]
    public void 쉬던_무리는_소리가_나면_일어난다()
    {
        var game = Stage.Empty();
        var party = game.Send(MissionKind.Explore, ("fugitive", 9, 43), ("clubman", 10, 44));
        var squad = party[0].Mind!.Squad;
        foreach (var member in party)
            member.Health = member.Base.MaxHealth * 0.4;
        squad.Door = game.Dungeon.Doors.Single(d => d.Joins(game.Room("start")) && d.Joins(game.Room("workyard")));
        squad.Stage = SquadStage.Rest;
        game.Run(1.0);
        Assert.Equal(SquadStage.Rest, squad.Stage);
        game.Senses.Noise(new Cell(12, 41), NoiseKind.Trap, null);
        game.Run(0.5);
        Assert.Equal(SquadStage.Rest, squad.Stage);
        foreach (var member in party)
            member.Awareness.Heard = null;
        game.Senses.Noise(new Cell(10, 41), NoiseKind.Attack, null);
        game.Run(0.5);
        Assert.NotEqual(SquadStage.Rest, squad.Stage);
    }
}
