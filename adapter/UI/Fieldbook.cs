using System.Numerics;
using Grim.Adapter.Play;
using Grim.Core.Data;
using Grim.Core.Humans;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.UI;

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
        var rows = ui.BeginScroll(list.Inset(8f), _list, groups.Sum(g => Head + g.Entries.Count * Row));
        float y = rows.Y;
        foreach (var (name, entries) in groups)
        {
            ui.Label(new Rectangle(rows.X + 8f, y, rows.Width, Head), name, 21f, Palette.BronzeLight, bold: true);
            y += Head;
            foreach (string subject in entries)
            {
                var row = rows with { Y = y, Height = Row - 6f };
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
            Canvas.Gradient(area.Inset(4f), Canvas.Rgb(0xdccbA4), Canvas.Rgb(0xc4ae84));
            Canvas.Frame(area.Inset(14f), 1.5f, faint.WithAlpha(0.5f));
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
        float y = ui.BeginScroll(body, _body, content).Y;
        foreach (string page in pages)
        {
            if (ui.IsDrawing)
                Canvas.Circle(new Vector2(body.X + 14f, y + 16f), 4f, faint);
            y += ui.Paragraph(new Vector2(body.X + 34f, y + 2f), body.Width - 60f, page, 24f, ink) + 26f;
        }
        ui.EndScroll();
    }
}
