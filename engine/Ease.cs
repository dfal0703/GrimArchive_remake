namespace Grim.Engine;

/// <summary>0~1의 진행도를 움직임의 느낌으로 바꾼다.</summary>
public static class Ease
{
    public static float Clamp(float t) => Math.Clamp(t, 0f, 1f);

    public static float OutCubic(float t) => 1f - MathF.Pow(1f - Clamp(t), 3f);

    public static float InCubic(float t) => MathF.Pow(Clamp(t), 3f);

    public static float InOut(float t)
    {
        t = Clamp(t);
        return t * t * (3f - 2f * t);
    }

    /// <summary>목표를 살짝 넘었다가 돌아온다.</summary>
    public static float OutBack(float t)
    {
        const float Overshoot = 1.7f;
        t = Clamp(t) - 1f;
        return 1f + (Overshoot + 1f) * t * t * t + Overshoot * t * t;
    }

    /// <summary>0에서 1로 갔다가 다시 0으로 돌아온다.</summary>
    public static float Pulse(float t) => MathF.Sin(MathF.PI * Clamp(t));

    /// <summary>프레임 간격과 상관없이 같은 빠르기로 목표에 다가간다.</summary>
    public static float Approach(float value, float target, float speed, float dt) =>
        value + (target - value) * (1f - MathF.Exp(-speed * dt));
}
