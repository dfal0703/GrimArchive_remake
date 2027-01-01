using System.Numerics;
using Grim.Adapter.View;
using Grim.Core.Data;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.UI;

/// <summary>도형으로 그리는 작은 그림. r은 그림의 반쪽 크기다.</summary>
internal static class Icons
{
    private static readonly Color Outline = Canvas.Rgb(0x120e16);

    // 자원

    /// <summary>생명 에너지. 잎처럼 생긴 불꽃이다.</summary>
    public static void Energy(Vector2 at, float r)
    {
        Leaf(at, r * 1.16f, Outline);
        Leaf(at, r, Canvas.Rgb(0x57b04a));
        Leaf(at + new Vector2(0f, r * 0.2f), r * 0.58f, Canvas.Rgb(0xc8f59a));
    }

    private static void Leaf(Vector2 at, float r, Color color)
    {
        Canvas.Circle(at + new Vector2(0f, r * 0.3f), r * 0.68f, color);
        Canvas.Polygon([at + new Vector2(0f, -r), at + new Vector2(r * 0.64f, r * 0.12f), at + new Vector2(-r * 0.64f, r * 0.12f)], color);
    }

    /// <summary>영혼 파편. 모난 수정이다.</summary>
    public static void Shard(Vector2 at, float r)
    {
        Crystal(at, r * 1.18f, Outline, Outline);
        Crystal(at, r, Canvas.Rgb(0xd6c4ff), Canvas.Rgb(0x8a63e0));
    }

    private static void Crystal(Vector2 at, float r, Color left, Color right)
    {
        Canvas.Polygon([at + new Vector2(0f, -r), at + new Vector2(0f, r), at + new Vector2(-r * 0.6f, r * 0.3f), at + new Vector2(-r * 0.6f, -r * 0.3f)], left);
        Canvas.Polygon([at + new Vector2(0f, -r), at + new Vector2(r * 0.6f, -r * 0.3f), at + new Vector2(r * 0.6f, r * 0.3f), at + new Vector2(0f, r)], right);
    }

    // 배속

    /// <param name="bars">0이면 멈춤, 아니면 화살촉의 수</param>
    public static void Pace(Vector2 at, float r, int bars, Color color)
    {
        if (bars == 0)
        {
            Canvas.Rect(at.X - r * 0.6f, at.Y - r * 0.75f, r * 0.42f, r * 1.5f, color);
            Canvas.Rect(at.X + r * 0.18f, at.Y - r * 0.75f, r * 0.42f, r * 1.5f, color);
            return;
        }
        float width = r * 0.86f;
        float left = at.X - width * bars / 2f;
        for (int i = 0; i < bars; i++)
            Canvas.Polygon([new Vector2(left + i * width, at.Y - r * 0.75f), new Vector2(left + (i + 1) * width, at.Y), new Vector2(left + i * width, at.Y + r * 0.75f)], color);
    }

    /// <summary>톱니바퀴</summary>
    public static void Gear(Vector2 at, float r, Color color)
    {
        for (int i = 0; i < 4; i++)
        {
            var axis = Canvas.Direction(MathF.PI * i / 4f);
            Canvas.Line(at - axis * r, at + axis * r, r * 0.42f, color);
        }
        Canvas.Ring(at, r * 0.76f, r * 0.42f, color);
        Canvas.Circle(at, r * 0.3f, Palette.Ink);
    }

    /// <summary>가위표</summary>
    public static void Cross(Vector2 at, float r, float thickness, Color color)
    {
        Canvas.Line(at + new Vector2(-r, -r), at + new Vector2(r, r), thickness, color);
        Canvas.Line(at + new Vector2(r, -r), at + new Vector2(-r, r), thickness, color);
    }

    /// <summary>위로 가는 화살촉</summary>
    public static void Up(Vector2 at, float r, Color color) =>
        Canvas.Polygon([at + new Vector2(0f, -r * 0.7f), at + new Vector2(r, r * 0.6f), at + new Vector2(-r, r * 0.6f)], color);

    // 기술

    /// <summary>기술의 움직임을 본뜬 그림.</summary>
    public static void Skill(SkillDefinition skill, Vector2 at, float r, bool isReady = true)
    {
        var look = SkillLook.Of(skill);
        var ink = isReady ? look.Color : Canvas.Mix(look.Color, Palette.StoneLight, 0.7f);
        float t = r * 0.2f;
        switch (look.Swing)
        {
            case Swing.Slash:
                Canvas.Arc(at + new Vector2(-r * 0.3f, r * 0.3f), r * 1.05f, t * 1.6f, 0.02f, 0.235f, ink);
                break;
            case Swing.Spin:
                Canvas.Arc(at, r * 0.8f, t * 1.4f, 0.05f, 0.42f, ink);
                Canvas.Arc(at, r * 0.8f, t * 1.4f, 0.55f, 0.92f, ink);
                break;
            case Swing.Thrust:
                Canvas.Line(at + new Vector2(-r * 0.7f, r * 0.7f), at + new Vector2(r * 0.4f, -r * 0.4f), t, ink);
                Canvas.Polygon([at + new Vector2(r * 0.8f, -r * 0.8f), at + new Vector2(r * 0.62f, -r * 0.1f), at + new Vector2(r * 0.1f, -r * 0.62f)], ink);
                break;
            case Swing.Bash:
                for (int i = 0; i < 4; i++)
                {
                    var axis = Canvas.Direction(MathF.PI * i / 4f + 0.2f);
                    Canvas.Line(at + axis * r * 0.3f, at + axis * r * 0.9f, t, ink);
                    Canvas.Line(at - axis * r * 0.3f, at - axis * r * 0.9f, t, ink);
                }
                Canvas.Circle(at, r * 0.32f, ink);
                break;
            case Swing.Smash:
                Canvas.Polygon([at + new Vector2(-r * 0.55f, -r * 0.85f), at + new Vector2(r * 0.55f, -r * 0.85f), at + new Vector2(0f, r * 0.45f)], ink);
                Canvas.Rect(at.X - r * 0.85f, at.Y + r * 0.6f, r * 1.7f, t * 1.2f, ink);
                break;
            case Swing.Shot:
                Canvas.Line(at + new Vector2(-r * 0.85f, 0f), at + new Vector2(r * 0.3f, 0f), t, ink);
                Canvas.Polygon([at + new Vector2(r * 0.9f, 0f), at + new Vector2(r * 0.15f, r * 0.45f), at + new Vector2(r * 0.15f, -r * 0.45f)], ink);
                break;
            case Swing.String:
                for (int i = 0; i < 3; i++)
                    Canvas.Line(at + new Vector2((i - 1) * r * 0.5f, -r * 0.85f), at + new Vector2((i - 1) * r * 0.2f, r * 0.5f), t * 0.6f, ink);
                Canvas.Circle(at + new Vector2(0f, r * 0.6f), r * 0.28f, ink);
                break;
            case Swing.Bless:
                Canvas.Rect(at.X - r * 0.24f, at.Y - r * 0.8f, r * 0.48f, r * 1.6f, ink);
                Canvas.Rect(at.X - r * 0.8f, at.Y - r * 0.24f, r * 1.6f, r * 0.48f, ink);
                break;
            case Swing.Shout:
                Canvas.Circle(at + new Vector2(-r * 0.6f, 0f), r * 0.24f, ink);
                Canvas.Arc(at + new Vector2(-r * 0.6f, 0f), r * 0.75f, t, 0.12f, 0.38f, ink);
                Canvas.Arc(at + new Vector2(-r * 0.6f, 0f), r * 1.25f, t, 0.12f, 0.38f, ink);
                break;
            case Swing.Point:
                Canvas.Ring(at, r * 0.72f, t, ink);
                Canvas.Line(at + new Vector2(-r, 0f), at + new Vector2(r, 0f), t * 0.7f, ink);
                Canvas.Line(at + new Vector2(0f, -r), at + new Vector2(0f, r), t * 0.7f, ink);
                break;
            case Swing.Call:
                Canvas.Ring(at, r * 0.9f, t * 0.8f, ink);
                for (int i = 0; i < 5; i++)
                {
                    var a = Canvas.Direction(-MathF.PI / 2f + MathF.Tau * i / 5f) * r * 0.8f;
                    var b = Canvas.Direction(-MathF.PI / 2f + MathF.Tau * (i + 2) / 5f) * r * 0.8f;
                    Canvas.Line(at + a, at + b, t * 0.5f, ink);
                }
                break;
            default:
                // 때리지 않고 자리만 옮기는 기술
                Canvas.Polygon([at + new Vector2(r * 0.8f, -r * 0.1f), at + new Vector2(0f, -r * 0.75f), at + new Vector2(0f, r * 0.55f)], ink);
                Canvas.Polygon([at + new Vector2(0f, -r * 0.1f), at + new Vector2(-r * 0.8f, -r * 0.75f), at + new Vector2(-r * 0.8f, r * 0.55f)], ink);
                break;
        }
    }

    // 상태

    private static Color ColorOf(StatusKind kind) => Canvas.Rgb(kind switch
    {
        StatusKind.Stun or StatusKind.Stagger => 0xffe08au,
        StatusKind.Root or StatusKind.Caught => 0xff8a5au,
        StatusKind.Taunt => 0xff6a5au,
        StatusKind.Slow => 0x9cc8f0u,
        StatusKind.HealCut => 0xc05080u,
        StatusKind.Poison => 0x8fd04au,
        StatusKind.Mend => 0x9be08au,
        StatusKind.Guard or StatusKind.Lock => 0xd8c8a0u,
        StatusKind.AttackUp => 0xffa040u,
        StatusKind.PlayDead => 0xa0a0b8u,
        _ => 0x9a7ac0u,
    });

    /// <summary>상태이상 하나. 남은 시간만큼 둘레가 줄어든다.</summary>
    public static void Status(StatusKind kind, Vector2 at, float r, float left)
    {
        var ink = ColorOf(kind);
        Canvas.Circle(at, r, Outline);
        Canvas.Arc(at, r * 0.96f, r * 0.2f, 0f, Math.Clamp(left, 0f, 1f), ink);
        float s = r * 0.52f;
        float t = r * 0.2f;
        switch (kind)
        {
            case StatusKind.Stun or StatusKind.Stagger:
                for (int i = 0; i < 3; i++)
                {
                    var axis = Canvas.Direction(MathF.PI * i / 3f + 0.3f);
                    Canvas.Line(at - axis * s, at + axis * s, t, ink);
                }
                break;
            case StatusKind.Root or StatusKind.Caught:
                Canvas.Ring(at, s, t, ink);
                Canvas.Line(at + new Vector2(0f, -s), at + new Vector2(0f, s), t, ink);
                break;
            case StatusKind.Taunt:
                Canvas.Rect(at.X - t * 0.6f, at.Y - s, t * 1.2f, s * 1.2f, ink);
                Canvas.Rect(at.X - t * 0.6f, at.Y + s * 0.55f, t * 1.2f, t * 1.2f, ink);
                break;
            case StatusKind.Slow or StatusKind.Shock:
                Canvas.Polygon([at + new Vector2(0f, s), at + new Vector2(s, -s * 0.5f), at + new Vector2(-s, -s * 0.5f)], ink);
                break;
            case StatusKind.Poison or StatusKind.HealCut:
                Canvas.Circle(at + new Vector2(0f, s * 0.3f), s * 0.62f, ink);
                Canvas.Polygon([at + new Vector2(0f, -s), at + new Vector2(s * 0.58f, s * 0.15f), at + new Vector2(-s * 0.58f, s * 0.15f)], ink);
                break;
            case StatusKind.Mend:
                Canvas.Rect(at.X - t * 0.7f, at.Y - s, t * 1.4f, s * 2f, ink);
                Canvas.Rect(at.X - s, at.Y - t * 0.7f, s * 2f, t * 1.4f, ink);
                break;
            case StatusKind.AttackUp:
                Canvas.Polygon([at + new Vector2(0f, -s), at + new Vector2(s, s * 0.6f), at + new Vector2(-s, s * 0.6f)], ink);
                break;
            default:
                Canvas.Polygon([at + new Vector2(-s, -s * 0.8f), at + new Vector2(s, -s * 0.8f), at + new Vector2(s * 0.8f, s * 0.3f), at + new Vector2(0f, s), at + new Vector2(-s * 0.8f, s * 0.3f)], ink);
                break;
        }
    }

    // 얼굴

    /// <summary>칸 안에 담은 유닛의 모습.</summary>
    public static void Portrait(Ui ui, UnitDefinition unit, Rectangle slot, Color? color = null)
    {
        ui.Frame(Slice.Slot, slot);
        if (!ui.IsDrawing)
            return;
        ui.Sprites.SheetOf(unit).Draw("idle", new Vector2(slot.X + slot.Width / 2f, slot.Y + slot.Height * 0.93f), slot.Height * 1.02f, mirrored: true, color);
    }

    /// <summary>칸 안에 담은 시설의 모습.</summary>
    public static void Picture(Ui ui, StructureDefinition structure, Rectangle slot, Color? color = null)
    {
        ui.Frame(Slice.Slot, slot);
        if (!ui.IsDrawing)
            return;
        if (structure.Kind == StructureKind.Tower)
        {
            ui.Sprites.Sheet(StructureLook.PathOf(structure)).Draw("idle", new Vector2(slot.X + slot.Width / 2f, slot.Y + slot.Height * 0.93f), slot.Height, false, color);
            return;
        }
        ui.Sprites.Image(StructureLook.PathOf(structure)).DrawFitted(slot.Inset(slot.Width * 0.08f), color);
    }
}
