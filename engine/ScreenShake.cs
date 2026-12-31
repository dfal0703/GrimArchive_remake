using System.Numerics;

namespace Grim.Engine;

/// <summary>화면 흔들림. 세게 부딪힐수록 크게 흔들리고 금방 잦아든다.</summary>
public sealed class ScreenShake
{
    private const float DecayPerSecond = 2.6f;

    /// <summary>가장 세게 흔들릴 때의 크기(Canvas 픽셀).</summary>
    private const float MaxPixels = 22f;

    private readonly Random _random = new(3);
    private float _strength;

    public Vector2 Offset { get; private set; }

    /// <param name="strength">0~1. 이미 더 세게 흔들리고 있으면 바꾸지 않는다</param>
    public void Kick(float strength) => _strength = Math.Max(_strength, Math.Clamp(strength, 0f, 1f));

    public void Update(float dt)
    {
        _strength = Math.Max(0f, _strength - DecayPerSecond * dt);
        float power = _strength * _strength * MaxPixels;
        Offset = power < 0.1f ? Vector2.Zero : new Vector2(_random.NextSingle() * 2f - 1f, _random.NextSingle() * 2f - 1f) * power;
    }
}
