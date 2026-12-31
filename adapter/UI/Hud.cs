using System.Numerics;
using Grim.Adapter.Play;
using Grim.Adapter.View;
using Grim.Core;
using Grim.Core.Data;
using Grim.Core.Humans;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.UI;

/// <summary>늘 떠 있는 것들. 자원, 침공 게이지, 층 단추, 배속, 알림, 아래쪽 메뉴.</summary>
internal sealed class Hud(Desk desk, Ui ui, PlacementTool placement)
{
    /// <summary>화면 가장자리에서 띄우는 거리.</summary>
    public const float Margin = 16f;

    /// <summary>아래쪽 메뉴의 위 끝. 카드 줄이 이 위에 놓인다.</summary>
    public const float MenuTop = Canvas.Height - Margin - 54f;

    private readonly SpriteImage _gauge = ui.Sprites.Image("ui/wave_gauge").Crisp();
    private double _shownEnergy = desk.Game.Treasury.Available.Energy;
    private double _shownShards = desk.Game.Treasury.Available.Shards;

    private Game Game => desk.Game;

    /// <summary>위쪽 가운데에 모인 것들의 아래 끝. 보스의 체력과 일시정지 표시가 이 아래에 놓인다.</summary>
    public float TopEnd { get; private set; }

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
        ui.Panel("resources", area);
        ui.Frame(Slice.Panel, area);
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

    // 침공

    /// <summary>던전 입구에 선 파티가 내려오기 직전이라고 알리기 시작하는 때(초).</summary>
    private const double ReadySeconds = 6.0;

    /// <summary>왼쪽 왕국의 문에서 오른쪽 던전의 문까지 파티가 걸어온다. 침공이 끝날 때까지는 던전의 문 앞에 머문다.</summary>
    public void Raid()
    {
        const float Width = 720f;
        float scale = Width / 346f;
        var frame = new Rectangle((Canvas.Width - Width) / 2f, 8f, Width, 23f * scale);
        ui.Panel("raid", frame);
        var invasions = Game.Invasions;
        float progress = invasions.IsUnderWay ? 1f : (float)Math.Clamp(1.0 - invasions.Countdown / Math.Max(1.0, invasions.Span), 0.0, 1.0);
        bool isReady = invasions is { IsUnderWay: false, IsAtTheGate: true, Countdown: < ReadySeconds };
        var track = new Rectangle(frame.X + 21f * scale, frame.Y + 7f * scale, 304f * scale, 9f * scale);
        if (ui.IsDrawing)
        {
            _gauge.Draw(new Rectangle(0f, 0f, 346f, 23f), frame);
            // 다 와 갈 때는 노랗게 깜박인다.
            float blink = 0.6f + 0.4f * MathF.Sin(ui.Time * 6f);
            _gauge.Draw(new Rectangle(22f, 22f, 304f * progress, 8f), track with { Width = track.Width * progress }, isReady ? Palette.Warning.WithAlpha(blink) : Color.White);
            DrawTravelers(new Vector2(track.X + track.Width * progress, track.Y + track.Height / 2f));
            var (text, color) = invasions switch
            {
                { IsUnderWay: true } => ($"{invasions.Arrived}차 침공", Palette.Danger),
                { IsAtTheGate: true } => ($"{(isReady ? "인류가 진입을 준비하는 중" : "인류가 던전 입구로 이동 중")} · {Words.Clock(invasions.Countdown)}", Palette.Warning),
                _ => ($"{invasions.Arrived + 1}차 침공까지 {Words.Clock(invasions.Countdown)}", Palette.Text),
            };
            Canvas.OutlinedText(text, new Vector2(Canvas.Width / 2f, frame.Y + frame.Height + 4f), 23f, color, Color.Black, TextAlign.Center);
        }
        ui.Hint(frame, () => DescribeNext());
        Intruders(frame.Y + frame.Height + 34f);
    }

    /// <summary>오는 사람들. 누가 오는지는 연구해야 미리 알 수 있어, 던전 입구에 모습을 드러내기 전에는 검은 그림자로만 보인다.</summary>
    private void DrawTravelers(Vector2 at)
    {
        var invasions = Game.Invasions;
        var coming = invasions.IsUnderWay ? invasions.Raiding.SelectMany(p => p.Present).Select(u => u.Definition) : invasions.Next.SelectMany(p => p.Members);
        var members = coming.Take(3).ToList();
        bool isKnown = invasions.IsUnderWay || Game.Laboratory.Has(HumanInsight.Dispatch)
            || Game.Expeditions.Parties.Any(p => p.Wave > invasions.Arrived && p.Present.Any(Game.Territory.CanSee));
        Vector2[] offsets = [new(0f, 0f), new(-24f, 0f), new(24f, 0f)];
        for (int i = Math.Min(members.Count, 3) - 1; i >= 0; i--)
        {
            var sheet = ui.Sprites.Sheet($"units/{members[i].Look.Sheet}");
            var foot = at + offsets[i] + new Vector2(0f, 21f + 2f * MathF.Abs(MathF.Sin(ui.Time * 7f + i)));
            string pose = (int)(ui.Time * 3.5f + i) % 2 == 0 ? "walk1" : "walk2";
            sheet.DrawOutline(pose, foot, 54f, mirrored: true, Canvas.Rgb(0xe8b0a0), 1.5f);
            if (isKnown)
                sheet.Draw(pose, foot, 54f, mirrored: true);
            else
                sheet.DrawShape(pose, foot, 54f, mirrored: true, Canvas.Rgb(0x1a121c));
        }
    }

    private Note DescribeNext()
    {
        var invasions = Game.Invasions;
        var note = new Note($"{invasions.Arrived + 1}차 침공");
        if (!Game.Laboratory.Has(HumanInsight.Dispatch))
            return note.Add(Words.WhenNext(invasions), Palette.Dim);
        foreach (var plan in invasions.Next)
        {
            note.Add($"{plan.Name} · {Words.Of(plan.Mission, plan.Quarry)}", Palette.Warning);
            note.Add(string.Join(", ", plan.Members.GroupBy(m => m.Name).Select(g => g.Count() > 1 ? $"{g.Key} {g.Count()}" : g.Key)), Palette.Dim);
        }
        if (invasions.Disruption is { } way)
            note.Add($"방해: {Words.Of(way)}", Palette.Good);
        return note;
    }

    /// <summary>와 있는 파티들. 누르면 보이는 대원에게 화면이 옮겨 간다.</summary>
    private void Intruders(float y)
    {
        const float Width = 252f;
        const float Height = 34f;
        const float Gap = 8f;
        const int Most = 4;
        // 던전 밖의 어둠 속에 있는 파티는 아직 온 줄 모른다.
        var parties = Game.Expeditions.Parties.Where(p => p.Present.Any(u => !u.Room.IsHall || Game.Territory.CanSee(u))).ToList();
        TopEnd = y + Height + (Height + Gap) * ((Math.Max(1, parties.Count) - 1) / Most);
        for (int i = 0; i < parties.Count; i++)
        {
            var party = parties[i];
            int inRow = Math.Min(Most, parties.Count - i / Most * Most);
            float x = (Canvas.Width + Gap - (Width + Gap) * inRow) / 2f;
            var chip = new Rectangle(x + (Width + Gap) * (i % Most), y + (Height + Gap) * (i / Most), Width, Height);
            ui.Panel($"party{party.Id}", chip);
            var seen = party.Present.FirstOrDefault(Game.Territory.CanSee);
            ui.Frame(Slice.Tooltip, chip);
            if (ui.Row(chip, note: () => DescribeParty(party)) && seen is not null)
                desk.Rig.MoveTo(seen.Position);
            if (ui.IsDrawing)
                Canvas.Circle(new Vector2(chip.X + 17f, chip.Y + 17f), 6f, seen is null ? Palette.Off : Tints.Of(Side.Human));
            ui.Label(new Rectangle(chip.X + 32f, chip.Y, chip.Width - 92f, chip.Height), party.Name, 20f, seen is null ? Palette.Dim : Palette.Text);
            ui.Label(new Rectangle(chip.X + chip.Width - 62f, chip.Y, 50f, chip.Height), $"{party.Present.Count()}/{party.Members.Count}", 20f, Palette.Dim, TextAlign.Right);
        }
    }

    private Note DescribeParty(Party party)
    {
        var note = new Note(party.Name);
        // 임무는 대원의 말로 짐작하게 두고, 출정 정보를 연구한 뒤에야 알려 준다.
        if (Game.Laboratory.Has(HumanInsight.Dispatch))
            note.Add(Words.Of(party.Mission, party.Quarry), Palette.Warning);
        return note.Add($"남은 인원 {party.Present.Count()}명", Palette.Dim);
    }

    // 층

    /// <summary>화면 왼쪽 가운데에 세로로 늘어선 층 단추. 누르면 곧바로 그 층이 보인다.</summary>
    public void Floors()
    {
        const float Width = 132f;
        const float Height = 46f;
        const float Gap = 6f;
        var floors = Game.Dungeon.Floors;
        float tall = floors.Count * (Height + Gap) - Gap + 16f;
        var area = new Rectangle(Margin, (Canvas.Height - tall) / 2f, Width + 16f, tall);
        ui.Panel("floors", area);
        ui.Frame(Slice.Panel, area);
        for (int i = 0; i < floors.Count; i++)
        {
            var button = new Rectangle(area.X + 8f, area.Y + 8f + i * (Height + Gap), Width, Height);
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
        ui.Panel("pace", area);
        ui.Frame(Slice.Panel, area);
        float x = area.X + 8f;
        for (int speed = 0; speed <= 3; speed++)
        {
            var button = new Rectangle(x, area.Y + 7f, Button, 44f);
            x += Button + 4f;
            bool isOn = speed == 0 ? desk.IsPaused : !desk.IsPaused && desk.Speed == speed;
            string name = speed == 0 ? "일시정지" : $"{speed}배속";
            string key = speed == 0 ? "Space" : $"{speed}";
            if (ui.Press(button, active: isOn, note: () => new Note(name).Add(key, Palette.Dim)))
                SetPace(speed);
            if (ui.IsDrawing)
                Icons.Pace(new Vector2(button.X + Button / 2f, button.Y + button.Height / 2f), speed == 0 ? 13f : 10f, speed, Ui.InkOf(true, isOn));
        }
        var menu = new Rectangle(x, area.Y + 7f, Button, 44f);
        bool clicked = ui.Press(menu, note: () => new Note("메뉴").Add("Esc", Palette.Dim));
        if (ui.IsDrawing)
            Icons.Gear(new Vector2(menu.X + Button / 2f, menu.Y + menu.Height / 2f), 13f, Palette.Text);
        return clicked;
    }

    /// <param name="speed">0이면 멈추거나 다시 흐르게 한다</param>
    public void SetPace(int speed)
    {
        if (speed == 0)
        {
            desk.SetPaused(!desk.IsPaused);
            return;
        }
        desk.Speed = speed;
        desk.SetPaused(false);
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

    public void TogglePlacement()
    {
        if (desk.Tool == ToolKind.Placement)
            placement.Leave();
        else if (!Game.Core.LetsFacilitiesRun)
            desk.Complain("코어 수복 후 배치 가능");
        else
            placement.Enter();
    }

    public void ToggleBuild(BuildTool build)
    {
        build.Choose(null);
        desk.Take(desk.Tool == ToolKind.Build ? ToolKind.Hand : ToolKind.Build);
    }

    /// <param name="hasNewResearch">새로 드러난 연구가 있는지. 점으로 알린다</param>
    /// <param name="hasNewPages">도감에 새로 열린 글이 있는지</param>
    public void Menu(BuildTool build, bool hasNewResearch, bool hasNewPages)
    {
        const float Width = 156f;
        const int Count = 7;
        var area = new Rectangle((Canvas.Width - (Width + 6f) * Count - 18f) / 2f, MenuTop - 8f, (Width + 6f) * Count + 18f, 70f);
        ui.Panel("menu", area);
        ui.Frame(Slice.Panel, area);
        float x = area.X + 12f;

        if (Item("방어 배치", desk.Tool == ToolKind.Placement, "Q", "유닛마다 지킬 자리를 정합니다. 들어가면 시간이 멈춥니다."))
            TogglePlacement();
        if (Item("건설", desk.Tool == ToolKind.Build, "E", "확보한 방에 시설과 함정을 짓습니다."))
            ToggleBuild(build);
        if (Item("연구", desk.Window == WindowKind.Research, "T", "팝업 설계실에서 연구합니다.", hasNewResearch))
            desk.Show(WindowKind.Research);
        if (Item("도감", desk.Window == WindowKind.Codex, "G", "직접 확인한 인류의 기록입니다.", hasNewPages))
            desk.Show(WindowKind.Codex);
        if (Item("인류", desk.Window == WindowKind.Humans, "H", "인류가 무엇을 알고 있는지 엿봅니다. 연구가 필요합니다."))
            desk.Show(WindowKind.Humans);
        int works = Game.Dungeon.Structures.Count(s => s.Job is not null) + Game.Dungeon.Doors.Count(d => d.Job is not null);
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
