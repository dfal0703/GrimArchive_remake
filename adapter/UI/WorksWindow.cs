using Grim.Adapter.Play;
using Grim.Core;
using Grim.Core.Commands;
using Grim.Core.Economy;
using Grim.Core.World;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.UI;

/// <summary>걸려 있는 현장 작업의 목록. 분해해서 바닥에 둔 시설도 잊지 않게 함께 적는다.</summary>
internal sealed class WorksWindow(Desk desk, Ui ui)
{
    private readonly Scroll _scroll = new();

    private Game Game => desk.Game;

    public void Run()
    {
        if (Windows.Open(desk, ui, WindowKind.Works, new Rectangle(460f, 152f, 1000f, 720f), "작업 현황", Slice.HeaderBlue) is not { } inner)
            return;
        var sites = Game.Dungeon.Structures.Cast<IWorkSite>().Concat(Game.Dungeon.Doors).Where(s => s is { Job: not null } or Structure { IsAway: true }).ToList();
        if (sites.Count == 0)
        {
            ui.Label(inner, "걸려 있는 작업이 없습니다.", 25f, Palette.Dim, TextAlign.Center);
            return;
        }
        const float Row = 82f;
        float y = ui.BeginScroll(inner, _scroll, sites.Count * Row).Y;
        foreach (var site in sites)
        {
            One(site, new Rectangle(inner.X, y, inner.Width - 14f, Row - 8f));
            y += Row;
        }
        ui.EndScroll();
    }

    private void One(IWorkSite site, Rectangle row)
    {
        var structure = site as Structure;
        if (site.Job is not { } job)
        {
            Away(structure!, row);
            return;
        }
        int hands = Game.Units.BuildersOf(site).Count();
        var call = new Rectangle(row.X + row.Width - 272f, row.Y + 18f, 154f, 38f);
        var cancel = new Rectangle(row.X + row.Width - 108f, row.Y + 18f, 94f, 38f);
        bool wantsMore = ui.IsOver(call);
        bool wantsLess = ui.IsOver(cancel);
        if (ui.Row(row) && !wantsMore && !wantsLess)
            desk.Rig.MoveTo(site.Area.Center);

        var room = Game.Dungeon.RoomAt(site.Area.Corner);
        string place = site is Door door ? $"{door.A.Name} – {door.B.Name}" : room?.Name ?? "";
        ui.Label(new Rectangle(row.X + 18f, row.Y + 10f, 250f, 28f), $"{Words.Of(site)} {(site is Door ? Words.Of(job.Kind).Replace("문 ", "") : structure?.Move is null ? Words.Of(job.Kind) : "이동")}", 23f);
        ui.Label(new Rectangle(row.X + 18f, row.Y + 40f, 250f, 24f), place, 19f, Palette.Dim);
        var bar = new Rectangle(row.X + 284f, row.Y + 16f, row.Width - 580f, 20f);
        ui.Bar(bar, (float)job.Progress, Slice.BarBlue);
        // 왜 멈춰 있는지를 구별해 적는다.
        string state = hands == 0 ? "작업자 대기"
            : structure?.Move is { } move ? $"{Words.StateOf(move) ?? (job.Started ? $"{Words.Of(job.Kind)} 중" : "작업자 이동 중")} · {hands}명"
            : job.Started ? $"작업 중 · {hands}명" : $"작업자 이동 중 · {hands}명";
        ui.Label(new Rectangle(bar.X, row.Y + 42f, bar.Width, 24f), state, 19f, hands == 0 ? Palette.Warning : Palette.Dim);
        if (ui.Button(call, "작업자 부르기", hands < Construction.MostHands, size: 20f))
            desk.Do(new AssistCommand([], SiteId.Of(site)));
        if (ui.Button(cancel, "취소", size: 20f))
            desk.Do(new CancelJobCommand(SiteId.Of(site)), GameSounds.Close);
    }

    /// <summary>분해해서 바닥에 두기만 한 시설. 누르면 그것을 골라, 패널에서 세울 자리를 정할 수 있게 한다.</summary>
    private void Away(Structure structure, Rectangle row)
    {
        if (ui.Row(row, note: () => new Note(structure.Name).Add("누르면 고릅니다. 패널에서 다시 세울 자리를 정할 수 있습니다.", Palette.Dim)))
        {
            desk.Show(WindowKind.None);
            desk.Selection.Pick(structure);
            desk.Rig.MoveTo(structure.Move!.Pack!.At!.Value.Center);
            return;
        }
        ui.Label(new Rectangle(row.X + 18f, row.Y + 10f, 250f, 28f), $"분해한 {structure.Name}", 23f);
        ui.Label(new Rectangle(row.X + 18f, row.Y + 40f, 250f, 24f), structure.Room.Name, 19f, Palette.Dim);
        ui.Label(new Rectangle(row.X + 284f, row.Y, row.Width - 300f, row.Height), "바닥에 놓임 · 세울 자리를 정하지 않음", 19f, Palette.Warning);
    }
}
