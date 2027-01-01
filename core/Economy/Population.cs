using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Core.Economy;

/// <summary>그 방에 머무는 아군의 수. 머릿수가 아니라 인구수다.</summary>
/// <param name="Inside">지금 그 방에 있는 수</param>
/// <param name="Coming">그 방으로 가고 있는 수</param>
/// <param name="Away">그 방에서 잠깐 일하러 나가 있는 수</param>
public readonly record struct Headcount(int Inside, int Coming, int Away)
{
    public int Total => Inside + Coming + Away;
}

/// <summary>방마다 머무는 아군의 수를 정원 안으로 지킨다. 지나가거나 잠깐 일하러 들른 유닛은 그 방에 세지 않는다.</summary>
public sealed class Population
{
    private readonly Game _game;

    internal Population(Game game) => _game = game;

    /// <summary>정원이 차서 마지막으로 명령을 거절한 방. 까닭을 알려 줄 때 쓴다.</summary>
    public Room? LastFull { get; private set; }

    public Headcount Of(Room room)
    {
        int inside = 0;
        int coming = 0;
        int away = 0;
        foreach (var unit in _game.Units)
        {
            if (!unit.IsCommandable || unit.Station != room)
                continue;
            int size = unit.Definition.Population;
            if (unit.Room == room)
                inside += size;
            else if (unit.Order is { IsErrand: true })
                away += size;
            else
                coming += size;
        }
        return new Headcount(inside, coming, away);
    }

    /// <summary>그만큼 더 머물러도 정원을 넘지 않는지.</summary>
    public bool CanAdmit(Room room, int more) => Of(room).Total + more <= room.Definition.Capacity;

    /// <summary>그 유닛들이 저마다의 방으로 옮겨 머물 수 있는지. 함께 떠나는 유닛의 자리는 빈 것으로 친다.</summary>
    internal bool CanMove(IReadOnlyCollection<(Unit Unit, Room To)> moves)
    {
        foreach (var room in moves.Where(m => m.Unit.Station != m.To).Select(m => m.To).Distinct())
        {
            int arriving = moves.Where(m => m.To == room).Sum(m => m.Unit.Definition.Population);
            int leaving = moves.Where(m => m.Unit.Station == room).Sum(m => m.Unit.Definition.Population);
            if (CanAdmit(room, arriving - leaving))
                continue;
            LastFull = room;
            return false;
        }
        return true;
    }

    /// <summary>맡은 일이 끝났다. 정해 둔 지킬 자리가 있고 그 방에 머물 수 있으면 그리로, 아니면 머무는 방으로 돌아간다.</summary>
    internal void Dismiss(Unit unit)
    {
        unit.Order = null;
        unit.Effort = 0.0;
        if (unit.Post is { } post && _game.Dungeon.RoomAt(post.Cell) is { } room && CanMove([(unit, room)]))
        {
            unit.Station = room;
            unit.Home = post;
        }
        else if (unit.Room == unit.Station)
        {
            unit.Home = null;
        }
    }
}
