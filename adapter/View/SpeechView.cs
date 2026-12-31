using System.Numerics;
using Grim.Core;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.View;

/// <summary>머리 위 말풍선. 리더의 명령은 왕관을 달고 더 크게 뜬다.</summary>
internal sealed class SpeechView
{
    /// <summary>다른 유닛이 같은 말을 이 안에 또 하면 띄우지 않는다(초). 여럿이 한꺼번에 외치는 것을 막는다.</summary>
    private const float ChorusGap = 2.2f;

    private sealed record Bubble(Figure Speaker, string Text, SpeechLine Line)
    {
        public float Age { get; set; }
        public float Life => 1.5f + Text.Length * 0.075f;
    }

    private readonly Dictionary<Figure, Bubble> _bubbles = [];
    private readonly Dictionary<SpeechTopic, float> _spoken = [];
    private readonly Random _random = new(5);
    private float _time;

    public void Say(Figure speaker, SpeechTopic topic, string? subject)
    {
        var line = SpeechLines.Of(topic);
        if (!line.IsCommand && _spoken.TryGetValue(topic, out float last) && _time - last < ChorusGap)
            return;
        // 급한 말은 덜 급한 말을 밀어내고 뜬다.
        if (_bubbles.TryGetValue(speaker, out var current) && current.Line.Rank > line.Rank && current.Age < current.Life * 0.7f)
            return;
        _spoken[topic] = _time;
        _bubbles[speaker] = new Bubble(speaker, line.Pick(_random, subject), line);
    }

    /// <param name="dt">게임이 나아간 시간(초). 멈춰 두면 말풍선도 남아 읽을 수 있다</param>
    public void Update(float dt)
    {
        _time += dt;
        foreach (var bubble in _bubbles.Values)
            bubble.Age += dt;
        foreach (var gone in _bubbles.Values.Where(b => b.Age >= b.Life || !b.Speaker.Unit.IsPresent).ToList())
            _bubbles.Remove(gone.Speaker);
    }

    public void Draw(WorldView camera, Func<Figure, bool> isVisible)
    {
        float zoom = Math.Clamp(camera.Scale / 72f, 0.75f, 1.25f);
        foreach (var bubble in _bubbles.Values.OrderBy(b => b.Line.Rank).ThenBy(b => b.Speaker.Foot.Y))
        {
            if (isVisible(bubble.Speaker))
                Draw(bubble, camera.ToCanvas(bubble.Speaker.Head) - new Vector2(0f, 22f * zoom), zoom * (bubble.Line.IsCommand ? 1.22f : 1f));
        }
    }

    private static void Draw(Bubble bubble, Vector2 tip, float scale)
    {
        float open = Ease.OutBack(bubble.Age / 0.16f);
        float alpha = 1f - Ease.Clamp((bubble.Age - bubble.Life + 0.25f) / 0.25f);
        float size = 23f * scale;
        float width = Canvas.TextWidth(bubble.Text, size) + 26f * scale;
        float height = size + 14f * scale;
        var center = tip - new Vector2(0f, height / 2f + 9f * scale);
        // 화면 밖으로 삐져나가지 않게 안쪽으로 당긴다.
        center.X = Math.Clamp(center.X, width / 2f + 8f, Canvas.Width - width / 2f - 8f);
        var box = new Rectangle(center.X - width * open / 2f, center.Y - height * open / 2f, width * open, height * open);

        var (paper, ink, edge) = bubble.Line.Tone switch
        {
            SpeechTone.Fear => (Canvas.Rgb(0xd9d4ea), Canvas.Rgb(0x2c2540), Canvas.Rgb(0x5a4f82)),
            SpeechTone.Panic => (Canvas.Rgb(0xf6c9c0), Canvas.Rgb(0x5a1016), Canvas.Rgb(0xb0302c)),
            SpeechTone.Alert => (Canvas.Rgb(0xfff0cf), Canvas.Rgb(0x3a2410), Canvas.Rgb(0x8a5a2a)),
            _ => (Canvas.Rgb(0xf4ecd8), Canvas.Rgb(0x2e2620), Canvas.Rgb(0x6a5a48)),
        };
        if (bubble.Line.IsCommand)
            edge = Canvas.Rgb(0xe0a92e);
        paper = paper.WithAlpha(alpha);
        ink = ink.WithAlpha(alpha);
        edge = edge.WithAlpha(alpha);

        float line = (bubble.Line.IsCommand ? 3.5f : 2.5f) * scale;
        Canvas.Polygon([new Vector2(tip.X - 8f * scale, box.Y + box.Height - 2f), new Vector2(tip.X + 8f * scale, box.Y + box.Height - 2f), tip], edge);
        Raylib.DrawRectangleRounded(new Rectangle(box.X - line, box.Y - line, box.Width + line * 2f, box.Height + line * 2f), 0.45f, 6, edge);
        Raylib.DrawRectangleRounded(box, 0.4f, 6, paper);
        Canvas.Polygon([new Vector2(tip.X - 5f * scale, box.Y + box.Height - 1f), new Vector2(tip.X + 5f * scale, box.Y + box.Height - 1f), tip - new Vector2(0f, 4f * scale)], paper);
        if (open > 0.8f)
            Canvas.Text(bubble.Text, new Vector2(center.X, center.Y - size / 2f), size, ink, TextAlign.Center);
        if (bubble.Line.IsCommand)
            DrawCrown(new Vector2(box.X + 2f * scale, box.Y - 1f * scale), 11f * scale, alpha);
    }

    private static void DrawCrown(Vector2 at, float r, float alpha)
    {
        foreach (var (grow, color) in ((float, Color)[])[(1.3f, Canvas.Rgb(0x4a3008)), (1f, Canvas.Rgb(0xffd24a))])
        {
            float s = r * grow;
            Canvas.Rect(at.X - s, at.Y + s * 0.1f, s * 2f, s * 0.6f, color.WithAlpha(alpha));
            for (int i = -1; i <= 1; i++)
                Canvas.Polygon([new Vector2(at.X + (i - 0.42f) * s * 0.7f, at.Y + s * 0.2f), new Vector2(at.X + (i + 0.42f) * s * 0.7f, at.Y + s * 0.2f), new Vector2(at.X + i * s * 0.86f, at.Y - s * (i == 0 ? 0.9f : 0.7f))], color.WithAlpha(alpha));
        }
    }
}
