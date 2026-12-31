using System.Numerics;
using Grim.Adapter.Play;
using Grim.Adapter.View;
using Grim.Core;
using Grim.Core.Combat;
using Grim.Core.Commands;
using Grim.Core.Data;
using Grim.Core.Units;
using Grim.Core.World;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.UI;

/// <summary>고른 것의 사정과, 거기에 시킬 수 있는 일.</summary>
internal sealed class SelectionPanel(Desk desk, Ui ui, PlacementTool placement)
{
    private const float Width = 392f;
    private const float Pad = 18f;
    private const float Top = 84f + MiniMap.Size + 34f;

    private readonly Scroll _scroll = new();
    private float _height = 300f;
    private float _y;
    private float _x;

    private Game Game => desk.Game;
    private float Inner => Width - Pad * 2f;

    public void Run()
    {
        var selection = desk.Selection;
        if (selection.IsEmpty || desk.Tool == ToolKind.Placement)
            return;
        var area = new Rectangle(Canvas.Width - Hud.Margin - Width, Top, Width, _height);
        ui.Panel("selection", area);
        ui.Frame(Slice.Panel, area);
        _x = area.X + Pad;
        _y = area.Y + 6f;
        switch (selection)
        {
            case { Units: [var unit] }:
                One(unit);
                break;
            case { Units.Count: > 1 }:
                Many(selection.Units);
                break;
            case { Structure: { } structure }:
                Building(structure);
                break;
            case { Door: { } door }:
                Doorway(door);
                break;
            case { Item: { } item }:
                Thing(item);
                break;
        }
        // 이번에 쌓은 높이로 다음 틀을 그린다. 누르는 차례가 늘 그리는 차례보다 먼저라 어긋나지 않는다.
        if (!ui.IsDrawing)
            _height = _y - area.Y + Pad;
    }

    // 쌓기

    /// <summary>아래로 한 덩이를 차지한다.</summary>
    private Rectangle Take(float height, float gap = 8f)
    {
        var area = new Rectangle(_x, _y, Inner, height);
        _y += height + gap;
        return area;
    }

    private void Title(string text, bool isOurs)
    {
        var bar = new Rectangle(_x - Pad + 6f, _y, Width - 12f, 44f);
        ui.Frame(isOurs ? Slice.HeaderBlue : Slice.Header, bar);
        ui.Label(new Rectangle(bar.X + 16f, bar.Y, bar.Width - 32f, bar.Height), text, 26f, Palette.Text, bold: true);
        _y += 56f;
    }

    private void Line(string name, string value, Color? color = null)
    {
        var area = Take(24f, 4f);
        ui.Label(area, name, 21f, Palette.Dim);
        ui.Label(area, value, 21f, color ?? Palette.Text, TextAlign.Right);
    }

    private void Text(string text, Color? color = null) => _y += ui.Paragraph(new Vector2(_x, _y), Inner, text, 20f, color ?? Palette.Dim) + 6f;

    private void Divide()
    {
        if (ui.IsDrawing)
            ui.Theme.DrawDivider(new Vector2(_x, _y), Inner);
        _y += 18f;
    }

    private void Heading(string text) => ui.Label(Take(26f, 6f), text, 22f, Palette.BronzeLight, bold: true);

    private void Gauge(double now, double most, Slice fill, string? text = null)
    {
        var bar = Take(24f);
        ui.Bar(bar, (float)(now / Math.Max(1.0, most)), fill);
        ui.Label(bar, text ?? $"{Words.Whole(now)} / {Words.Whole(most)}", 18f, Palette.Text, TextAlign.Center);
    }

    /// <summary>한 줄에 나란한 단추들. 누른 것의 번호를 돌려준다.</summary>
    private int Buttons(params (string Text, bool Enabled, Func<Note>? Note)[] buttons)
    {
        var row = Take(42f);
        float width = (row.Width - 6f * (buttons.Length - 1)) / buttons.Length;
        int clicked = -1;
        for (int i = 0; i < buttons.Length; i++)
        {
            if (ui.Button(new Rectangle(row.X + (width + 6f) * i, row.Y, width, row.Height), buttons[i].Text, buttons[i].Enabled, size: 22f, note: buttons[i].Note))
                clicked = i;
        }
        return clicked;
    }

    // 유닛

    private void One(Unit unit)
    {
        Title(unit.Name, unit.Side == Side.Dungeon);
        bool isOpen = !unit.IsHuman || desk.Session.Codex.Find(unit.Definition)?.ShowsStats() == true;

        var top = Take(92f);
        Icons.Portrait(ui, unit.Definition, new Rectangle(top.X, top.Y, 92f, 92f));
        var side = new Rectangle(top.X + 104f, top.Y, top.Width - 104f, 26f);
        string role = isOpen ? $"{Words.Of(unit.Side)} · {Words.Of(unit.Definition.Role)}" : Words.Of(unit.Side);
        ui.Label(side, unit.Summoner is null ? role : $"{role} · 소환", 20f, Palette.Dim);
        ui.Label(side with { Y = top.Y + 30f }, unit.Side == Side.Dungeon ? Words.Of(unit.Intent.Kind) : unit.Room.Name, 23f);
        ui.Label(side with { Y = top.Y + 60f }, unit.Side == Side.Dungeon ? unit.Room.Name : "", 20f, Palette.Dim);

        Gauge(unit.Health, unit.Base.MaxHealth, Slice.BarRed, isOpen ? null : Words.Percent(unit.HealthRatio));
        if (unit.Base.MaxMana > 0.0 && isOpen)
            Gauge(unit.Mana, unit.Base.MaxMana, Slice.BarBlue);
        if (unit.IsHuman)
        {
            var stage = Morale.StageOf(unit.Morale);
            Line("정신력", Words.Of(stage), stage <= MoraleStage.Fear ? Palette.Danger : stage >= MoraleStage.Steady ? Palette.Good : Palette.Text);
        }
        if (unit.Lifetime is { } left)
            Line("남은 시간", $"{left:0}초");
        Statuses(unit);
        if (isOpen)
            Stats(unit);
        Skills(unit);
        Traits(unit, isOpen);
        if (unit.Load.Count > 0)
            Line("들고 있는 것", string.Join(", ", unit.Load.GroupBy(Words.Of).Select(g => g.Count() > 1 ? $"{g.Key} {g.Count()}" : g.Key)));
        if (unit.IsCommandable)
            Commands([unit]);
    }

    private void Statuses(Unit unit)
    {
        if (unit.Statuses.Count == 0)
            return;
        var row = Take(30f);
        float x = row.X;
        foreach (var status in unit.Statuses.Take(9))
        {
            var spot = new Rectangle(x, row.Y, 30f, 30f);
            x += 38f;
            if (ui.IsDrawing)
                Icons.Status(status.Kind, new Vector2(spot.X + 15f, spot.Y + 15f), 15f, (float)(status.Remaining / Math.Max(0.01, status.Duration)));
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
        float half = (Inner - 24f) / 2f;
        for (int i = 0; i < cells.Length; i += 2)
        {
            var row = Take(23f, 3f);
            for (int side = 0; side < 2; side++)
            {
                var (name, value, normal, format) = cells[i + side];
                var cell = new Rectangle(row.X + (half + 24f) * side, row.Y, half, row.Height);
                ui.Label(cell, name, 19f, Palette.Dim);
                // 평소보다 오르거나 내린 값은 색으로 알린다.
                var color = value > normal * 1.005 ? Palette.Good : value < normal * 0.995 ? Palette.Danger : Palette.Text;
                ui.Label(cell, value.ToString(format), 19f, color, TextAlign.Right);
            }
        }
        _y += 6f;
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
        var row = Take(Slot);
        for (int at = 0; at < shown.Count; at++)
        {
            int i = shown[at];
            var skill = skills[i];
            var box = new Rectangle(row.X + (Slot + 8f) * at, row.Y, Slot, Slot);
            ui.Frame(Slice.Slot, box);
            var center = new Vector2(box.X + Slot / 2f, box.Y + Slot / 2f);
            double wait = unit.Cooldowns[i];
            if (ui.IsDrawing)
            {
                Icons.Skill(skill, center, 16f, wait <= 0.0);
                if (wait > 0.0 && skill.Cooldown > 0.0)
                {
                    float left = (float)Math.Clamp(wait / skill.Cooldown, 0.0, 1.0);
                    Canvas.Rect(box.X + 5f, box.Y + 5f + (Slot - 10f) * (1f - left), Slot - 10f, (Slot - 10f) * left, Color.Black.WithAlpha(0.5f));
                    if (skill.Kind != SkillKind.Basic)
                        Canvas.OutlinedText($"{Math.Ceiling(wait):0}", new Vector2(center.X, center.Y - 12f), 24f, Palette.Text, Color.Black, TextAlign.Center);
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

    private void Traits(Unit unit, bool isOpen)
    {
        if (!isOpen || unit.Definition.Traits.Count == 0)
            return;
        foreach (var trait in unit.Definition.Traits)
        {
            var row = Take(25f, 3f);
            ui.Label(row, $"◆ {trait.Name}", 20f, Palette.BronzeLight);
            ui.Hint(row, () => new Note(trait.Name).Add(trait.Description));
        }
        _y += 5f;
    }

    private void Many(IReadOnlyList<Unit> units)
    {
        Title($"유닛 {units.Count}", units.All(u => u.Side == Side.Dungeon));
        const float Slot = 64f;
        const int Columns = 5;
        int rows = (units.Count + Columns - 1) / Columns;
        var grid = Take(rows * (Slot + 14f));
        for (int i = 0; i < units.Count; i++)
        {
            var unit = units[i];
            var box = new Rectangle(grid.X + i % Columns * (Slot + 9f), grid.Y + i / Columns * (Slot + 14f), Slot, Slot);
            Icons.Portrait(ui, unit.Definition, box);
            ui.Bar(new Rectangle(box.X, box.Y + Slot, Slot, 9f), (float)unit.HealthRatio, Slice.BarRed);
            ui.Hint(box, () => new Note(unit.Name).Add($"체력 {Words.Whole(unit.Health)} / {Words.Whole(unit.Base.MaxHealth)}").Add(Words.Of(unit.Intent.Kind), Palette.Dim));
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
        int clicked = Buttons(
            ("정지", true, () => new Note("정지").Add("하던 일을 그만두고 그 자리에 섭니다.").Add("X", Palette.Dim)),
            ("방어 배치", true, () => new Note("방어 배치").Add("지킬 자리를 정합니다.").Add("Q", Palette.Dim)));
        if (clicked == 0)
            desk.Do(new StopCommand([.. units.Select(u => u.Id)]));
        else if (clicked == 1)
            placement.Enter();
    }

    // 시설

    private void Building(Structure structure)
    {
        var definition = structure.Definition;
        bool isOurs = structure.Owner == Side.Dungeon;
        Title(structure.IsUpgraded ? $"{structure.Name} +1" : structure.Name, isOurs);

        var top = Take(92f);
        Icons.Picture(ui, definition, new Rectangle(top.X, top.Y, 92f, 92f));
        var side = new Rectangle(top.X + 104f, top.Y, top.Width - 104f, 26f);
        ui.Label(side, isOurs || definition.Kind == StructureKind.Stairs ? Words.Of(definition.Kind) : $"{Words.Of(structure.Owner)} · {Words.Of(definition.Kind)}", 20f, Palette.Dim);
        ui.Label(side with { Y = top.Y + 30f }, StateOf(structure), 23f);
        ui.Label(side with { Y = top.Y + 60f }, structure.Room.Name, 20f, Palette.Dim);

        if (definition.Kind is not (StructureKind.Stairs or StructureKind.Relic) && structure.IsBuilt && !definition.IsTrap)
        {
            double health = structure.Turret?.Health ?? structure.Health;
            double most = structure.Turret?.Base.MaxHealth ?? structure.MaxHealth;
            Gauge(health, most, Slice.BarRed);
        }
        Text(definition.Description);
        if (structure.IsBuilt && isOurs && structure.Efficiency < 0.995 && (structure.Line ?? structure.Workplace ?? (object?)structure.Refinery) is not null)
            Line("가동 효율", Words.Percent(structure.Efficiency), Palette.Warning);

        if (isOurs && structure.IsBuilt)
        {
            if (structure.Line is not null)
                Production(structure);
            if (structure.Refinery is not null)
                Refining(structure);
            if (definition.Kind == StructureKind.Research)
                Studying(structure);
            if (structure.Workplace is not null)
                Workers(structure);
            if (definition.Kind == StructureKind.Core)
                CoreWork(structure);
        }
        SiteWork(structure);
    }

    private string StateOf(Structure structure)
    {
        if (structure.Job is { } job)
            return job.Started ? $"{Words.Of(job.Kind)} 중" : $"{Words.Of(job.Kind)} 예정";
        if (structure.Definition.Kind == StructureKind.Core)
            return Words.Of(Game.Core.State);
        if (structure.Definition.Kind == StructureKind.Stairs)
            return Game.Core.WasActivated ? "열림" : "닫힘";
        if (structure.Definition.IsTrap)
            return structure.Rearm > 0.0 ? $"재장전 {structure.Rearm:0}초" : "작동 준비";
        if (structure.Owner != Side.Dungeon || structure.Definition.Kind is StructureKind.Wall or StructureKind.Relic)
            return "";
        if (!Game.Core.LetsFacilitiesRun)
            return "코어 수복 대기";
        return desk.Stage.Structures.IsRunning(structure) || structure.Definition.Kind == StructureKind.Tower ? "가동 중" : "대기";
    }

    private void Production(Structure structure)
    {
        var line = structure.Line!;
        Divide();
        // 단추의 자리는 예약이 늘어도 그대로다. 같은 곳을 이어 눌러 여러 기를 예약할 수 있다.
        const float Card = 82f;
        var units = Game.Industry.UnlockedUnits.ToList();
        int rows = (units.Count + 3) / 4;
        var grid = Take(rows * (Card + 8f), 2f);
        for (int i = 0; i < units.Count; i++)
        {
            var unit = units[i];
            var box = new Rectangle(grid.X + i % 4 * (Card + 9f), grid.Y + i / 4 * (Card + 8f), Card, Card);
            var cost = Game.Industry.CostOf(unit);
            bool isAble = Game.Treasury.CanAfford(cost);
            if (ui.Press(box, isAble, note: () => DescribeProduct(unit, cost)))
                // Shift를 누른 채면 다섯 기를 한꺼번에 예약한다.
                desk.Do(new QueueUnitCommand(structure.Id, unit.Id, desk.Host.Input.Shift ? 5 : 1), GameSounds.Select);
            if (!ui.IsDrawing)
                continue;
            ui.Sprites.Sheet($"units/{unit.Look.Sheet}").Draw("idle", new Vector2(box.X + Card / 2f, box.Y + 60f), 58f, mirrored: true, isAble ? Color.White : Canvas.Rgb(0x807888));
            Canvas.Text(Words.Whole(cost.Energy), new Vector2(box.X + Card / 2f, box.Y + 59f), 18f, isAble ? Palette.Energy : Palette.Danger, TextAlign.Center);
        }

        if (line.Current is { } current)
        {
            var row = Take(52f);
            Icons.Portrait(ui, current, new Rectangle(row.X, row.Y, 52f, 52f));
            var bar = new Rectangle(row.X + 62f, row.Y + 27f, row.Width - 110f, 20f);
            ui.Label(new Rectangle(bar.X, row.Y, bar.Width, 24f), line.IsStuck ? $"{current.Name} · 공간 부족" : current.Name, 20f, line.IsStuck ? Palette.Warning : Palette.Text);
            ui.Bar(bar, (float)line.Progress, Slice.BarBronze);
            if (Cross(new Rectangle(row.X + row.Width - 40f, row.Y + 6f, 40f, 40f), "생산 취소"))
                desk.Do(new DequeueUnitCommand(structure.Id, -1), GameSounds.Close);
        }
        if (line.Orders.Count > 0)
        {
            var row = Take(50f);
            for (int i = 0; i < Math.Min(6, line.Orders.Count); i++)
            {
                var order = line.Orders[i];
                var box = new Rectangle(row.X + i * 58f, row.Y, 50f, 50f);
                Icons.Portrait(ui, order.Unit, box);
                if (ui.IsDrawing && order.Left > 1)
                    Canvas.OutlinedText($"{order.Left}", new Vector2(box.X + 47f, box.Y + 27f), 21f, Palette.Text, Color.Black, TextAlign.Right);
                ui.Hint(box, () => new Note(order.Unit.Name).Add("누르면 예약을 하나 취소합니다.", Palette.Dim));
                if (ui.Clicked(box))
                {
                    desk.Do(new DequeueUnitCommand(structure.Id, i), GameSounds.Close);
                    return;
                }
            }
        }
    }

    private Note DescribeProduct(UnitDefinition unit, Cost cost)
    {
        var note = new Note(unit.Name).Add(Words.Of(unit.Role), Palette.Dim).Add(cost, Game.Treasury).Add($"생산 시간 {unit.Production!.Seconds:0}초", Palette.Dim);
        var stats = unit.Stats;
        note.Add($"체력 {stats.Health:0} · 공격력 {stats.Attack:0} · 방어력 {stats.Defense:0}", Palette.Text, 19f);
        foreach (var skill in unit.Skills.Where(s => s.Kind != SkillKind.Basic))
            note.Add($"{skill.Name}: {skill.Description}", Palette.Dim, 19f);
        return note;
    }

    /// <summary>가위표 단추.</summary>
    private bool Cross(Rectangle area, string name)
    {
        bool clicked = ui.Press(area, note: () => new Note(name));
        if (ui.IsDrawing)
        {
            var center = new Vector2(area.X + area.Width / 2f, area.Y + area.Height / 2f);
            Canvas.Line(center + new Vector2(-7f, -7f), center + new Vector2(7f, 7f), 3.5f, Palette.Text);
            Canvas.Line(center + new Vector2(7f, -7f), center + new Vector2(-7f, 7f), 3.5f, Palette.Text);
        }
        return clicked;
    }

    private void Refining(Structure structure)
    {
        var refinery = structure.Refinery!;
        Divide();
        Line("보관", $"{refinery.Used:0.##} / {refinery.Capacity}");
        if (refinery.Stored.Count == 0)
            return;
        var first = refinery.Stored[0];
        var value = Game.Industry.ValueOf(first);
        ui.Label(Take(24f, 4f), Words.Of(first), 20f);
        var bar = Take(20f);
        ui.Bar(bar, (float)refinery.Progress, Slice.BarBronze);
        Line("정제하면", value.Shards >= 0.5 ? $"생명 에너지 {Words.Whole(value.Energy, false)} · 영혼 파편 {Words.Whole(value.Shards, false)}" : $"생명 에너지 {Words.Whole(value.Energy, false)}");
    }

    private void Studying(Structure structure)
    {
        Divide();
        if (structure.Queue.Count > 0)
        {
            var research = structure.Queue[0];
            ui.Label(Take(24f, 4f), research.Name, 21f);
            ui.Bar(Take(20f), (float)Game.Laboratory.Progress(research), Slice.BarBlue);
            if (structure.Queue.Count > 1)
                Line("다음 연구", structure.Queue[1].Name);
        }
        if (Buttons(("연구 고르기", true, null)) == 0)
            desk.Show(WindowKind.Research);
    }

    /// <summary>안에서 일하는 유닛과, 보낼 수 있는 유닛의 명단.</summary>
    private void Workers(Structure structure)
    {
        var workplace = structure.Workplace!;
        Divide();
        var coming = Game.Units.Where(u => u.Order is WorkOrder order && order.Structure == structure).ToList();
        Heading(structure.Definition.Kind == StructureKind.Resource ? $"자원 생산 {workplace.Workers.Count}/{workplace.Capacity}" : $"작업자 {workplace.Workers.Count}/{workplace.Capacity}");
        if (structure.Definition.Resource is { } resource)
        {
            ui.Bar(Take(18f), (float)workplace.Progress, Slice.BarBronze);
            Line("한 번에", $"생명 에너지 {resource.Amount * structure.Efficiency * (1.0 + Game.Laboratory.Bonus(OperationKind.ResourceOutput)):0}");
        }
        foreach (var unit in coming)
        {
            if (Roster(unit, workplace.Workers.Contains(unit) ? "작업 중" : "가는 중", "나오게 한다"))
                desk.Do(new StopCommand([unit.Id]));
        }
        if (coming.Count >= workplace.Capacity)
            return;
        var idle = Game.Units
            .Where(u => u.IsCommandable && u.IsPresent && u.Order is null && u.Target is null)
            .OrderByDescending(u => u.Room == structure.Room).ThenBy(u => u.Room.Index).ThenBy(u => u.Id)
            .ToList();
        const float Row = 46f;
        float content = idle.Count * Row;
        // 아래에 남을 단추들까지 화면 안에 들어오게 목록의 높이를 맞춘다.
        float room = Canvas.Height - Hud.Margin - Pad - 60f - _y;
        var list = Take(Math.Clamp(content, 0f, Math.Clamp(room, Row, Row * 4f)));
        float y = ui.BeginScroll(list, _scroll, content);
        foreach (var unit in idle)
        {
            if (Roster(unit, unit.Room.Name, "들여보낸다", new Rectangle(list.X, y, list.Width - (content > list.Height ? 14f : 0f), Row - 4f)))
                desk.Do(new WorkCommand([unit.Id], structure.Id));
            y += Row;
        }
        ui.EndScroll();
    }

    private bool Roster(Unit unit, string state, string use, Rectangle? place = null)
    {
        var row = place ?? Take(42f, 4f);
        bool clicked = ui.Row(row, note: () => new Note(unit.Name).Add($"누르면 {use}.", Palette.Dim));
        if (ui.IsDrawing)
            ui.Sprites.Sheet($"units/{unit.Definition.Look.Sheet}").Draw("idle", new Vector2(row.X + 24f, row.Y + 39f), 40f, mirrored: true);
        ui.Label(new Rectangle(row.X + 50f, row.Y, row.Width - 170f, row.Height), unit.Name, 20f);
        ui.Label(new Rectangle(row.X + row.Width - 118f, row.Y, 108f, row.Height), state, 18f, Palette.Dim, TextAlign.Right);
        return clicked;
    }

    private void CoreWork(Structure heart)
    {
        var core = Game.Core;
        if (core.State == CoreState.Dormant)
        {
            var refusal = core.CheckActivate();
            if (ui.Button(Take(52f), "완전 활성화", refusal is null, active: refusal is null, size: 25f, note: () => new Note("코어 완전 활성화")
                .Add("다음 층으로 가는 길과 연구가 열립니다. 이때부터 인류가 코어를 노립니다.")
                .Add(refusal is { } why ? Words.Of(why) : "", Palette.Danger)))
                desk.Do(new ActivateCoreCommand());
        }
        else if (core.State == CoreState.Broken)
        {
            if (core.Attached > 0.0)
                Gauge(core.Attached * 100.0, 100.0, Slice.BarRed, $"부산물 장치 결합 {Words.Percent(core.Attached)}");
            if (heart.Job is null)
                Job(heart, JobKind.Restore, "수복", 52f);
        }
    }

    // 현장 작업

    private void SiteWork(IWorkSite site)
    {
        if (site.Job is { } job)
        {
            Divide();
            int hands = Game.Units.Count(u => u.Order is BuildOrder order && order.Site == site);
            Gauge(job.Progress * 100.0, 100.0, Slice.BarBlue, $"{Words.Of(job.Kind)} {Words.Percent(job.Progress)}");
            Line("작업자", hands == 0 ? "대기" : $"{hands} / 4", hands == 0 ? Palette.Warning : null);
            int clicked = Buttons(("작업자 부르기", hands < 4, () => new Note("작업자 부르기").Add("쉬고 있는 가까운 유닛 하나가 더 옵니다.")), ("취소", true, null));
            if (clicked == 0)
                desk.Do(new AssistCommand([], SiteId.Of(site)));
            else if (clicked == 1)
                desk.Do(new CancelJobCommand(SiteId.Of(site)), GameSounds.Close);
            return;
        }
        var kinds = ((JobKind[])[JobKind.RebuildDoor, JobKind.Repair, JobKind.WidenDoor, JobKind.Upgrade, JobKind.Dismantle])
            .Where(k => Game.Construction.Check(site, k) is not (Core.Commands.Refusal.NotAvailable or Core.Commands.Refusal.NotDamaged))
            .ToArray();
        if (kinds.Length == 0)
            return;
        _y += 4f;
        var row = Take(42f);
        float width = (row.Width - 6f * (kinds.Length - 1)) / kinds.Length;
        for (int i = 0; i < kinds.Length; i++)
            Job(site, kinds[i], Words.Of(kinds[i]), row.Height, new Rectangle(row.X + (width + 6f) * i, row.Y, width, row.Height));
    }

    private void Job(IWorkSite site, JobKind kind, string text, float height, Rectangle? place = null)
    {
        var refusal = Game.Construction.Check(site, kind);
        var cost = Game.Construction.CostOf(site, kind);
        bool isAble = refusal is null && Game.Treasury.CanAfford(cost);
        if (!ui.Button(place ?? Take(height), text, isAble, size: 21f, note: () => new Note(text).Add(cost, Game.Treasury).Add(Explain(kind)).Add(refusal is { } why ? Words.Of(why) : "", Palette.Danger)))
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

    // 문과 물건

    private void Doorway(Door door)
    {
        bool isOurs = door is { IsStanding: true, Owner: Side.Dungeon };
        Title(door.IsWidened ? "넓은 문" : "문", isOurs);
        ui.Label(Take(26f), $"{door.A.Name} – {door.B.Name}", 21f, Palette.Dim);
        ui.Label(Take(28f), !door.IsStanding ? "부서짐" : door.IsOpen ? "열림" : "닫힘", 24f, door.IsStanding ? Palette.Text : Palette.Danger);
        if (door.IsStanding)
        {
            Line("소유", Words.Of(door.Owner), Tints.Of(door.Owner));
            Gauge(door.Health, door.MaxHealth, Slice.BarRed);
        }
        if (isOurs && door.Job is null)
        {
            bool isBlocked = door.IsOpen && Game.Territory.HasBodiesNear(door);
            bool isAble = Game.Core.LetsFacilitiesRun && !isBlocked;
            string why = !Game.Core.LetsFacilitiesRun ? Words.Of(Core.Commands.Refusal.CoreBroken) : isBlocked ? Words.Of(Core.Commands.Refusal.UnitsNearDoor) : "";
            if (ui.Button(Take(46f), door.IsOpen ? "닫기" : "열기", isAble, size: 24f, note: () => new Note(door.IsOpen ? "문 닫기" : "문 열기").Add(why, Palette.Danger)))
                desk.Do(new DoorCommand(door.Id, !door.IsOpen));
        }
        SiteWork(door);
    }

    private void Thing(Item item)
    {
        Title(Words.Of(item), item.Side == Side.Dungeon);
        if (item is { Kind: ItemKind.Corpse, Of: { } unit })
        {
            var top = Take(80f);
            Icons.Portrait(ui, unit, new Rectangle(top.X, top.Y, 80f, 80f), Canvas.Rgb(0xa8a0a8));
            var value = Game.Industry.ValueOf(item);
            ui.Label(new Rectangle(top.X + 94f, top.Y + 8f, top.Width - 94f, 26f), $"생명 에너지 {Words.Whole(value.Energy, false)}", 21f, Palette.Energy);
            ui.Label(new Rectangle(top.X + 94f, top.Y + 40f, top.Width - 94f, 26f), value.Shards >= 0.5 ? $"영혼 파편 {Words.Whole(value.Shards, false)}" : "", 21f, Palette.Shard);
        }
        else if (item is { Kind: ItemKind.CoreShard })
        {
            Text("코어를 수복할 때 쓰면 비용이 절반으로 줄어듭니다.");
        }
        if (item.Kind is not (ItemKind.Corpse or ItemKind.Salvage))
            return;
        if (Buttons((item.Kind == ItemKind.Corpse ? "정제 시설로 나르기" : "거두기", true, () => new Note("나르기").Add("쉬고 있는 가장 가까운 유닛이 갑니다."))) == 0)
        {
            var hand = Game.Units
                .Where(u => u.IsCommandable && u.IsPresent && u.Order is null && u.Target is null)
                .MinBy(u => Vector2.Distance(u.Position, item.At?.Center ?? u.Position));
            if (hand is null)
                desk.Complain(Words.Of(Core.Commands.Refusal.NoWorker));
            else
                desk.Do(new CollectCommand([hand.Id], item.Id));
        }
    }
}
