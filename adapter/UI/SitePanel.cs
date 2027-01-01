using Grim.Adapter.Play;
using Grim.Core;
using Grim.Core.Commands;
using Grim.Core.Data;
using Grim.Core.Economy;
using Grim.Core.World;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.UI;

/// <summary>고른 시설이나 문에 걸린 현장 작업과, 걸 수 있는 작업들.</summary>
internal sealed class SitePanel(Desk desk, Ui ui, PanelStack stack, BuildTool build)
{
    private static readonly JobKind[] Kinds = [JobKind.RebuildDoor, JobKind.Repair, JobKind.WidenDoor, JobKind.Upgrade, JobKind.Dismantle];

    private Game Game => desk.Game;

    public void Show(IWorkSite site)
    {
        var mine = site is Structure { Owner: Side.Dungeon, Definition.IsBuildable: true } structure ? structure : null;
        if (mine is { Move: { } move })
        {
            Follow(mine, move);
            return;
        }
        if (site.Job is { } job)
        {
            Follow(site, job);
            // 짓던 시설도 지은 만큼을 지닌 채 옮길 수 있다.
            if (mine is not null && job.Kind == JobKind.Build)
                OfferMove(mine, stack.Take(42f));
            return;
        }
        var kinds = Kinds.Where(k => Game.Construction.Check(site, k) is not (Refusal.NotAvailable or Refusal.NotDamaged)).ToArray();
        int count = kinds.Length + (mine is null ? 0 : 1);
        if (count == 0)
            return;
        stack.Skip(4f);
        var row = stack.Take(42f);
        for (int i = 0; i < kinds.Length; i++)
            Offer(site, kinds[i], row.Column(i, count, 6f));
        if (mine is not null)
            OfferMove(mine, row.Column(count - 1, count, 6f));
    }

    // 옮기기

    private void OfferMove(Structure structure, Rectangle button)
    {
        if (ui.Button(button, "이동", size: 21f, note: () => new Note("이동")
            .Add("분해해서 같은 층의 다른 자리로 나른 뒤 다시 세웁니다. 제자리에서 돌릴 수도 있습니다.")
            .Add("비용은 들지 않습니다. 분해를 시작하면 다시 세울 때까지 시설이 멈춥니다.", Palette.Dim)))
            build.Move(structure);
    }

    /// <summary>옮기는 시설의 사정.</summary>
    private void Follow(Structure structure, Relocation move)
    {
        stack.Divide();
        int hands = Game.Units.BuildersOf(structure).Count();
        if (structure.Job is { } job)
        {
            stack.Gauge(job.Progress * 100.0, 100.0, Slice.BarBlue, Words.StateOf(move) ?? $"{Words.Of(job.Kind)} {Words.Percent(job.Progress)}");
            stack.Line("작업자", hands == 0 ? "대기" : $"{hands} / {Construction.MostHands}", hands == 0 ? Palette.Warning : null);
        }
        if (move.Target is { } target)
            stack.Line("옮길 곳", target.Room.Name);
        if (move.Building is { } building)
            stack.Line("건설", Words.Percent(building.Progress));

        if (structure.IsAway)
        {
            if (stack.Buttons(("다시 세우기", true, () => new Note("다시 세우기").Add("세울 자리를 고르면 쉬고 있는 가까운 유닛이 나릅니다."))) == 0)
                build.Move(structure);
        }
        else
        {
            int clicked = stack.Buttons(("작업자 부르기", hands < Construction.MostHands, Calling), ("목적지 변경", true, null));
            if (clicked == 0)
                desk.Do(new AssistCommand([], SiteId.Of(structure)));
            else if (clicked == 1)
                build.Move(structure);
        }

        (string Text, bool Enabled, Func<Note>? Note) stop = (move.Stage == MoveStage.Raising ? "작업 중단" : "이동 취소",
            !structure.IsAway && (move.Stage != MoveStage.Raising || hands > 0), () => new Note("그만두기").Add(AfterStop(move.Stage)));
        (string Text, bool Enabled, Func<Note>? Note) scrap = ("건설 취소", true, () => new Note("건설 취소").Add("짓던 시설을 없애고 낸 비용을 돌려받습니다."));
        int ended = move.Building is not null ? stack.Buttons(stop, scrap) : structure.IsAway ? -1 : stack.Buttons(stop);
        if (ended >= 0)
            desk.Do(new CancelJobCommand(SiteId.Of(structure), Scrap: ended == 1), GameSounds.Close);
    }

    private static string AfterStop(MoveStage stage) => stage switch
    {
        MoveStage.TakingApart => "시설을 제자리에 그대로 둡니다.",
        MoveStage.Packed => "분해한 시설을 바닥에 내려놓습니다. 나중에 자리를 정해 다시 세울 수 있습니다.",
        _ => "작업자만 물러납니다. 세우던 만큼 남아 있어 이어서 세울 수 있습니다.",
    };

    private static Note Calling() => new Note("작업자 부르기").Add("쉬고 있는 가까운 유닛 하나가 더 옵니다.");

    // 현장 작업

    /// <summary>걸려 있는 작업의 진행.</summary>
    private void Follow(IWorkSite site, Job job)
    {
        stack.Divide();
        int hands = Game.Units.BuildersOf(site).Count();
        stack.Gauge(job.Progress * 100.0, 100.0, Slice.BarBlue, $"{Words.Of(job.Kind)} {Words.Percent(job.Progress)}");
        stack.Line("작업자", hands == 0 ? "대기" : $"{hands} / {Construction.MostHands}", hands == 0 ? Palette.Warning : null);
        int clicked = stack.Buttons(
            ("작업자 부르기", hands < Construction.MostHands, Calling),
            ("취소", true, null));
        if (clicked == 0)
            desk.Do(new AssistCommand([], SiteId.Of(site)));
        else if (clicked == 1)
            desk.Do(new CancelJobCommand(SiteId.Of(site)), GameSounds.Close);
    }

    /// <summary>작업 하나를 거는 단추.</summary>
    public void Offer(IWorkSite site, JobKind kind, Rectangle button)
    {
        string name = Words.Of(kind);
        var refusal = Game.Construction.Check(site, kind);
        var cost = Game.Construction.CostOf(site, kind);
        bool isAble = refusal is null && Game.Treasury.CanAfford(cost);
        if (!ui.Button(button, name, isAble, size: 21f, note: () => new Note(name).Add(cost, Game.Treasury).Add(Explain(kind)).Add(refusal is { } why ? Words.Of(why) : "", Palette.Danger)))
            return;
        // 유닛을 골라 두지 않았으므로 가까이에서 쉬는 유닛이 간다.
        desk.Do(new JobCommand(SiteId.Of(site), kind, []));
    }

    private string Explain(JobKind kind) => kind switch
    {
        JobKind.Dismantle => "작업을 시작하면 시설이 멈춥니다. 끝나면 비용의 일부를 돌려받습니다.",
        JobKind.WidenDoor => "양쪽으로 한 칸씩 넓어집니다. 큰 유닛이 지나다닐 수 있습니다.",
        JobKind.Restore => Game.Core.Shard is null ? "수복하는 동안 공격받으면 다시 부서집니다." : "코어 잔해를 써서 비용이 절반으로 줄었습니다.",
        _ => "",
    };
}
