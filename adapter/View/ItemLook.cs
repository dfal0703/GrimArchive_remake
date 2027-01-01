using System.Numerics;
using Grim.Core.Data;
using Grim.Core.World;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.View;

/// <summary>바닥에 놓였거나 누군가 들고 있는 물건의 모습.</summary>
internal static class ItemLook
{
    /// <param name="at">물건 한가운데의 자리(칸)</param>
    /// <param name="scale">바닥에 놓인 크기를 1로 본 크기</param>
    public static void Draw(Item item, Vector2 at, SpriteBank sprites, float time, float scale = 1f)
    {
        switch (item.Kind)
        {
            case ItemKind.Corpse:
                DrawCorpse(item, at, sprites, scale);
                break;
            case ItemKind.Salvage:
                DrawSalvage(item, at, sprites, scale);
                break;
            case ItemKind.Relic:
                var relic = sprites.Image("objects/relic");
                float height = 0.8f * scale;
                relic.Draw(new Rectangle(at.X - height * relic.Width / relic.Height / 2f, at.Y + 0.4f * scale - height, height * relic.Width / relic.Height, height));
                break;
            case ItemKind.CoreShard:
                DrawShard(at, time, scale);
                break;
            case ItemKind.Device:
                DrawDevice(at, time, scale);
                break;
            case ItemKind.Pack:
                DrawPack(item, at, sprites, scale);
                break;
        }
    }

    private static void DrawCorpse(Item item, Vector2 at, SpriteBank sprites, float scale)
    {
        if (item.Of is not { } definition)
            return;
        var sheet = sprites.SheetOf(definition);
        // 몫으로 나뉜 시체는 그만큼 작다.
        float size = UnitSprite.SizeOf(definition) * (float)Math.Sqrt(item.Share) * scale;
        var color = Canvas.Rgb(0xb4aab0);
        if (sheet.Has("death"))
            sheet.Draw("death", at + new Vector2(0f, 0.3f * scale), size * 0.92f, item.Id % 2 == 0, color);
        else
            // 쓰러진 그림이 없는 유닛은 선 그림을 눕힌다.
            sheet.Draw("idle", at + new Vector2(-0.42f * scale * definition.Size.Width, 0.12f * scale), size * 0.8f, false, color, degrees: 90f);
    }

    /// <summary>부서진 시설의 조각. 그 시설의 그림을 작게 기울여 놓는다.</summary>
    private static void DrawSalvage(Item item, Vector2 at, SpriteBank sprites, float scale)
    {
        if (item.From is null)
            return;
        var image = sprites.Image(StructureLook.PathOf(item.From));
        float height = 0.72f * scale;
        Canvas.Ellipse(at + new Vector2(0f, 0.3f * scale), 0.34f * scale, 0.12f * scale, Color.Black.WithAlpha(0.35f));
        image.DrawTurned(at, new Vector2(height * image.Width / image.Height, height), 16f + item.Id % 3 * 9f, Canvas.Rgb(0xa8988c));
    }

    /// <summary>분해한 시설. 부서진 조각과 헷갈리지 않게, 그 시설의 그림을 똑바로 세워 나무 판에 얹고 끈으로 묶는다.</summary>
    private static void DrawPack(Item item, Vector2 at, SpriteBank sprites, float scale)
    {
        if (item.From is not { } definition)
            return;
        float half = 0.42f * scale;
        float floor = at.Y + 0.4f * scale;
        Canvas.Ellipse(new Vector2(at.X, floor), half * 1.1f, 0.12f * scale, Color.Black.WithAlpha(0.35f));
        if (definition.Kind == StructureKind.Tower)
            sprites.Sheet(StructureLook.PathOf(definition)).Draw("idle", new Vector2(at.X, floor - 0.06f * scale), 0.95f * scale);
        else
            sprites.Image(StructureLook.PathOf(definition)).DrawFitted(new Rectangle(at.X - half * 0.9f, floor - 0.8f * scale, half * 1.8f, 0.74f * scale));
        Canvas.Rect(at.X - half, floor - 0.1f * scale, half * 2f, 0.13f * scale, Canvas.Rgb(0x3a2416));
        Canvas.Rect(at.X - half * 0.95f, floor - 0.085f * scale, half * 1.9f, 0.08f * scale, Canvas.Rgb(0xa8743c));
        foreach (float side in (ReadOnlySpan<float>)[-0.45f, 0.45f])
            Canvas.Rect(at.X + half * side - 0.02f * scale, floor - 0.66f * scale, 0.045f * scale, 0.6f * scale, Canvas.Rgb(0xe0c48a));
    }

    /// <summary>코어에서 떨어져 나온 잔해. 아직 빛이 남아 있다.</summary>
    private static void DrawShard(Vector2 at, float time, float scale)
    {
        float r = 0.34f * scale;
        at.Y += MathF.Sin(time * 2f) * 0.04f;
        DrawStone(at, r, Canvas.Rgb(0x3a2018));
        r *= 0.84f;
        DrawStone(at, r, Canvas.Mix(Canvas.Rgb(0xffb04a), Canvas.Rgb(0xffe9b0), 0.5f + 0.5f * MathF.Sin(time * 3f)));
        Canvas.Polygon([at + new Vector2(0f, -r * 1.3f), at + new Vector2(r * 0.12f, r * 0.2f), at + new Vector2(-r * 0.4f, r * 0.9f), at + new Vector2(-r * 0.6f, -r * 0.3f)], Canvas.Rgb(0xd87a2c));
    }

    private static void DrawStone(Vector2 at, float r, Color color) =>
        Canvas.Polygon([at + new Vector2(0f, -r * 1.3f), at + new Vector2(r * 0.62f, -r * 0.2f), at + new Vector2(r * 0.3f, r), at + new Vector2(-r * 0.4f, r * 0.9f), at + new Vector2(-r * 0.6f, -r * 0.3f)], color);

    /// <summary>인류가 코어에 결합하는 장치. 차가운 빛이 도는 상자다.</summary>
    private static void DrawDevice(Vector2 at, float time, float scale)
    {
        float r = 0.3f * scale;
        Canvas.Ellipse(at + new Vector2(0f, r), r * 1.1f, r * 0.4f, Color.Black.WithAlpha(0.35f));
        Canvas.Rect(at.X - r, at.Y - r, r * 2f, r * 2f, Canvas.Rgb(0x1b2230));
        Canvas.Rect(at.X - r * 0.86f, at.Y - r * 0.86f, r * 1.72f, r * 1.72f, Canvas.Rgb(0x5b6f8a));
        Canvas.Ring(at, r * 0.5f, r * 0.16f, Canvas.Mix(Canvas.Rgb(0x4fb7ff), Color.White, 0.3f + 0.3f * MathF.Sin(time * 5f)));
        Canvas.Circle(at, r * 0.2f, Canvas.Rgb(0xc8ecff));
    }
}
