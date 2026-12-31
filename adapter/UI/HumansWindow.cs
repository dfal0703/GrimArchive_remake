using System.Numerics;
using Grim.Adapter.Play;
using Grim.Core;
using Grim.Core.Commands;
using Grim.Core.Data;
using Grim.Core.Humans;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.UI;

/// <summary>인류 진영 창. 인류가 무엇을 알고 무엇을 꾸미는지, 연구한 만큼만 엿본다.</summary>
internal sealed class HumansWindow(Desk desk, Ui ui)
{
    private enum Page
    {
        Fieldbook,
        Map,
        Dispatch,
        Disruption,
    }

    private static readonly (Page Page, string Name, HumanInsight Insight)[] Pages =
    [
        (Page.Fieldbook, "야전도감", HumanInsight.Fieldbook),
        (Page.Map, "인류 지도", HumanInsight.Map),
        (Page.Dispatch, "출정 정보", HumanInsight.Dispatch),
        (Page.Disruption, "인류 방해", HumanInsight.DelayRaid),
    ];

    private readonly Fieldbook _fieldbook = new(desk, ui);
    private readonly HumanMap _map = new(desk, ui);
    private Page _page;

    private Game Game => desk.Game;

    public void Run()
    {
        if (desk.Window != WindowKind.Humans)
            return;
        var area = ResearchWindow.Area;
        ui.Panel("humans", area);
        var inner = ui.Window(area, "인류");
        if (ui.CloseButton(area))
            desk.Show(WindowKind.None);

        const float TabWidth = 206f;
        for (int i = 0; i < Pages.Length; i++)
        {
            if (ui.Tab(new Rectangle(inner.X + i * (TabWidth + 6f), inner.Y - 4f, TabWidth, 44f), Pages[i].Name, Pages[i].Page == _page))
                _page = Pages[i].Page;
        }
        var body = new Rectangle(inner.X, inner.Y + 48f, inner.Width, inner.Height - 48f);
        var current = Pages[(int)_page];
        if (!Game.Laboratory.Has(current.Insight))
        {
            ui.Frame(Slice.Inset, body);
            ui.Label(body, $"‘{ResearchFor(current.Insight).Name}’ 연구가 필요합니다.", 25f, Palette.Dim, TextAlign.Center);
            return;
        }
        switch (_page)
        {
            case Page.Fieldbook:
                _fieldbook.Run(body);
                break;
            case Page.Map:
                _map.Run(body);
                break;
            case Page.Dispatch:
                Dispatch(body);
                break;
            default:
                Disrupt(body);
                break;
        }
    }

    private ResearchDefinition ResearchFor(HumanInsight insight) =>
        Game.Data.Research.Values.First(r => r.Effects.Any(e => e is InsightResearch found && found.Insight == insight));

    // 출정 정보

    private void Dispatch(Rectangle area)
    {
        ui.Frame(Slice.Inset, area);
        var invasions = Game.Invasions;
        ui.Label(new Rectangle(area.X + 24f, area.Y + 16f, area.Width - 48f, 36f), $"{invasions.Arrived + 1}차 침공 · 도착까지 {Words.Clock(invasions.Countdown)}", 27f, Palette.BronzeLight, bold: true);
        if (invasions.Next.Count == 0)
        {
            ui.Label(area, "아직 출정할 파티가 정해지지 않았습니다.", 25f, Palette.Dim, TextAlign.Center);
            return;
        }
        const float Height = 176f;
        float y = area.Y + 66f;
        foreach (var plan in invasions.Next)
        {
            var row = new Rectangle(area.X + 16f, y, area.Width - 32f, Height);
            y += Height + 12f;
            ui.Frame(Slice.Row, row);
            ui.Label(new Rectangle(row.X + 20f, row.Y + 12f, 400f, 32f), plan.Name, 26f, bold: true);
            ui.Label(new Rectangle(row.X + row.Width - 420f, row.Y + 12f, 400f, 32f), Words.Of(plan.Mission, plan.Quarry), 24f, Palette.Warning, TextAlign.Right);
            for (int i = 0; i < plan.Members.Count; i++)
            {
                var member = plan.Members[i];
                var slot = new Rectangle(row.X + 20f + i * 138f, row.Y + 52f, 84f, 84f);
                Icons.Portrait(ui, member, slot);
                ui.Label(new Rectangle(slot.X - 20f, slot.Y + 88f, 124f, 24f), member.Name, 19f, Palette.Text, TextAlign.Center);
            }
        }
    }

    // 방해

    private void Disrupt(Rectangle area)
    {
        ui.Frame(Slice.Inset, area);
        var invasions = Game.Invasions;
        var tuning = Game.Tuning.Humans;
        ui.Label(new Rectangle(area.X + 24f, area.Y + 16f, area.Width - 48f, 36f), $"{invasions.Arrived + 1}차 침공 · 도착까지 {Words.Clock(invasions.Countdown)}", 27f, Palette.BronzeLight, bold: true);
        ui.Label(new Rectangle(area.X + 24f, area.Y + 54f, area.Width - 48f, 28f), "침공마다 한 가지만 걸 수 있습니다.", 22f, Palette.Dim);
        (HumanInsight Way, string Effect)[] ways =
        [
            (HumanInsight.DelayRaid, $"도착이 {tuning.DelaySeconds:0}초 늦어집니다."),
            (HumanInsight.WeakenRaid, $"최대 체력이 {tuning.WeakenRatio * 100.0:0}% 줄어든 채로 옵니다."),
            (HumanInsight.UnsettleRaid, "정신력이 크게 떨어진 채로 옵니다."),
        ];
        float width = (area.Width - 32f - 2f * 16f) / 3f;
        for (int i = 0; i < ways.Length; i++)
        {
            var (way, effect) = ways[i];
            var card = new Rectangle(area.X + 16f + i * (width + 16f), area.Y + 104f, width, 240f);
            bool isChosen = invasions.Disruption == way;
            ui.Frame(isChosen ? Slice.RowSelected : Slice.Row, card);
            ui.Label(new Rectangle(card.X, card.Y + 26f, card.Width, 34f), Words.Of(way), 28f, isChosen ? Palette.BronzeLight : Palette.Text, TextAlign.Center, bold: true);
            ui.Paragraph(new Vector2(card.X + 28f, card.Y + 84f), card.Width - 56f, effect, 22f, Palette.Dim);
            if (isChosen)
                ui.Label(new Rectangle(card.X, card.Y + 176f, card.Width, 40f), "걸어 두었습니다", 23f, Palette.Good, TextAlign.Center);
            else if (ui.Button(new Rectangle(card.X + 50f, card.Y + 176f, card.Width - 100f, 46f), "방해하기", invasions.CheckDisrupt(way) is null))
                desk.Do(new DisruptCommand(way));
        }
    }
}

/// <summary>인류의 야전도감. 살아 돌아간 사람이 전한 것만 실린다.</summary>
internal sealed class Fieldbook(Desk desk, Ui ui)
{
    private readonly Scroll _list = new();
    private readonly Scroll _body = new();
    private string? _chosen;

    private GameData Data => desk.Data;
    private HumanArchive Archive => desk.Game.Archive;
    private IReadOnlyDictionary<string, FieldText> Texts => desk.Context.FieldTexts;

    public void Run(Rectangle area)
    {
        var groups = new (string Name, IEnumerable<string> Subjects)[]
        {
            ("몬스터", Data.Units.Values.Where(u => u is { Side: Side.Wild, Structure: false }).Select(u => u.Id)),
            ("함정", Data.Structures.Values.Where(s => s.IsTrap).Select(s => s.Id)),
            ("시설", Data.Units.Values.Where(u => u.Structure).Select(u => u.Id).Concat(Data.Structures.Values.Where(s => !s.IsTrap).Select(s => s.Id))),
        }
        .Select(g => (g.Name, Entries: g.Subjects.Where(s => Texts.ContainsKey(s) && Archive.IsRegistered(s)).ToList()))
        .Where(g => g.Entries.Count > 0).ToList();
        if (groups.Count == 0)
        {
            ui.Frame(Slice.Inset, area);
            ui.Label(area, "아직 살아 돌아간 사람의 보고가 없습니다.", 25f, Palette.Dim, TextAlign.Center);
            return;
        }
        if (_chosen is null || !groups.Any(g => g.Entries.Contains(_chosen)))
            _chosen = groups[0].Entries[0];

        const float Row = 62f;
        const float Head = 36f;
        var list = new Rectangle(area.X, area.Y, 330f, area.Height);
        ui.Frame(Slice.Inset, list);
        var rows = new Rectangle(list.X + 8f, list.Y + 8f, list.Width - 16f, list.Height - 16f);
        float content = groups.Sum(g => Head + g.Entries.Count * Row);
        float y = ui.BeginScroll(rows, _list, content);
        foreach (var (name, entries) in groups)
        {
            ui.Label(new Rectangle(rows.X + 8f, y, rows.Width, Head), name, 21f, Palette.BronzeLight, bold: true);
            y += Head;
            foreach (string subject in entries)
            {
                var row = new Rectangle(rows.X, y, rows.Width - (content > rows.Height ? 14f : 0f), Row - 6f);
                y += Row;
                if (ui.Row(row, selected: subject == _chosen))
                {
                    _chosen = subject;
                    _body.Offset = 0f;
                }
                Picture(subject, new Rectangle(row.X + 6f, row.Y + 4f, 48f, 48f));
                ui.Label(new Rectangle(row.X + 66f, row.Y, row.Width - 76f, row.Height), NameOf(subject), 22f, subject == _chosen ? Palette.BronzeLight : Palette.Text);
            }
        }
        ui.EndScroll();
        Sheet(_chosen, new Rectangle(area.X + 348f, area.Y, area.Width - 348f, area.Height));
    }

    /// <summary>이름을 듣지 못한 것은 그림만 실린다.</summary>
    private string NameOf(string subject) =>
        !Archive.IsNamed(subject) ? "???" : Data.Units.TryGetValue(subject, out var unit) ? unit.Name : Data.Structures[subject].Name;

    private void Picture(string subject, Rectangle slot)
    {
        if (Data.Units.TryGetValue(subject, out var unit))
            Icons.Portrait(ui, unit, slot);
        else
            Icons.Picture(ui, Data.Structures[subject], slot);
    }

    private void Sheet(string subject, Rectangle area)
    {
        // 인류가 적은 책이라 돌이 아니라 낡은 종이 위에 쓴다.
        var ink = Canvas.Rgb(0x2e2118);
        var faint = Canvas.Rgb(0x6d5842);
        if (ui.IsDrawing)
        {
            Canvas.Rect(area, Canvas.Rgb(0x4a3826));
            Canvas.Gradient(new Rectangle(area.X + 4f, area.Y + 4f, area.Width - 8f, area.Height - 8f), Canvas.Rgb(0xdccbA4), Canvas.Rgb(0xc4ae84));
            Canvas.Frame(new Rectangle(area.X + 14f, area.Y + 14f, area.Width - 28f, area.Height - 28f), 1.5f, faint.WithAlpha(0.5f));
        }
        const float Size = 220f;
        Picture(subject, new Rectangle(area.X + 34f, area.Y + 34f, Size, Size));
        float x = area.X + Size + 64f;
        float width = area.X + area.Width - x - 34f;
        ui.Label(new Rectangle(x, area.Y + 34f, width, 44f), NameOf(subject), 36f, ink, bold: true);
        ui.Paragraph(new Vector2(x, area.Y + 92f), width, Texts[subject].Feature, 24f, ink);

        var body = new Rectangle(area.X + 34f, area.Y + Size + 62f, area.Width - 68f, area.Height - Size - 92f);
        if (ui.IsDrawing)
            Canvas.Line(new Vector2(body.X, body.Y - 12f), new Vector2(body.X + body.Width, body.Y - 12f), 1.5f, faint.WithAlpha(0.6f));
        var pages = Texts[subject].Pages.Take(Archive.PagesOf(subject)).ToList();
        float content = pages.Sum(p => Canvas.Wrap(p, 24f, body.Width - 60f).Count * 30f + 26f);
        float y = ui.BeginScroll(body, _body, content);
        foreach (string page in pages)
        {
            if (ui.IsDrawing)
                Canvas.Circle(new Vector2(body.X + 14f, y + 16f), 4f, faint);
            y += ui.Paragraph(new Vector2(body.X + 34f, y + 2f), body.Width - 60f, page, 24f, ink) + 26f;
        }
        ui.EndScroll();
    }
}
