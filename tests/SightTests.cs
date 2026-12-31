using Grim.Core;
using Grim.Core.Data;
using Grim.Core.Geometry;
using Grim.Core.Units;

namespace Grim.Tests;

/// <summary>보고 듣는 일. 기획 문서 '시야·인지·반응'을 따른다.</summary>
public class SightTests
{
    [Theory]
    [InlineData(0.0, 6.0, 4.0)]
    [InlineData(40.0, 8.0, 6.0)]
    [InlineData(60.0, 9.0, 7.0)]
    [InlineData(100.0, 11.0, 9.0)]
    public void 감지가_20_오를_때마다_한_칸씩_더_보고_알아본다(double sense, double sight, double recognition) =>
        Assert.Equal((sight, recognition), (Senses.SightRange(sense), Senses.RecognitionRange(sense)));

    [Fact]
    public void 앞으로_120도_안만_본다()
    {
        var game = Stage.Empty();
        var viewer = game.Put("tumbler", 23, 20, facing: Facing.North);
        Assert.True(game.Senses.CanSee(viewer, game.Put("tumbler", 23, 16, Side.Wild)));
        Assert.True(game.Senses.CanSee(viewer, game.Put("tumbler", 26, 18, Side.Wild)));
        Assert.False(game.Senses.CanSee(viewer, game.Put("tumbler", 26, 20, Side.Wild)));
        Assert.False(game.Senses.CanSee(viewer, game.Put("tumbler", 23, 23, Side.Wild)));
    }

    [Fact]
    public void 벽과_닫힌_문이_시야를_막는다()
    {
        var game = Stage.Empty();
        var viewer = game.Put("tumbler", 12, 41, facing: Facing.North);
        var target = game.Put("tumbler", 12, 37, Side.Wild);
        Assert.False(game.Senses.CanSee(viewer, target));
        game.Do(new Core.Commands.DoorCommand(game.Dungeon.Doors.First(d => !d.IsPassage).Id, true));
        Assert.True(game.Senses.CanSee(viewer, target));
        game.CreateStructure(game.Data.Structure("block_wall"), Stage.At(12, 38), Facing.South, game.Room("workyard"), Side.Dungeon);
        Assert.False(game.Senses.CanSee(viewer, target));
    }

    [Fact]
    public void 던전_입구의_안팎은_서로_보이지_않는다()
    {
        var game = Stage.Empty();
        var guard = game.Put("signalman", 10, 43, facing: Facing.West).Freeze();
        var intruder = game.Send(MissionKind.Explore, hasLeader: false, ("novice_archer", 6, 43))[0].Freeze();
        intruder.Facing = Facing.East;
        Assert.False(game.Senses.CanSee(guard, intruder));
        Assert.False(game.Senses.CanSee(intruder, guard));
    }
}
