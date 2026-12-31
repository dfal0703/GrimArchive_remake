using Grim.Core;
using Grim.Core.World;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.View;

/// <summary>방마다의 밝기. 보이는 방은 밝고, 한 번 본 방은 어둡게 남고, 모르는 곳은 캄캄하다.</summary>
internal sealed class LightView : IDisposable
{
    /// <summary>던전 밖의 어둠이 던전 입구 안쪽으로 번진 폭(칸).</summary>
    public const int Dusk = 4;

    private readonly Game _game;
    private readonly LightMap _map;
    private readonly float[] _known;
    private readonly float[] _lit;
    private readonly int[] _roomsOf;

    /// <summary>던전 밖에 가까울수록 0이 되는 칸마다의 밝기.</summary>
    private readonly float[] _shade;

    public LightView(Game game)
    {
        _game = game;
        _map = new LightMap(game.Dungeon.Width, game.Dungeon.Height);
        _known = new float[game.Dungeon.Rooms.Count];
        _lit = new float[game.Dungeon.Rooms.Count];
        _roomsOf = new int[game.Dungeon.Width * game.Dungeon.Height];
        foreach (var room in game.Dungeon.Rooms)
        {
            // 방을 두른 벽 한 겹까지 그 방의 빛을 받는다.
            foreach (var cell in room.Area.Grow(1).Cells())
                _roomsOf[game.Dungeon.Index(cell)] |= 1 << room.Index;
        }
        _shade = new float[_roomsOf.Length];
        Array.Fill(_shade, 1f);
        foreach (var cell in game.Dungeon.Hall.Area.Grow(1).Cells())
            _shade[game.Dungeon.Index(cell)] = Ease.InOut((cell.X + 0.5f - game.Dungeon.Definition.Hall.Outside.Right) / Dusk);
    }

    /// <summary>방이 드러난 정도(0~1). 방 안의 것을 서서히 나타나게 할 때 쓴다.</summary>
    public float LitOf(Room room) => _lit[room.Index];

    public void Update(float dt)
    {
        foreach (var room in _game.Dungeon.Rooms)
        {
            _known[room.Index] = Ease.Approach(_known[room.Index], _game.Territory.IsKnown(room) ? 1f : 0f, 5f, dt);
            _lit[room.Index] = Ease.Approach(_lit[room.Index], _game.Territory.IsLit(room) ? 1f : 0f, 5f, dt);
        }
    }

    /// <summary>방의 바탕 밝기를 칠하고, 그 위에 불빛을 더할 준비를 한다. End로 닫는다.</summary>
    public LightMap Begin(WorldView camera)
    {
        var dungeon = _game.Dungeon;
        for (int i = 0; i < _roomsOf.Length; i++)
        {
            var color = Color.Black;
            for (int r = 0, rooms = _roomsOf[i]; rooms != 0; r++, rooms >>= 1)
            {
                if ((rooms & 1) == 0)
                    continue;
                var room = dungeon.Rooms[r];
                var own = Canvas.Mix(Color.Black, Tints.Remembered, _known[r]);
                own = Canvas.Mix(own, Tints.AmbientOf(room.Definition.Id), _lit[r]);
                own = Canvas.Mix(Color.Black, own, _shade[i]);
                color = new Color(Math.Max(color.R, own.R), Math.Max(color.G, own.G), Math.Max(color.B, own.B), (byte)255);
            }
            _map.SetCell(i % dungeon.Width, i / dungeon.Width, color);
        }
        _map.Begin(camera);
        return _map;
    }

    public LightMap Map => _map;

    public void Dispose() => _map.Dispose();
}
