using System.Numerics;
using Grim.Adapter.Play;
using Grim.Core;
using Grim.Core.Commands;
using Grim.Core.Dev;
using Grim.Core.World;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.UI;

/// <summary>디버그 창. 보고 싶은 장면까지 기다리지 않게 침공을 부르고, 1층과 코어와 자원을 바로 바꾼다.</summary>
/// <remarks>바꾼 것이 던전에서 어떻게 보이는지 함께 볼 수 있게, 화면 가운데를 비우고 왼쪽 아래에 놓는다.</remarks>
internal sealed class DebugWindow(Desk desk, Ui ui)
{
    private const float RowHeight = 44f;
    private const float Gap = 8f;

    /// <summary>손잡이로 고를 수 있는 가장 큰 값. 더 많이는 단추로 더한다.</summary>
    private const double SliderMost = 2000.0;

    private const double SliderStep = 10.0;

    private static readonly Rectangle Area = new(176f, 430f, 424f, 562f);

    /// <summary>끌고 있는 손잡이와 지금 가리키는 값. 놓을 때 한 번만 게임에 시킨다.</summary>
    private (string Name, double Amount)? _dragged;

    private Game Game => desk.Game;

    public void Run()
    {
        if (desk.Window != WindowKind.Debug)
        {
            _dragged = null;
            return;
        }
        ui.Panel("debug", Area);
        var inner = ui.Window(Area, "디버그", Slice.HeaderBlue);
        if (ui.CloseButton(Area))
            desk.Show(WindowKind.None);

        float y = inner.Y;
        Row("부르기", ref y, inner, (DebugAction.SendOccupiers, "점령 파티", NoteOccupiers), (DebugAction.HurryInvasion, "다음 침공", NoteInvasion));
        Row("1층", ref y, inner,
            (DebugAction.SecureFloor, "모두 확보", () => new Note("1층 모두 확보").Add("야생 유닛과 문을 치우고 모든 방을 확보합니다. 시체는 남지 않습니다.")),
            (DebugAction.RevealHumans, "인류 창 열기", () => new Note("인류 창 열기").Add("인류 진영의 연구를 모두 마친 것으로 합니다.")));
        Row("코어", ref y, inner,
            (DebugAction.ActivateCore, "활성화", () => new Note("코어 활성화").Add("왕궁을 확보하지 않았어도 완전히 활성화합니다.")),
            (DebugAction.BreakCore, "파괴", () => new Note("코어 파괴").Add("시설이 멈추고 잔해가 남습니다.")),
            (DebugAction.RestoreCore, "수복", () => new Note("코어 수복").Add("자원도 작업자도 없이 바로 되살립니다. 남은 잔해는 사라집니다.")));
        y += Gap;
        Stock(new Rectangle(inner.X, y, inner.Width, inner.Y + inner.Height - y));
    }

    private void Row(string name, ref float y, Rectangle area, params (DebugAction Action, string Text, Func<Note> Note)[] buttons)
    {
        const float Head = 70f;
        ui.Label(new Rectangle(area.X, y, Head, RowHeight), name, 22f, Palette.Dim);
        float width = (area.Width - Head - Gap * (buttons.Length - 1)) / buttons.Length;
        for (int i = 0; i < buttons.Length; i++)
        {
            var (action, text, note) = buttons[i];
            var refusal = Game.Debug.Check(action);
            var button = new Rectangle(area.X + Head + (width + Gap) * i, y, width, RowHeight);
            if (ui.Button(button, text, refusal is null, size: 22f, note: () => refusal is { } why ? note().Add(Words.Of(why), Palette.Danger) : note()))
                desk.Do(new DebugCommand(action));
        }
        y += RowHeight + Gap;
    }

    private Note NoteOccupiers()
    {
        var note = new Note("점령 파티 부르기").Add($"장치를 든 {desk.Data.Invasions.Occupiers.Members.Count}명이 1층 입구로 바로 들어와, 코어를 부수고 던전을 빼앗으려 합니다.");
        // 불러도 코어로 가지 않는 까닭을 알려 준다.
        if (Game.Dungeon.Rooms.Any(Game.Territory.IsClosedToHumans))
            note.Add("인류는 확보하지 않은 방에 들어가지 않습니다. 코어까지 오게 하려면 1층을 모두 확보하세요.", Palette.Warning);
        if (Game.Core.State == CoreState.Dormant)
            note.Add("활성화한 적 없는 코어는 노리지 않습니다.", Palette.Warning);
        return note;
    }

    private Note NoteInvasion() => new Note("다음 침공 부르기")
        .Add($"{Game.Invasions.Arrived + 1}차 침공이 바로 출발합니다. 와 있는 침공이 있으면 겹쳐서 옵니다.");

    // 자원

    private void Stock(Rectangle area)
    {
        const float Card = 126f;
        var have = Game.Treasury.Available;
        Amount(area with { Height = Card }, Icons.Energy, "생명 에너지", Palette.Energy, have.Energy, energy => Set(have with { Energy = energy }));
        Amount(area with { Y = area.Y + Card + Gap, Height = Card }, Icons.Shard, "영혼 파편", Palette.Shard, have.Shards, shards => Set(have with { Shards = shards }));

        var start = Game.Tuning.Economy;
        (string Text, Cost To)[] choices =
            [("처음 값", new Cost(start.Energy, start.Shards)), ("모두 +1000", new Cost(have.Energy + 1000.0, have.Shards + 1000.0)), ("모두 0", Cost.Free)];
        var row = new Rectangle(area.X, area.Y + (Card + Gap) * 2f, area.Width, RowHeight);
        if (Choose(row, [.. choices.Select(c => c.Text)]) is { } picked)
            Set(choices[picked].To);
    }

    private void Amount(Rectangle card, Action<Vector2, float> icon, string name, Color color, double have, Action<double> set)
    {
        ui.Frame(Slice.Inset, card);
        if (ui.IsDrawing)
            icon(new Vector2(card.X + 26f, card.Y + 24f), 12f);
        double shown = _dragged is { } drag && drag.Name == name ? drag.Amount : have;
        ui.Label(new Rectangle(card.X + 48f, card.Y + 6f, 150f, 36f), name, 22f);
        ui.Label(new Rectangle(card.X + 200f, card.Y + 6f, card.Width - 216f, 36f), Words.Whole(shown, up: false), 28f, color, TextAlign.Right, bold: true);

        var track = new Rectangle(card.X + 24f, card.Y + 50f, card.Width - 48f, 16f);
        float ratio = ui.Slider(name, track, (float)Math.Min(1.0, shown / SliderMost));
        if (ui.Dragging(name, track))
        {
            _dragged = (name, Math.Round(ratio * SliderMost / SliderStep) * SliderStep);
        }
        else if (_dragged is { } dropped && dropped.Name == name)
        {
            _dragged = null;
            set(dropped.Amount);
        }

        (string Text, double To)[] steps = [("0", 0.0), ("-100", have - 100.0), ("+100", have + 100.0), ("+1000", have + 1000.0)];
        var row = new Rectangle(card.X + 10f, card.Y + 82f, card.Width - 20f, 36f);
        if (Choose(row, [.. steps.Select(s => s.Text)]) is { } picked)
            set(steps[picked].To);
    }

    /// <summary>한 줄에 나란히 놓은 단추들. 누른 것의 번호를 돌려준다.</summary>
    private int? Choose(Rectangle row, string[] names)
    {
        int? picked = null;
        float width = (row.Width - Gap * (names.Length - 1)) / names.Length;
        for (int i = 0; i < names.Length; i++)
        {
            if (ui.Button(row with { X = row.X + (width + Gap) * i, Width = width }, names[i], size: 20f))
                picked = i;
        }
        return picked;
    }

    private void Set(Cost stock) => desk.Do(new DebugStockCommand(stock.Energy, stock.Shards));
}
