using System.Numerics;
using Grim.Adapter.Play;
using Grim.Core;
using Grim.Core.Commands;
using Grim.Core.Units;
using Grim.Core.World;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.UI;

/// <summary>걸려 있는 현장 작업의 목록.</summary>
internal sealed class WorksWindow(Desk desk, Ui ui)
{
    private readonly Scroll _scroll = new();

    private Game Game => desk.Game;

    public void Run()
    {
        if (desk.Window != WindowKind.Works)
            return;
        var area = new Rectangle(460f, 152f, 1000f, 720f);
        ui.Panel("works", area);
        var inner = ui.Window(area, "작업 현황", Slice.HeaderBlue);
        if (ui.CloseButton(area))
            desk.Show(WindowKind.None);
        var sites = Game.Dungeon.Structures.Cast<IWorkSite>().Concat(Game.Dungeon.Doors).Where(s => s.Job is not null).ToList();
        if (sites.Count == 0)
        {
            ui.Label(inner, "걸려 있는 작업이 없습니다.", 25f, Palette.Dim, TextAlign.Center);
            return;
        }
        const float Row = 82f;
        float y = ui.BeginScroll(inner, _scroll, sites.Count * Row);
        foreach (var site in sites)
        {
            One(site, new Rectangle(inner.X, y, inner.Width - 14f, Row - 8f));
            y += Row;
        }
        ui.EndScroll();
    }

    private void One(IWorkSite site, Rectangle row)
    {
        var job = site.Job!;
        int hands = Game.Units.Count(u => u.Order is BuildOrder order && order.Site == site);
        var call = new Rectangle(row.X + row.Width - 272f, row.Y + 18f, 154f, 38f);
        var cancel = new Rectangle(row.X + row.Width - 108f, row.Y + 18f, 94f, 38f);
        bool wantsMore = ui.IsOver(call);
        bool wantsLess = ui.IsOver(cancel);
        if (ui.Row(row) && !wantsMore && !wantsLess)
            desk.Rig.MoveTo(site.Area.Center);

        var room = Game.Dungeon.RoomAt(site.Area.Corner);
        string place = site is Door door ? $"{door.A.Name} – {door.B.Name}" : room?.Name ?? "";
        ui.Label(new Rectangle(row.X + 18f, row.Y + 10f, 250f, 28f), $"{Words.Of(site)} {(site is Door ? Words.Of(job.Kind).Replace("문 ", "") : Words.Of(job.Kind))}", 23f);
        ui.Label(new Rectangle(row.X + 18f, row.Y + 40f, 250f, 24f), place, 19f, Palette.Dim);
        var bar = new Rectangle(row.X + 284f, row.Y + 16f, row.Width - 580f, 20f);
        ui.Bar(bar, (float)job.Progress, Slice.BarBlue);
        // 왜 멈춰 있는지를 구별해 적는다.
        string state = hands == 0 ? "작업자 대기" : job.Started ? $"작업 중 · {hands}명" : $"작업자 이동 중 · {hands}명";
        ui.Label(new Rectangle(bar.X, row.Y + 42f, bar.Width, 24f), state, 19f, hands == 0 ? Palette.Warning : Palette.Dim);
        if (ui.Button(call, "작업자 부르기", hands < 4, size: 20f))
            desk.Do(new AssistCommand([], SiteId.Of(site)));
        if (ui.Button(cancel, "취소", size: 20f))
            desk.Do(new CancelJobCommand(SiteId.Of(site)), GameSounds.Close);
    }
}
