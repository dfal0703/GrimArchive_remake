using Grim.Core.Economy;
using Grim.Core.World;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.UI;

/// <summary>마우스를 올리면 곁에 뜨는 설명. 제목 한 줄과 본문 몇 줄로 되어 있다.</summary>
internal sealed class Note(string title)
{
    private const float Width = 380f;
    private const float Pad = 16f;

    private readonly record struct Line(string Text, Color Color, float Size, bool Bold);

    private readonly List<Line> _lines = [new(title, Palette.BronzeLight, 25f, true)];

    public Note Add(string text, Color? color = null, float size = 21f)
    {
        if (text.Length > 0)
            _lines.Add(new Line(text, color ?? Palette.Text, size, false));
        return this;
    }

    /// <summary>드는 값. 모자라면 얼마가 있는지 함께 적는다.</summary>
    public Note Add(Cost cost, Treasury treasury)
    {
        Add(cost.Energy, treasury.Available.Energy, "생명 에너지");
        Add(cost.Shards, treasury.Available.Shards, "영혼 파편");
        return this;

        void Add(double need, double have, string name)
        {
            if (need > 0.0)
                this.Add(have + 1e-6 >= need ? $"{name} {Words.Whole(need)}" : $"{name} 필요 {Words.Whole(need)} / 사용 가능 {Words.Whole(have, false)}", have + 1e-6 >= need ? Palette.Dim : Palette.Danger);
        }
    }

    public void Draw(Theme theme, Rectangle anchor)
    {
        var lines = _lines.SelectMany(l => Canvas.Wrap(l.Text, l.Size, Width - Pad * 2f, l.Bold).Select(t => l with { Text = t })).ToList();
        float width = lines.Max(l => Canvas.TextWidth(l.Text, l.Size, l.Bold)) + Pad * 2f;
        float height = lines.Sum(l => l.Size + 5f) + Pad * 2f - 5f;
        // 가리킨 것의 위에 띄우고, 자리가 없으면 아래에 띄운다.
        float x = Math.Clamp(anchor.X + anchor.Width / 2f - width / 2f, 8f, Canvas.Width - width - 8f);
        float y = anchor.Y - height - 8f;
        if (y < 8f)
            y = Math.Min(anchor.Y + anchor.Height + 8f, Canvas.Height - height - 8f);
        theme.Draw(Slice.Tooltip, new Rectangle(x, y, width, height));
        y += Pad;
        foreach (var line in lines)
        {
            Canvas.Text(line.Text, new System.Numerics.Vector2(x + Pad, y), line.Size, line.Color, bold: line.Bold);
            y += line.Size + 5f;
        }
    }
}
