using System.Numerics;
using Grim.Core.World;

namespace Grim.Core.Humans;

/// <summary>무리가 다음에 갈 방을 고른다.</summary>
internal sealed class RoomChoice(Game game)
{
    /// <summary>못 본 칸 하나의 흥미도. 기획 문서의 값이다.</summary>
    private const double UnseenInterest = 5.0;

    /// <summary>지도에 다 그려진 방에 들러 볼 만큼의 흥미도. 못 본 칸 하나보다 작다.</summary>
    private const double KnownInterest = 1.0;

    private const double RoomInterest = 100.0;
    private const double QuarryInterest = 400.0;
    private const double CoreInterest = 5000.0;

    /// <summary>
    /// 아는 문만 지나 갈 수 있는 방들 가운데 임무에 쓸모 있으면서 가까운 방을 고르고, 그리로 가는 첫 문을 돌려준다. 야생의 방은 고르지 않는다.
    /// </summary>
    internal Door? Choose(Squad squad)
    {
        var start = squad.Scout.Body.Center;
        var reached = new Dictionary<Room, (double Distance, Door? First, Vector2 At)> { [squad.Room] = (0.0, null, start) };
        var open = new PriorityQueue<Room, double>();
        open.Enqueue(squad.Room, 0.0);
        while (open.TryDequeue(out var room, out double distance))
        {
            var here = reached[room];
            if (distance > here.Distance)
                continue;
            foreach (var door in room.Doors)
            {
                var next = door.Other(room);
                if (squad.Abandoned.Contains(door) || game.Territory.IsClosedToHumans(next)
                    || !squad.Members.Any(m => m.Mind!.Knows(door)))
                    continue;
                double length = here.Distance + Vector2.Distance(here.At, door.Area.Center);
                if (reached.TryGetValue(next, out var old) && old.Distance <= length)
                    continue;
                reached[next] = (length, here.First ?? door, door.Area.Center);
                open.Enqueue(next, length);
            }
        }

        Door? best = null;
        double bestScore = 0.0;
        foreach (var (room, way) in reached)
        {
            if (way.First is null)
                continue;
            double score = InterestOf(squad, room) / Math.Max(1.0, way.Distance);
            if (score > bestScore)
                (best, bestScore) = (way.First, score);
        }
        return best;
    }

    /// <summary>그 방에 갈 만한 정도. 임무마다 다르고, 0이면 가지 않는다.</summary>
    private double InterestOf(Squad squad, Room room)
    {
        var mind = squad.Scout.Mind!;
        var mission = squad.Party.Mission;
        // 살아 나간 사람이 코어를 보았다고 전했으면, 리더가 이끄는 파티는 코어부터 노린다.
        if (room.IsCoreRoom && squad.Leader is not null && !squad.Visited.Contains(room)
            && (mission == MissionKind.Occupy || mind.Briefing.Investigated.Contains(game.Core.Heart.Definition.Id)))
            return CoreInterest;
        // 일을 마친 방에는 다시 가지 않는다. 시설에 가려 끝내 못 본 칸이 남아 있어도 그 때문에 되돌아오지 않는다.
        if (squad.Visited.Contains(room))
            return 0.0;
        if (mission is MissionKind.Explore or MissionKind.Hide)
        {
            // 지도에 다 그려진 방도 탐색하러 왔으면 한 번은 들러 본다. 못 본 칸이 있는 방이 언제나 먼저다.
            return room.Area.Cells().Count(c => !squad.HasSeen(game.Dungeon.Index(c))) * UnseenInterest
                + (mission == MissionKind.Explore ? KnownInterest : 0.0);
        }
        double danger = mind.MonstersIn(room).Sum(mind.Briefing.DangerOf);
        return mission switch
        {
            MissionKind.Hunt => RoomInterest + danger,
            MissionKind.HuntKind => RoomInterest + (mind.MonstersIn(room).Contains(squad.Party.Quarry) ? QuarryInterest : 0.0),
            MissionKind.Salvage => RoomInterest + mind.Structures.Count(s => s.Room == room && s.IsSolid) * RoomInterest / 2.0,
            _ => RoomInterest,
        };
    }
}
