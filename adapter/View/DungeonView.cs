using System.Numerics;
using Grim.Core;
using Grim.Core.World;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.View;

/// <summary>벽에 걸린 횃불.</summary>
/// <param name="At">불꽃이 타는 자리(칸)</param>
internal readonly record struct Torch(Room Room, Vector2 At, float Phase)
{
    /// <summary>지금 불꽃의 세기. 1 언저리에서 흔들린다.</summary>
    public float Flicker(float time) =>
        0.92f + 0.05f * MathF.Sin(time * 9.1f + Phase * 7f) + 0.05f * MathF.Sin(time * 5.3f + Phase * 13f);
}

/// <summary>바닥, 벽, 문, 횃불을 그린다. 칸 하나가 1이다.</summary>
internal sealed class DungeonView
{
    /// <summary>문짝을 접은 폭. 열린 문 그림의 띠 너비와 같다.</summary>
    private const float FoldedLeaf = 0.22f;

    /// <summary>방에서 이만큼 떨어진 바위까지 그린다(칸). 횃불의 빛이 닿는 거리보다 길어야 한다.</summary>
    private const int WallDepth = 6;

    private readonly Game _game;
    private readonly SpriteImage _floor;
    private readonly SpriteImage _wall;
    private readonly SpriteImage _leaf;
    private readonly SpriteImage _frame;
    private readonly SpriteImage _torch;
    private readonly SpriteImage _stairsDown;
    private readonly SpriteImage _stairsUp;
    private readonly List<(Cell Cell, int Tile)> _walls = [];
    private readonly List<Torch> _torches = [];
    private readonly Dictionary<Door, float> _openness = [];
    private int _version = -1;

    public DungeonView(Game game, SpriteBank sprites)
    {
        _game = game;
        _floor = sprites.Image("tiles/floor");
        _wall = sprites.Image("tiles/wall");
        _leaf = sprites.Image("tiles/door_closed").Crisp();
        _frame = sprites.Image("tiles/door_frame").Crisp();
        _torch = sprites.Image("tiles/torch").Crisp();
        _stairsDown = sprites.Image("tiles/stairs_down").Crisp();
        _stairsUp = sprites.Image("tiles/stairs_up").Crisp();
        foreach (var room in Dungeon.Rooms)
            HangTorches(room);
    }

    private Dungeon Dungeon => _game.Dungeon;

    public IReadOnlyList<Torch> Torches => _torches;

    public void Update(float dt)
    {
        if (_version != Dungeon.Version)
        {
            _version = Dungeon.Version;
            FindWalls();
        }
        foreach (var door in Dungeon.Doors)
        {
            float target = door.IsShut ? 0f : 1f;
            _openness[door] = _openness.TryGetValue(door, out float now) ? Ease.Approach(now, target, 14f, dt) : target;
        }
    }

    /// <summary>방 둘레의 바위만 벽으로 그린다. 그 너머는 빛이 닿지 않아 어차피 캄캄하다.</summary>
    private void FindWalls()
    {
        _walls.Clear();
        // 문이 선 자리도 벽으로 쳐야 벽이 문틀까지 이어진다.
        bool IsSolid(Cell cell) => IsWall(cell) || Dungeon.DoorAt(cell) is not null;
        foreach (var cell in Dungeon.Rooms.SelectMany(r => r.Area.Grow(WallDepth).Cells()).Distinct())
        {
            if (IsWall(cell))
                _walls.Add((cell, WallTiles.Pick((dx, dy) => IsSolid(cell + new Cell(dx, dy)))));
        }
    }

    /// <summary>벽을 그릴 바위인지. 계단이 차지한 자리는 바위로 치지만 바닥이 드러나 있다.</summary>
    private bool IsWall(Cell cell) =>
        Dungeon.IsRock(cell) && !Dungeon.Entrance.Upper.Area.Contains(cell) && !Dungeon.Entrance.Lower.Area.Contains(cell);

    /// <summary>위쪽 벽에 네 칸쯤마다 하나씩 건다. 문이나 큰 시설에 가려질 자리와, 던전 밖의 어둠이 드리운 자리는 피한다.</summary>
    private void HangTorches(Room room)
    {
        bool IsClear(int x)
        {
            var wall = new Cell(x, room.Area.Y - 1);
            return x >= room.Area.X && x < room.Area.Right && Dungeon.IsRock(wall)
                && Dungeon.StructureAt(new Cell(x, room.Area.Y)) is null
                && Dungeon.DoorAt(wall + new Cell(1, 0)) is null && Dungeon.DoorAt(wall - new Cell(1, 0)) is null;
        }

        int left = room.IsHall ? Dungeon.Definition.Hall.Outside.Right + LightView.Dusk : room.Area.X;
        int width = room.Area.Right - left;
        int count = Math.Max(2, (int)MathF.Round(width / 4f));
        for (int i = 0; i < count; i++)
        {
            int wanted = left + (int)((i + 0.5f) * width / count);
            foreach (int shift in (int[])[0, -1, 1])
            {
                int x = wanted + shift;
                if (!IsClear(x) || _torches.Any(t => t.Room == room && MathF.Abs(t.At.X - x - 0.5f) < 2f))
                    continue;
                _torches.Add(new Torch(room, new Vector2(x + 0.5f, room.Area.Y - 0.72f), x * 0.37f + room.Area.Y * 0.71f));
                break;
            }
        }
    }

    // 그리기

    /// <param name="signs">벽에 걸린 이름표들이 차지한 자리(칸). 그 뒤에 놓일 횃불은 빛만 남기고 그리지 않는다</param>
    public void DrawGround(Rectangle visible, IReadOnlyList<Rectangle> signs)
    {
        foreach (var room in Dungeon.Rooms)
        {
            if (!_game.Territory.IsKnown(room) || !Raylib.CheckCollisionRecs(visible, Box(room.Area.Grow(2))))
                continue;
            DrawFloor(room);
        }
        foreach (var door in Dungeon.Doors)
        {
            if (!_game.Territory.IsKnown(door))
                continue;
            foreach (var cell in door.Area.Cells())
                DrawSlab(cell, Tints.FloorOf(door.A.Definition.Id));
        }
        foreach (var (cell, tile) in _walls)
        {
            if (Raylib.CheckCollisionRecs(visible, new Rectangle(cell.X, cell.Y, 1f, 1f)))
                _wall.Draw(WallTiles.Source(tile), new Rectangle(cell.X, cell.Y, 1f, 1f), Tints.Wall);
        }
        foreach (var room in Dungeon.Rooms)
            DrawWallShadow(room);
        foreach (var torch in _torches)
        {
            if (!signs.Any(s => Raylib.CheckCollisionCircleRec(torch.At, 0.2f, s)))
                _torch.Draw(new Rectangle(0f, 0f, 32f, 32f), new Rectangle(torch.At.X - 0.5f, torch.At.Y - 0.3f, 1f, 1f));
        }
    }

    private void DrawFloor(Room room)
    {
        var tint = Tints.FloorOf(room.Definition.Id);
        foreach (var cell in room.Area.Cells())
        {
            if (Dungeon.DoorAt(cell) is null)
                DrawSlab(cell, tint);
        }
        if (room.IsCoreRoom)
            DrawCarpet(room);
        if (room.Stairs is { } stairs)
            DrawStairs(room, stairs, tint);
    }

    /// <summary>다른 층으로 가는 계단. 차지한 자리에 바닥을 깔고 그 한가운데에 놓는다. 벽 안에 난 것은 들어갈수록 어둡다.</summary>
    private void DrawStairs(Room room, CellRect stairs, (Color A, Color B) tint)
    {
        foreach (var cell in stairs.Cells())
            DrawSlab(cell, tint);
        if (stairs.Right <= room.Area.X)
            Canvas.GradientAcross(Box(stairs), Color.Black.WithAlpha(0.75f), Color.Black.WithAlpha(0f));
        float size = Math.Min(stairs.Width, stairs.Height);
        var image = room.IsHall ? _stairsDown : _stairsUp;
        image.Draw(new Rectangle(stairs.Center.X - size / 2f, stairs.Center.Y - size / 2f, size, size));
    }

    private void DrawSlab(Cell cell, (Color A, Color B) tint) =>
        _floor.Draw(new Rectangle(cell.X, cell.Y, 1f, 1f), ((cell.X + cell.Y) & 1) == 0 ? tint.A : tint.B);

    /// <summary>코어 방의 문에서 맞은편으로 뻗은 융단. 맞은편에 놓인 시설 앞에서 끝난다.</summary>
    private void DrawCarpet(Room room)
    {
        if (room.Doors.FirstOrDefault(d => d.IsVertical && d.Area.Y >= room.Area.Bottom) is not { } door)
            return;
        float x = door.Area.Center.X - 1f;
        int top = room.Area.Bottom - 1;
        while (top > room.Area.Y && Dungeon.StructureAt(new Cell((int)x, top - 1)) is null or { Definition.IsWalkable: true })
            top--;
        var area = new Rectangle(x + 0.08f, top + 0.12f, 1.84f, room.Area.Bottom - top - 0.12f);
        Canvas.Rect(area, Canvas.Rgb(0x6e1f30).WithAlpha(0.88f));
        Canvas.Frame(area, 0.09f, Canvas.Rgb(0xc49a52));
        Canvas.Frame(area.Inset(0.16f), 0.035f, Canvas.Rgb(0x8c6a35));
        for (float y = area.Y + 0.75f; y < area.Y + area.Height - 0.5f; y += 1f)
            DrawDiamond(new Vector2(area.X + area.Width / 2f, y), 0.17f, Canvas.Rgb(0xa9803f));
    }

    private static void DrawDiamond(Vector2 at, float radius, Color color) => Canvas.Polygon(
        [at + new Vector2(0f, -radius), at + new Vector2(radius, 0f), at + new Vector2(0f, radius), at + new Vector2(-radius, 0f)], color);

    /// <summary>벽 바로 아래와 오른쪽 바닥에 드리운 그늘. 벽이 솟아 보이게 한다.</summary>
    private void DrawWallShadow(Room room)
    {
        var shade = Color.Black.WithAlpha(0.46f);
        var clear = Color.Black.WithAlpha(0f);
        for (int x = room.Area.X; x < room.Area.Right; x++)
        {
            if (IsWall(new Cell(x, room.Area.Y - 1)))
                Canvas.Gradient(new Rectangle(x, room.Area.Y, 1f, 0.55f), shade, clear);
        }
        for (int y = room.Area.Y; y < room.Area.Bottom; y++)
        {
            if (IsWall(new Cell(room.Area.X - 1, y)))
                Canvas.GradientAcross(new Rectangle(room.Area.X, y, 0.3f, 1f), shade.WithAlpha(0.6f), clear);
        }
    }

    public void DrawDoors()
    {
        foreach (var door in Dungeon.Doors)
        {
            if (!_game.Territory.IsKnown(door))
                continue;
            DrawFrame(door);
            if (!door.IsStanding)
                continue;
            DrawLeaves(door, _openness.GetValueOrDefault(door));
            foreach (var lamp in LampsOf(door))
            {
                Canvas.Circle(lamp, 0.12f, Canvas.Rgb(0x1c1620));
                Canvas.Circle(lamp, 0.085f, Tints.Of(door.Owner));
                Canvas.Circle(lamp - new Vector2(0.02f, 0.025f), 0.035f, Color.White.WithAlpha(0.8f));
            }
        }
    }

    /// <summary>문틀 양 끝의 등. 문을 세운 쪽의 색으로 켜져 있고, 문이 부서지면 함께 사라진다.</summary>
    public static Vector2[] LampsOf(Door door)
    {
        var area = door.Area;
        return door.IsVertical
            ? [new(area.X, area.Y + 0.5f), new(area.Right, area.Y + 0.5f)]
            : [new(area.X + 0.5f, area.Y), new(area.X + 0.5f, area.Bottom)];
    }

    private void DrawFrame(Door door)
    {
        const float Thickness = 0.19f;
        var area = Box(door.Area);
        if (door.IsVertical)
        {
            _frame.Draw(new Rectangle(area.X - Thickness / 2f, area.Y, Thickness, 1f), Tints.Wall);
            _frame.Draw(new Rectangle(area.X + area.Width - Thickness / 2f, area.Y, Thickness, 1f), Tints.Wall);
        }
        else
        {
            _frame.DrawTurned(new Vector2(area.X + 0.5f, area.Y), new Vector2(Thickness, 1f), 90f, Tints.Wall);
            _frame.DrawTurned(new Vector2(area.X + 0.5f, area.Y + area.Height), new Vector2(Thickness, 1f), 90f, Tints.Wall);
        }
    }

    /// <summary>문짝은 양 끝의 문틀에 달려 있어, 열리면 양쪽으로 접힌다.</summary>
    private void DrawLeaves(Door door, float open)
    {
        int length = Math.Max(door.Area.Width, door.Area.Height);
        float half = length / 2f;
        // 접힌 문짝은 문틀 곁에 띠로만 남는다.
        float leaf = half + (FoldedLeaf - half) * open;
        var color = door.Health < door.MaxHealth * 0.5 ? Canvas.Rgb(0xc9a99a) : Color.White;
        var center = door.Area.Center;
        var along = door.IsVertical ? Vector2.UnitX : Vector2.UnitY;
        for (int side = -1; side <= 1; side += 2)
        {
            var middle = center + along * side * (half - leaf / 2f);
            // 손잡이는 문이 만나는 가운데에 있다. 그림의 손잡이는 오른쪽에 있다.
            float degrees = (door.IsVertical ? 0f : 90f) + (side > 0 ? 180f : 0f);
            if (length > 2 && open < 0.5f)
            {
                // 넓힌 문은 한 짝이 두 칸이다. 바깥 칸은 손잡이가 없는 널빤지로 채운다.
                float board = leaf / 2f;
                var outer = center + along * side * (half - board / 2f);
                var inner = center + along * side * (half - board * 1.5f);
                _leaf.DrawTurned(new Rectangle(0f, 0f, 20f, 32f), outer, new Vector2(board, 1f), degrees, color);
                _leaf.DrawTurned(inner, new Vector2(board, 1f), degrees, color);
            }
            else
            {
                _leaf.DrawTurned(middle, new Vector2(leaf, 1f), degrees, color);
            }
        }
    }

    public static Rectangle Box(CellRect area) => new(area.X, area.Y, area.Width, area.Height);
}
