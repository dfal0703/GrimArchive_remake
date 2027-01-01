using System.Numerics;
using Grim.Adapter.UI;
using Grim.Adapter.View;
using Grim.Core;
using Grim.Core.Data;
using Grim.Core.Units;
using Grim.Core.World;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.Play;

/// <summary>던전 위에 겹쳐 그리는 표시. 체력, 상태, 작업의 진행, 고른 유닛이 가는 길을 보여 준다.</summary>
internal sealed class Marks(Desk desk, Theme theme)
{
    /// <summary>맞은 뒤 체력 막대를 띄워 두는 시간(초).</summary>
    private const double ShowAfterHurt = 4.0;

    private readonly Dictionary<Unit, float> _lagging = [];

    private Game Game => desk.Game;
    private float Zoom => Math.Clamp(desk.Camera.Zoom, 0.6f, 1.5f);

    public void Update(float dt)
    {
        // 줄어든 체력은 옅은 막대가 천천히 따라 내려가며 얼마나 맞았는지 보여 준다.
        foreach (var unit in Game.Units)
        {
            float now = (float)unit.HealthRatio;
            _lagging[unit] = _lagging.TryGetValue(unit, out float shown) && shown > now ? Ease.Approach(shown, now, 5f, dt) : now;
        }
        foreach (var gone in _lagging.Keys.Where(u => !u.IsAlive).ToList())
            _lagging.Remove(gone);
    }

    // 바닥

    /// <summary>고른 유닛들이 어디로 가고 누구를 노리는지.</summary>
    public void DrawFloor()
    {
        foreach (var unit in desk.Selection.Units)
        {
            if (!unit.IsCommandable || !unit.IsPresent || desk.Stage.FigureOf(unit) is not { } figure)
                continue;
            var (goal, color) = unit.Order switch
            {
                MoveOrder move => (unit.BodyAt(move.Cell).Center, Tints.Goal),
                AttackOrder attack => (attack.Target.Position, Canvas.Rgb(0xff7a6a)),
                BreakOrder smash => (smash.Door.Area.Center, Canvas.Rgb(0xff7a6a)),
                BuildOrder build => (build.Site.Area.Center, Tints.Errand),
                WorkOrder work => (work.Structure.Area.Center, Tints.Errand),
                CollectOrder { Item.At: { } at } => (at.Center, Tints.Errand),
                _ => ((Vector2?)null, Color.White),
            };
            if (goal is not { } to)
                continue;
            PlacementTool.DrawWay(figure.Foot, to, color.WithAlpha(0.7f));
            Canvas.Ring(to, 0.3f, 0.05f, color.WithAlpha(0.8f));
        }
        if (desk.Selection.Structure is { } structure)
        {
            // 분해해서 바닥에 두었으면 그것이 놓인 칸을, 새 자리를 정했으면 그 자리도 함께 보여 준다.
            var pack = structure.Move?.Pack?.At;
            if (pack is { } lying)
                Canvas.Frame(DungeonView.Box(lying.ToRect()), 0.06f, Tints.Picked);
            if (!structure.IsAway)
                Canvas.Frame(DungeonView.Box(structure.Area).Inset(-0.06f), 0.07f, Tints.Picked);
            if ((pack?.ToRect() ?? (structure.IsPlan ? (CellRect?)null : structure.Area)) is { } from && structure.Move?.Target is { } target && target.Area != from)
                PlacementTool.DrawWay(from.Center, target.Area.Center, Tints.Errand.WithAlpha(0.7f));
        }
        if (desk.Selection.Door is { } door)
            Canvas.Frame(DungeonView.Box(door.Area).Inset(-0.06f), 0.07f, Tints.Picked);
        if (desk.Selection.Item?.At is { } place)
            Canvas.Frame(DungeonView.Box(place.ToRect()), 0.06f, Tints.Picked);
    }

    /// <summary>마우스가 가리키는 칸이나 시설의 테두리.</summary>
    public static void DrawPointer(object? pointed, Cell cell, bool isWalkable)
    {
        var area = pointed switch
        {
            Structure structure => structure.Area,
            Door door => door.Area,
            Unit => (CellRect?)null,
            _ => isWalkable ? cell.ToRect() : null,
        };
        if (area is { } box)
            Canvas.Frame(DungeonView.Box(box), 0.04f, Color.White.WithAlpha(pointed is Structure or Door ? 0.55f : 0.22f));
    }

    // 위

    public void DrawAbove(object? pointed)
    {
        foreach (var structure in Game.Dungeon.Structures)
        {
            if (desk.Stage.Structures.IsVisible(structure))
                DrawStructure(structure, structure == pointed || structure == desk.Selection.Structure);
        }
        foreach (var door in Game.Dungeon.Doors)
        {
            if (Game.Territory.IsKnown(door))
                DrawDoor(door, door == pointed || door == desk.Selection.Door);
        }
        foreach (var unit in Game.Units)
        {
            if (desk.Stage.IsVisible(unit) && desk.Stage.FigureOf(unit) is { } figure)
                DrawUnit(figure, unit == pointed || desk.Selection.Contains(unit), unit == pointed || desk.Selection.Units is [var only] && only == unit);
        }
    }

    /// <summary>끌어서 고르는 상자.</summary>
    public void DrawBox(Rectangle? box)
    {
        if (box is not { } area)
            return;
        var from = desk.Camera.ToCanvas(new Vector2(area.X, area.Y));
        var frame = new Rectangle(from.X, from.Y, area.Width * desk.Camera.Scale, area.Height * desk.Camera.Scale);
        Canvas.Rect(frame, Tints.Picked.WithAlpha(0.1f));
        Canvas.Frame(frame, 2f, Tints.Picked.WithAlpha(0.8f));
    }

    private static Color HealthOf(Side side) => Canvas.Rgb(side switch
    {
        Side.Dungeon => 0x7fd06au,
        Side.Wild => 0xd57be0u,
        _ => 0xe8604au,
    });

    private void DrawUnit(Figure figure, bool isMarked, bool isNamed)
    {
        var unit = figure.Unit;
        if (unit.IsAlive && Game.Expeditions.IsMarked(unit))
            DrawCrosshair(desk.Camera.ToCanvas(unit.Position));
        bool isBusy = unit.Target is not null || Game.Time - unit.LastHurt < ShowAfterHurt;
        bool isHurt = unit.HealthRatio < 0.995 || unit.Shield > 0.0;
        if (!isMarked && !isHurt && !isBusy && unit.Statuses.Count == 0)
            return;
        float width = MathF.Round((unit.Definition.Structure ? 46f : 50f) * unit.Definition.Size.Width * Zoom);
        float height = MathF.Round(7f * Zoom);
        var at = desk.Camera.ToCanvas(figure.Head) - new Vector2(0f, 6f * Zoom);
        var bar = new Rectangle(MathF.Round(at.X - width / 2f), MathF.Round(at.Y - height), width, height);
        DrawBar(bar, (float)unit.HealthRatio, HealthOf(unit.Side), _lagging.GetValueOrDefault(unit));
        if (unit.Shield > 0.0)
            Canvas.Rect(bar.X, bar.Y - 3f * Zoom, width * Math.Clamp((float)(unit.Shield / unit.Base.MaxHealth), 0.05f, 1f), 3f * Zoom, Canvas.Rgb(0x9fd8ff));
        // 겹겹이 든 몸이면 남은 겹을 점으로 센다.
        for (int i = 0; unit.Definition.Trait(TraitKind.NestedShells) is not null && i < unit.Shells; i++)
            Canvas.Circle(new Vector2(bar.X + bar.Width + (7f + i * 9f) * Zoom, bar.Y + height / 2f), 3.6f * Zoom, Canvas.Rgb(0xffb0a0));

        float x = bar.X + 9f * Zoom;
        foreach (var status in unit.Statuses.Take(5))
        {
            Icons.Status(status.Kind, new Vector2(x, bar.Y - 13f * Zoom), 9f * Zoom, (float)(status.Remaining / Math.Max(0.01, status.Duration)));
            x += 20f * Zoom;
        }
        // 여럿을 골랐을 때 이름까지 띄우면 서로 겹쳐 읽히지 않는다.
        if (isNamed && unit.Statuses.Count == 0)
            Canvas.OutlinedText(unit.Name, new Vector2(at.X, bar.Y - 25f * Zoom), 21f * Zoom, Canvas.Mix(Tints.Of(unit.Side), Color.White, 0.55f), Color.Black, TextAlign.Center);
    }

    /// <summary>인류의 리더가 함께 치라고 가리킨 유닛의 과녁.</summary>
    private void DrawCrosshair(Vector2 at)
    {
        float radius = 24f * Zoom;
        Canvas.Ring(at, radius, 6f * Zoom, Color.Black.WithAlpha(0.5f));
        Canvas.Ring(at, radius, 3f * Zoom, Palette.Danger);
        foreach (var way in new[] { Vector2.UnitX, -Vector2.UnitX, Vector2.UnitY, -Vector2.UnitY })
            Canvas.Line(at + way * radius * 0.65f, at + way * radius * 1.35f, 3f * Zoom, Palette.Danger);
    }

    private static void DrawBar(Rectangle bar, float ratio, Color color, float lagging = 0f)
    {
        Canvas.Rect(bar.Inset(-2f), Canvas.Rgb(0x100c14));
        Canvas.Rect(bar, Canvas.Rgb(0x34303c));
        if (lagging > ratio)
            Canvas.Rect(bar with { Width = bar.Width * Math.Clamp(lagging, 0f, 1f) }, Canvas.Rgb(0xf5e6c0));
        var fill = bar with { Width = bar.Width * Math.Clamp(ratio, 0f, 1f) };
        Canvas.Gradient(fill, Canvas.Mix(color, Color.White, 0.25f), Canvas.Mix(color, Color.Black, 0.18f));
    }

    // 시설

    private void DrawStructure(Structure structure, bool isMarked)
    {
        if (structure.Definition.Kind is StructureKind.Stairs or StructureKind.Relic)
            return;
        var box = desk.Stage.Structures.BoxOf(structure.Definition, structure.Area);
        var top = desk.Camera.ToCanvas(new Vector2(box.X + box.Width / 2f, box.Y));
        var bottom = desk.Camera.ToCanvas(new Vector2(structure.Area.Center.X, structure.Area.Bottom));
        float width = MathF.Round(Math.Min(130f, structure.Area.Width * 58f) * Zoom);

        if (structure.Job is { } job)
        {
            DrawJob(job, structure, bottom + new Vector2(0f, -20f * Zoom), width);
        }
        else if (structure.Owner == Side.Dungeon && structure.IsBuilt)
        {
            DrawWork(structure, bottom + new Vector2(0f, -15f * Zoom), width);
        }
        if (Game.Disarming.ProgressOn(structure) is { } progress)
        {
            var bar = new Rectangle(MathF.Round(top.X - width / 2f), MathF.Round(top.Y - 6f * Zoom), width, MathF.Round(9f * Zoom));
            DrawBar(bar, (float)progress, Palette.Warning);
            Canvas.OutlinedText($"해제 {Words.Percent(progress)}", new Vector2(top.X, bar.Y - 22f * Zoom), 18f * Zoom, Palette.Warning, Color.Black, TextAlign.Center);
        }
        // 방어 건물은 유닛의 체력 막대가 대신한다.
        double most = Game.Hauling.MostHealthOf(structure);
        bool isHurt = structure.IsBuilt && structure.Health < most - 0.5;
        if (structure.Turret is null && structure.IsBuilt && structure.IsSolid && (isHurt || isMarked) && !structure.Definition.IsTrap)
        {
            var bar = new Rectangle(MathF.Round(top.X - width / 2f), MathF.Round(top.Y - 6f * Zoom), width, MathF.Round(7f * Zoom));
            DrawBar(bar, (float)(structure.Health / most), HealthOf(structure.Owner));
        }
    }

    private void DrawDoor(Door door, bool isMarked)
    {
        var at = desk.Camera.ToCanvas(door.Area.Center);
        float width = MathF.Round(84f * Zoom);
        if (door.Job is { } job)
            DrawJob(job, door, at, width);
        if (door.IsStanding && (isMarked || door.Health < door.MaxHealth - 0.5))
            DrawBar(new Rectangle(MathF.Round(at.X - width / 2f), MathF.Round(at.Y - 34f * Zoom), width, MathF.Round(7f * Zoom)), (float)(door.Health / door.MaxHealth), HealthOf(door.Owner));
    }

    /// <summary>현장 작업. 아직 아무도 오지 않았으면 기다리는 중이라고 알린다.</summary>
    private void DrawJob(Job job, IWorkSite site, Vector2 at, float width)
    {
        int hands = Game.Units.BuildersOf(site).Count();
        var bar = new Rectangle(MathF.Round(at.X - width / 2f), MathF.Round(at.Y), width, MathF.Round(9f * Zoom));
        DrawBar(bar, (float)job.Progress, Tints.Plan);
        string text = site is Structure { Move: { } move } && Words.StateOf(move) is { } pack ? pack : job.Started ? $"{Words.Of(job.Kind)} {Words.Percent(job.Progress)}" : hands > 0 ? $"{Words.Of(job.Kind)} 준비" : "작업자 대기";
        Canvas.OutlinedText(text, new Vector2(at.X, bar.Y - 22f * Zoom), 18f * Zoom, hands > 0 ? Canvas.Rgb(0xcdeeff) : Palette.Warning, Color.Black, TextAlign.Center);
    }

    /// <summary>돌아가는 시설의 진행.</summary>
    private void DrawWork(Structure structure, Vector2 at, float width)
    {
        if (!Game.Core.LetsFacilitiesRun && structure.Definition.Kind is not (StructureKind.Wall or StructureKind.Trap or StructureKind.Core))
        {
            Canvas.OutlinedText("코어 수복 대기", new Vector2(at.X, at.Y - 10f * Zoom), 18f * Zoom, Palette.Danger, Color.Black, TextAlign.Center);
            return;
        }
        var bar = new Rectangle(MathF.Round(at.X - width / 2f), MathF.Round(at.Y), width, MathF.Round(8f * Zoom));
        switch (structure)
        {
            case { Line: { Current: { } unit } line }:
                DrawBar(bar, (float)line.Progress, Canvas.Rgb(0xe6b04a));
                if (line.IsStuck)
                    Canvas.OutlinedText("출현 대기", new Vector2(at.X, bar.Y - 21f * Zoom), 18f * Zoom, Palette.Warning, Color.Black, TextAlign.Center);
                else
                    desk.Host.Sprites.SheetOf(unit).Draw("idle", new Vector2(bar.X - 15f * Zoom, bar.Y + 15f * Zoom), 40f * Zoom, mirrored: true);
                break;
            case { Refinery: { Stored.Count: > 0 } refinery }:
                DrawBar(bar, (float)refinery.Progress, Canvas.Rgb(0xb79cff));
                Canvas.OutlinedText($"시체 {refinery.Stored.Count}/{refinery.Capacity}", new Vector2(at.X, bar.Y - 21f * Zoom), 18f * Zoom, Palette.Text, Color.Black, TextAlign.Center);
                break;
            case { Workplace: { Workers.Count: > 0 } workplace }:
                bool isStudying = structure.Definition.Kind == StructureKind.Research;
                double progress = isStudying && structure.Queue.Count > 0 ? Game.Laboratory.Progress(structure.Queue[0]) : workplace.Progress;
                DrawBar(bar, (float)progress, isStudying ? Canvas.Rgb(0x8ab8ff) : Canvas.Rgb(0x8fe07a));
                Canvas.OutlinedText($"작업자 {workplace.Workers.Count}/{workplace.Capacity}", new Vector2(at.X, bar.Y - 21f * Zoom), 18f * Zoom, Palette.Text, Color.Black, TextAlign.Center);
                break;
        }
    }

    // 보스

    /// <summary>싸우고 있는 보스의 체력을 화면 위쪽에 크게 띄운다.</summary>
    /// <param name="top">이 아래에 그린다</param>
    public void DrawBoss(float top)
    {
        var boss = Game.Units.FirstOrDefault(u => u is { Definition.Boss: true, Side: not Side.Dungeon } && desk.Stage.IsVisible(u) && (u.Target is not null || Game.Time - u.LastHurt < 6.0));
        if (boss is null)
            return;
        const float Width = 620f;
        var bar = new Rectangle(Canvas.Width / 2f - Width / 2f, top + 40f, Width, 22f);
        Canvas.OutlinedText(boss.Name, new Vector2(Canvas.Width / 2f, bar.Y - 32f), 27f, Canvas.Rgb(0xf0d0f5), Color.Black, TextAlign.Center);
        theme.Draw(Slice.BarTrack, bar);
        float ratio = (float)boss.HealthRatio;
        float lagging = _lagging.GetValueOrDefault(boss);
        Canvas.Rect(bar.X + 4f, bar.Y + 4f, (Width - 8f) * lagging, bar.Height - 8f, Canvas.Rgb(0xf5e6c0));
        theme.Draw(Slice.BarRed, new Rectangle(bar.X + 2f, bar.Y + 2f, (Width - 4f) * Math.Max(0.02f, ratio), bar.Height - 4f));
    }
}
