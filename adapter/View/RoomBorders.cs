using System.Numerics;
using Grim.Core;
using Grim.Core.Data;
using Grim.Core.Geometry;
using Grim.Core.World;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.View;

/// <summary>방 둘레의 바닥에 두르는 띠. 누구의 방인지를 진영의 색으로 보여 준다.</summary>
internal sealed class RoomBorders(Game game)
{
    private const float Thickness = 0.11f;

    /// <summary>주인이 바뀐 방의 띠가 일렁이는 시간(초). 물결의 수와 빠르기까지 원본 게임의 것이다.</summary>
    private const float WaveSeconds = 1.5f;
    private const float Waves = 3f;
    private const float WaveSpeed = 1.5f;

    /// <summary>주인이 바뀐 지 얼마 되지 않은 방과 그 뒤로 흐른 시간(초).</summary>
    private readonly Dictionary<Room, float> _taken = [];

    private float _time;

    /// <summary>주인의 색. 적이 들어온 아군의 방은 붉은색이 번갈아 켜진다. 두 색이 섞이면 잿빛이 되므로 빠르게 바꾼다.</summary>
    public static Color ColorOf(Game game, Room room, float time)
    {
        var color = Tints.Of(room.Owner);
        return room.IsCleared && game.Territory.CountFoes(room) > 0
            ? Canvas.Mix(color, Tints.Of(Side.Human), 0.5f + 2.5f * MathF.Sin(time * 6f))
            : color;
    }

    /// <summary>방의 주인이 바뀌었다.</summary>
    public void Take(Room room) => _taken[room] = 0f;

    public void Update(float dt)
    {
        _time += dt;
        foreach (var room in _taken.Keys.ToList())
        {
            if ((_taken[room] += dt) >= WaveSeconds)
                _taken.Remove(room);
        }
    }

    public void Draw(Rectangle visible)
    {
        foreach (var room in game.Dungeon.Rooms)
        {
            if (room.IsHall || !game.Territory.IsKnown(room) || !Raylib.CheckCollisionRecs(visible, DungeonView.Box(room.Area)))
                continue;
            var color = ColorOf(game, room, _time);
            DrawGlow(room, color);
            DrawBand(room, color);
        }
    }

    /// <summary>띠에서 방 안쪽으로 옅게 번진 빛.</summary>
    private static void DrawGlow(Room room, Color color)
    {
        const int Steps = 6;
        const float Step = 0.13f;
        for (int i = 0; i < Steps; i++)
            Canvas.Frame(DungeonView.Box(room.Area).Inset(i * Step), Step, color.WithAlpha(0.26f * (1f - i / (float)Steps)));
    }

    /// <summary>벽을 따라 한 바퀴 돈다. 문 앞은 비워 두어 드나드는 곳임을 알게 한다.</summary>
    private void DrawBand(Room room, Color color)
    {
        var area = room.Area;
        float around = 2f * (area.Width + area.Height);
        float walked = 0f;
        // 문은 칸에 맞춰 놓이므로 한 칸씩 그리면 된다. 물결이 이는 동안에는 층져 보이지 않게 잘게 나눈다.
        float piece = _taken.ContainsKey(room) ? 0.125f : 1f;
        Edge(new Vector2(area.X, area.Y), Vector2.UnitX, Vector2.UnitY, area.Width);
        Edge(new Vector2(area.Right, area.Y), Vector2.UnitY, -Vector2.UnitX, area.Height);
        Edge(new Vector2(area.Right, area.Bottom), -Vector2.UnitX, -Vector2.UnitY, area.Width);
        Edge(new Vector2(area.X, area.Bottom), -Vector2.UnitY, Vector2.UnitX, area.Height);

        void Edge(Vector2 from, Vector2 along, Vector2 inward, int length)
        {
            for (float at = 0f; at < length; at += piece, walked += piece)
            {
                var near = from + along * at;
                if (game.Dungeon.DoorAt(Cell.At(near + along * (piece / 2f) - inward * 0.5f)) is not null)
                    continue;
                float wave = WaveAt(room, walked / around);
                var far = near + along * piece + inward * Thickness * (1f + 1.3f * wave);
                Canvas.Rect(
                    MathF.Min(near.X, far.X), MathF.Min(near.Y, far.Y), MathF.Abs(far.X - near.X), MathF.Abs(far.Y - near.Y),
                    Canvas.Mix(color, Color.White, 0.6f * wave));
            }
        }
    }

    /// <summary>주인이 바뀐 방의 띠를 따라 도는 물결의 높이(0~1).</summary>
    /// <param name="at">한 바퀴 가운데 어디인지(0~1)</param>
    private float WaveAt(Room room, float at) =>
        _taken.TryGetValue(room, out float age)
            ? MathF.Max(0f, MathF.Sin((at * Waves - age * WaveSpeed) * MathF.Tau)) * (1f - age / WaveSeconds)
            : 0f;
}
