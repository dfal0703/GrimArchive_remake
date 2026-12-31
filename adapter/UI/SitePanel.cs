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
internal sealed class SitePanel(Desk desk, Ui ui, PanelStack stack)
{
    private static readonly JobKind[] Kinds = [JobKind.RebuildDoor, JobKind.Repair, JobKind.WidenDoor, JobKind.Upgrade, JobKind.Dismantle];

    private Game Game => desk.Game;

    public void Show(IWorkSite site)
    {
        if (site.Job is { } job)
        {
            Follow(site, job);
            return;
        }
        var kinds = Kinds.Where(k => Game.Construction.Check(site, k) is not (Refusal.NotAvailable or Refusal.NotDamaged)).ToArray();
        if (kinds.Length == 0)
            return;
        stack.Skip(4f);
        var row = stack.Take(42f);
        for (int i = 0; i < kinds.Length; i++)
            Offer(site, kinds[i], row.Column(i, kinds.Length, 6f));
    }

    /// <summary>걸려 있는 작업의 진행.</summary>
    private void Follow(IWorkSite site, Job job)
    {
        stack.Divide();
        int hands = Game.Units.BuildersOf(site).Count();
        stack.Gauge(job.Progress * 100.0, 100.0, Slice.BarBlue, $"{Words.Of(job.Kind)} {Words.Percent(job.Progress)}");
        stack.Line("작업자", hands == 0 ? "대기" : $"{hands} / {Construction.MostHands}", hands == 0 ? Palette.Warning : null);
        int clicked = stack.Buttons(
            ("작업자 부르기", hands < Construction.MostHands, () => new Note("작업자 부르기").Add("쉬고 있는 가까운 유닛 하나가 더 옵니다.")),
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
