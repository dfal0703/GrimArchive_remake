using System.Numerics;
using Grim.Adapter.Play;
using Grim.Adapter.View;
using Grim.Core;
using Grim.Core.Data;
using Grim.Core.Humans;
using Grim.Core.World;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.UI;

/// <summary>
/// 인류가 보고를 모아 그린 지도. 던전의 지금 모습이 아니라 보고된 것만 그리므로, 옛 소식이 그대로 남아 있을 수 있다.
/// </summary>
internal sealed class HumanMap(Desk desk, Ui ui)
{
    private const float Closest = 46f;
    private const float Farthest = 9f;

    private static readonly Color Paper = Canvas.Rgb(0xd2c19a);
    private static readonly Color Ink = Canvas.Rgb(0x3a2a1c);
    private static readonly Color Floor = Canvas.Rgb(0xb79f72);

    private Vector2? _center;
    private float _scale;
    private Vector2? _grab;
    private Vector2 _pressedAt;
    private Room? _room;
    private bool _showsProgress;

    private Game Game => desk.Game;
    private HumanArchive Archive => desk.Game.Archive;

    public void Run(Rectangle area)
    {
        // 던전 입구는 누구나 아는 곳이라 넣지 않는다.
        var rooms = Game.Dungeon.Rooms.Where(r => !r.IsHall && Archive.KnownRatio(r) > 0.0).ToList();
        if (ui.IsDrawing)
        {
            Canvas.Rect(area, Canvas.Rgb(0x4a3826));
            Canvas.Rect(new Rectangle(area.X + 4f, area.Y + 4f, area.Width - 8f, area.Height - 8f), Paper);
        }
        if (rooms.Count == 0)
        {
            if (ui.IsDrawing)
                Canvas.Text("아직 전해진 지형이 없습니다.", new Vector2(area.X + area.Width / 2f, area.Y + area.Height / 2f - 14f), 26f, Ink, TextAlign.Center);
            return;
        }
        if (_center is null)
            Fit(area, rooms);
        var paper = new Rectangle(area.X + 4f, area.Y + 4f, area.Width - 8f, area.Height - 8f);
        if (!ui.IsDrawing)
            Handle(paper, rooms);
        else
            Draw(paper, rooms);
        Panel(area, rooms[0].Floor);
    }

    private void Fit(Rectangle area, List<Room> rooms)
    {
        float left = rooms.Min(r => r.Area.X);
        float top = rooms.Min(r => r.Area.Y);
        float right = rooms.Max(r => r.Area.Right);
        float bottom = rooms.Max(r => r.Area.Bottom);
        _center = new Vector2(left + right, top + bottom) / 2f;
        _scale = Math.Clamp(Math.Min((area.Width - 360f) / (right - left + 6f), (area.Height - 60f) / (bottom - top + 6f)), Farthest, 34f);
    }

    private Vector2 ToScreen(Rectangle area, Vector2 at) => (at - _center!.Value) * _scale + new Vector2(area.X + area.Width / 2f, area.Y + area.Height / 2f);

    private Vector2 ToDungeon(Rectangle area, Vector2 at) => (at - new Vector2(area.X + area.Width / 2f, area.Y + area.Height / 2f)) / _scale + _center!.Value;

    // 조작

    private void Handle(Rectangle area, List<Room> rooms)
    {
        var input = desk.Host.Input;
        if (ui.IsOver(area) && input.Wheel != 0f)
        {
            var before = ToDungeon(area, ui.Mouse);
            _scale = Math.Clamp(_scale * MathF.Pow(1.14f, input.Wheel), Farthest, Closest);
            _center += before - ToDungeon(area, ui.Mouse);
        }
        var side = PanelOf(area);
        if (ui.Clicked(area) && !Raylib.CheckCollisionPointRec(ui.Mouse, side))
        {
            _grab = ToDungeon(area, ui.Mouse);
            _pressedAt = ui.Mouse;
        }
        if (_grab is { } held)
            _center += held - ToDungeon(area, ui.Mouse);
        if (input.Left.Released && _grab is not null)
        {
            // 끌지 않고 뗐으면 그 방을 고른 것이다.
            if (Vector2.Distance(_pressedAt, ui.Mouse) < 8f)
            {
                var cell = ToDungeon(area, ui.Mouse);
                _room = rooms.FirstOrDefault(r => r.Area.Contains(Cell.At(cell)));
            }
            _grab = null;
        }
    }

    private static Rectangle PanelOf(Rectangle area) => new(area.X + area.Width - 316f, area.Y + 16f, 300f, area.Height - 32f);

    // 그리기

    private void Draw(Rectangle area, List<Room> rooms)
    {
        Canvas.BeginClip(area);
        Rectangle Box(float x, float y, float width, float height)
        {
            var from = ToScreen(area, new Vector2(x, y));
            return new Rectangle(from.X, from.Y, width * _scale, height * _scale);
        }

        foreach (var room in rooms)
        {
            foreach (var cell in room.Area.Cells())
            {
                if (Archive.HasSeen(Game.Dungeon.Index(cell)))
                    Canvas.Rect(Box(cell.X, cell.Y, 1.02f, 1.02f), Floor);
            }
            DrawEdges(room, Box);
            if (room.Stairs is { } stairs)
                ui.Sprites.Image("tiles/stairs_up").Crisp().Draw(Box(stairs.Center.X - 0.5f, stairs.Center.Y - 0.5f, 1f, 1f), Canvas.Rgb(0xe8dcc0));
            if (room == _room)
                Canvas.Frame(Box(room.Area.X - 0.15f, room.Area.Y - 0.15f, room.Area.Width + 0.3f, room.Area.Height + 0.3f), 3f, Canvas.Rgb(0x9a2f2a));
        }
        foreach (var door in Game.Dungeon.Doors)
        {
            if (!door.Area.Cells().Any(c => Archive.HasSeen(Game.Dungeon.Index(c))))
                continue;
            Canvas.Rect(Box(door.Area.X, door.Area.Y, door.Area.Width, door.Area.Height), Canvas.Rgb(0x7a5a34));
            foreach (var beyond in (Room[])[door.A, door.B])
            {
                if (Archive.KnownRatio(beyond) <= 0.0)
                    DrawUnknown(area, door, beyond);
            }
        }
        foreach (var (corner, id) in Archive.Buildings)
            DrawBuilding(Game.Data.Structure(id), corner, Box);
        foreach (var trap in Archive.Traps)
            DrawTrap(ToScreen(area, trap.Key.Center), _scale * 0.34f);
        foreach (var room in rooms)
            DrawMonsters(room, area);
        if (_showsProgress)
        {
            foreach (var room in rooms)
            {
                var at = ToScreen(area, new Vector2(room.Area.Center.X, room.Area.Y + 0.4f));
                double known = Archive.KnownRatio(room);
                Canvas.OutlinedText(known >= 0.95 ? "확인 완료" : "일부 확인", at, 21f, Canvas.Rgb(known >= 0.95 ? 0xcfe8b0u : 0xffd890u), Ink, TextAlign.Center);
            }
        }
        Canvas.EndClip();
    }

    /// <summary>벽과 맞닿은 쪽에만 줄을 긋는다. 아직 못 본 쪽은 열어 둔다.</summary>
    private void DrawEdges(Room room, Func<float, float, float, float, Rectangle> box)
    {
        foreach (var cell in room.Area.Cells())
        {
            if (!Archive.HasSeen(Game.Dungeon.Index(cell)))
                continue;
            if (cell.Y == room.Area.Y)
                Canvas.Rect(box(cell.X, cell.Y - 0.08f, 1.02f, 0.14f), Ink);
            if (cell.Y == room.Area.Bottom - 1)
                Canvas.Rect(box(cell.X, cell.Y + 0.94f, 1.02f, 0.14f), Ink);
            if (cell.X == room.Area.X)
                Canvas.Rect(box(cell.X - 0.08f, cell.Y, 0.14f, 1.02f), Ink);
            if (cell.X == room.Area.Right - 1)
                Canvas.Rect(box(cell.X + 0.94f, cell.Y, 0.14f, 1.02f), Ink);
        }
    }

    /// <summary>문 너머를 아직 모른다는 표시. 짧은 선 끝에 물음표를 단다.</summary>
    private void DrawUnknown(Rectangle area, Door door, Room beyond)
    {
        var from = door.Area.Center;
        var away = door.IsVertical
            ? new Vector2(0f, beyond.Area.Center.Y < from.Y ? -1f : 1f)
            : new Vector2(beyond.Area.Center.X < from.X ? -1f : 1f, 0f);
        var a = ToScreen(area, from + away * 0.6f);
        var b = ToScreen(area, from + away * 1.7f);
        Canvas.Line(a, b, 3f, Ink);
        var mark = ToScreen(area, from + away * 2.4f);
        Canvas.Text("?", mark - new Vector2(0f, _scale * 0.6f), _scale * 1.2f, Ink, TextAlign.Center, bold: true);
    }

    private void DrawBuilding(StructureDefinition structure, Cell corner, Func<float, float, float, float, Rectangle> box)
    {
        if (structure.Kind == StructureKind.Wall)
        {
            Canvas.Rect(box(corner.X, corner.Y, 1f, 1f), Canvas.Rgb(0x6d5842));
            return;
        }
        // 돌려 지은 시설은 가로세로가 다를 수 있지만, 지도에서는 자리만 알면 된다.
        var area = box(corner.X, corner.Y, structure.Size.Width, structure.Size.Height);
        if (structure.Kind == StructureKind.Tower)
        {
            ui.Sprites.Sheet($"units/{structure.Look}").Draw("idle", new Vector2(area.X + area.Width / 2f, area.Y + area.Height), area.Height, false, Canvas.Rgb(0xe8dcc0));
            return;
        }
        var image = ui.Sprites.Image(StructureLook.PathOf(structure));
        float scale = Math.Min(area.Width / image.Width, area.Height / image.Height);
        image.Draw(new Rectangle(area.X + (area.Width - image.Width * scale) / 2f, area.Y + (area.Height - image.Height * scale) / 2f, image.Width * scale, image.Height * scale), Canvas.Rgb(0xe8dcc0));
    }

    private static void DrawTrap(Vector2 at, float r)
    {
        var red = Canvas.Rgb(0x9a2f2a);
        Canvas.Line(at + new Vector2(-r, -r), at + new Vector2(r, r), r * 0.45f, red);
        Canvas.Line(at + new Vector2(r, -r), at + new Vector2(-r, r), r * 0.45f, red);
    }

    /// <summary>그 방에서 보았다는 몬스터. 자리까지는 전해지지 않으므로, 보고된 땅의 빈 곳에 늘어놓는다.</summary>
    private void DrawMonsters(Room room, Rectangle area)
    {
        var seen = Archive.SeenIn(room).Where(m => !m.Structure).ToList();
        if (seen.Count == 0)
            return;
        var spots = Spots(room, seen.Count);
        for (int i = 0; i < spots.Count; i++)
        {
            var foot = ToScreen(area, spots[i].Center + new Vector2(0f, 0.6f));
            ui.Sprites.Sheet($"units/{seen[i].Look.Sheet}").DrawOutline("idle", foot, _scale * 1.35f, false, Paper, 2f);
            ui.Sprites.Sheet($"units/{seen[i].Look.Sheet}").Draw("idle", foot, _scale * 1.35f);
        }
    }

    /// <summary>알려진 땅의 가운데부터, 시설과 함정이 없는 칸을 서로 붙지 않게 고른다. 모자라면 붙여서라도 채운다.</summary>
    private List<Cell> Spots(Room room, int count)
    {
        var known = room.Area.Cells().Where(c => Archive.HasSeen(Game.Dungeon.Index(c))).ToList();
        var middle = known.Aggregate(Vector2.Zero, (sum, c) => sum + c.Center) / known.Count;
        var taken = Archive.Traps.Select(t => t.Key).ToHashSet();
        foreach (var (corner, id) in Archive.Buildings)
        {
            var size = Game.Data.Structure(id).Size;
            taken.UnionWith(new CellRect(corner.X, corner.Y, size.Width, size.Height).Cells());
        }
        var near = known.OrderBy(c => Vector2.Distance(c.Center, middle)).ToLookup(taken.Contains);
        var spots = new List<Cell>();
        foreach (bool isTaken in (bool[])[false, true])
        {
            foreach (float gap in (float[])[1.9f, 1.3f, 0.9f])
            {
                foreach (var cell in near[isTaken])
                {
                    if (spots.Count < count && spots.All(s => Vector2.Distance(s.Center, cell.Center) >= gap))
                        spots.Add(cell);
                }
            }
        }
        // 위에서 아래로 그려야 앞사람이 뒷사람을 가린다.
        return [.. spots.OrderBy(s => s.Y)];
    }

    // 정보

    private void Panel(Rectangle area, Floor floor)
    {
        var side = PanelOf(area);
        ui.Label(new Rectangle(area.X + 24f, area.Y + 18f, 200f, 34f), floor.Name, 28f, Ink, bold: true);
        if (ui.Button(side with { Height = 44f }, "탐사 상태 보기", active: _showsProgress, size: 22f))
            _showsProgress = !_showsProgress;
        if (_room is not { } room)
            return;
        var monsters = Archive.SeenIn(room).GroupBy(m => m).ToList();
        var traps = Archive.Traps.Where(t => room.Area.Contains(t.Key)).GroupBy(t => t.Value).Select(g => Game.Data.Structure(g.Key)).ToList();
        var buildings = Archive.Buildings.Where(b => room.Area.Contains(b.Key)).Select(b => Game.Data.Structure(b.Value)).Where(s => s.Kind != StructureKind.Wall).GroupBy(s => s).ToList();
        var lines = new List<(string Head, List<string> Items)>
        {
            ("몬스터", [.. monsters.Select(g => Name(g.Key.Id, g.Key.Name, g.Count()))]),
            ("시설", [.. buildings.Select(g => Name(g.Key.Turret ?? g.Key.Id, g.Key.Name, g.Count()))]),
            ("함정", [.. traps.Select(t => Name(t.Id, t.Name, 1))]),
        }.Where(l => l.Items.Count > 0).ToList();
        float height = 66f + (lines.Count == 0 ? 34f : lines.Sum(l => 34f + l.Items.Count * 28f));
        var box = new Rectangle(side.X, side.Y + 56f, side.Width, height);
        ui.Frame(Slice.Panel, box);
        ui.Label(new Rectangle(box.X + 20f, box.Y + 14f, box.Width - 40f, 32f), room.Name, 25f, Palette.BronzeLight, bold: true);
        float y = box.Y + 52f;
        if (lines.Count == 0)
            ui.Label(new Rectangle(box.X + 20f, y, box.Width - 40f, 26f), "전해진 것이 없습니다.", 20f, Palette.Dim);
        foreach (var (head, items) in lines)
        {
            ui.Label(new Rectangle(box.X + 20f, y, box.Width - 40f, 28f), head, 20f, Palette.Dim);
            y += 28f;
            foreach (string item in items)
            {
                ui.Label(new Rectangle(box.X + 34f, y, box.Width - 54f, 28f), item, 21f);
                y += 28f;
            }
            y += 6f;
        }

        // 이름을 아직 모르는 것은 야전도감에서처럼 가린다.
        string Name(string subject, string name, int count) =>
            (Archive.IsNamed(subject) ? name : "???") + (count > 1 ? $" {count}" : "");
    }
}
