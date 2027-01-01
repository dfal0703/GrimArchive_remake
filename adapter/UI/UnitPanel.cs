using System.Numerics;
using Grim.Adapter.Play;
using Grim.Core.Combat;
using Grim.Core.Commands;
using Grim.Core.Data;
using Grim.Core.Units;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.UI;

/// <summary>고른 유닛의 사정과, 내릴 수 있는 명령.</summary>
internal sealed class UnitPanel(Desk desk, Ui ui, PanelStack stack, PlacementTool placement)
{
    public void One(Unit unit)
    {
        bool isOurs = unit.Side == Side.Dungeon;
        stack.Title(unit.Name, isOurs);
        bool isOpen = !unit.IsHuman || desk.Session.Codex.Find(unit.Definition)?.ShowsStats() == true;

        string role = isOpen ? $"{Words.Of(unit.Side)} · {Words.Of(unit.Definition.Role)}" : Words.Of(unit.Side);
        Icons.Portrait(ui, unit.Definition, stack.Head(
            unit.Summoner is null ? role : $"{role} · 소환", isOurs ? Words.Of(unit.Intent) : unit.Room.Name, isOurs ? Words.Whereabouts(unit) : ""));

        stack.Gauge(unit.Health, unit.Base.MaxHealth, Slice.BarRed, isOpen ? null : Words.Percent(unit.HealthRatio));
        if (unit.Base.MaxMana > 0.0 && isOpen)
            stack.Gauge(unit.Mana, unit.Base.MaxMana, Slice.BarBlue);
        if (unit.IsHuman)
            stack.Line("정신력", Words.Of(unit.Mood), unit.Mood <= MoraleStage.Fear ? Palette.Danger : unit.Mood >= MoraleStage.Steady ? Palette.Good : Palette.Text);
        if (unit.Mind is { } mind && mind.DirectivesAt(desk.Game.Time).ToList() is { Count: > 0 } directives)
            stack.Line("리더의 명령", string.Join(", ", directives.Select(Words.Of)), Palette.Warning);
        if (unit.Lifetime is { } left)
            stack.Line("남은 시간", $"{left:0}초");
        Statuses(unit);
        if (isOpen)
            Stats(unit);
        Skills(unit);
        if (isOpen)
            Traits(unit.Definition.Traits);
        if (unit.Load.Count > 0)
            stack.Line("들고 있는 것", string.Join(", ", unit.Load.GroupBy(Words.Of).Select(g => g.Count() > 1 ? $"{g.Key} {g.Count()}" : g.Key)));
        if (unit.IsCommandable)
            Commands([unit]);
    }

    private void Statuses(Unit unit)
    {
        if (unit.Statuses.Count == 0)
            return;
        var row = stack.Take(30f);
        float x = row.X;
        foreach (var status in unit.Statuses.Take(9))
        {
            var spot = new Rectangle(x, row.Y, 30f, 30f);
            x += 38f;
            if (ui.IsDrawing)
                Icons.Status(status.Kind, spot.Center, 15f, (float)(status.Remaining / Math.Max(0.01, status.Duration)));
            ui.Hint(spot, () => new Note(Words.Of(status.Kind)).Add($"{status.Remaining:0.0}초 남음", Palette.Dim));
        }
    }

    private void Stats(Unit unit)
    {
        var now = unit.Stats;
        var usual = UnitStats.Of(unit.Definition.Stats);
        (string Name, double Now, double Usual, string Format)[] cells =
        [
            ("공격력", now.Attack, usual.Attack, "0"),
            ("방어력", now.Defense, usual.Defense, "0"),
            ("마력", now.Magic, usual.Magic, "0"),
            ("마법 방어", now.MagicDefense, usual.MagicDefense, "0"),
            ("공격 속도", now.AttackSpeed, usual.AttackSpeed, "0"),
            ("이동 속도", now.MoveSpeed, usual.MoveSpeed, "0.0"),
            ("반응", now.Reaction, usual.Reaction, "0"),
            ("치명타", now.Critical, usual.Critical, "0'%'"),
        ];
        for (int i = 0; i < cells.Length; i += 2)
        {
            var row = stack.Take(23f, 3f);
            for (int side = 0; side < 2; side++)
            {
                var (name, value, normal, format) = cells[i + side];
                var cell = row.Column(side, 2, 24f);
                ui.Label(cell, name, 19f, Palette.Dim);
                // 평소보다 오르거나 내린 값은 색으로 알린다.
                var color = value > normal * 1.005 ? Palette.Good : value < normal * 0.995 ? Palette.Danger : Palette.Text;
                ui.Label(cell, value.ToString(format), 19f, color, TextAlign.Right);
            }
        }
        stack.Skip(6f);
    }

    private void Skills(Unit unit)
    {
        const float Slot = 52f;
        var skills = unit.Definition.Skills;
        // 겪어 보지 않은 인류의 기술은 있는지조차 알리지 않는다.
        var record = unit.IsHuman ? desk.Session.Codex.Find(unit.Definition) : null;
        var shown = Enumerable.Range(0, skills.Count).Where(i => !unit.IsHuman || record?.Shows(skills[i]) == true).ToList();
        if (shown.Count == 0)
            return;
        var row = stack.Take(Slot);
        for (int at = 0; at < shown.Count; at++)
        {
            int i = shown[at];
            var skill = skills[i];
            var box = new Rectangle(row.X + (Slot + 8f) * at, row.Y, Slot, Slot);
            ui.Frame(Slice.Slot, box);
            double wait = unit.Cooldowns[i];
            if (ui.IsDrawing)
            {
                Icons.Skill(skill, box.Center, 16f, wait <= 0.0);
                if (wait > 0.0 && skill.Cooldown > 0.0)
                {
                    float left = (float)Math.Clamp(wait / skill.Cooldown, 0.0, 1.0);
                    Canvas.Rect(box.X + 5f, box.Y + 5f + (Slot - 10f) * (1f - left), Slot - 10f, (Slot - 10f) * left, Color.Black.WithAlpha(0.5f));
                    if (skill.Kind != SkillKind.Basic)
                        Canvas.OutlinedText($"{Math.Ceiling(wait):0}", box.Center - new Vector2(0f, 12f), 24f, Palette.Text, Color.Black, TextAlign.Center);
                }
            }
            ui.Hint(box, () => Describe(skill));
        }
    }

    private static Note Describe(SkillDefinition skill)
    {
        var note = new Note(skill.Name).Add(skill.Description);
        var facts = new List<string> { $"준비 {skill.Windup / 1000.0:0.##}초" };
        if (skill.Cooldown > 0.0)
            facts.Add($"재사용 {skill.Cooldown:0.#}초");
        if (skill.Range > 1)
            facts.Add($"사거리 {skill.Range}칸");
        if (skill.Mana > 0.0)
            facts.Add($"마나 {skill.Mana:0}");
        return note.Add(string.Join(" · ", facts), Palette.Dim, 19f);
    }

    private void Traits(IReadOnlyList<TraitDefinition> traits)
    {
        if (traits.Count == 0)
            return;
        foreach (var trait in traits)
        {
            var row = stack.Take(25f, 3f);
            ui.Label(row, $"◆ {trait.Name}", 20f, Palette.BronzeLight);
            ui.Hint(row, () => new Note(trait.Name).Add(trait.Description));
        }
        stack.Skip(5f);
    }

    public void Many(IReadOnlyList<Unit> units)
    {
        stack.Title($"유닛 {units.Count}", units.All(u => u.Side == Side.Dungeon));
        const float Slot = 64f;
        const int Columns = 5;
        int rows = (units.Count + Columns - 1) / Columns;
        var grid = stack.Take(rows * (Slot + 14f));
        for (int i = 0; i < units.Count; i++)
        {
            var unit = units[i];
            var box = new Rectangle(grid.X + i % Columns * (Slot + 9f), grid.Y + i / Columns * (Slot + 14f), Slot, Slot);
            Icons.Portrait(ui, unit.Definition, box);
            ui.Bar(new Rectangle(box.X, box.Y + Slot, Slot, 9f), (float)unit.HealthRatio, Slice.BarRed);
            ui.Hint(box, () => new Note(unit.Name).Add($"체력 {Words.Whole(unit.Health)} / {Words.Whole(unit.Base.MaxHealth)}").Add(Words.Of(unit.Intent), Palette.Dim));
            if (ui.Clicked(box))
            {
                if (desk.Host.Input.Shift)
                    desk.Selection.Toggle(unit);
                else
                    desk.Selection.Pick([unit]);
                return;
            }
        }
        var able = units.Where(u => u.IsCommandable).ToList();
        if (able.Count > 0)
            Commands(able);
    }

    private void Commands(IReadOnlyList<Unit> units)
    {
        int clicked = stack.Buttons(
            ("정지", true, () => new Note("정지").Add("하던 일을 그만두고 그 자리에 섭니다.").Add("X", Palette.Dim)),
            ("방어 배치", true, () => new Note("방어 배치").Add("지킬 자리를 정합니다.").Add("Q", Palette.Dim)));
        if (clicked == 0)
            desk.Do(new StopCommand([.. units.Select(u => u.Id)]));
        else if (clicked == 1)
            placement.Enter();
    }
}
