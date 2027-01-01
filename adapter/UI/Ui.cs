using System.Numerics;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.UI;

/// <summary>목록을 얼마나 내려 보았는지.</summary>
internal sealed class Scroll
{
    public float Offset { get; set; }
}

/// <summary>
/// 화면을 만드는 도구. 같은 함수를 한 프레임에 두 번 부른다. Update에서는 위에 있는 층부터 눌렸는지 보고,
/// Draw에서는 아래에 있는 층부터 그린다. 그래서 화면마다 누르기와 그리기를 따로 짜지 않아도 된다.
/// </summary>
internal sealed class Ui(GameHost host)
{
    private string? _owner;
    private string? _panel;
    private string? _held;
    private Rectangle? _clip;
    private (Note Note, Rectangle Anchor)? _note;

    public Theme Theme { get; } = new(host.Sprites);
    public SpriteBank Sprites => host.Sprites;

    /// <summary>지금이 그리는 차례인지. 아니면 눌렸는지 보는 차례다.</summary>
    public bool IsDrawing { get; private set; }

    public Vector2 Mouse => host.Input.Mouse;
    public float Time => host.Elapsed;

    /// <summary>마우스가 어느 패널에도 가려지지 않고 던전 위에 있는지.</summary>
    public bool IsOnDungeon => _owner is null && _held is null;

    /// <param name="layers">아래에 있는 것부터 적은 화면의 층</param>
    public void Update(IReadOnlyList<Action> layers)
    {
        IsDrawing = false;
        _owner = null;
        if (!host.Input.Left.Held && !host.Input.Left.Released)
            _held = null;
        for (int i = layers.Count - 1; i >= 0; i--)
            layers[i]();
    }

    public void Draw(IReadOnlyList<Action> layers)
    {
        IsDrawing = true;
        _note = null;
        foreach (var layer in layers)
            layer();
        if (_note is { } note)
            note.Note.Draw(Theme, note.Anchor);
    }

    /// <summary>그리지도 누르지도 않고 자리만 놓아 본다. 내용의 길이에 맞춰 틀을 그리는 패널이 먼저 부른다.</summary>
    public void Measure(Action layout)
    {
        var (wasDrawing, panel) = (IsDrawing, _panel);
        // 마우스가 있을 수 없는 이름의 패널이라 아무것도 눌리지 않는다.
        (IsDrawing, _panel) = (false, "measure");
        layout();
        (IsDrawing, _panel) = (wasDrawing, panel);
    }

    // 층과 포인터

    /// <summary>여기부터 그리는 것이 들어갈 패널. 이 네모 위의 마우스는 아래 층에 닿지 않는다.</summary>
    public void Panel(string name, Rectangle area)
    {
        _panel = name;
        if (!IsDrawing && _owner is null && Contains(area, Mouse))
            _owner = name;
    }

    /// <summary>틀까지 갖춘 패널.</summary>
    public void Panel(string name, Rectangle area, Slice frame)
    {
        Panel(name, area);
        Frame(frame, area);
    }

    /// <summary>화면 전체를 덮어 아래 층을 막는다.</summary>
    public void Cover(string name, float darkness = 0.55f)
    {
        var all = new Rectangle(0f, 0f, Canvas.Width, Canvas.Height);
        Panel(name, all);
        if (IsDrawing)
            Canvas.Rect(all, Color.Black.WithAlpha(darkness));
    }

    /// <summary>지금 패널 안의 이 네모를 가리키고 있는지.</summary>
    public bool IsOver(Rectangle area) =>
        _owner == _panel && _held is null && Contains(area, Mouse) && (_clip is null || Contains(_clip.Value, Mouse));

    /// <summary>이 네모를 이번 프레임에 눌렀는지.</summary>
    public bool Clicked(Rectangle area) => !IsDrawing && host.Input.Left.Pressed && IsOver(area);

    /// <summary>이 네모에서 누르기 시작해 아직 누르고 있는지. 네모 밖으로 나가도 이어진다.</summary>
    public bool Dragging(string name, Rectangle area)
    {
        if (Clicked(area))
            _held = name;
        return _held == name && host.Input.Left.Held;
    }

    private static bool Contains(Rectangle area, Vector2 at) => Raylib.CheckCollisionPointRec(at, area);

    // 글자

    /// <summary>네모 안에 한 줄을 쓴다. 넘치면 끝을 줄인다.</summary>
    public void Label(Rectangle area, string text, float size, Color? color = null, TextAlign align = TextAlign.Left, bool bold = false)
    {
        if (!IsDrawing || text.Length == 0)
            return;
        float x = align switch { TextAlign.Center => area.X + area.Width / 2f, TextAlign.Right => area.X + area.Width, _ => area.X };
        Canvas.Text(Canvas.Fit(text, size, area.Width, bold), new Vector2(x, area.Y + (area.Height - size) / 2f), size, color ?? Palette.Text, align, bold);
    }

    /// <summary>여러 줄로 나눠 쓴다. 차지한 높이를 돌려준다.</summary>
    public float Paragraph(Vector2 at, float width, string text, float size, Color? color = null)
    {
        var lines = Canvas.Wrap(text, size, width);
        for (int i = 0; IsDrawing && i < lines.Count; i++)
            Canvas.Text(lines[i], at + new Vector2(0f, i * (size + 6f)), size, color ?? Palette.Text);
        return lines.Count * (size + 6f);
    }

    /// <summary>이 네모를 가리키는 동안 설명을 띄운다.</summary>
    public void Hint(Rectangle area, Func<Note> note)
    {
        if (IsDrawing && IsOver(area))
            _note = (note(), area);
    }

    /// <summary>패널이 아닌 것을 가리키는 동안 설명을 띄운다. 누르는 것은 그대로 아래의 던전에 닿는다.</summary>
    public void Glance(Rectangle area, Func<Note> note)
    {
        if (IsDrawing && IsOnDungeon && Contains(area, Mouse))
            _note = (note(), area);
    }

    // 틀

    public void Frame(Slice slice, Rectangle area, Color? color = null)
    {
        if (IsDrawing)
            Theme.Draw(slice, area, color);
    }

    /// <summary>제목이 있는 패널의 틀. 제목 아래의 빈자리를 돌려준다.</summary>
    public Rectangle Window(Rectangle area, string title, Slice? header = null)
    {
        const float Head = 46f;
        Frame(Slice.Panel, area);
        var bar = new Rectangle(area.X + 6f, area.Y + 6f, area.Width - 12f, Head);
        Frame(header ?? Slice.Header, bar);
        Label(new Rectangle(bar.X + 18f, bar.Y, bar.Width - 36f, bar.Height), title, 27f, Palette.Text, bold: true);
        return new Rectangle(area.X + 20f, area.Y + Head + 20f, area.Width - 40f, area.Height - Head - 40f);
    }

    /// <summary>오른쪽 위의 닫기 단추. 눌렀으면 참.</summary>
    public bool CloseButton(Rectangle window)
    {
        var area = new Rectangle(window.X + window.Width - 50f, window.Y + 10f, 38f, 38f);
        bool clicked = Clicked(area);
        if (IsDrawing)
        {
            Icons.Cross(area.Center, 8f, 4f, IsOver(area) ? Palette.Text : Palette.Dim);
        }
        if (clicked)
            host.Sounds.Play(GameSounds.Close);
        return clicked;
    }

    // 누르는 것

    /// <param name="active">켜져 있는 상태로 그린다</param>
    public bool Button(Rectangle area, string text, bool enabled = true, bool active = false, float size = 24f, Func<Note>? note = null)
    {
        bool clicked = Press(area, enabled, active, note);
        Label(new Rectangle(area.X + 10f, area.Y, area.Width - 20f, area.Height), text, size, InkOf(enabled, active), TextAlign.Center, bold: active);
        return clicked;
    }

    /// <summary>글자 없는 단추. 위에 무엇을 그릴지는 부른 쪽이 정한다.</summary>
    public bool Press(Rectangle area, bool enabled = true, bool active = false, Func<Note>? note = null)
    {
        bool over = IsOver(area);
        if (IsDrawing)
        {
            Theme.Draw(!enabled ? Slice.ButtonOff : active ? Slice.ButtonActive : over && host.Input.Left.Held ? Slice.ButtonPressed : over ? Slice.ButtonHover : Slice.Button, area);
            if (active && over)
                Canvas.Rect(area.Inset(4f), Color.White.WithAlpha(0.06f));
        }
        if (note is not null)
            Hint(area, note);
        return Clicked(area) && Accept(enabled);
    }

    public static Color InkOf(bool enabled, bool active = false) => !enabled ? Palette.Off : active ? Palette.BronzeLight : Palette.Text;

    /// <summary>누를 수 있으면 딸깍, 아니면 거절하는 소리를 낸다.</summary>
    private bool Accept(bool enabled)
    {
        host.Sounds.Play(enabled ? GameSounds.Select : GameSounds.Denied, 0.7f);
        return enabled;
    }

    /// <summary>목록의 한 줄.</summary>
    public bool Row(Rectangle area, bool selected = false, bool enabled = true, Func<Note>? note = null)
    {
        Frame(selected ? Slice.RowSelected : enabled && IsOver(area) ? Slice.RowHover : Slice.Row, area);
        if (note is not null)
            Hint(area, note);
        return Clicked(area) && Accept(enabled);
    }

    public bool Tab(Rectangle area, string text, bool active)
    {
        Frame(active ? Slice.TabActive : Slice.Tab, area, !active && !IsOver(area) ? Canvas.Rgb(0xc8c0c0) : null);
        Label(new Rectangle(area.X + 8f, area.Y, area.Width - 16f, area.Height), text, 24f, active ? Palette.BronzeLight : Palette.Text, TextAlign.Center, bold: active);
        return Clicked(area) && Accept(true);
    }

    /// <summary>0에서 1 사이를 고르는 손잡이. 고른 값을 돌려준다.</summary>
    public float Slider(string name, Rectangle area, float value)
    {
        if (!IsDrawing && Dragging(name, new Rectangle(area.X - 12f, area.Y - 8f, area.Width + 24f, area.Height + 16f)))
            value = Math.Clamp((Mouse.X - area.X) / area.Width, 0f, 1f);
        Bar(area, value, Slice.BarBronze);
        Frame(Slice.Button, new Rectangle(area.X + area.Width * value - 11f, area.Y + area.Height / 2f - 17f, 22f, 34f));
        return value;
    }

    // 막대

    public void Bar(Rectangle area, float ratio, Slice fill, Color? color = null)
    {
        if (!IsDrawing)
            return;
        Theme.Draw(Slice.BarTrack, area);
        float width = (area.Width - 4f) * Math.Clamp(ratio, 0f, 1f);
        if (width >= 4f)
            Theme.Draw(fill, new Rectangle(area.X + 2f, area.Y + 2f, width, area.Height - 4f), color);
    }

    // 목록

    /// <summary>길어서 넘치는 내용을 휠로 내려 본다. EndScroll로 닫는다. 내용이 놓일 네모를 돌려준다.</summary>
    /// <param name="content">내용 전체의 높이</param>
    public Rectangle BeginScroll(Rectangle area, Scroll scroll, float content)
    {
        float hidden = Math.Max(0f, content - area.Height);
        if (!IsDrawing && IsOver(area))
            scroll.Offset -= host.Input.Wheel * 64f;
        scroll.Offset = Math.Clamp(scroll.Offset, 0f, hidden);
        if (IsDrawing)
        {
            if (hidden > 0f)
            {
                var track = new Rectangle(area.X + area.Width - 10f, area.Y, 10f, area.Height);
                float thumb = Math.Max(30f, area.Height * area.Height / content);
                Theme.Draw(Slice.ScrollTrack, track);
                Theme.Draw(Slice.ScrollThumb, track with { Y = area.Y + (area.Height - thumb) * scroll.Offset / hidden, Height = thumb });
            }
            Canvas.BeginClip(area);
        }
        _clip = area;
        // 넘치면 손잡이가 놓일 만큼 좁아진다.
        return new Rectangle(area.X, area.Y - scroll.Offset, area.Width - (hidden > 0f ? 14f : 0f), content);
    }

    public void EndScroll()
    {
        _clip = null;
        if (IsDrawing)
            Canvas.EndClip();
    }
}
