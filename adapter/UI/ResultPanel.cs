using System.Numerics;
using Grim.Core;
using Grim.Core.Commands;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.UI;

/// <summary>목표를 이루었거나 던전을 잃었을 때 뜨는 창.</summary>
internal static class ResultPanel
{
    public enum Choice
    {
        None,
        Continue,
        Restart,
        Title,
    }

    /// <param name="age">창이 뜬 지 지난 시간(초)</param>
    public static Choice Run(Ui ui, Session session, Outcome outcome, float age)
    {
        ui.Cover("result", 0.62f * Ease.Clamp(age / 0.5f));
        bool isWon = outcome == Outcome.Awakened;
        float rise = (1f - Ease.OutCubic(age / 0.45f)) * 60f;
        var area = Menus.Centered(760f, 640f);
        area.Y += rise;
        ui.Frame(Slice.Panel, area);
        var head = new Rectangle(area.X + 6f, area.Y + 6f, area.Width - 12f, 104f);
        ui.Frame(isWon ? Slice.HeaderBlue : Slice.Header, head);
        ui.Label(head, isWon ? "코어 완전 활성화" : "던전 상실", 48f, isWon ? Palette.BronzeLight : Palette.Danger, TextAlign.Center, bold: true);
        string story = outcome switch
        {
            Outcome.Awakened => "연구와 강화가 열렸습니다. 이제부터 인류는 코어를 노립니다.",
            Outcome.Captured => "인류가 부서진 코어에 부산물 장치를 결합했습니다.",
            _ => "유닛이 모두 쓰러졌고 더 만들 수도 없습니다.",
        };
        ui.Label(new Rectangle(area.X + 30f, area.Y + 130f, area.Width - 60f, 34f), story, 25f, Palette.Text, TextAlign.Center);

        var chronicle = session.Chronicle;
        (string Name, string Value)[] lines =
        [
            ("걸린 시간", Words.Clock(session.Game.Time)),
            ("찾아온 침공", $"{session.Game.Invasions.Arrived}"),
            ("쓰러뜨린 인류", $"{chronicle.Slain}"),
            ("살아 돌아간 인류", $"{chronicle.Escaped}"),
            ("만든 유닛", $"{chronicle.Produced}"),
            ("잃은 유닛", $"{chronicle.Lost}"),
        ];
        float y = area.Y + 196f;
        foreach (var (name, value) in lines)
        {
            var row = new Rectangle(area.X + 130f, y, area.Width - 260f, 40f);
            ui.Label(row, name, 25f, Palette.Dim);
            ui.Label(row, value, 27f, Palette.Text, TextAlign.Right, bold: true);
            if (ui.IsDrawing)
                Canvas.Line(new Vector2(row.X, row.Y + 42f), new Vector2(row.X + row.Width, row.Y + 42f), 1f, Palette.StoneLight);
            y += 48f;
        }

        var buttons = new Rectangle(area.X + 80f, area.Y + area.Height - 100f, area.Width - 160f, 60f);
        float width = (buttons.Width - 20f) / 2f;
        if (ui.Button(buttons with { Width = width }, isWon ? "계속하기" : "다시 시작", size: 28f))
            return isWon ? Choice.Continue : Choice.Restart;
        return ui.Button(new Rectangle(buttons.X + width + 20f, buttons.Y, width, buttons.Height), "타이틀로", size: 28f) ? Choice.Title : Choice.None;
    }
}
