using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Core.Economy;

/// <summary>방마다 함께 머물 수 있는 아군의 수를 지킨다.</summary>
public sealed class Population
{
    private readonly Game _game;

    internal Population(Game game) => _game = game;

    /// <summary>그 방에 있는 아군과, 그 방으로 가고 있는 아군.</summary>
    public (int Inside, int Coming) Of(Room room)
    {
        int inside = 0;
        int coming = 0;
        foreach (var unit in _game.Units)
        {
            if (unit.Side != Side.Dungeon || !unit.IsAlive || unit.Summoner is not null || unit.Definition.Structure)
                continue;
            var heading = (unit.Order as MoveOrder)?.Room;
            if (heading == room && unit.Room != room)
                coming += unit.Definition.Population;
            else if (unit.Room == room && (heading is null || heading == room))
                inside += unit.Definition.Population;
        }
        return (inside, coming);
    }

    /// <summary>그만큼 더 들어와도 정원을 넘지 않는지.</summary>
    /// <param name="excluding">이미 그 방에 셈해진, 옮기려는 유닛들</param>
    public bool CanAdmit(Room room, int more, IEnumerable<Unit>? excluding = null)
    {
        var (inside, coming) = Of(room);
        int already = excluding?.Where(u => ((u.Order as MoveOrder)?.Room ?? u.Room) == room).Sum(u => u.Definition.Population) ?? 0;
        return inside + coming - already + more <= room.Definition.Capacity;
    }
}
