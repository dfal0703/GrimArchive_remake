using System.Numerics;
using Grim.Adapter.Play;
using Grim.Adapter.View;
using Grim.Core;
using Grim.Core.Data;
using Grim.Core.Humans;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.UI;

/// <summary>위쪽 가운데의 침공 게이지와, 그 아래에 늘어선 와 있는 파티들.</summary>
internal sealed class RaidGauge(Desk desk, Ui ui)
{
    /// <summary>던전 입구에 선 파티가 내려오기 직전이라고 알리기 시작하는 때(초).</summary>
    private const double ReadySeconds = 6.0;

    private readonly SpriteImage _gauge = ui.Sprites.Image("ui/wave_gauge").Crisp();

    private Game Game => desk.Game;

    /// <summary>여기 모인 것들의 아래 끝. 보스의 체력과 일시정지 표시가 이 아래에 놓인다.</summary>
    public float Bottom { get; private set; }

    /// <summary>왼쪽 왕국의 문에서 오른쪽 던전의 문까지 파티가 걸어온다. 침공이 끝날 때까지는 던전의 문 앞에 머문다.</summary>
    public void Run()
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
            var sheet = ui.Sprites.SheetOf(members[i]);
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
        Bottom = y + Height + (Height + Gap) * ((Math.Max(1, parties.Count) - 1) / Most);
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
}
