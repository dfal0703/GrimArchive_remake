using System.Numerics;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.UI;

/// <summary>패널 안에 위에서 아래로 한 덩이씩 쌓는다.</summary>
internal sealed class PanelStack(Ui ui)
{
    /// <summary>패널의 가장자리에서 띄우는 거리.</summary>
    public const float Pad = 18f;

    private Rectangle _panel;

    /// <summary>다음 덩이가 놓일 세로 자리.</summary>
    public float Y { get; private set; }

    /// <summary>지금까지 쌓은 것을 담을 패널의 높이.</summary>
    public float Height => Y - _panel.Y + Pad;

    private float X => _panel.X + Pad;
    private float Width => _panel.Width - Pad * 2f;

    /// <summary>패널의 맨 위에서부터 쌓기 시작한다.</summary>
    public void Begin(Rectangle panel)
    {
        _panel = panel;
        Y = panel.Y + 6f;
    }

    /// <summary>아래로 한 덩이를 차지한다.</summary>
    public Rectangle Take(float height, float gap = 8f)
    {
        var area = new Rectangle(X, Y, Width, height);
        Y += height + gap;
        return area;
    }

    public void Skip(float height) => Y += height;

    public void Title(string text, bool isOurs)
    {
        var bar = new Rectangle(_panel.X + 6f, Y, _panel.Width - 12f, 44f);
        ui.Frame(isOurs ? Slice.HeaderBlue : Slice.Header, bar);
        ui.Label(new Rectangle(bar.X + 16f, bar.Y, bar.Width - 32f, bar.Height), text, 26f, Palette.Text, bold: true);
        Y += 56f;
    }

    /// <summary>왼쪽에 그림 칸을 비우고 오른쪽에 세 줄을 쓴다. 그림 칸을 돌려준다.</summary>
    public Rectangle Head(string kind, string state, string place)
    {
        const float Size = 92f;
        var row = Take(Size);
        var line = new Rectangle(row.X + Size + 12f, row.Y, row.Width - Size - 12f, 26f);
        ui.Label(line, kind, 20f, Palette.Dim);
        ui.Label(line with { Y = row.Y + 30f }, state, 23f);
        ui.Label(line with { Y = row.Y + 60f }, place, 20f, Palette.Dim);
        return row with { Width = Size };
    }

    public void Line(string name, string value, Color? color = null)
    {
        var area = Take(24f, 4f);
        ui.Label(area, name, 21f, Palette.Dim);
        ui.Label(area, value, 21f, color ?? Palette.Text, TextAlign.Right);
    }

    public void Text(string text) => Y += ui.Paragraph(new Vector2(X, Y), Width, text, 20f, Palette.Dim) + 6f;

    public void Divide()
    {
        if (ui.IsDrawing)
            ui.Theme.DrawDivider(new Vector2(X, Y), Width);
        Y += 18f;
    }

    public void Gauge(double now, double most, Slice fill, string? text = null)
    {
        var bar = Take(24f);
        ui.Bar(bar, (float)(now / Math.Max(1.0, most)), fill);
        ui.Label(bar, text ?? $"{Words.Whole(now)} / {Words.Whole(most)}", 18f, Palette.Text, TextAlign.Center);
    }

    /// <summary>한 줄에 나란한 단추들. 누른 것의 번호를, 누르지 않았으면 −1을 돌려준다.</summary>
    public int Buttons(params (string Text, bool Enabled, Func<Note>? Note)[] buttons)
    {
        var row = Take(42f);
        int clicked = -1;
        for (int i = 0; i < buttons.Length; i++)
        {
            if (ui.Button(row.Column(i, buttons.Length, 6f), buttons[i].Text, buttons[i].Enabled, size: 22f, note: buttons[i].Note))
                clicked = i;
        }
        return clicked;
    }
}
