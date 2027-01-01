using System.Numerics;
using Grim.Adapter.Play;
using Grim.Adapter.View;
using Grim.Core;
using Grim.Core.Commands;
using Grim.Core.Data;
using Grim.Core.Economy;
using Grim.Core.Units;
using Grim.Core.World;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.UI;

/// <summary>고른 시설의 사정과, 거기에 시킬 수 있는 일.</summary>
internal sealed class StructurePanel(Desk desk, Ui ui, PanelStack stack, SitePanel site)
{
    private readonly Scroll _scroll = new();

    private Game Game => desk.Game;

    public void Show(Structure structure)
    {
        var definition = structure.Definition;
        bool isOurs = structure.Owner == Side.Dungeon;
        stack.Title(structure.IsUpgraded ? $"{structure.Name} +1" : structure.Name, isOurs);

        string kind = isOurs || definition.Kind == StructureKind.Stairs ? Words.Of(definition.Kind) : $"{Words.Of(structure.Owner)} · {Words.Of(definition.Kind)}";
        Icons.Picture(ui, definition, stack.Head(kind, StateOf(structure), structure.Room.Name));

        if (definition.Kind is not (StructureKind.Stairs or StructureKind.Relic) && structure.IsBuilt && !definition.IsTrap)
        {
            double health = structure.Turret?.Health ?? structure.Health;
            double most = structure.Turret?.Base.MaxHealth ?? Game.Hauling.MostHealthOf(structure);
            stack.Gauge(health, most, Slice.BarRed);
        }
        // 작업이 걸려 있으면 그 사정을 적을 자리를 비워 준다.
        if (structure is { Job: null, Move: null })
            stack.Text(definition.Description);
        if (isOurs && structure.IsBuilt)
            Run(structure);
        site.Show(structure);
    }

    private string StateOf(Structure structure)
    {
        if (structure.Move is { } move && Words.StateOf(move) is { } pack)
            return pack;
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

    /// <summary>우리 시설을 돌리는 일.</summary>
    private void Run(Structure structure)
    {
        if (!structure.IsBeingMoved && structure.Efficiency < 0.995 && (structure.Line ?? structure.Workplace ?? (object?)structure.Refinery) is not null)
            stack.Line("가동 효율", Words.Percent(structure.Efficiency), Palette.Warning);
        if (structure.Line is { } line)
            Produce(structure, line);
        if (structure.Refinery is { } refinery)
            Refine(refinery);
        if (structure.Definition.Kind == StructureKind.Research)
            Study(structure);
        if (structure.Workplace is { } workplace)
            Work(structure, workplace);
        if (structure.Definition.Kind == StructureKind.Core)
            Restore(structure);
    }

    // 생산

    private void Produce(Structure structure, ProductionLine line)
    {
        stack.Divide();
        // 옮기는 동안에는 예약을 더할 수 없으므로 걸어 둔 것만 보여 준다.
        if (!structure.IsBeingMoved)
            Offer(structure);
        Queue(structure, line);
    }

    /// <summary>만들 수 있는 유닛들.</summary>
    private void Offer(Structure structure)
    {
        // 단추의 자리는 예약이 늘어도 그대로다. 같은 곳을 이어 눌러 여러 기를 예약할 수 있다.
        const float Card = 82f;
        var units = Game.Industry.UnlockedUnits.ToList();
        int rows = (units.Count + 3) / 4;
        var grid = stack.Take(rows * (Card + 8f), 2f);
        for (int i = 0; i < units.Count; i++)
        {
            var unit = units[i];
            var box = new Rectangle(grid.X + i % 4 * (Card + 9f), grid.Y + i / 4 * (Card + 8f), Card, Card);
            var cost = Game.Industry.CostOf(unit);
            bool isAble = Game.Treasury.CanAfford(cost);
            if (ui.Press(box, isAble, note: () => Describe(unit, cost)))
                // Shift를 누른 채면 다섯 기를 한꺼번에 예약한다.
                desk.Do(new QueueUnitCommand(structure.Id, unit.Id, desk.Host.Input.Shift ? 5 : 1), GameSounds.Select);
            if (!ui.IsDrawing)
                continue;
            ui.Sprites.SheetOf(unit).Draw("idle", new Vector2(box.X + Card / 2f, box.Y + 60f), 58f, mirrored: true, isAble ? Color.White : Palette.Unable);
            Canvas.Text(Words.Whole(cost.Energy), new Vector2(box.X + Card / 2f, box.Y + 59f), 18f, isAble ? Palette.Energy : Palette.Danger, TextAlign.Center);
        }
    }

    /// <summary>만들고 있는 유닛과, 그다음으로 예약한 유닛들.</summary>
    private void Queue(Structure structure, ProductionLine line)
    {
        if (line.Current is { } current)
        {
            var row = stack.Take(52f);
            Icons.Portrait(ui, current, new Rectangle(row.X, row.Y, 52f, 52f));
            var bar = new Rectangle(row.X + 62f, row.Y + 27f, row.Width - 110f, 20f);
            ui.Label(new Rectangle(bar.X, row.Y, bar.Width, 24f), line.IsStuck ? $"{current.Name} · 공간 부족" : current.Name, 20f, line.IsStuck ? Palette.Warning : Palette.Text);
            ui.Bar(bar, (float)line.Progress, Slice.BarBronze);
            var cancel = new Rectangle(row.X + row.Width - 40f, row.Y + 6f, 40f, 40f);
            if (ui.Press(cancel, note: () => new Note("생산 취소")))
                desk.Do(new DequeueUnitCommand(structure.Id, -1), GameSounds.Close);
            if (ui.IsDrawing)
                Icons.Cross(cancel.Center, 7f, 3.5f, Palette.Text);
        }
        if (line.Orders.Count > 0)
        {
            var row = stack.Take(50f);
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

    private Note Describe(UnitDefinition unit, Cost cost)
    {
        var note = new Note(unit.Name).Add(Words.Of(unit.Role), Palette.Dim).Add(cost, Game.Treasury).Add($"생산 시간 {unit.Production!.Seconds:0}초", Palette.Dim);
        var stats = unit.Stats;
        note.Add($"체력 {stats.Health:0} · 공격력 {stats.Attack:0} · 방어력 {stats.Defense:0}", Palette.Text, 19f);
        foreach (var skill in unit.Skills.Where(s => s.Kind != SkillKind.Basic))
            note.Add($"{skill.Name}: {skill.Description}", Palette.Dim, 19f);
        return note;
    }

    // 정제와 연구

    private void Refine(Refinery refinery)
    {
        stack.Divide();
        stack.Line("보관", $"{refinery.Used:0.##} / {refinery.Capacity}");
        if (refinery.Stored.Count == 0)
            return;
        var first = refinery.Stored[0];
        var value = Game.Industry.ValueOf(first);
        ui.Label(stack.Take(24f, 4f), Words.Of(first), 20f);
        ui.Bar(stack.Take(20f), (float)refinery.Progress, Slice.BarBronze);
        string energy = $"생명 에너지 {Words.Whole(value.Energy, false)}";
        stack.Line("정제하면", value.Shards >= 0.5 ? $"{energy} · 영혼 파편 {Words.Whole(value.Shards, false)}" : energy);
    }

    private void Study(Structure structure)
    {
        stack.Divide();
        if (structure.Queue.Count > 0)
        {
            var research = structure.Queue[0];
            ui.Label(stack.Take(24f, 4f), research.Name, 21f);
            ui.Bar(stack.Take(20f), (float)Game.Laboratory.Progress(research), Slice.BarBlue);
            if (structure.Queue.Count > 1)
                stack.Line("다음 연구", structure.Queue[1].Name);
        }
        if (stack.Buttons(("연구 고르기", true, null)) == 0)
            desk.Show(WindowKind.Research);
    }

    // 일꾼

    /// <summary>안에서 일하는 유닛과, 보낼 수 있는 유닛의 명단.</summary>
    private void Work(Structure structure, Workplace workplace)
    {
        stack.Divide();
        var coming = Game.Units.WorkersOf(structure).ToList();
        string title = structure.Definition.Kind == StructureKind.Resource ? "자원 생산" : "작업자";
        ui.Label(stack.Take(26f, 6f), $"{title} {workplace.Workers.Count}/{workplace.Capacity}", 22f, Palette.BronzeLight, bold: true);
        if (structure.Definition.Resource is { } resource)
        {
            ui.Bar(stack.Take(18f), (float)workplace.Progress, Slice.BarBronze);
            stack.Line("한 번에", $"생명 에너지 {resource.Amount * structure.Efficiency * (1.0 + Game.Laboratory.Bonus(OperationKind.ResourceOutput)):0}");
        }
        foreach (var unit in coming)
        {
            if (Hand(stack.Take(42f, 4f), unit, workplace.Workers.Contains(unit) ? "작업 중" : "가는 중", "나오게 한다"))
                desk.Do(new StopCommand([unit.Id]));
        }
        if (coming.Count >= workplace.Capacity)
            return;
        var idle = Game.Units
            .Where(u => u.IsSpare)
            .OrderByDescending(u => u.Room == structure.Room).ThenBy(u => u.Room.Index).ThenBy(u => u.Id)
            .ToList();
        const float Row = 46f;
        // 아래에 남을 단추들까지 화면 안에 들어오게 목록의 높이를 맞춘다.
        float room = Canvas.Height - Hud.Margin - PanelStack.Pad - 60f - stack.Y;
        float content = idle.Count * Row;
        var list = stack.Take(Math.Clamp(content, 0f, Math.Clamp(room, Row, Row * 4f)));
        var rows = ui.BeginScroll(list, _scroll, content);
        for (int i = 0; i < idle.Count; i++)
        {
            if (Hand(rows with { Y = rows.Y + i * Row, Height = Row - 4f }, idle[i], idle[i].Room.Name, "들여보낸다"))
                desk.Do(new WorkCommand([idle[i].Id], structure.Id));
        }
        ui.EndScroll();
    }

    /// <summary>명단의 한 줄. 눌렀으면 참이다.</summary>
    /// <param name="use">누르면 하는 일</param>
    private bool Hand(Rectangle row, Unit unit, string state, string use)
    {
        bool clicked = ui.Row(row, note: () => new Note(unit.Name).Add($"누르면 {use}.", Palette.Dim));
        if (ui.IsDrawing)
            ui.Sprites.SheetOf(unit.Definition).Draw("idle", new Vector2(row.X + 24f, row.Y + 39f), 40f, mirrored: true);
        ui.Label(new Rectangle(row.X + 50f, row.Y, row.Width - 170f, row.Height), unit.Name, 20f);
        ui.Label(new Rectangle(row.X + row.Width - 118f, row.Y, 108f, row.Height), state, 18f, Palette.Dim, TextAlign.Right);
        return clicked;
    }

    // 코어

    private void Restore(Structure heart)
    {
        var core = Game.Core;
        if (core.State == CoreState.Dormant)
        {
            var refusal = core.CheckActivate();
            if (ui.Button(stack.Take(52f), "완전 활성화", refusal is null, active: refusal is null, size: 25f, note: () => new Note("코어 완전 활성화")
                .Add("다음 층으로 가는 길과 연구가 열립니다. 이때부터 인류가 코어를 노립니다.")
                .Add(refusal is { } why ? Words.Of(why) : "", Palette.Danger)))
                desk.Do(new ActivateCoreCommand());
        }
        else if (core.State == CoreState.Broken)
        {
            if (core.Attached > 0.0)
                stack.Gauge(core.Attached * 100.0, 100.0, Slice.BarRed, $"부산물 장치 결합 {Words.Percent(core.Attached)}");
            if (heart.Job is null)
                site.Offer(heart, JobKind.Restore, stack.Take(52f));
        }
    }
}
