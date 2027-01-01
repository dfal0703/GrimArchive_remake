using System.Numerics;
using Grim.Adapter.UI;
using Grim.Adapter.View;
using Grim.Core;
using Grim.Core.Commands;
using Grim.Core.Data;
using Grim.Core.Units;
using Grim.Core.World;
using Grim.Engine;
using Raylib_cs;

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

    /// <summary>시설을 옮길 곳을 고른다</summary>
    Move,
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
    private const float FullSeconds = 0.7f;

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

    /// <summary>정원이 차서 방금 유닛을 더 받지 못한 방과, 그러고 흐른 비율(0~1).</summary>
    public (Room Room, float Age)? FullRoom { get; private set; }

    /// <summary>1, 2, 3배</summary>
    public int Speed { get; private set; } = 1;

    /// <summary>게임에 시킨다. 받아들이지 않으면 까닭을 마우스 곁에 띄운다.</summary>
    public bool Do(Command command, string sound = GameSounds.Order)
    {
        if (session.Do(command) is { } refusal)
        {
            Refuse(refusal);
            return false;
        }
        host.Sounds.Play(sound, 0.7f);
        return true;
    }

    /// <summary>쉬고 있는 유닛 가운데 가장 가까운 하나에게 시킨다. 그 유닛이 갈 수 없으면 그다음으로 가까운 유닛에게 시킨다.</summary>
    public void SendNearest(Vector2 to, Func<int[], Command> order)
    {
        Refusal? nearest = null;
        foreach (var hand in Game.Units.Where(u => u.IsSpare).OrderBy(u => Vector2.Distance(u.Position, to)).ToList())
        {
            if (session.Do(order([hand.Id])) is not { } refusal)
            {
                host.Sounds.Play(GameSounds.Order, 0.7f);
                return;
            }
            nearest ??= refusal;
            if (refusal is not (Refusal.RoomFull or Refusal.NoWay or Refusal.DoorShut))
                break;
        }
        Refuse(nearest ?? Refusal.NoWorker);
    }

    private void Refuse(Refusal refusal)
    {
        Complain(Words.Of(refusal));
        if (refusal == Refusal.RoomFull && Game.Population.LastFull is { } room)
            FullRoom = (room, 0f);
    }

    /// <summary>이 네모(칸 좌표) 안에 있는, 명령을 내릴 수 있는 유닛들.</summary>
    public IEnumerable<Unit> CommandableIn(Rectangle area) =>
        Game.Units.Where(u => u.IsCommandable && u.IsPresent && Raylib.CheckCollisionPointRec(u.Position, area));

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

    /// <summary>멈춰 있었으면 다시 흐르게 한다.</summary>
    public void Run(int speed)
    {
        Speed = speed;
        SetPaused(false);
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
        if (FullRoom is { } full)
            FullRoom = full.Age + dt / FullSeconds < 1f ? full with { Age = full.Age + dt / FullSeconds } : null;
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
        theme.Draw(Slice.Tooltip, new Rectangle(x, y, width, 44f), Color.White.WithAlpha(alpha));
        Canvas.Text(complaint.Text, new Vector2(x + 18f, y + 10.5f), Size, Canvas.Rgb(0xffb0a0).WithAlpha(alpha));
    }
}
