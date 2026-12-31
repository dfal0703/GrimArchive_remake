using System.Numerics;
using Grim.Core.World;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.View;

/// <summary>화면을 움직이고 확대한다. 손을 떼면 부드럽게 멈춘다. 한 번에 한 층만 비춘다.</summary>
internal sealed class CameraRig
{
    private const float ClosestScale = 140f;
    private const float FarthestScale = 28f;

    /// <summary>1초에 화면 폭의 이만큼을 지나간다.</summary>
    private const float Pace = 0.95f;

    private readonly Dungeon _dungeon;

    /// <summary>떠나온 층마다 보던 자리와 배율.</summary>
    private readonly Dictionary<Floor, (Vector2 At, float Scale)> _left = [];

    private Vector2 _target;
    private float _scale;
    private Vector2? _grab;

    public CameraRig(Dungeon dungeon, Vector2 start)
    {
        _dungeon = dungeon;
        Floor = dungeon.FloorAt(Cell.At(start));
        Camera.Center = _target = start;
        _scale = Camera.Scale;
    }

    public WorldView Camera { get; } = new();

    /// <summary>지금 비추는 층.</summary>
    public Floor Floor { get; private set; }

    /// <summary>곧바로 그 층을 비춘다. 전에 보던 층이면 보던 자리로 돌아가고, 처음이면 양 끝의 벽까지 보이게 비춘다.</summary>
    public void Show(Floor floor)
    {
        if (floor == Floor)
            return;
        _left[Floor] = (_target, _scale);
        Floor = floor;
        _grab = null;
        (_target, _scale) = _left.TryGetValue(floor, out var view) ? view
            : (floor.Area.Center, Math.Clamp((float)Canvas.Width / floor.Area.Grow(1).Width, FarthestScale, _scale));
        Camera.Center = _target;
        Camera.Scale = _scale;
    }

    /// <summary>그 자리로 부드럽게 옮긴다. 다른 층에 있는 자리면 곧바로 그리로 바뀐다.</summary>
    public void MoveTo(Vector2 at)
    {
        var floor = _dungeon.FloorAt(Cell.At(at));
        bool isHere = floor == Floor;
        Show(floor);
        if (isHere)
            _target = Clamp(at);
        else
            JumpTo(at);
    }

    /// <summary>비추고 있는 층 안에서 그 자리로 곧바로 옮긴다. 미니맵을 끌 때 쓴다.</summary>
    public void JumpTo(Vector2 at) => Camera.Center = _target = Clamp(at);

    /// <param name="usesPointer">마우스가 패널이 아니라 던전 위에 있는지</param>
    public void Update(float dt, InputState input, bool usesPointer)
    {
        var push = Vector2.Zero;
        push.X += Held(input, KeyboardKey.D, KeyboardKey.Right) - Held(input, KeyboardKey.A, KeyboardKey.Left);
        push.Y += Held(input, KeyboardKey.S, KeyboardKey.Down) - Held(input, KeyboardKey.W, KeyboardKey.Up);
        if (push != Vector2.Zero)
            _target = Clamp(_target + Vector2.Normalize(push) * Pace * Canvas.Width / Camera.Scale * dt);

        if (input.Middle.Pressed && usesPointer)
            _grab = Camera.ToWorld(input.Mouse);
        if (!input.Middle.Held)
            _grab = null;
        if (_grab is { } held)
            JumpTo(Camera.Center + held - Camera.ToWorld(input.Mouse));

        if (usesPointer && input.Wheel != 0f)
            _scale = Math.Clamp(_scale * MathF.Pow(1.14f, input.Wheel), FarthestScale, ClosestScale);
        if (MathF.Abs(_scale - Camera.Scale) > 0.05f)
        {
            // 확대하는 동안 마우스가 가리키던 자리가 그대로 있게 한다.
            var shift = Camera.Center;
            Camera.ZoomAt(usesPointer ? input.Mouse : Canvas.Center, Ease.Approach(Camera.Scale, _scale, 16f, dt));
            _target = Clamp(_target + Camera.Center - shift);
        }
        Camera.Center = Clamp(Vector2.Lerp(Camera.Center, _target, 1f - MathF.Exp(-14f * dt)));
    }

    private static float Held(InputState input, KeyboardKey a, KeyboardKey b) => input.Held(a) || input.Held(b) ? 1f : 0f;

    /// <summary>화면의 한가운데가 비추는 층을 벗어나지 않게 한다.</summary>
    private Vector2 Clamp(Vector2 at)
    {
        var bounds = Floor.Area.Grow(1);
        return new Vector2(Math.Clamp(at.X, bounds.X, bounds.Right), Math.Clamp(at.Y, bounds.Y, bounds.Bottom));
    }
}
