using Grim.Core;
using Grim.Core.Dev;

namespace Grim.Tests;

/// <summary>봇으로 한 판을 처음부터 돌려 본다. 막히거나 겹치거나 멈추는 일이 없는지 본다.</summary>
public class PlayTests
{
    [Theory]
    [InlineData(1UL)]
    [InlineData(2UL)]
    [InlineData(3UL)]
    public void 봇이_여섯_방을_얻고_코어를_깨운다(ulong seed)
    {
        var game = new Game(Stage.Data, seed);
        var pilot = new AutoPilot(game);
        for (int i = 0; i < 60 * 1200 && !game.Core.WasActivated; i++)
        {
            pilot.Step();
            game.Step();
            game.TakeEvents();
            Assert.Null(game.Defeat);
            if (i % 10 == 0)
                MovementTests.AssertApart(game);
        }
        Assert.True(game.Core.WasActivated, $"{game.Time:0}초까지 {game.Dungeon.Rooms.Count(r => r.IsCleared)}방을 얻었다");
        Assert.True(game.Invasions.Arrived >= 3);
        Assert.True(game.Archive.DungeonDanger > 0.0);
    }
}
