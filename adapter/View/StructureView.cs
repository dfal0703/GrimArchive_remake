using System.Numerics;
using Grim.Core;
using Grim.Core.Data;
using Grim.Core.World;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.View;

/// <summary>시설과 함정을 그린다. 계획, 공사, 가동, 고장이 한눈에 구별되게 한다.</summary>
internal sealed class StructureView(Game game, SpriteBank sprites)
{
    /// <summary>코어 그림에서 태엽 열쇠가 차지하는 윗부분의 비율. 열쇠만 따로 돌린다.</summary>
    private const float CoreKey = 0.125f;

    /// <summary>수선소 지붕의 태엽 열쇠.</summary>
    private const float WorkshopKey = 0.115f;

    /// <summary>바닥에 붙어 있어 유닛의 발밑에 깔리는 것인지.</summary>
    public static bool IsFlat(Structure structure) => structure.Definition.Kind is StructureKind.Trap or StructureKind.Stairs;

    /// <summary>플레이어의 화면에 보이는지. 알아채지 못한 야생의 함정은 보이지 않고, 분해해서 바닥에 둔 시설은 물건으로만 보인다.</summary>
    public bool IsVisible(Structure structure) =>
        !structure.IsAway && game.Territory.IsKnown(structure.Room) && (!structure.Definition.IsTrap || game.Traps.IsFound(structure));

    /// <summary>그림이 놓이는 네모. 아래 끝이 차지한 칸의 아래 끝에 닿고, 높은 시설은 위로 솟는다.</summary>
    public Rectangle BoxOf(StructureDefinition definition, CellRect area)
    {
        if (definition.Kind == StructureKind.Wall)
            return new Rectangle(area.X, area.Bottom - WallLook.Height, area.Width, WallLook.Height);
        if (definition.Kind == StructureKind.Stairs)
            return DungeonView.Box(area);
        var (width, height) = PictureSize(definition);
        float scale = area.Width * StructureLook.WidthOf(definition) / width;
        if (definition.IsTrap)
            // 함정은 바닥의 칸 안에 들어가게 그린다.
            scale = Math.Min(scale, area.Height * 1.08f / height);
        float w = width * scale;
        float h = height * scale;
        return new Rectangle(area.Center.X - w / 2f, area.Bottom - h - (definition.IsTrap ? 0f : 0.04f), w, h);
    }

    private (float Width, float Height) PictureSize(StructureDefinition definition)
    {
        if (definition.Kind == StructureKind.Tower)
            return (1f, 1.25f);
        var image = sprites.Image(StructureLook.PathOf(definition));
        return (image.Width, image.Height);
    }

    /// <summary>그 자리에 그릴 그림과 놓일 네모. 성벽은 이웃한 성벽과 이어지는 조각을 고른다.</summary>
    /// <param name="isPlan">아직 짓지 않은 자리인지. 계획은 다른 계획과도 이어 보여 준다</param>
    private (SpriteImage Image, Rectangle Source, Rectangle Target) PictureAt(StructureDefinition definition, CellRect area, bool isPlan)
    {
        if (definition.Kind == StructureKind.Wall)
        {
            var (source, target) = WallLook.PartAt(area.Corner, cell =>
                game.Dungeon.StructureAt(cell) is { Definition.Kind: StructureKind.Wall } wall && (isPlan || wall is { IsBuilt: true, IsSolid: true }));
            return (sprites.Image(StructureLook.PartsOf(definition)), source, target);
        }
        var image = sprites.Image(StructureLook.PathOf(definition));
        return (image, new Rectangle(0f, 0f, image.Width, image.Height), BoxOf(definition, area));
    }

    public void Draw(Structure structure, float time, bool faded, float alpha = 1f)
    {
        var definition = structure.Definition;
        if (structure.Move is { Stage: MoveStage.TakingApart, Target: { } target })
            DrawPlan(definition, target.Area, Tints.Plan, 0.35f);
        // 다 지은 망루는 싸우는 몸이 그림을 대신한다.
        if (structure.Turret is not null)
            return;
        if (structure.Move is { Stage: MoveStage.TakingApart } && structure.Job is { Started: true })
        {
            DrawRising(definition, structure.Area, Standing(structure));
            return;
        }
        if (!structure.IsBuilt || structure.Move is { Stage: not MoveStage.TakingApart })
        {
            DrawPlan(definition, structure.Area, Tints.Plan, structure.IsPlan ? 0.5f : 0.35f);
            if (!structure.IsPlan)
                DrawRising(definition, structure.Area, Standing(structure));
            return;
        }
        var (image, source, box) = PictureAt(definition, structure.Area, false);

        var color = Shade(structure, faded).WithAlpha(alpha);
        if (IsRunning(structure))
        {
            // 일하는 시설은 태엽이 도는 것처럼 살짝 들썩인다.
            float beat = MathF.Sin(time * 6f + structure.Id) * 0.012f;
            box = new Rectangle(box.X - box.Width * beat / 2f, box.Y + box.Height * beat, box.Width * (1f + beat), box.Height * (1f - beat));
        }
        switch (definition.Id)
        {
            case "core":
                DrawKeyed(definition, box, CoreKey, time * (game.Core.State == CoreState.Active ? 2.4f : game.Core.State == CoreState.Broken && !game.Core.IsRestoring ? 0f : 0.6f), color);
                break;
            case "workshop":
                DrawKeyed(definition, box, WorkshopKey, IsRunning(structure) ? time * 3f : 0f, color);
                break;
            default:
                image.Draw(source, box, color);
                break;
        }
    }

    /// <summary>공사하는 시설이 얼마나 서 있는지(0~1). 짓던 시설을 옮기면 지은 만큼만 내려가고 올라온다.</summary>
    private static float Standing(Structure structure)
    {
        double now = structure.Job is { Started: true } job ? job.Progress : 0.0;
        return (float)(structure.Move switch
        {
            null => now,
            { Stage: MoveStage.TakingApart } move => (1.0 - now) * (move.Building?.Progress ?? 1.0),
            var move => now * (move.Building?.Progress ?? 1.0),
        });
    }

    /// <summary>위쪽의 태엽 열쇠만 세로축으로 돌린다. 옆에서 보면 폭이 줄었다 늘어난다.</summary>
    private void DrawKeyed(StructureDefinition definition, Rectangle box, float key, float angle, Color color)
    {
        var image = sprites.Image(StructureLook.PathOf(definition));
        float cut = image.Height * key;
        image.Draw(new Rectangle(0f, cut, image.Width, image.Height - cut), new Rectangle(box.X, box.Y + box.Height * key, box.Width, box.Height * (1f - key)), color);
        float turn = MathF.Cos(angle);
        float width = box.Width * Math.Max(0.12f, MathF.Abs(turn));
        image.Draw(
            new Rectangle(0f, 0f, image.Width, cut), new Rectangle(box.X + (box.Width - width) / 2f, box.Y, width, box.Height * key + 0.01f),
            Canvas.Mix(color, Canvas.Rgb(0x8c6a35).WithAlpha(color.A / 255f), 0.35f * (1f - MathF.Abs(turn))), mirrored: turn < 0f);
    }

    /// <summary>아직 짓지 않은 자리의 비치는 모습. 지을 곳을 고를 때도 쓴다.</summary>
    public void DrawPlan(StructureDefinition definition, CellRect area, Color color, float alpha)
    {
        Canvas.Rect(DungeonView.Box(area), color.WithAlpha(0.16f));
        Canvas.Frame(DungeonView.Box(area), 0.05f, color.WithAlpha(0.8f));
        if (definition.Kind == StructureKind.Tower)
        {
            var sheet = sprites.Sheet(StructureLook.PathOf(definition));
            var foot = new Vector2(area.Center.X, area.Bottom - 0.16f);
            sheet.DrawBlended("idle", foot, 1.9f, false, color.WithAlpha(0.5f), Color.White.WithAlpha(alpha));
            return;
        }
        var (image, source, box) = PictureAt(definition, area, true);
        image.Draw(source, box, Color.White.WithAlpha(alpha));
        image.DrawShape(source, box, color.WithAlpha(alpha * 0.45f));
    }

    /// <summary>공사 중인 시설은 아래에서부터 올라오고, 분해하는 시설은 위에서부터 내려간다.</summary>
    private void DrawRising(StructureDefinition definition, CellRect area, float progress)
    {
        if (definition.Kind == StructureKind.Tower)
            return;
        var (image, source, box) = PictureAt(definition, area, true);
        float shown = 0.12f + 0.88f * progress;
        image.Draw(
            source with { Y = source.Y + source.Height * (1f - shown), Height = source.Height * shown },
            new Rectangle(box.X, box.Y + box.Height * (1f - shown), box.Width, box.Height * shown));
        Canvas.Rect(box.X, box.Y + box.Height * (1f - shown) - 0.02f, box.Width, 0.05f, Tints.Plan.WithAlpha(0.9f));
    }

    private Color Shade(Structure structure, bool faded)
    {
        var color = Color.White;
        if (faded && structure.Definition.Kind is not (StructureKind.Stairs or StructureKind.Core))
            color = Canvas.Rgb(0xc4bab6);
        if (structure.Definition.Kind == StructureKind.Core)
            return game.Core.State switch
            {
                CoreState.Active => Hurt(color),
                CoreState.Dormant => Canvas.Rgb(0xb0a8b4),
                // 되살리는 만큼 빛이 돌아온다.
                _ => Canvas.Mix(Canvas.Rgb(0x6a5a5e), Canvas.Rgb(0xe0c8b0), Restored),
            };
        if (structure.Definition.IsTrap && structure.Rearm > 0.0)
            color = Canvas.Rgb(0x807a88);
        return Hurt(color);

        // 많이 부서진 시설은 그을려 보인다.
        Color Hurt(Color whole)
        {
            double hurt = 1.0 - structure.Health / Math.Max(1.0, structure.MaxHealth);
            return hurt > 0.02 ? Canvas.Mix(whole, Canvas.Rgb(0x7a5a52), (float)hurt * 0.6f) : whole;
        }
    }

    /// <summary>부서진 코어를 되살린 정도(0~1).</summary>
    public float Restored => game.Core.IsRestoring ? (float)game.Core.Heart.Job!.Progress : 0f;

    /// <summary>지금 돌아가고 있는 시설인지.</summary>
    public bool IsRunning(Structure structure)
    {
        if (!structure.IsBuilt || structure.IsHalted || (structure.Owner == Side.Dungeon && !game.Core.LetsFacilitiesRun))
            return false;
        return structure.Line is { Current: not null, IsStuck: false }
            || structure.Workplace is { Workers.Count: > 0 }
            || structure.Refinery is { Stored.Count: > 0 };
    }
}
