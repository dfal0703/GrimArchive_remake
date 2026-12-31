using System.Numerics;
using Grim.Adapter.Play;
using Grim.Core.Codex;
using Grim.Core.Data;
using Grim.Core.Units;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.UI;

/// <summary>플레이어가 직접 확인한 인류의 도감. 겪어 본 만큼만 적혀 있다.</summary>
internal sealed class CodexWindow(Desk desk, Ui ui)
{
    private readonly Scroll _list = new();
    private readonly Scroll _page = new();
    private UnitDefinition? _chosen;

    /// <summary>새로 열렸는데 아직 보지 않은 글이 있는지.</summary>
    public bool HasNews => desk.Session.Codex.Fresh.Count > 0;

    public void Run()
    {
        if (desk.Window != WindowKind.Codex)
            return;
        var area = ResearchWindow.Area;
        ui.Panel("codex", area);
        var inner = ui.Window(area, "인류 도감");
        if (ui.CloseButton(area))
            desk.Show(WindowKind.None);
        var codex = desk.Session.Codex;
        var known = desk.Data.Units.Values.Where(u => u.Side == Side.Human && codex.Find(u) is not null).ToList();
        if (known.Count == 0)
        {
            ui.Label(inner, "아직 겪어 본 인류가 없습니다.", 25f, Palette.Dim, TextAlign.Center);
            return;
        }
        _chosen ??= known[0];
        HumanPage.List(ui, known, _chosen, new Rectangle(inner.X, inner.Y, 330f, inner.Height), _list, u => codex.Fresh.Contains(u.Id), picked =>
        {
            _chosen = picked;
            _page.Offset = 0f;
        });
        // 보고 있는 쪽은 더 이상 새 소식이 아니다.
        codex.Fresh.Remove(_chosen.Id);
        HumanPage.Draw(ui, _chosen, codex.Find(_chosen)!, new Rectangle(inner.X + 348f, inner.Y, inner.Width - 348f, inner.Height), _page);
    }
}

/// <summary>인류 도감의 목록과 한 쪽. 게임 안의 도감과 타이틀의 누적 도감이 같이 쓴다.</summary>
internal static class HumanPage
{
    /// <param name="isFresh">새로 열린 글이 있는지. 점으로 알린다</param>
    public static void List(Ui ui, IReadOnlyList<UnitDefinition> units, UnitDefinition chosen, Rectangle area, Scroll scroll, Func<UnitDefinition, bool>? isFresh, Action<UnitDefinition> pick)
    {
        const float Row = 66f;
        ui.Frame(Slice.Inset, area);
        var rows = new Rectangle(area.X + 8f, area.Y + 8f, area.Width - 16f, area.Height - 16f);
        float content = units.Count * Row;
        float y = ui.BeginScroll(rows, scroll, content);
        foreach (var unit in units)
        {
            var row = new Rectangle(rows.X, y, rows.Width - (content > rows.Height ? 14f : 0f), Row - 6f);
            y += Row;
            if (ui.Row(row, selected: unit == chosen))
                pick(unit);
            if (ui.IsDrawing)
            {
                ui.Sprites.Sheet($"units/{unit.Look.Sheet}").Draw("idle", new Vector2(row.X + 34f, row.Y + 57f), 58f, mirrored: true);
                if (isFresh?.Invoke(unit) == true)
                    Canvas.Circle(new Vector2(row.X + row.Width - 14f, row.Y + 14f), 5f, Palette.Warning);
            }
            ui.Label(new Rectangle(row.X + 72f, row.Y, row.Width - 90f, row.Height), unit.Name, 22f, unit == chosen ? Palette.BronzeLight : Palette.Text);
        }
        ui.EndScroll();
    }

    public static void Draw(Ui ui, UnitDefinition unit, HumanRecord record, Rectangle area, Scroll scroll)
    {
        bool showsStats = record.ShowsStats();
        ui.Frame(Slice.Inset, area);
        const float Portrait = 250f;
        var picture = new Rectangle(area.X + 20f, area.Y + 20f, Portrait, Portrait);
        Icons.Portrait(ui, unit, picture);
        float x = picture.X + Portrait + 28f;
        float width = area.X + area.Width - x - 24f;
        ui.Label(new Rectangle(x, area.Y + 20f, width, 40f), unit.Name, 34f, Palette.BronzeLight, bold: true);
        ui.Label(new Rectangle(x, area.Y + 64f, width, 26f), $"치른 전투 {record.Battles} · 처치 {record.Kills}", 21f, Palette.Dim);
        if (showsStats)
            Stats(ui, unit.Stats, new Rectangle(x, area.Y + 100f, width, 170f));
        else
            ui.Label(new Rectangle(x, area.Y + 150f, width, 40f), "???", 30f, Palette.Off);

        var body = new Rectangle(area.X + 20f, area.Y + Portrait + 44f, area.Width - 40f, area.Height - Portrait - 64f);
        // 아직 겪지 못한 기술은 몇 가지가 더 있는지도 알리지 않는다.
        var skills = unit.Skills.Where(record.Shows).ToList();
        float content = skills.Count * 92f + (showsStats ? unit.Traits.Count * 66f : 0f);
        float y = ui.BeginScroll(body, scroll, content);
        foreach (var skill in skills)
        {
            var row = new Rectangle(body.X, y, body.Width - 16f, 84f);
            y += 92f;
            ui.Frame(Slice.Row, row);
            ui.Frame(Slice.Slot, new Rectangle(row.X + 12f, row.Y + 14f, 56f, 56f));
            if (ui.IsDrawing)
                Icons.Skill(skill, new Vector2(row.X + 40f, row.Y + 42f), 17f);
            ui.Label(new Rectangle(row.X + 84f, row.Y + 12f, row.Width - 100f, 28f), skill.Name, 23f, Palette.Text, bold: true);
            ui.Label(new Rectangle(row.X + 84f, row.Y + 44f, row.Width - 100f, 26f), skill.Description, 20f, Palette.Dim);
        }
        foreach (var trait in showsStats ? unit.Traits : [])
        {
            var row = new Rectangle(body.X, y, body.Width - 16f, 58f);
            y += 66f;
            ui.Frame(Slice.Row, row);
            ui.Label(new Rectangle(row.X + 18f, row.Y, 200f, row.Height), $"◆ {trait.Name}", 21f, Palette.BronzeLight);
            ui.Label(new Rectangle(row.X + 220f, row.Y, row.Width - 236f, row.Height), trait.Description, 20f, Palette.Dim);
        }
        ui.EndScroll();
    }

    private static void Stats(Ui ui, StatBlock stats, Rectangle area)
    {
        (string Name, string Value)[] cells =
        [
            ("체력", $"{stats.Health:0}"), ("이동 속도", $"{stats.MoveSpeed:0.0}"),
            ("공격력", $"{stats.Attack:0}"), ("공격 속도", $"{stats.AttackSpeed:0}"),
            ("방어력", $"{stats.Defense:0}"), ("반응", $"{stats.Reaction:0}"),
            ("마력", $"{stats.Magic:0}"), ("치명타", $"{stats.Critical:0}%"),
            ("마법 방어", $"{stats.MagicDefense:0}"), ("마나", $"{stats.Mana:0}"),
        ];
        float half = (area.Width - 40f) / 2f;
        for (int i = 0; i < cells.Length; i++)
        {
            var cell = new Rectangle(area.X + i % 2 * (half + 40f), area.Y + i / 2 * 34f, half, 30f);
            ui.Label(cell, cells[i].Name, 22f, Palette.Dim);
            ui.Label(cell, cells[i].Value, 22f, Palette.Text, TextAlign.Right);
        }
    }
}
