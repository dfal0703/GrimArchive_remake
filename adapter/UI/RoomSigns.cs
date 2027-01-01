using System.Numerics;
using Grim.Adapter.Play;
using Grim.Adapter.View;
using Grim.Core;
using Grim.Core.Data;
using Grim.Core.Geometry;
using Grim.Core.World;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.UI;

/// <summary>방마다 아래쪽 벽에 거는 이름표. 누구의 방인지, 정원이 얼마나 찼는지, 적이 몇인지를 늘 보여 준다.</summary>
/// <param name="findView">늘 떠 있는 것들에 가리지 않는 화면의 안쪽. 이름표는 되도록 이 안에 머문다</param>
internal sealed class RoomSigns(Desk desk, Ui ui, PlacementTool placement, Func<Rectangle> findView)
{
    private const float Height = 44f;

    /// <summary>화면 가장자리에서 띄우는 거리.</summary>
    private const float Margin = 8f;

    /// <summary>아래 끝에 깔린 정원 칸의 높이.</summary>
    private const float GaugeHeight = 7f;

    /// <summary>방어 배치를 하는 동안 아래에 붙는 줄의 높이와, 그 줄이 다 들어가는 폭.</summary>
    private const float PlacementHeight = 38f;
    private const float PlacementWidth = 246f;

    /// <summary>글을 적는 줄의 높이. 정원 칸 위에 놓인다.</summary>
    private const float LineHeight = Height - GaugeHeight - 7f;

    private static readonly Color Ink = Canvas.Rgb(0x15111a);

    private Game Game => desk.Game;

    /// <summary>벽 한 칸을 넘지 않게 화면의 배율을 따라가되, 멀리서도 읽을 수 있게 더 천천히 작아진다.</summary>
    private float Scale => Math.Min(0.45f + 0.78f * desk.Camera.Zoom, 1.35f);

    /// <summary>글자까지 다 적으면 옆방의 이름표와 겹칠 만큼 멀리서 보는지.</summary>
    private bool IsFar => desk.Camera.Zoom < 0.62f;

    private bool IsPlacing(Room room) => desk.Tool == ToolKind.Placement && room.IsCleared;

    /// <summary>아군이 떠나 적이 얼마나 남았는지 알 수 없는 방인지. 확보한 방은 늘 보인다.</summary>
    private bool IsUnseen(Room room) => !Game.Territory.IsLit(room);

    /// <summary>이름표들이 차지한 자리(칸).</summary>
    public IReadOnlyList<Rectangle> OnWalls
    {
        get
        {
            var camera = desk.Camera;
            return [.. Placed().Select(p => new Rectangle(camera.ToWorld(new Vector2(p.Box.X, p.Box.Y)), p.Box.Width / camera.Scale, p.Box.Height / camera.Scale))];
        }
    }

    /// <summary>던전 바로 위에 그린다. 유닛의 체력 막대와 말풍선은 이 위에 뜬다.</summary>
    public void Draw()
    {
        foreach (var (room, box) in Placed())
            DrawSign(room, box);
    }

    /// <summary>가리키면 자세히 알려 주고, 방어 배치를 하는 동안에는 그 방으로만 보내는 단추를 단다.</summary>
    public void Run()
    {
        foreach (var (room, box) in Placed())
        {
            if (!IsPlacing(room))
            {
                ui.Glance(box, () => Describe(room));
                continue;
            }
            float s = Scale;
            ui.Panel($"room{room.Index}", box);
            ui.Hint(box with { Height = Height * s }, () => Describe(room));
            var posted = placement.Posted(room).ToList();
            int planned = posted.Sum(u => u.Definition.Population);
            var row = new Rectangle(box.X, box.Y + Height * s, box.Width, PlacementHeight * s);
            ui.Label(
                new Rectangle(row.X + 12f * s, row.Y, row.Width - 130f * s, row.Height - 6f * s), $"방어 배치 {planned}", 22f * s,
                planned > room.Definition.Capacity ? Palette.Warning : Palette.Text);
            if (ui.Button(new Rectangle(row.X + row.Width - 114f * s, row.Y, 106f * s, 31f * s), "이동 적용", posted.Count > 0, size: 19f * s))
                placement.Send(posted);
        }
    }

    // 자리

    private IEnumerable<(Room Room, Rectangle Box)> Placed()
    {
        foreach (var room in desk.Rig.Floor.Rooms)
        {
            if (!room.IsHall && Game.Territory.IsKnown(room) && Place(room) is { } box)
                yield return (room, box);
        }
    }

    /// <summary>아래쪽 벽에 건다. 그 벽이 화면 밖이면 옆쪽 벽에, 거기에 다른 방이 있으면 방 안에 건다. 이름표가 들어갈 만큼도 보이지 않는 방에는 걸지 않는다.</summary>
    private Rectangle? Place(Room room)
    {
        var area = InCanvas(room.Area);
        bool isPlacing = IsPlacing(room);
        float width = MathF.Round(Math.Max(Write(room, default, draws: false), isPlacing ? PlacementWidth * Scale : 0f));
        float height = MathF.Round((isPlacing ? Height + PlacementHeight : Height) * Scale);
        float lowest = findView().Height - 6f - height;
        float bottom = area.Y + area.Height;
        // 띠에 바로 붙여, 벽을 나눠 쓰는 두 방 가운데 누구의 것인지 알게 한다.
        if (bottom <= lowest)
            return bottom + height < 0f ? null : new Rectangle(MathF.Round(AlongWall(room, width)), MathF.Round(bottom - 1f), width, height);
        if (area.Y > lowest)
            return null;
        foreach (float x in (float[])[area.X + area.Width - 1f, area.X - width + 1f])
        {
            var beside = new Rectangle(MathF.Round(x), lowest, width, height);
            if (IntoView(x, width) == x && !desk.Rig.Floor.Rooms.Any(r => r != room && Raylib.CheckCollisionRecs(beside, InCanvas(r.Area.Grow(1)))))
                return beside;
        }
        // 가운데에서 벌어지는 싸움을 덜 가리게 왼쪽 벽에 붙인다.
        float inside = IntoView(area.X, width);
        return inside >= area.X && inside + width <= area.X + area.Width ? new Rectangle(MathF.Round(inside), lowest, width, height) : null;
    }

    /// <summary>층 단추와 미니맵과 패널에 가리지 않는 가장 가까운 자리.</summary>
    private float IntoView(float x, float width)
    {
        var view = findView();
        return Math.Clamp(x, view.X + Margin, view.X + view.Width - Margin - width);
    }

    private Rectangle InCanvas(CellRect area) =>
        new(desk.Camera.ToCanvas(new Vector2(area.X, area.Y)), area.Width * desk.Camera.Scale, area.Height * desk.Camera.Scale);

    /// <summary>문을 피해 가장 긴 벽의 가운데. 벽의 한쪽만 보이면 그쪽으로 따라오고, 벽보다 길면 문이 아니라 그 반대쪽으로 넘친다.</summary>
    private float AlongWall(Room room, float width)
    {
        const float DoorFrame = 0.22f;
        var (from, to) = WallOf(room);
        bool endsAtDoor = to < room.Area.Right;
        bool beginsAtDoor = from > room.Area.X;
        float left = desk.Camera.ToCanvas(new Vector2(from + (beginsAtDoor ? DoorFrame : 0f), 0f)).X;
        float right = desk.Camera.ToCanvas(new Vector2(to - (endsAtDoor ? DoorFrame : 0f), 0f)).X;
        float middle = (left + right - width) / 2f;
        if (width <= right - left)
            return Math.Clamp(IntoView(middle, width), left, right - width);
        return beginsAtDoor == endsAtDoor ? middle : endsAtDoor ? right - width : left;
    }

    /// <summary>아래쪽 벽에서 문이 없는 가장 긴 곳. 문을 넓히면 그만큼 짧아진다.</summary>
    private (int From, int To) WallOf(Room room)
    {
        (int From, int To) longest = (room.Area.X, room.Area.X);
        int from = room.Area.X;
        for (int x = room.Area.X; x <= room.Area.Right; x++)
        {
            if (x < room.Area.Right && Game.Dungeon.DoorAt(new Cell(x, room.Area.Bottom)) is null)
                continue;
            if (x - from > longest.To - longest.From)
                longest = (from, x);
            from = x + 1;
        }
        return longest;
    }

    // 그리기

    private void DrawSign(Room room, Rectangle box)
    {
        float s = Scale;
        var color = RoomBorders.ColorOf(Game, room, ui.Time);
        // 정원이 차서 보내지 못했으면, 까닭이 적힌 이곳을 흔들어 알린다.
        float alarm = desk.FullRoom is { } full && full.Room == room ? 1f - full.Age : 0f;
        box.X += 7f * s * alarm * MathF.Sin(alarm * 28f);
        ui.Theme.Draw(Slice.Tooltip, box);
        Canvas.Rect(box, Palette.Warning.WithAlpha(0.6f * alarm));
        Write(room, new Vector2(box.X, box.Y), draws: true);
        DrawGauge(room, new Rectangle(box.X + 6f * s, box.Y + (Height - GaugeHeight - 5f) * s, box.Width - 12f * s, GaugeHeight * s));
        Canvas.Frame(box, 2.5f * s, Canvas.Mix(color, Palette.Warning, alarm));
    }

    /// <summary>왼쪽부터 차례로 적고, 다 적은 폭을 돌려준다.</summary>
    private float Write(Room room, Vector2 at, bool draws)
    {
        float s = Scale;
        float x = at.X;
        int foes = Game.Territory.CountFoes(room);
        int count = Game.Population.Of(room).Total;
        int capacity = room.Definition.Capacity;

        Chip(Words.Of(room.Owner), Tints.Of(room.Owner));
        x += 9f * s;
        Say(room.Name, 22f, Palette.Text);
        x += 12f * s;
        if (!IsFar)
        {
            Say("정원", 18f, Palette.Dim);
            x += 6f * s;
        }
        Say($"{count}/{capacity}", 27f, count >= capacity ? Palette.Warning : Color.White);
        x += 11f * s;
        if (foes > 0)
            Chip($"적 {foes}", Tints.Of(room.IsCleared ? Side.Human : Side.Wild));
        else if (IsUnseen(room))
            Chip("적 ?", Canvas.Mix(Tints.Of(Side.Wild), Color.Black, 0.35f));
        return x - at.X;

        void Say(string text, float size, Color color)
        {
            if (draws)
                Canvas.Text(text, new Vector2(x, at.Y + (LineHeight - size) * s / 2f), size * s, color, bold: true);
            x += Canvas.TextWidth(text, size * s, bold: true);
        }

        void Chip(string text, Color color)
        {
            const float Size = 20f;
            const float Pad = 9f;
            float width = Canvas.TextWidth(text, Size * s, bold: true) + Pad * 2f * s;
            if (draws)
            {
                Canvas.Rect(x, at.Y, width, LineHeight * s, color);
                Canvas.Text(text, new Vector2(x + Pad * s, at.Y + (LineHeight - Size) * s / 2f), Size * s, Ink, bold: true);
            }
            x += width;
        }
    }

    /// <summary>정원만큼 나눈 칸. 방에 있는 만큼 채우고, 오고 있거나 일하러 나간 만큼은 옅게 채운다.</summary>
    private void DrawGauge(Room room, Rectangle area)
    {
        var count = Game.Population.Of(room);
        int capacity = room.Definition.Capacity;
        var color = count.Total >= capacity ? Palette.Warning : Tints.Of(Side.Dungeon);
        for (int i = 0; i < capacity; i++)
        {
            var cell = area.Column(i, capacity, 3f * Scale);
            Canvas.Rect(cell, i < count.Inside ? color : i < count.Total ? color.WithAlpha(0.45f) : Canvas.Rgb(0x3b3644));
        }
    }

    private Note Describe(Room room)
    {
        var count = Game.Population.Of(room);
        int foes = Game.Territory.CountFoes(room);
        var note = new Note(room.Name)
            .Add(room.IsCleared ? "아군이 확보한 방입니다. 시설을 지을 수 있습니다." : "야생이 차지한 방입니다. 적을 모두 쓰러뜨리면 확보합니다.", Tints.Of(room.Owner))
            .Add($"방 정원 ({count.Total}/{room.Definition.Capacity}) · 방 내부 {count.Inside} · 이동 중 {count.Coming}{(count.Away > 0 ? $" · 일하러 나감 {count.Away}" : "")}");
        if (count.Total >= room.Definition.Capacity)
            note.Add("정원이 차서 더 보낼 수 없습니다.", Palette.Warning);
        if (foes > 0)
            note.Add(room.IsCleared ? $"침입한 적 {foes}" : $"보이는 적 {foes}", Palette.Danger);
        else if (IsUnseen(room))
            note.Add("아군이 떠나 안이 보이지 않습니다.", Palette.Dim);
        if (room.IsCoreRoom)
            note.Add($"코어: {Words.Of(Game.Core.State)}", Palette.Dim);
        return note;
    }
}
