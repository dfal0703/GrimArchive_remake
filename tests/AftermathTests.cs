using Grim.Core;
using Grim.Core.Commands;
using Grim.Core.Data;
using Grim.Core.Humans;
using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Tests;

/// <summary>싸움이 끝난 뒤. 기획 문서 '행동경로 03'의 전투 종료 후와 '파티 임무'의 운반을 따른다.</summary>
public class AftermathTests
{
    /// <summary>상대가 언제 쓰러지든, 다음에 생각할 때 싸움이 끝난 것을 안다. 생각하는 때는 여섯 스텝마다 온다.</summary>
    public static TheoryData<int> Moments => [.. Enumerable.Range(0, 6)];

    [Theory]
    [MemberData(nameof(Moments))]
    public void 상대가_쓰러지면_몬스터는_10초_동안_경계한다(int steps)
    {
        var game = Stage.Empty();
        var guard = game.Put("tumbler", 11, 43);
        var intruder = game.Send(MissionKind.Hide, hasLeader: false, ("fugitive", 13, 43))[0].Freeze();
        Assert.True(game.RunUntil(() => guard.Target == intruder, 5.0));
        game.Run(steps * Game.StepSeconds);
        game.Fighting.HurtBy(intruder, 1e9);
        Assert.True(game.RunUntil(() => guard.Alert > 0.0, 2.0));
        Assert.Equal(game.Tuning.Monsters.AlertSeconds, guard.Alert, 0.02);
        Assert.Null(guard.Target);
    }

    [Theory]
    [MemberData(nameof(Moments))]
    public void 상대가_쓰러지면_인류는_5초_동안_경계하고_그동안_리더는_다음_일을_정하지_않는다(int steps)
    {
        var game = Stage.Empty();
        var party = game.Send(MissionKind.Explore, ("squire", 11, 43), ("escort", 11, 44));
        var guard = game.Put("tumbler", 13, 43).Freeze();
        Assert.True(game.RunUntil(() => party.All(u => u.Target == guard), 5.0));
        game.Run(steps * Game.StepSeconds);
        game.Fighting.HurtBy(guard, 1e9);
        Assert.True(game.RunUntil(() => party.All(u => u.Alert > 0.0), 2.0));
        Assert.Equal(game.Tuning.Humans.AlertSeconds, party.Max(u => u.Alert), 0.02);
        double elapsed = party[0].Mind!.Squad.Elapsed;
        game.Run(game.Tuning.Humans.AlertSeconds - 0.5);
        Assert.Equal(elapsed, party[0].Mind!.Squad.Elapsed);
    }

    [Theory]
    [InlineData(SquadStage.Act)]
    [InlineData(SquadStage.Gather)]
    [InlineData(SquadStage.Breach)]
    [InlineData(SquadStage.Leave)]
    public void 싸우느라_내려놓은_짐은_다시_들고_방을_떠난다(SquadStage stage)
    {
        var game = Stage.Empty();
        var start = game.Room("start");
        var party = game.Send(MissionKind.Occupy, ("squire", 11, 43), ("escort", 12, 44));
        var (bearer, squad) = (party[0], party[0].Mind!.Squad);
        // 방을 다 둘러본 뒤라 리더는 곧바로 다음 방으로 가려고 한다.
        foreach (var cell in start.Area.Cells())
            bearer.Mind!.See(game.Dungeon.Index(cell));
        squad.Elapsed = 2.0;
        squad.Door = game.Dungeon.Doors[0];
        squad.Patience = game.Tuning.Humans.GatherSeconds;
        squad.Stage = stage;
        var device = Assert.Single(bearer.Load);

        var guard = game.Put("tumbler", 14, 43).Freeze();
        Assert.True(game.RunUntil(() => device.At is not null, 5.0));
        game.Fighting.HurtBy(guard, 1e9);
        Assert.True(game.RunUntil(() => bearer.Load.Contains(device) || squad.Room != start, 30.0));
        Assert.Contains(device, bearer.Load);
        Assert.Equal(start, bearer.Room);
    }

    [Fact]
    public void 시설에서_일하던_유닛은_침입자가_오면_나와서_싸우고_끝난_뒤에_다시_들어간다()
    {
        var game = Stage.Empty();
        var carousel = game.Dungeon.Structures.Single(s => s.Definition.Id == "carousel");
        var worker = game.Put("tumbler", 12, 36);
        Assert.Null(game.Do(new WorkCommand([worker.Id], carousel.Id)));
        Assert.True(game.RunUntil(() => worker.Inside == carousel, 10.0));

        var intruder = game.Send(MissionKind.Hide, hasLeader: false, ("fugitive", 14, 38))[0].Freeze();
        Assert.True(game.RunUntil(() => worker.Inside is null, 1.0));
        // 침입자가 있는 동안에는 다시 들어가지 않는다. 드나들기만 되풀이하면 서로 한 대도 치지 못한다.
        while (intruder.IsAlive)
        {
            game.Step();
            Assert.Null(worker.Inside);
            Assert.True(game.Time < 60.0);
        }
        Assert.True(game.RunUntil(() => worker.Alert > 0.0, 2.0));
        Assert.True(game.RunUntil(() => worker.Inside == carousel, game.Tuning.Monsters.AlertSeconds + 5.0));
    }

    [Fact]
    public void 짐을_든_사람이_쓰러지면_동료가_그_짐을_든다()
    {
        var game = Stage.Empty();
        var party = game.Send(MissionKind.Occupy, ("squire", 11, 43), ("escort", 12, 44), ("clubman", 10, 44));
        var device = Assert.Single(party[0].Load);
        game.Fighting.HurtBy(party[0], 1e9);
        Assert.True(game.RunUntil(() => party.Any(u => u.IsAlive && u.Load.Contains(device)), 20.0));
    }
}
