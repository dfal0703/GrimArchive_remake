using Grim.Core;
using Grim.Core.Commands;
using Grim.Core.Data;
using Grim.Core.Geometry;
using Grim.Core.World;

namespace Grim.Tests;

/// <summary>팝업 설계실의 연구. 기획 문서 '연구와 오브젝트 업그레이드'를 따른다.</summary>
public class ResearchTests
{
    [Fact]
    public void 앞선_연구를_마쳐야_다음_연구를_예약할_수_있다()
    {
        var (game, studio) = Studio();
        Assert.Equal(Refusal.NeedsResearch, game.Laboratory.Check(game.Data.Research["shell_2"]) switch
        {
            // 아직 공개되지 않은 연구는 있는 줄도 모른다.
            Refusal.NotAvailable => Refusal.NeedsResearch,
            var refusal => refusal,
        });
        Assert.Null(game.Do(new ResearchCommand(studio.Id, "shell_1")));
        Assert.NotNull(game.Do(new ResearchCommand(studio.Id, "shell_2")));
        Finish(game, "shell_1");
        Assert.Null(game.Laboratory.Check(game.Data.Research["shell_2"]));
    }

    [Fact]
    public void 먼저_시작한_특화가_반대쪽을_막고_예약해_둔_자원은_풀린다()
    {
        var (game, studio) = Studio();
        Finish(game, "shell_1", "shell_2", "body_1", "body_2");
        Assert.Null(game.Do(new ResearchCommand(studio.Id, "guard")));
        Assert.Null(game.Do(new ResearchCommand(studio.Id, "fury")));
        double available = game.Treasury.Available.Energy;
        Send(game, studio);
        Assert.True(game.RunUntil(() => game.Laboratory.IsFinished(game.Data.Research["guard"]), 300.0));
        game.Run(0.5);
        Assert.False(game.Laboratory.IsFinished(game.Data.Research["fury"]));
        Assert.Equal(Refusal.ChoseOther, game.Laboratory.Check(game.Data.Research["fury"]));
        Assert.Equal(available + game.Data.Research["fury"].Energy, game.Treasury.Available.Energy, 6);
    }

    [Fact]
    public void 그만둔_연구는_자원을_돌려받고_나아간_만큼은_남는다()
    {
        var (game, studio) = Studio();
        var research = game.Data.Research["shell_1"];
        double before = game.Treasury.Available.Energy;
        game.Do(new ResearchCommand(studio.Id, research.Id));
        Send(game, studio);
        Assert.True(game.RunUntil(() => game.Laboratory.Progress(research) > 0.3, 200.0));
        double progress = game.Laboratory.Progress(research);
        Assert.Null(game.Do(new CancelResearchCommand(research.Id)));
        Assert.Equal(before, game.Treasury.Available.Energy, 6);
        Assert.Equal(progress, game.Laboratory.Progress(research), 6);
    }

    [Fact]
    public void 설계실을_잃어도_낸_자원과_나아간_것이_남아_다시_내지_않고_잇는다()
    {
        var (game, studio) = Studio();
        var research = game.Data.Research["shell_1"];
        game.Do(new ResearchCommand(studio.Id, research.Id));
        Send(game, studio);
        game.RunUntil(() => game.Laboratory.Progress(research) > 0.3, 200.0);
        double progress = game.Laboratory.Progress(research);
        game.Laboratory.Abandon(studio);
        Assert.Equal(0.0, game.Laboratory.CostOf(research).Energy);
        Assert.Equal(progress, game.Laboratory.Progress(research), 6);
        Assert.Null(game.Do(new ResearchCommand(studio.Id, research.Id)));
    }

    [Fact]
    public void 순서를_바꾸면_하던_연구는_멈추고_다시_차례가_와도_또_내지_않는다()
    {
        var (game, studio) = Studio();
        var (first, second) = (game.Data.Research["shell_1"], game.Data.Research["body_1"]);
        game.Do(new ResearchCommand(studio.Id, first.Id));
        game.Do(new ResearchCommand(studio.Id, second.Id));
        Send(game, studio);
        Assert.True(game.RunUntil(() => game.Laboratory.Progress(first) > 0.3, 200.0));
        double progress = game.Laboratory.Progress(first);
        double available = game.Treasury.Available.Energy;
        Assert.Null(game.Do(new ReorderResearchCommand(second.Id, 0)));
        Assert.Equal([second, first], studio.Queue);

        Assert.True(game.RunUntil(() => game.Laboratory.IsFinished(second), 400.0));
        Assert.Equal(progress, game.Laboratory.Progress(first), 2);
        Assert.True(game.RunUntil(() => game.Laboratory.IsFinished(first), 400.0));
        // 둘 다 걸 때 묶어 둔 만큼만 냈다.
        Assert.Equal(available, game.Treasury.Available.Energy, 6);
    }

    [Fact]
    public void 먼저_시작한_특화를_뒤로_미루어도_반대쪽은_막혀_있다()
    {
        var (game, studio) = Studio();
        Finish(game, "shell_1", "shell_2", "body_1", "body_2");
        game.Do(new ResearchCommand(studio.Id, "guard"));
        game.Do(new ResearchCommand(studio.Id, "fury"));
        Send(game, studio);
        Assert.True(game.RunUntil(() => game.Laboratory.Progress(game.Data.Research["guard"]) > 0.1, 200.0));
        game.Do(new ReorderResearchCommand("fury", 0));
        game.Run(0.5);
        Assert.Equal([game.Data.Research["guard"]], studio.Queue);
    }

    [Fact]
    public void 줄에_없는_연구나_없는_차례로는_옮길_수_없다()
    {
        var (game, studio) = Studio();
        game.Do(new ResearchCommand(studio.Id, "shell_1"));
        Assert.Equal(Refusal.NotAvailable, game.Do(new ReorderResearchCommand("shell_1", 1)));
        Assert.Equal(Refusal.NotAvailable, game.Do(new ReorderResearchCommand("shell_1", -1)));
        Assert.Equal(Refusal.NotAvailable, game.Do(new ReorderResearchCommand("shell_2", 0)));
    }

    [Fact]
    public void 최대_체력_연구를_마치면_지금_체력도_같은_만큼_오른다()
    {
        var game = Stage.Empty();
        var unit = game.Put("tumbler", 12, 43);
        unit.Health = 50.0;
        double most = unit.Base.MaxHealth;
        Finish(game, "shell_1", "body_1");
        Assert.Equal(most + 20.0, unit.Base.MaxHealth, 6);
        Assert.Equal(70.0, unit.Health, 6);
        // 새로 만드는 유닛에게도 적용한다.
        Assert.Equal(most + 20.0, game.Put("tumbler", 13, 43).Health, 6);
    }

    [Fact]
    public void 설계실에는_한_명만_들어가고_연구를_걸어야_들어간다()
    {
        var (game, studio) = Studio();
        int[] two = [game.Put("tumbler", 21, 14).Id, game.Put("tumbler", 21, 15).Id];
        Assert.Equal(Refusal.NeedsResearch, game.Do(new WorkCommand(two, studio.Id)));
        game.Do(new ResearchCommand(studio.Id, "shell_1"));
        Assert.Null(game.Do(new WorkCommand(two, studio.Id)));
        Assert.True(game.RunUntil(() => studio.Workplace!.Workers.Count == 1, 20.0));
        Assert.Equal(Refusal.FacilityFull, game.Do(new WorkCommand(two, studio.Id)));
    }

    /// <summary>코어를 깨우고 왕궁에 설계실을 세운 판.</summary>
    private static (Game Game, Structure Studio) Studio()
    {
        var game = Stage.Empty().Rich();
        Assert.Null(game.Do(new ActivateCoreCommand()));
        var definition = game.Data.Structure("popup_studio");
        return (game, game.Facilities.Create(definition, Stage.At(18, 11, 2, 2), Facing.South, game.Room("palace"), Side.Dungeon));
    }

    private static void Send(Game game, Structure studio)
    {
        var worker = game.Put("tumbler", 21, 14);
        Assert.Null(game.Do(new WorkCommand([worker.Id], studio.Id)));
    }

    /// <summary>연구를 마친 것으로 한다.</summary>
    internal static void Finish(Game game, params string[] research)
    {
        foreach (string id in research)
            game.Laboratory.Finish(game.Data.Research[id]);
    }
}
