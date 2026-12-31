using System.Numerics;
using Grim.Adapter.View;
using Grim.Core.Commands;
using Grim.Core.Data;
using Grim.Core.Units;
using Grim.Core.World;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.Play;

/// <summary>던전 위에서 왼쪽 단추로 고르고 오른쪽 단추로 시킨다.</summary>
internal sealed class MapInput(Desk desk)
{
    private const float DoubleClickSeconds = 0.35f;

    /// <summary>이만큼 끌어야 상자로 고르는 것으로 본다(화면 좌표).</summary>
    private const float DragDistance = 12f;

    private readonly List<(Vector2 At, Color Color, float Age)> _pings = [];
    private Vector2? _grab;
    private Unit? _lastPicked;
    private float _lastPickedAt;

    /// <summary>마우스 밑에 있는 것. 유닛, 물건, 문, 시설 가운데 하나거나 null이다.</summary>
    public object? Pointed { get; private set; }

    /// <summary>마우스 밑의 칸.</summary>
    public Cell Cell { get; private set; }

    /// <summary>끌어서 고르고 있는 상자(칸 좌표).</summary>
    public Rectangle? Box => _grab is { } from && IsDragging(from) ? Between(from, desk.Camera.ToWorld(Input.Mouse)) : null;

    private InputState Input => desk.Host.Input;

    /// <summary>던전 위에서 눌렀다가 끌지 않고 뗐는지.</summary>
    public bool IsClick => Input.Left.Released && _grab is { } from && !IsDragging(from);

    /// <param name="onDungeon">마우스가 패널에 가려지지 않았는지</param>
    public void Look(bool onDungeon)
    {
        var at = desk.Camera.ToWorld(Input.Mouse);
        Cell = Cell.At(at);
        Pointed = onDungeon ? Find(at) : null;
    }

    /// <param name="commands">고르고 시키는지. 방어 위치를 정할 때는 끌고 있는 상자만 따라간다</param>
    public void Update(float dt, bool onDungeon, bool commands)
    {
        for (int i = _pings.Count - 1; i >= 0; i--)
        {
            _pings[i] = _pings[i] with { Age = _pings[i].Age + dt };
            if (_pings[i].Age > 0.6f)
                _pings.RemoveAt(i);
        }

        if (onDungeon && Input.Left.Pressed)
            _grab = desk.Camera.ToWorld(Input.Mouse);
        if (Input.Left.Released && _grab is { } from)
        {
            if (commands && IsDragging(from))
                PickInside(Between(from, desk.Camera.ToWorld(Input.Mouse)));
            else if (commands && onDungeon)
                Pick();
            _grab = null;
        }
        if (commands && onDungeon && Input.Right.Pressed)
            Order();
    }

    /// <summary>상자를 그리다 만다.</summary>
    public void Cancel() => _grab = null;

    private bool IsDragging(Vector2 from) => Vector2.Distance(desk.Camera.ToCanvas(from), Input.Mouse) > DragDistance;

    private static Rectangle Between(Vector2 a, Vector2 b) => new(MathF.Min(a.X, b.X), MathF.Min(a.Y, b.Y), MathF.Abs(a.X - b.X), MathF.Abs(a.Y - b.Y));

    // 찾기

    private object? Find(Vector2 at)
    {
        if (UnitAt(at) is { } unit)
            return unit;
        if (desk.Game.Dungeon.RoomAt(Cell) is not { } room)
            return desk.Game.Dungeon.DoorAt(Cell) is { } door && (desk.Game.Territory.IsKnown(door.A) || desk.Game.Territory.IsKnown(door.B)) ? door : null;
        if (!desk.Game.Territory.IsKnown(room))
            return null;
        if (desk.Game.Dungeon.ItemsAt(Cell).LastOrDefault() is { } item)
            return item;
        if (desk.Game.Dungeon.StructureAt(Cell) is { } below)
            return desk.Stage.Structures.IsVisible(below) ? below : null;
        // 높이 솟은 그림을 눌러도 그 시설을 고른다.
        return desk.Game.Dungeon.Structures
            .Where(s => !StructureView.IsFlat(s) && desk.Stage.Structures.IsVisible(s)
                && Raylib.CheckCollisionPointRec(at, desk.Stage.Structures.BoxOf(s.Definition, s.Area)))
            .MaxBy(s => s.Area.Bottom);
    }

    /// <summary>겹쳐 있으면 앞에 선 유닛을 고른다.</summary>
    private Unit? UnitAt(Vector2 at) => desk.Game.Units
        .Where(u => desk.Stage.IsVisible(u) && desk.Stage.FigureOf(u) is { } figure && Raylib.CheckCollisionPointRec(at, BodyOf(figure)))
        .MaxBy(u => u.Position.Y);

    private static Rectangle BodyOf(Figure figure)
    {
        float width = figure.Size * 0.56f;
        float height = figure.Size * 0.84f;
        return new Rectangle(figure.Foot.X - width / 2f, figure.Foot.Y - height + 0.08f, width, height);
    }

    // 고르기

    private void Pick()
    {
        var selection = desk.Selection;
        switch (Pointed)
        {
            case Unit { Tower: { } tower }:
                selection.Pick(tower);
                break;
            case Unit unit when Input.Shift:
                selection.Toggle(unit);
                break;
            case Unit unit:
                bool isAgain = _lastPicked == unit && desk.Host.Elapsed - _lastPickedAt < DoubleClickSeconds;
                // 두 번 누르면 화면 안의 같은 종류를 모두 고른다.
                selection.Pick(isAgain && unit.IsCommandable
                    ? desk.Game.Units.Where(u => u.IsCommandable && u.IsPresent && u.Definition == unit.Definition && Raylib.CheckCollisionPointRec(u.Position, desk.Camera.Visible))
                    : [unit]);
                _lastPicked = unit;
                _lastPickedAt = desk.Host.Elapsed;
                break;
            case Structure structure:
                selection.Pick(structure);
                break;
            case Door door:
                selection.Pick(door);
                break;
            case Item item:
                selection.Pick(item);
                break;
            default:
                if (!Input.Shift)
                    selection.Clear();
                return;
        }
        desk.Host.Sounds.Play(GameSounds.Select, 0.6f);
    }

    private void PickInside(Rectangle box)
    {
        var inside = desk.Game.Units.Where(u => u.IsCommandable && u.IsPresent && Raylib.CheckCollisionPointRec(u.Position, box)).ToList();
        if (inside.Count == 0)
            return;
        desk.Selection.Pick(Input.Shift ? desk.Selection.Units.Union(inside).ToList() : inside);
        desk.Host.Sounds.Play(GameSounds.Select, 0.6f);
    }

    // 시키기

    /// <summary>가리킨 것에 맞는 일을 시킨다.</summary>
    private void Order()
    {
        // 우리 문은 누구도 고르지 않고 여닫는다. 남의 문은 부술 유닛을 골라야 하므로, 없으면 여닫을 수 없는 까닭을 알린다.
        if (Pointed is Door { IsStanding: true, Job: null } door && Aim(door) is null)
        {
            desk.Do(new DoorCommand(door.Id, !door.IsOpen));
            return;
        }
        int[] units = desk.Selection.Commandable;
        if (units.Length == 0)
            return;
        var command = Aim(Pointed) ?? new MoveCommand(units, Cell);
        var color = command switch
        {
            AttackCommand or BreakCommand => Canvas.Rgb(0xff6a5a),
            MoveCommand => Canvas.Rgb(0x8fe0ff),
            _ => Canvas.Rgb(0xffd27a),
        };
        if (desk.Do(command))
            _pings.Add((Cell.Center, color, 0f));
    }

    /// <summary>고른 유닛들이 가리킨 것에 할 수 있는 일. 그냥 걸어가면 되는 곳이면 null이다.</summary>
    public Command? Aim(object? target)
    {
        int[] units = desk.Selection.Commandable;
        if (units.Length == 0)
            return null;
        return target switch
        {
            Unit { Side: not Side.Dungeon } enemy => new AttackCommand(units, enemy.Id),
            Door { IsStanding: true, Owner: not Side.Dungeon } door => new BreakCommand(units, door.Id),
            Item { Kind: ItemKind.Corpse or ItemKind.Salvage or ItemKind.CoreShard } item => new CollectCommand(units, item.Id),
            IWorkSite { Job: not null } site => new AssistCommand(units, SiteId.Of(site)),
            Structure { Owner: Side.Dungeon, Workplace: not null } place => new WorkCommand(units, place.Id),
            Structure { Owner: Side.Dungeon, IsBuilt: true, Definition.IsBuildable: true } hurt when hurt.Health < hurt.MaxHealth =>
                new JobCommand(SiteId.Of(hurt), JobKind.Repair, units),
            _ => null,
        };
    }

    /// <summary>시킨 자리에 퍼지는 고리.</summary>
    public void DrawPings()
    {
        foreach (var (at, color, age) in _pings)
        {
            float t = Ease.OutCubic(age / 0.6f);
            Canvas.Ring(at, 0.25f + 0.45f * (1f - t), 0.07f, color.WithAlpha(1f - t * t));
        }
    }
}
