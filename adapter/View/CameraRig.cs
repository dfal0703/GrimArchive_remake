using System.Numerics;
using Grim.Core.World;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.View;

/// <summary>화면을 움직이고 확대한다. 손을 떼면 부드럽게 멈춘다.</summary>
internal sealed class CameraRig
{
    private const float ClosestScale = 140f;
    private const float FarthestScale = 28f;

    /// <summary>1초에 화면 폭의 이만큼을 지나간다.</summary>
    private const float Pace = 0.95f;

    private readonly WorldView _camera;
    private readonly Rectangle _bounds;
    private Vector2 _target;
    private float _scale;
    private Vector2? _grab;

    public CameraRig(WorldView camera, Dungeon dungeon, Vector2 start)
    {
        _camera = camera;
        var rooms = dungeon.Rooms.Select(r => r.Area).ToList();
        float left = rooms.Min(r => r.X) - 1f;
        float top = rooms.Min(r => r.Y) - 1f;
        _bounds = new Rectangle(left, top, rooms.Max(r => r.Right) + 1f - left, rooms.Max(r => r.Bottom) + 1f - top);
        _camera.Center = _target = start;
        _scale = _camera.Scale;
    }

    /// <summary>그 자리로 부드럽게 옮긴다.</summary>
    public void MoveTo(Vector2 at) => _target = Clamp(at);

    /// <summary>그 자리로 곧바로 옮긴다. 미니맵을 끌 때 쓴다.</summary>
    public void JumpTo(Vector2 at) => _camera.Center = _target = Clamp(at);

    /// <param name="usesPointer">마우스가 패널이 아니라 던전 위에 있는지</param>
    public void Update(float dt, InputState input, bool usesPointer)
    {
        var push = Vector2.Zero;
        push.X += Held(input, KeyboardKey.D, KeyboardKey.Right) - Held(input, KeyboardKey.A, KeyboardKey.Left);
        push.Y += Held(input, KeyboardKey.S, KeyboardKey.Down) - Held(input, KeyboardKey.W, KeyboardKey.Up);
        if (push != Vector2.Zero)
            _target = Clamp(_target + Vector2.Normalize(push) * Pace * Canvas.Width / _camera.Scale * dt);

        if (input.Middle.Pressed && usesPointer)
            _grab = _camera.ToWorld(input.Mouse);
        if (!input.Middle.Held)
            _grab = null;
        if (_grab is { } held)
            JumpTo(_camera.Center + held - _camera.ToWorld(input.Mouse));

        if (usesPointer && input.Wheel != 0f)
            _scale = Math.Clamp(_scale * MathF.Pow(1.14f, input.Wheel), FarthestScale, ClosestScale);
        if (MathF.Abs(_scale - _camera.Scale) > 0.05f)
        {
            // 확대하는 동안 마우스가 가리키던 자리가 그대로 있게 한다.
            var shift = _camera.Center;
            _camera.ZoomAt(usesPointer ? input.Mouse : Canvas.Center, Ease.Approach(_camera.Scale, _scale, 16f, dt));
            _target = Clamp(_target + _camera.Center - shift);
        }
        _camera.Center = Vector2.Lerp(_camera.Center, _target, 1f - MathF.Exp(-14f * dt));
    }

    private static float Held(InputState input, KeyboardKey a, KeyboardKey b) => input.Held(a) || input.Held(b) ? 1f : 0f;

    private Vector2 Clamp(Vector2 at) => new(
        Math.Clamp(at.X, _bounds.X, _bounds.X + _bounds.Width), Math.Clamp(at.Y, _bounds.Y, _bounds.Y + _bounds.Height));
}
