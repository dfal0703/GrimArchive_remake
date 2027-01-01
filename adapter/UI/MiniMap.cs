using System.Numerics;
using Grim.Adapter.Play;
using Grim.Adapter.View;
using Grim.Core;
using Grim.Core.Data;
using Grim.Core.World;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.UI;

/// <summary>화면 오른쪽의 작은 지도. 비추는 층만 그린다. 지금 보이는 곳은 밝게, 알지만 보이지 않는 곳은 어둡게, 모르는 곳은 비워 둔다.</summary>
internal sealed class MiniMap(Desk desk, Ui ui)
{
    public const float Size = 268f;

    public static readonly Rectangle Area = new(Canvas.Width - Hud.Margin - Size - 24f, 84f, Size + 24f, Size + 24f);

    private Game Game => desk.Game;
    private Floor Floor => desk.Rig.Floor;

    public void Run()
    {
        ui.Panel("minimap", Area, Slice.Panel);
        var (origin, scale) = Fit();
        // 누르거나 끌면 그 자리로 화면이 옮겨 간다. 부대는 움직이지 않는다.
        if (ui.Dragging("minimap", Area.Inset(8f)))
            desk.Rig.JumpTo((ui.Mouse - origin) / scale);
        if (ui.IsDrawing)
            Draw(origin, scale);
    }

    /// <summary>층이 칸에 꽉 차게 맞춘 자리와 배율.</summary>
    private (Vector2 Origin, float Scale) Fit()
    {
        float scale = MathF.Min(Size / Floor.Area.Width, Size / Floor.Area.Height);
        return (Area.Center - Floor.Area.Center * scale, scale);
    }

    private void Draw(Vector2 origin, float scale)
    {
        Rectangle Box(CellRect area) => new(origin.X + area.X * scale, origin.Y + area.Y * scale, area.Width * scale, area.Height * scale);

        var territory = Game.Territory;
        foreach (var room in Floor.Rooms)
        {
            if (!territory.IsKnown(room))
                continue;
            bool isLit = territory.IsLit(room);
            // 던전 입구의 늘 어두운 바깥은 넣지 않는다.
            var box = Box(room.IsHall ? Floor.Area : room.Area);
            // 바닥의 색보다 누구의 방인지가 먼저 보이게 한다.
            var owner = RoomBorders.ColorOf(Game, room, ui.Time);
            Canvas.Rect(box, Canvas.Mix(Canvas.Mix(Tints.FloorOf(room.Definition.Id).A, owner, 0.35f), Color.Black, isLit ? 0.3f : 0.68f));
            Canvas.Frame(box, 2.5f, Canvas.Mix(owner, Color.Black, isLit ? 0f : 0.45f));
        }
        foreach (var structure in Game.Dungeon.Structures)
        {
            // 지형인 벽과 이정표만 그린다. 다른 시설과 함정은 넣지 않는다.
            if (structure.Definition.Kind == StructureKind.Wall && IsShown(structure.Room) && structure is { IsBuilt: true, IsSolid: true })
                Canvas.Rect(Box(structure.Area), Canvas.Rgb(territory.IsLit(structure.Room) ? 0x8a8098u : 0x4c4656u));
        }
        foreach (var door in Game.Dungeon.Doors)
        {
            if (IsShown(door.A) || IsShown(door.B))
                Canvas.Rect(Box(door.Area), !door.IsStanding ? Canvas.Rgb(0x4a3a30) : Tints.Of(door.Owner).WithAlpha(door.IsOpen ? 0.5f : 1f));
        }
        foreach (var room in Floor.Rooms)
        {
            if (room.Stairs is not { } stairs || !territory.IsKnown(room))
                continue;
            if (room.IsHall)
                DrawStairs(origin + stairs.Center * scale);
            else
                DrawArrow(origin + stairs.Center * scale);
        }
        foreach (var structure in Game.Dungeon.Structures)
        {
            if (!IsShown(structure.Room))
                continue;
            var center = origin + structure.Area.Center * scale;
            if (structure.Definition.Kind == StructureKind.Stairs)
                DrawStairs(center);
            else if (structure.Definition.Kind == StructureKind.Core)
                DrawCore(center);
        }
        foreach (var unit in Game.Units)
        {
            if (!desk.Stage.IsVisible(unit) || unit.Definition.Structure)
                continue;
            float r = desk.Selection.Contains(unit) ? 4.5f : 3.4f;
            var at = origin + unit.Position * scale;
            Canvas.Circle(at, r + 1.2f, Canvas.Rgb(0x120e16));
            Canvas.Circle(at, r, desk.Selection.Contains(unit) ? Tints.Picked : Tints.Of(unit.Side));
        }
        DrawSight(origin, scale);
    }

    private bool IsShown(Room room) => room.Floor == Floor && Game.Territory.IsKnown(room);

    /// <summary>지금 화면에 보이는 범위.</summary>
    private void DrawSight(Vector2 origin, float scale)
    {
        var visible = desk.Camera.Visible;
        float left = Math.Clamp(origin.X + visible.X * scale, Area.X + 8f, Area.X + Area.Width - 8f);
        float top = Math.Clamp(origin.Y + visible.Y * scale, Area.Y + 8f, Area.Y + Area.Height - 8f);
        float right = Math.Clamp(origin.X + (visible.X + visible.Width) * scale, Area.X + 8f, Area.X + Area.Width - 8f);
        float bottom = Math.Clamp(origin.Y + (visible.Y + visible.Height) * scale, Area.Y + 8f, Area.Y + Area.Height - 8f);
        Canvas.Frame(new Rectangle(left, top, right - left, bottom - top), 2f, Palette.BronzeLight.WithAlpha(0.8f));
    }

    private static void DrawArrow(Vector2 at)
    {
        const float r = 6f;
        Canvas.Polygon([at + new Vector2(r, 0f), at + new Vector2(-r * 0.7f, r), at + new Vector2(-r * 0.7f, -r)], Canvas.Rgb(0xd8e8ff));
    }

    private static void DrawStairs(Vector2 at)
    {
        const float r = 6.5f;
        Canvas.Rect(at.X - r, at.Y - r, r * 2f, r * 2f, Canvas.Rgb(0x1a141e));
        for (int i = 0; i < 3; i++)
            Canvas.Rect(at.X - r + 1.5f, at.Y - r + 2f + i * r * 0.62f, (r * 2f - 3f) * (1f - i * 0.28f), r * 0.34f, Canvas.Rgb(0xd8c8a8));
    }

    private void DrawCore(Vector2 at)
    {
        var color = Canvas.Rgb(Game.Core.State switch { CoreState.Active => 0xffb84au, CoreState.Broken => 0x7a6a72u, _ => 0xc09a70u });
        float r = Game.Core.State == CoreState.Active ? 7f + MathF.Sin(ui.Time * 3f) : 6.5f;
        Canvas.Polygon([at + new Vector2(0f, -r * 1.3f), at + new Vector2(r * 1.3f, 0f), at + new Vector2(0f, r * 1.3f), at + new Vector2(-r * 1.3f, 0f)], Canvas.Rgb(0x120e16));
        Canvas.Polygon([at + new Vector2(0f, -r), at + new Vector2(r, 0f), at + new Vector2(0f, r), at + new Vector2(-r, 0f)], color);
    }
}
