using Grim.Core;
using Grim.Core.Dev;

namespace Grim.Tests;

/// <summary>봇으로 한 판을 처음부터 돌려 본다. 막히거나 겹치거나 멈추는 일이 없는지 본다.</summary>
public class PlayTests
{
    [Fact]
    public void 봇이_네_판_가운데_세_판은_코어를_깨운다()
    {
        // 봇도 가끔은 침공을 막지 못하고 진다. 씨앗 하나하나의 승패보다, 대체로 이길 수 있는 난이도인지를 본다.
        var games = new[] { 1UL, 2UL, 3UL, 4UL }.AsParallel().Select(Play).ToList();
        Assert.True(games.Count(g => g.Core.WasActivated) >= 3, string.Join("\n", games.Select(Describe)));
        foreach (var game in games.Where(g => g.Core.WasActivated))
        {
            Assert.True(game.Invasions.Arrived >= 3, Describe(game));
            Assert.True(game.Archive.DungeonDanger > 0.0, Describe(game));
        }
    }

    private static Game Play(ulong seed)
    {
        var game = new Game(Stage.Data, seed);
        var pilot = new AutoPilot(game);
        for (int i = 0; i < 60 * 1200 && !game.Core.WasActivated && game.Defeat is null; i++)
        {
            pilot.Step();
            game.Step();
            game.TakeEvents();
            if (i % 10 == 0)
                MovementTests.AssertApart(game);
            foreach (var room in game.Dungeon.Rooms)
                Assert.True(room.IsHall || game.Population.Of(room).Total <= room.Definition.Capacity, $"{game.Time:0.0}초 {room.Name}의 정원을 넘었다");
        }
        return game;
    }

    private static string Describe(Game game) =>
        $"씨앗 {game.Seed}: {game.Time:0}초, {game.Dungeon.Rooms.Count(r => r.IsCleared)}방, 침공 {game.Invasions.Arrived}번, {game.Defeat?.ToString() ?? (game.Core.WasActivated ? "코어를 깨움" : "끝나지 않음")}";
}
