using System.Numerics;
using Raylib_cs;

namespace Grim.Engine;

/// <summary>마우스 단추 하나의 이번 프레임 상태.</summary>
public readonly record struct ButtonState(bool Pressed, bool Held, bool Released);

/// <summary>한 프레임의 입력. 실제 장치와 대본(InputScript)을 합쳐서 준다.</summary>
public sealed class InputState(InputScript? script)
{
    private readonly HashSet<KeyboardKey> _scriptKeys = [];
    private bool _scriptLeft;
    private bool _scriptDragging;
    private bool _scriptRight;

    /// <summary>Canvas 좌표로 바꾼 마우스 위치.</summary>
    public Vector2 Mouse { get; private set; }

    public ButtonState Left { get; private set; }
    public ButtonState Right { get; private set; }
    public ButtonState Middle { get; private set; }

    /// <summary>휠을 굴린 양. 위로 굴리면 양수다.</summary>
    public float Wheel { get; private set; }

    public bool Shift => Held(KeyboardKey.LeftShift) || Held(KeyboardKey.RightShift);
    public bool Control => Held(KeyboardKey.LeftControl) || Held(KeyboardKey.RightControl);

    public bool Pressed(KeyboardKey key) =>
        script is null ? Raylib.IsKeyPressed(key) : _scriptKeys.Contains(key);

    public bool Held(KeyboardKey key) =>
        script is null ? Raylib.IsKeyDown(key) : _scriptKeys.Contains(key);

    internal void Poll(Camera2D view, float now, float dt)
    {
        if (script is not null)
        {
            Play(script, now, dt);
            return;
        }
        Mouse = (Raylib.GetMousePosition() - view.Offset) / view.Zoom;
        Left = Read(MouseButton.Left);
        Right = Read(MouseButton.Right);
        Middle = Read(MouseButton.Middle);
        Wheel = Raylib.GetMouseWheelMove();
    }

    private static ButtonState Read(MouseButton button) =>
        new(Raylib.IsMouseButtonPressed(button), Raylib.IsMouseButtonDown(button), Raylib.IsMouseButtonReleased(button));

    private void Play(InputScript script, float now, float dt)
    {
        _scriptKeys.Clear();
        Wheel = 0f;
        bool left = _scriptLeft;
        bool right = _scriptRight;
        // 누르고 떼는 것이 한 프레임에 겹치지 않게, 누른 단추는 다음 프레임에 뗀다.
        _scriptLeft = false;
        _scriptRight = false;
        foreach (var step in script.Between(now - dt, now))
        {
            Mouse = step.At ?? Mouse;
            if (step.Kind is InputStepKind.LeftDown or InputStepKind.LeftUp)
                _scriptDragging = step.Kind == InputStepKind.LeftDown;
            _scriptLeft |= step.Kind == InputStepKind.LeftClick;
            _scriptRight |= step.Kind == InputStepKind.RightClick;
            Wheel += step.Kind == InputStepKind.Wheel ? step.Amount : 0f;
            if (step.Kind == InputStepKind.Key)
                _scriptKeys.Add(step.Key);
        }
        _scriptLeft |= _scriptDragging;
        Left = new ButtonState(_scriptLeft && !left, _scriptLeft, left && !_scriptLeft);
        Right = new ButtonState(_scriptRight && !right, _scriptRight, right && !_scriptRight);
        Middle = default;
    }
}

public enum InputStepKind
{
    Move,
    LeftClick,
    RightClick,
    Wheel,
    Key,

    /// <summary>왼쪽 단추를 누른 채 있는다. 다음 LeftUp까지 이어진다</summary>
    LeftDown,
    LeftUp,
}

/// <param name="Time">창을 연 뒤의 시각(초)</param>
/// <param name="At">마우스를 옮길 Canvas 위치. null이면 그대로 둔다</param>
public sealed record InputStep(float Time, InputStepKind Kind, Vector2? At = null, float Amount = 0f, KeyboardKey Key = KeyboardKey.Null);

/// <summary>정해진 시각에 넣을 입력의 목록. 창을 띄우지 않고 조작을 확인할 때 쓴다.</summary>
public sealed class InputScript(IEnumerable<InputStep> steps)
{
    private readonly InputStep[] _steps = [.. steps.OrderBy(step => step.Time)];

    internal IEnumerable<InputStep> Between(float after, float until) =>
        _steps.Where(step => step.Time > after && step.Time <= until);

    /// <summary>
    /// 한 줄에 하나씩 적은 대본을 읽는다. 예: <c>2.5 click 960 540</c>, <c>3 rclick 700 400</c>, <c>4 key Space</c>, <c>5 wheel -2</c>, <c>6 move 10 10</c>, <c>7 drag 100 100 400 300</c>
    /// </summary>
    public static InputScript Parse(string text)
    {
        var steps = new List<InputStep>();
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.Split('#')[0].Trim();
            if (line.Length == 0)
                continue;
            string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            float time = float.Parse(parts[0]);
            if (parts[1] == "drag")
            {
                // 누르고, 옮기고, 떼는 것이 저마다 다른 프레임이어야 끄는 것으로 읽힌다.
                var to = new Vector2(float.Parse(parts[4]), float.Parse(parts[5]));
                steps.Add(new InputStep(time, InputStepKind.LeftDown, Point(parts)));
                steps.Add(new InputStep(time + 0.1f, InputStepKind.Move, (Point(parts) + to) / 2f));
                steps.Add(new InputStep(time + 0.2f, InputStepKind.Move, to));
                steps.Add(new InputStep(time + 0.3f, InputStepKind.LeftUp, to));
                continue;
            }
            steps.Add(parts[1] switch
            {
                "move" => new InputStep(time, InputStepKind.Move, Point(parts)),
                "click" => new InputStep(time, InputStepKind.LeftClick, Point(parts)),
                "rclick" => new InputStep(time, InputStepKind.RightClick, Point(parts)),
                "wheel" => new InputStep(time, InputStepKind.Wheel, Amount: float.Parse(parts[2])),
                "key" => new InputStep(time, InputStepKind.Key, Key: KeyOf(parts[2])),
                _ => throw new FormatException($"모르는 입력: {line}"),
            });
        }
        return new InputScript(steps);

        static Vector2 Point(string[] parts) => new(float.Parse(parts[2]), float.Parse(parts[3]));

        // 숫자를 그대로 넘기면 이름이 아니라 번호로 읽힌다.
        static KeyboardKey KeyOf(string name) => name is [>= '0' and <= '9' and var digit]
            ? KeyboardKey.Zero + (digit - '0')
            : Enum.Parse<KeyboardKey>(name, ignoreCase: true);
    }
}
