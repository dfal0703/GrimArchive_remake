using System.Numerics;
using Grim.Adapter.Play;
using Grim.Core;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.UI;

/// <summary>늘 떠 있는 것들. 자원, 층 단추, 배속, 알림, 아래쪽 메뉴.</summary>
internal sealed class Hud(Desk desk, Ui ui, BuildTool build, PlacementTool placement)
{
    /// <summary>화면 가장자리에서 띄우는 거리.</summary>
    public const float Margin = 16f;

    /// <summary>아래쪽 메뉴의 위 끝. 카드 줄이 이 위에 놓인다.</summary>
    public const float MenuTop = Canvas.Height - Margin - 54f;

    /// <summary>왼쪽에 늘어선 층 단추의 폭.</summary>
    public const float FloorsWidth = 148f;

    private double _shownEnergy = desk.Game.Treasury.Available.Energy;
    private double _shownShards = desk.Game.Treasury.Available.Shards;

    private Game Game => desk.Game;

    public void Update(float dt)
    {
        // 자원의 숫자는 부드럽게 따라 오르내린다.
        var have = Game.Treasury.Available;
        _shownEnergy = Settle(_shownEnergy, have.Energy, dt);
        _shownShards = Settle(_shownShards, have.Shards, dt);

        static double Settle(double shown, double now, float dt) =>
            Math.Abs(now - shown) < 0.6 ? now : now + (shown - now) * Math.Exp(-10.0 * dt);
    }

    // 자원

    public void Resources()
    {
        var area = new Rectangle(Margin, Margin, 372f, 58f);
        ui.Panel("resources", area, Slice.Panel);
        var treasury = Game.Treasury;
        Amount(new Rectangle(area.X + 12f, area.Y, 196f, area.Height), Icons.Energy, "생명 에너지", _shownEnergy, treasury.Stock.Energy, treasury.Held.Energy, Palette.Energy,
            "시설을 짓고 고치고 유닛을 만드는 데 씁니다.");
        Amount(new Rectangle(area.X + 212f, area.Y, 148f, area.Height), Icons.Shard, "영혼 파편", _shownShards, treasury.Stock.Shards, treasury.Held.Shards, Palette.Shard,
            "연구와 강화에 씁니다. 시체를 정제해 얻습니다.");
    }

    private void Amount(Rectangle area, Action<Vector2, float> icon, string name, double shown, double stock, double held, Color color, string use)
    {
        if (ui.IsDrawing)
        {
            icon(new Vector2(area.X + 20f, area.Y + area.Height / 2f), 13f);
            string text = Words.Whole(shown, up: false);
            Canvas.Text(text, new Vector2(area.X + 44f, area.Y + area.Height / 2f - 15f), 30f, color, bold: true);
            if (held > 0.0)
                Canvas.Text($"(-{Words.Whole(held)})", new Vector2(area.X + 52f + Canvas.TextWidth(text, 30f, true), area.Y + area.Height / 2f - 9f), 20f, Palette.Dim);
        }
        ui.Hint(area, () => new Note(name).Add(use).Add($"보유 {Words.Whole(stock, false)}", Palette.Dim).Add(held > 0.0 ? $"예약한 일에 묶인 양 {Words.Whole(held)}" : "", Palette.Dim));
    }

    // 층

    /// <summary>화면 왼쪽 가운데에 세로로 늘어선 층 단추. 누르면 곧바로 그 층이 보인다.</summary>
    public void Floors()
    {
        const float Height = 46f;
        const float Gap = 6f;
        var floors = Game.Dungeon.Floors;
        float tall = floors.Count * (Height + Gap) - Gap + 16f;
        var area = new Rectangle(Margin, (Canvas.Height - tall) / 2f, FloorsWidth, tall);
        ui.Panel("floors", area, Slice.Panel);
        for (int i = 0; i < floors.Count; i++)
        {
            var button = new Rectangle(area.X + 8f, area.Y + 8f + i * (Height + Gap), FloorsWidth - 16f, Height);
            if (ui.Button(button, floors[i].Name, active: floors[i] == desk.Rig.Floor, size: 23f))
                desk.Rig.Show(floors[i]);
        }
    }

    // 배속

    /// <summary>메뉴 단추를 눌렀으면 참.</summary>
    public bool Pace()
    {
        const float Button = 54f;
        var area = new Rectangle(Canvas.Width - Margin - Button * 5f - 32f, Margin, Button * 5f + 32f, 58f);
        ui.Panel("pace", area, Slice.Panel);
        float x = area.X + 8f;
        for (int speed = 0; speed <= 3; speed++)
        {
            var button = new Rectangle(x, area.Y + 7f, Button, 44f);
            x += Button + 4f;
            bool isOn = speed == 0 ? desk.IsPaused : !desk.IsPaused && desk.Speed == speed;
            string name = speed == 0 ? "일시정지" : $"{speed}배속";
            string key = speed == 0 ? "Space" : $"{speed}";
            if (ui.Press(button, active: isOn, note: () => new Note(name).Add(key, Palette.Dim)))
            {
                if (speed == 0)
                    desk.SetPaused(!desk.IsPaused);
                else
                    desk.Run(speed);
            }
            if (ui.IsDrawing)
                Icons.Pace(button.Center, speed == 0 ? 13f : 10f, speed, Ui.InkOf(true, isOn));
        }
        var menu = new Rectangle(x, area.Y + 7f, Button, 44f);
        bool clicked = ui.Press(menu, note: () => new Note("메뉴").Add("Esc", Palette.Dim));
        if (ui.IsDrawing)
            Icons.Gear(menu.Center, 13f, Palette.Text);
        return clicked;
    }

    // 알림

    public void Notices()
    {
        float y = Margin + 74f;
        foreach (var notice in desk.Notices.All.Reverse().ToList())
        {
            float slide = Ease.OutCubic(notice.Age / 0.3f);
            float alpha = 1f - Ease.Clamp((notice.Age - Play.Notices.Life + 0.8f) / 0.8f);
            float width = Math.Min(430f, (ui.IsDrawing ? Canvas.TextWidth(notice.Text, 22f) : 380f) + 44f);
            var box = new Rectangle(Margin - (1f - slide) * 120f, y, width, 40f);
            y += 45f;
            ui.Panel("notice" + notice.Text, box);
            if (ui.Clicked(box))
            {
                if (notice.At is { } at)
                    desk.Rig.MoveTo(at);
                desk.Notices.Remove(notice);
            }
            if (!ui.IsDrawing)
                continue;
            ui.Theme.Draw(ui.IsOver(box) && notice.At is not null ? Slice.RowHover : Slice.Tooltip, box, Color.White.WithAlpha(alpha * slide));
            Canvas.Rect(box.X + 8f, box.Y + 9f, 5f, box.Height - 18f, notice.Color.WithAlpha(alpha * slide));
            Canvas.Text(Canvas.Fit(notice.Text, 22f, box.Width - 36f), new Vector2(box.X + 22f, box.Y + 9f), 22f, Palette.Text.WithAlpha(alpha * slide));
        }
    }

    // 메뉴

    /// <param name="hasNewResearch">새로 드러난 연구가 있는지. 점으로 알린다</param>
    /// <param name="hasNewPages">도감에 새로 열린 글이 있는지</param>
    public void Menu(bool hasNewResearch, bool hasNewPages)
    {
        const float Width = 156f;
        const int Count = 7;
        var area = new Rectangle((Canvas.Width - (Width + 6f) * Count - 18f) / 2f, MenuTop - 8f, (Width + 6f) * Count + 18f, 70f);
        ui.Panel("menu", area, Slice.Panel);
        float x = area.X + 12f;

        if (Item("방어 배치", desk.Tool == ToolKind.Placement, "Q", "유닛마다 지킬 자리를 정합니다. 들어가면 시간이 멈춥니다."))
            placement.Toggle();
        if (Item("건설", desk.Tool == ToolKind.Build, "E", "확보한 방에 시설과 함정을 짓습니다."))
            build.Toggle();
        if (Item("연구", desk.Window == WindowKind.Research, "T", "팝업 설계실에서 연구합니다.", hasNewResearch))
            desk.Show(WindowKind.Research);
        if (Item("도감", desk.Window == WindowKind.Codex, "G", "직접 확인한 인류의 기록입니다.", hasNewPages))
            desk.Show(WindowKind.Codex);
        if (Item("인류", desk.Window == WindowKind.Humans, "H", "인류가 무엇을 알고 있는지 엿봅니다. 연구가 필요합니다."))
            desk.Show(WindowKind.Humans);
        int works = Game.Dungeon.Structures.Count(s => s.Job is not null || s.IsAway) + Game.Dungeon.Doors.Count(d => d.Job is not null);
        if (Item("작업 현황", desk.Window == WindowKind.Works, "F", "걸려 있는 건설과 수리를 모아 봅니다.", count: works))
            desk.Show(WindowKind.Works);
        if (Item("디버그", desk.Window == WindowKind.Debug, "F1", "점령 파티를 부르고, 1층과 자원을 바로 바꿉니다."))
            desk.Show(WindowKind.Debug);

        bool Item(string name, bool isOn, string key, string use, bool isNew = false, int count = 0)
        {
            var button = new Rectangle(x, area.Y + 9f, Width, 52f);
            x += Width + 6f;
            // 막 연 창의 아래쪽을 가리지 않게, 켜진 단추에는 설명을 띄우지 않는다.
            bool isPressed = ui.Button(button, count > 0 ? $"{name} {count}" : name, active: isOn, size: 25f,
                note: isOn ? null : () => new Note(name).Add(use).Add(key, Palette.Dim));
            if (isNew && ui.IsDrawing)
                Canvas.Circle(new Vector2(button.X + Width - 16f, button.Y + 15f), 5f, Palette.Warning);
            return isPressed;
        }
    }
}
