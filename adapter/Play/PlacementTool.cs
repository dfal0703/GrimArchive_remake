using System.Numerics;
using Grim.Adapter.UI;
using Grim.Adapter.View;
using Grim.Core.Commands;
using Grim.Core.Units;
using Grim.Core.World;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.Play;

/// <summary>유닛마다 지킬 자리와 바라볼 쪽을 정한다. 정해 두기만 하고, 보내는 것은 따로 누른다.</summary>
internal sealed class PlacementTool(Desk desk)
{
    private readonly List<Unit> _hand = [];
    private Unit? _lastClicked;
    private float _lastClickedAt;

    /// <summary>자리를 정해 줄 차례를 기다리는 유닛들. 앞에서부터 한 명씩 놓는다.</summary>
    public IReadOnlyList<Unit> Hand => _hand;

    /// <summary>놓을 때 바라보게 할 쪽.</summary>
    private Facing Facing { get; set; } = Facing.South;

    public bool ShowsSight { get; set; }
    public bool ShowsReach { get; set; }

    /// <summary>코어가 부서져 있어 자리를 정할 수 없으면 까닭을 알린다.</summary>
    public bool IsRefused()
    {
        if (desk.Game.Core.LetsFacilitiesRun)
            return false;
        desk.Complain("코어 수복 후 배치 가능");
        return true;
    }

    public void Toggle()
    {
        if (desk.Tool == ToolKind.Placement)
            Leave();
        else if (!IsRefused())
            Enter();
    }

    /// <summary>방어 위치를 정하는 동안에는 시간을 멈춘다. 나가도 멈춘 채로 둔다.</summary>
    public void Enter()
    {
        desk.Take(ToolKind.Placement);
        desk.SetPaused(true);
        _hand.Clear();
        _hand.AddRange(desk.Selection.Units.Where(u => u.IsCommandable));
        desk.Selection.Clear();
    }

    public void Leave()
    {
        _hand.Clear();
        desk.Take(ToolKind.Hand);
    }

    /// <summary>골라 둔 유닛을 놓는다. 놓을 것이 있었는지를 돌려준다.</summary>
    public bool Release()
    {
        bool had = _hand.Count > 0;
        _hand.Clear();
        return had;
    }

    public void Pick(Unit unit, bool more)
    {
        if (more)
        {
            if (!_hand.Remove(unit))
                _hand.Add(unit);
            return;
        }
        _hand.Clear();
        _hand.Add(unit);
        if (unit.Post is { } post)
            Facing = post.Facing;
    }

    /// <summary>차례를 맨 앞으로 당긴다.</summary>
    public void Advance(Unit unit)
    {
        if (_hand.Remove(unit))
            _hand.Insert(0, unit);
    }

    /// <summary>45도 돌린다. 이미 자리를 정한 유닛을 골랐으면 그 자리에서 돌아선다.</summary>
    public void Turn()
    {
        Facing = Facing.Turn(1);
        foreach (var unit in _hand)
        {
            if (unit.Post is { } post)
                desk.Do(new SetPostCommand(unit.Id, post.Cell, Facing), GameSounds.Select);
        }
    }

    /// <summary>고른 유닛의 방어 위치를 지운다.</summary>
    public void Unplace()
    {
        foreach (var unit in _hand.Where(u => u.Post is not null))
            desk.Do(new ClearPostCommand(unit.Id), GameSounds.Close);
    }

    /// <summary>정해 둔 자리로 보낸다. 방을 적으면 그 방에 자리를 둔 유닛만 보낸다.</summary>
    public void Send(IEnumerable<Unit> units) =>
        desk.Do(new ApplyPostsCommand([.. units.Where(u => u.Post is not null).Select(u => u.Id)]));

    public IEnumerable<Unit> Posted(Room? room = null) => desk.Game.Units.Where(u =>
        u.IsCommandable && u.Post is { } post && (room is null || desk.Game.Dungeon.RoomAt(post.Cell) == room));

    /// <summary>방어 위치가 없는 유닛들.</summary>
    public IEnumerable<Unit> Unposted => desk.Game.Units.Where(u => u.IsCommandable && u.Post is null);

    /// <summary>MapInput이 끌던 상자를 놓기 전에 부른다.</summary>
    public void Update(MapInput map, bool onDungeon)
    {
        _hand.RemoveAll(u => !u.IsCommandable);
        var input = desk.Host.Input;
        if (map.Box is { } area && input.Left.Released)
        {
            // 끌기 시작한 자리에서 가까운 유닛부터 차례를 준다.
            var inside = desk.CommandableIn(area).ToList();
            if (inside.Count > 0)
            {
                _hand.Clear();
                _hand.AddRange(inside.OrderBy(u => Vector2.Distance(u.Position, new Vector2(area.X, area.Y))).ThenBy(u => u.Id));
            }
            return;
        }
        if (!onDungeon)
            return;
        if (input.Right.Pressed)
            Release();
        else if (map.IsClick)
            Click(map.Cell, map.Pointed);
    }

    private void Click(Cell pointer, object? pointed)
    {
        // 자리를 표시한 비치는 모습을 누르면 그 유닛을 고르고, 곧바로 다시 누르면 자리를 지운다.
        var owner = Posted().FirstOrDefault(u => u.BodyAt(u.Post!.Value.Cell).Contains(pointer));
        var clicked = owner ?? pointed as Unit;
        if (clicked is { IsCommandable: true } && !(owner is null && _hand.Count > 0))
        {
            bool isAgain = _lastClicked == clicked && desk.Host.Elapsed - _lastClickedAt < 0.35f;
            _lastClicked = clicked;
            _lastClickedAt = desk.Host.Elapsed;
            if (isAgain && clicked.Post is not null)
            {
                desk.Do(new ClearPostCommand(clicked.Id), GameSounds.Close);
                _hand.Remove(clicked);
                return;
            }
            Pick(clicked, desk.Host.Input.Shift);
            desk.Host.Sounds.Play(GameSounds.Select, 0.6f);
            return;
        }
        if (_hand.Count == 0)
            return;
        var unit = _hand[0];
        if (desk.Do(new SetPostCommand(unit.Id, pointer, Facing)))
            _hand.RemoveAt(0);
    }

    // 그리기

    public void DrawFloor(Cell pointer, bool onDungeon)
    {
        foreach (var unit in Posted())
        {
            var post = unit.Post!.Value;
            bool isHeld = _hand.Contains(unit);
            DrawPost(unit, post.Cell, post.Facing, Canvas.Rgb(isHeld ? 0xfff0b0u : 0x8fe0ffu), 0.6f);
            if (unit.At != post.Cell && unit.IsPresent)
                DrawWay(unit.Position + new Vector2(0f, 0.3f), unit.BodyAt(post.Cell).Center, Canvas.Rgb(0x8fe0ff).WithAlpha(0.5f));
        }
        if (_hand.Count > 0 && onDungeon && desk.Game.Dungeon.RoomAt(pointer) is not null)
            DrawPost(_hand[0], pointer, Facing, Canvas.Rgb(0xfff0b0), 0.75f);
    }

    private void DrawPost(Unit unit, Cell cell, Facing facing, Color color, float alpha)
    {
        var body = unit.BodyAt(cell);
        if (ShowsReach)
        {
            foreach (var near in body.Grow(unit.Definition.Basic.Range).Cells())
            {
                if (desk.Game.Dungeon.RoomAt(near) is not null && !body.Contains(near))
                    Canvas.Rect(near.X + 0.06f, near.Y + 0.06f, 0.88f, 0.88f, Canvas.Rgb(0xff8a5a).WithAlpha(0.13f));
            }
        }
        if (ShowsSight)
        {
            float angle = facing.Angle();
            Raylib.DrawCircleSector(
                body.Center, (float)Senses.SightRange(unit.Stats.Sense), (angle - MathF.PI / 3f) * 180f / MathF.PI, (angle + MathF.PI / 3f) * 180f / MathF.PI, 24, Canvas.Rgb(0xffe9a0).WithAlpha(0.1f));
        }
        Canvas.Rect(DungeonView.Box(body), color.WithAlpha(0.14f));
        Canvas.Frame(DungeonView.Box(body), 0.05f, color.WithAlpha(0.85f));
        desk.Host.Sprites.SheetOf(unit.Definition).DrawBlended(
            "idle", new Vector2(body.Center.X, body.Bottom - 0.16f), UnitSprite.SizeOf(unit.Definition), UnitSprite.IsMirrored(facing), color.WithAlpha(0.4f), Color.White.WithAlpha(alpha));
        var step = Vector2.Normalize(facing.Step().ToVector());
        var side = new Vector2(-step.Y, step.X);
        var tip = body.Center + step * (Math.Max(body.Width, body.Height) / 2f + 0.34f);
        Canvas.Polygon([tip, tip - step * 0.26f + side * 0.2f, tip - step * 0.26f - side * 0.2f], color);
    }

    /// <summary>점선.</summary>
    public static void DrawWay(Vector2 from, Vector2 to, Color color)
    {
        var along = to - from;
        float length = along.Length();
        if (length < 0.3f)
            return;
        along /= length;
        for (float at = 0.2f; at < length - 0.1f; at += 0.36f)
            Raylib.DrawLineEx(from + along * at, from + along * Math.Min(at + 0.2f, length), 0.045f, color);
    }

    // 방마다의 이름표

    /// <summary>방 위쪽 벽에 다는 ‘방 정원’과 ‘방어 배치’. 방마다 따로 보낼 수 있다.</summary>
    public void RoomLabels(Ui ui)
    {
        foreach (var room in desk.Game.Dungeon.Rooms)
        {
            if (!room.IsCleared || room.IsHall)
                continue;
            var at = desk.Camera.ToCanvas(new Vector2(room.Area.Center.X, room.Area.Y));
            var box = new Rectangle(MathF.Round(at.X - 118f), MathF.Round(at.Y - 74f), 236f, 72f);
            if (box.Y > Canvas.Height - 300f || box.Y + box.Height < 90f || box.X > Canvas.Width - 330f || box.X + box.Width < 0f)
                continue;
            ui.Panel($"room{room.Index}", box, Slice.Tooltip);
            var (inside, coming) = desk.Game.Population.Of(room);
            int posted = Posted(room).Count();
            ui.Hint(box, () => new Note(room.Name).Add($"방 내부 {inside} · 이동 중 {coming}"));
            ui.Label(new Rectangle(box.X + 14f, box.Y + 9f, box.Width - 28f, 24f), $"방 정원 ({inside + coming}/{room.Definition.Capacity})", 20f, inside + coming > room.Definition.Capacity ? Palette.Danger : Palette.Text);
            ui.Label(new Rectangle(box.X + 14f, box.Y + 37f, 110f, 24f), $"방어 배치 {posted}", 20f);
            if (ui.Button(new Rectangle(box.X + 124f, box.Y + 33f, 102f, 32f), "이동 적용", posted > 0, size: 19f))
                Send(Posted(room));
        }
    }
}
