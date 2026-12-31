using System.Numerics;
using Grim.Core.Codex;
using Grim.Core.Data;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.UI;

/// <summary>여러 판에 걸쳐 쌓인 도감. 타이틀에서 본다.</summary>
internal sealed class TitleCodex(Ui ui, GameContext context)
{
    private static readonly string[] Tabs = ["인류", "인류의 야전도감", "장난감 왕국"];

    private readonly HumanTally _humans = context.Save.Codex.Everything();
    private readonly Fieldbook _fieldbook = new(ui, context.Data, context.FieldTexts);
    private readonly Scroll _list = new();
    private readonly Scroll _page = new();
    private readonly Scroll _dungeon = new();
    private UnitDefinition? _human;
    private int _tab;

    /// <summary>닫았으면 참.</summary>
    public bool Run()
    {
        ui.Cover("title_codex", 0.7f);
        var area = Menus.Centered(1400f, 900f);
        var inner = ui.Window(area, "도감");
        bool isClosed = ui.CloseButton(area);
        for (int i = 0; i < Tabs.Length; i++)
        {
            if (ui.Tab(new Rectangle(inner.X + i * 236f, inner.Y - 4f, 230f, 44f), Tabs[i], _tab == i))
                _tab = i;
        }
        var body = new Rectangle(inner.X, inner.Y + 48f, inner.Width, inner.Height - 48f);
        if (_tab == 0)
            Humans(body);
        else if (_tab == 1)
            _fieldbook.Run(body, subject => context.Save.Codex.Field.TryGetValue(subject, out var entry) ? entry : null);
        else
            Dungeon(body);
        return isClosed;
    }

    private void Humans(Rectangle area)
    {
        var known = context.Data.Units.Values.Where(u => u.Side == Side.Human && _humans.Find(u) is not null).ToList();
        if (known.Count == 0)
        {
            Empty(area, "아직 겪어 본 인류가 없습니다.");
            return;
        }
        _human ??= known[0];
        HumanPage.List(ui, known, _human, new Rectangle(area.X, area.Y, 330f, area.Height), _list, isFresh: null, picked =>
        {
            _human = picked;
            _page.Offset = 0f;
        });
        HumanPage.Draw(ui, _human, _humans.Find(_human)!, new Rectangle(area.X + 348f, area.Y, area.Width - 348f, area.Height), _page);
    }

    /// <summary>한 번이라도 만들 수 있게 된 유닛과 시설.</summary>
    private void Dungeon(Rectangle area)
    {
        var unlocked = context.Save.Codex.Unlocked;
        var units = context.Data.Units.Values.Where(u => unlocked.Contains(u.Id)).ToList();
        var structures = context.Data.Structures.Values.Where(s => unlocked.Contains(s.Id)).ToList();
        if (units.Count + structures.Count == 0)
        {
            Empty(area, "아직 얻은 유닛과 시설이 없습니다.");
            return;
        }
        ui.Frame(Slice.Inset, area);
        var body = new Rectangle(area.X + 12f, area.Y + 12f, area.Width - 24f, area.Height - 24f);
        const float UnitHeight = 188f;
        const float StructureHeight = 116f;
        float half = (body.Width - 28f) / 2f;
        float content = (units.Count + 1) / 2 * UnitHeight + (structures.Count + 1) / 2 * StructureHeight + 88f;
        float y = ui.BeginScroll(body, _dungeon, content);
        ui.Label(new Rectangle(body.X + 6f, y, 300f, 36f), "유닛", 25f, Palette.BronzeLight, bold: true);
        y += 40f;
        for (int i = 0; i < units.Count; i++)
            One(units[i], new Rectangle(body.X + i % 2 * (half + 10f), y + i / 2 * UnitHeight, half, UnitHeight - 10f));
        y += (units.Count + 1) / 2 * UnitHeight + 6f;
        ui.Label(new Rectangle(body.X + 6f, y, 300f, 36f), "시설", 25f, Palette.BronzeLight, bold: true);
        y += 40f;
        for (int i = 0; i < structures.Count; i++)
        {
            var row = new Rectangle(body.X + i % 2 * (half + 10f), y + i / 2 * StructureHeight, half, StructureHeight - 10f);
            ui.Frame(Slice.Row, row);
            Icons.Picture(ui, structures[i], new Rectangle(row.X + 12f, row.Y + 11f, 84f, 84f));
            ui.Label(new Rectangle(row.X + 112f, row.Y + 10f, row.Width - 126f, 30f), structures[i].Name, 24f, Palette.Text, bold: true);
            ui.Paragraph(new Vector2(row.X + 112f, row.Y + 44f), row.Width - 130f, structures[i].Description, 19f, Palette.Dim);
        }
        ui.EndScroll();
    }

    private void One(UnitDefinition unit, Rectangle row)
    {
        ui.Frame(Slice.Row, row);
        Icons.Portrait(ui, unit, new Rectangle(row.X + 14f, row.Y + 14f, 110f, 110f));
        float x = row.X + 142f;
        float width = row.Width - 160f;
        ui.Label(new Rectangle(x, row.Y + 12f, width, 32f), unit.Name, 26f, Palette.Text, bold: true);
        ui.Label(new Rectangle(x, row.Y + 14f, width, 28f), Words.Of(unit.Role), 20f, Palette.Dim, TextAlign.Right);
        var stats = unit.Stats;
        ui.Label(new Rectangle(x, row.Y + 48f, width, 26f), $"체력 {stats.Health:0} · 공격력 {stats.Attack:0} · 방어력 {stats.Defense:0} · 이동 {stats.MoveSpeed:0.0}", 20f, Palette.Dim);
        for (int i = 0; i < unit.Skills.Count; i++)
        {
            var skill = unit.Skills[i];
            var slot = new Rectangle(x + i * 62f, row.Y + 84f, 54f, 54f);
            ui.Frame(Slice.Slot, slot);
            if (ui.IsDrawing)
                Icons.Skill(skill, new Vector2(slot.X + 27f, slot.Y + 27f), 16f);
            ui.Hint(slot, () => SelectionPanel.Describe(skill));
        }
        ui.Label(new Rectangle(x, row.Y + 145f, width, 24f), string.Join(" · ", unit.Traits.Select(t => $"{t.Name}: {t.Description}")), 18f, Palette.Dim);
    }

    private void Empty(Rectangle area, string text)
    {
        ui.Frame(Slice.Inset, area);
        ui.Label(area, text, 25f, Palette.Dim, TextAlign.Center);
    }
}
