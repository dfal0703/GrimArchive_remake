using System.Numerics;
using Grim.Core.Combat;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.View;

/// <summary>날아가는 것의 모습.</summary>
internal static class MissileLook
{
    /// <summary>바닥에서 떠 있는 높이(칸).</summary>
    private static readonly Vector2 Height = new(0f, 0.42f);

    /// <summary>화면에 그릴 자리.</summary>
    public static Vector2 PlaceOf(Projectile shot) => shot.Position - Height;

    public static void Draw(Projectile shot, SpriteBank sprites, float time)
    {
        var at = PlaceOf(shot);
        float degrees = MathF.Atan2(shot.Direction.Y, shot.Direction.X) * 180f / MathF.PI;
        var look = SkillLook.Of(shot.Skill);
        var side = new Vector2(-shot.Direction.Y, shot.Direction.X) * 0.07f;
        Canvas.Polygon([at - shot.Direction * 0.7f, at + side, at - side], look.Color.WithAlpha(0.5f));
        switch (look.Missile)
        {
            case Missile.Bullet:
                sprites.Image("vfx/bullet").DrawTurned(at, new Vector2(0.42f, 0.42f), degrees);
                break;
            case Missile.Marble:
                Canvas.Circle(at, 0.16f, Canvas.Rgb(0x1c2a40));
                Canvas.Circle(at, 0.13f, Canvas.Rgb(0x5a9ae0));
                Canvas.Circle(at - new Vector2(0.04f, 0.05f), 0.045f, Color.White);
                break;
            case Missile.Bottle:
                var spin = Canvas.Direction(time * 14f) * 0.12f;
                Canvas.Line(at - spin, at + spin, 0.14f, Canvas.Rgb(0x2a4a18));
                Canvas.Line(at - spin * 0.8f, at + spin * 0.8f, 0.09f, look.Color);
                break;
            case Missile.Light:
                Canvas.Line(at - shot.Direction * 0.3f, at + shot.Direction * 0.15f, 0.1f, look.Color);
                Canvas.Circle(at + shot.Direction * 0.15f, 0.09f, Color.White);
                break;
            default:
                sprites.Image("vfx/arrow").Crisp().DrawTurned(at, new Vector2(0.7f, 0.7f), degrees);
                break;
        }
    }
}
