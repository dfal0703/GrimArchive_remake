using System.Numerics;
using Grim.Adapter.UI;
using Grim.Adapter.View;
using Grim.Core;
using Grim.Core.Commands;
using Grim.Core.Data;
using Grim.Engine;

namespace Grim.Adapter.Play;

/// <summary>던전 위에서 마우스가 하는 일.</summary>
internal enum ToolKind
{
    /// <summary>고르고 명령한다</summary>
    Hand,

    /// <summary>지을 곳을 고른다</summary>
    Build,

    /// <summary>방어 위치를 정한다</summary>
    Placement,
}

/// <summary>던전을 덮는 큰 창.</summary>
internal enum WindowKind
{
    None,
    Research,
    Codex,
    Humans,
    Works,
    Debug,
}

/// <summary>플레이 화면의 여러 부분이 함께 보고 고치는 것. 게임에 시키는 일은 모두 여기를 거친다.</summary>
internal sealed class Desk(GameContext context, Session session, GameHost host, StageView stage, CameraRig rig)
{
    private const float ComplaintSeconds = 2.4f;

    private (string Text, Vector2 At, float Age)? _complaint;

    public GameContext Context => context;
    public Session Session => session;
    public Game Game => session.Game;
    public GameData Data => session.Game.Data;
    public GameHost Host => host;
    public StageView Stage => stage;
    public CameraRig Rig => rig;
    public WorldView Camera => rig.Camera;
    public Selection Selection { get; } = new();
    public Notices Notices { get; } = new();

    public ToolKind Tool { get; private set; }
    public WindowKind Window { get; private set; }

    public bool IsPaused { get; set; }

    /// <summary>1, 2, 3배</summary>
    public int Speed { get; set; } = 1;

    /// <summary>게임에 시킨다. 받아들이지 않으면 까닭을 마우스 곁에 띄운다.</summary>
    public bool Do(Command command, string sound = GameSounds.Order)
    {
        if (session.Do(command) is { } refusal)
        {
            Complain(Words.Of(refusal));
            return false;
        }
        host.Sounds.Play(sound, 0.7f);
        return true;
    }

    public void Complain(string text)
    {
        _complaint = (text, host.Input.Mouse, 0f);
        host.Sounds.Play(GameSounds.Denied, 0.8f);
    }

    /// <summary>다른 일을 고르면 하던 일은 그만둔다.</summary>
    public void Take(ToolKind tool)
    {
        Tool = tool;
        if (tool != ToolKind.Hand)
            Window = WindowKind.None;
    }

    public void Show(WindowKind window)
    {
        Window = Window == window ? WindowKind.None : window;
        host.Sounds.Play(Window == WindowKind.None ? GameSounds.Close : GameSounds.Open);
        if (Window != WindowKind.None)
            Tool = ToolKind.Hand;
    }

    public void SetPaused(bool paused)
    {
        if (IsPaused == paused)
            return;
        IsPaused = paused;
        host.Sounds.Play(paused ? GameSounds.Pause : GameSounds.Resume);
    }

    public void Update(float dt)
    {
        Selection.Refresh(Game);
        Notices.Update(dt);
        if (_complaint is { } complaint)
            _complaint = complaint.Age + dt < ComplaintSeconds ? complaint with { Age = complaint.Age + dt } : null;
    }

    public void DrawComplaint(Theme theme)
    {
        if (_complaint is not { } complaint)
            return;
        const float Size = 23f;
        float width = Canvas.TextWidth(complaint.Text, Size) + 36f;
        float x = Math.Clamp(complaint.At.X - width / 2f, 8f, Canvas.Width - width - 8f);
        float y = Math.Clamp(complaint.At.Y - 62f - 10f * Ease.OutCubic(complaint.Age * 4f), 8f, Canvas.Height - 60f);
        float alpha = 1f - Ease.Clamp((complaint.Age - ComplaintSeconds + 0.4f) / 0.4f);
        theme.Draw(Slice.Tooltip, new Raylib_cs.Rectangle(x, y, width, 44f), Raylib_cs.Color.White.WithAlpha(alpha));
        Canvas.Text(complaint.Text, new Vector2(x + 18f, y + 10.5f), Size, Canvas.Rgb(0xffb0a0).WithAlpha(alpha));
    }
}
