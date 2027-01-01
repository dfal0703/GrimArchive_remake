using System.Numerics;
using Grim.Core.Units;

namespace Grim.Core.World;

/// <summary>길을 찾을 때의 규칙.</summary>
/// <param name="Within">이 방을 벗어나지 않는다</param>
/// <param name="AvoidUnits">서 있는 유닛을 벽처럼 돌아간다</param>
/// <param name="OpenDoors">닫힌 문도 열린 것처럼 지나는 길을 찾는다. 갈 수 있는 길이 있는지 물을 때만 쓴다</param>
/// <param name="Blind">인류가 본 적 없는 칸도 지난다</param>
/// <param name="PastEnemies">적이 메운 길로도 간다. 실제로는 적 앞에서 멈춰 선다</param>
/// <param name="Quarry">이 적을 치러 스스로 가는 길이다. 쏘는 유닛은 그 밖의 근접 적 곁을 지나지 않는다</param>
/// <param name="Breaching">부수고 지나갈 수 있는 것이 막은 길도 찾는다. 어디를 부술지 고를 때만 쓴다</param>
public readonly record struct WalkRules(
    Room? Within = null, bool AvoidUnits = false, bool OpenDoors = false, bool Blind = false, bool PastEnemies = false,
    Unit? Quarry = null, bool Breaching = false);

/// <summary>유닛마다 지날 수 있는 길을 찾는다. 유닛을 움직이지는 않는다.</summary>
internal sealed class Routes(Game game)
{
    /// <summary>멈춰 있는 아군 옆으로 돌아가게 하는 값(칸).</summary>
    private const double StandingAllyCost = 4.0;

    private const double WalkingAllyCost = 0.5;

    /// <summary>아는 함정은 이만큼 돌아서라도 피한다(칸).</summary>
    private const double TrapCost = 40.0;

    /// <summary>싸우지 않는 인류가 아는 함정의 바로 옆 칸을 지나는 값(칸).</summary>
    private const double TrapSideCost = 2.0;

    /// <summary>길을 막은 것을 부수고 지나가는 값(칸). 부수는 동안 걸었을 거리에 가깝다.</summary>
    private const double BreachCost = 8.0;

    /// <summary>두 칸 넓이의 문에서 왼쪽 줄로 지나는 값(칸). 마주 오는 줄끼리 저마다 오른쪽으로 비켜 지나게 한다.</summary>
    private const double WrongSideCost = 0.7;

    /// <summary>방금 떠난 칸으로 되돌아가는 값(칸)과, 방금으로 치는 시간(초). 비슷한 두 길을 두고 앞뒤로 오가지 않게 한다.</summary>
    private const double TurnBackCost = 1.5;

    private const double TurnBackSeconds = 1.0;

    /// <summary>길이 없던 목표는 던전이 그대로인 동안 이만큼 지나야 다시 찾아본다(초).</summary>
    private const double RetrySeconds = 0.5;

    /// <summary>기억해 두는 막다른 목표의 수.</summary>
    private const int DeadEndMemory = 8;

    private readonly Pathfinder _pathfinder = new(game.Dungeon);
    private readonly List<Vector2> _shunned = [];
    private readonly HashSet<Cell> _besideTraps = [];

    /// <summary>
    /// 그 목표까지 가는 길. 갈 수 없으면 null이다. 방금 막다른 길로 드러난 목표는 잠시 다시 찾지 않는다.
    /// </summary>
    internal List<Cell>? Plan(Unit unit, PathGoal goal, WalkRules rules = default, double limit = double.MaxValue)
    {
        var dead = unit.Walk.DeadEnds;
        dead.RemoveAll(d => d.Version != game.Dungeon.Version || game.Time >= d.Until);
        foreach (var end in dead)
        {
            if (end.Goal == goal && end.Rules == rules)
                return null;
        }
        Shun(unit, rules.Quarry);
        var path = _pathfinder.Find(unit.BodyAt(unit.Footing), goal, new UnitPath(game, unit, rules), limit);
        if (path is null && limit == double.MaxValue)
        {
            if (dead.Count == DeadEndMemory)
                dead.RemoveAt(0);
            dead.Add((goal, rules, game.Dungeon.Version, game.Time + RetrySeconds));
            unit.Walk.LostAt = game.Time;
        }
        return path;
    }

    /// <summary>다가갈 길이 있는지. 이미 그리로 가는 중이면 다시 찾지 않는다.</summary>
    internal bool CanReach(Unit unit, PathGoal goal, WalkRules rules) => IsOnWay(unit, goal, rules) || Plan(unit, goal, rules) is not null;

    /// <summary>그 목표로 가는 길이 아예 끊긴 까닭. 적이 잠시 길목을 메운 것은 끊긴 것으로 치지 않는다. 길이 있으면 null이다.</summary>
    internal Refusal? WhyCut(Unit unit, PathGoal goal) => Plan(unit, goal, new WalkRules(PastEnemies: true)) is not null ? null
        : Plan(unit, goal, new WalkRules(OpenDoors: true, PastEnemies: true)) is not null ? Refusal.DoorShut
        : Refusal.NoWay;

    /// <summary>이미 그리로 가는 중이고, 그 뒤로 벽이나 문이 바뀌지 않았는지.</summary>
    internal bool IsOnWay(Unit unit, PathGoal goal, WalkRules rules) =>
        unit.Walk is { Path.Count: > 0 } walk && walk.Goal == goal && walk.Rules == rules && walk.Version == game.Dungeon.Version;

    /// <summary>쏘는 유닛이 곁을 지나지 않으려는 적들의 자리와, 인류가 가까이 가지 않으려는 함정의 둘레를 적어 둔다. 노리는 적은 뺀다.</summary>
    private void Shun(Unit unit, Unit? quarry)
    {
        _shunned.Clear();
        _besideTraps.Clear();
        if (unit is { Mind: { IsAlone: false } mind, Target: null })
        {
            foreach (var (cell, _) in mind.Traps.Standing)
                _besideTraps.UnionWith(cell.ToRect().Grow(1).Cells());
        }
        if (quarry is null || unit.Definition.Role != UnitRole.RangedAttacker)
            return;
        foreach (var (enemy, sighting) in unit.Awareness.Enemies)
        {
            if (enemy != quarry && enemy.IsTargetable && !enemy.Definition.IsRanged)
                _shunned.Add(enemy.BodyAt(sighting.Cell).Center);
        }
    }

    private bool IsShunned(Cell cell)
    {
        float berth = (float)game.Tuning.Combat.ShooterBerth;
        foreach (var at in _shunned)
        {
            if (Vector2.DistanceSquared(at, cell.Center) < berth * berth)
                return true;
        }
        return false;
    }

    /// <summary>그 방에서 닿을 수 있는 빈자리 가운데 <paramref name="near"/>에 가장 가까운 칸.</summary>
    /// <param name="hasWayOut">짓기로 한 것을 다 지은 뒤에도 방을 드나들 수 있는 자리여야 하는지</param>
    internal Cell? NearestOpen(Unit unit, Cell near, Room room, bool hasWayOut = false)
    {
        Shun(unit, null);
        return _pathfinder.Nearest(unit.BodyAt(unit.Footing), near, new UnitPath(game, unit, default),
            body => room.Area.Contains(body) && game.Dungeon.IsFree(body, unit) && (!hasWayOut || game.Passage.HasWayOut(body, room)));
    }

    /// <summary>조건에 맞는 자리 가운데 가장 가까운 곳까지 가는 길. 지금 비어 있는 같은 방의 칸만 밟는다. 없으면 null이다.</summary>
    /// <param name="limit">드는 값이 이보다 크면 포기한다</param>
    internal List<Cell>? Nearby(Unit unit, Func<CellRect, bool> fits, double limit) =>
        _pathfinder.FindAny(unit.Body, fits, new FreePath(game, unit, game.Dungeon.RoomAt(unit.At)), limit);

    /// <summary>그 길의 길이(칸).</summary>
    internal static double Length(Cell start, IReadOnlyList<Cell> path)
    {
        double length = 0.0;
        var previous = start;
        foreach (var cell in path)
        {
            length += Walk.LengthOf(cell - previous);
            previous = cell;
        }
        return length;
    }

    /// <summary>
    /// 던전의 유닛은 곧 시설이 들어설 자리에 멈춰 서지 않는다. 지나가기만 한다. 지으러 온 유닛은 다 지은 뒤에 나갈 수 없게 될 자리에도 서지 않는다.
    /// </summary>
    private static bool CanRest(Game game, Unit unit, CellRect body)
    {
        if (unit.Side != Side.Dungeon)
            return true;
        foreach (var cell in body.Cells())
        {
            if (game.Dungeon.StructureAt(cell) is { IsPlan: true, Definition.IsWalkable: false })
                return false;
        }
        return unit is not { Order: BuildOrder { Site: Structure { IsPlan: true } plan }, Target: null }
            || !plan.Room.Area.Contains(body) || game.Passage.HasWayOut(body, plan.Room);
    }

    /// <summary>한 유닛이 지날 수 있는 칸을 정하는 규칙.</summary>
    private readonly struct UnitPath(Game game, Unit unit, WalkRules rules) : IPathRules
    {
        private readonly Dungeon _dungeon = game.Dungeon;
        private readonly Door? _standingIn = game.Dungeon.DoorAt(unit.At);
        private readonly Cell? _left = unit.Walk.Left is { } left && game.Time - left.Time < TurnBackSeconds ? left.Cell : null;

        public double Enter(Cell cell)
        {
            bool isBreach = rules.Breaching && game.Demolition.CanClear(unit, cell);
            if ((!isBreach && (IsClosed(cell) || _dungeon.ItemAt(cell) is not null)) || game.Routes.IsShunned(cell))
                return -1.0;
            if (!rules.Blind && unit.Mind is { } mind && !mind.HasSeen(_dungeon.Index(cell)))
                return -1.0;

            var room = _dungeon.RoomAt(cell);
            if (room is null)
            {
                // 방을 벗어나지 않는 동안에는 문턱에도 들어서지 않는다. 이미 문턱에 서 있으면 그 문은 지난다.
                if (rules.Within is not null && _dungeon.DoorAt(cell) != _standingIn)
                    return -1.0;
            }
            else if (rules.Within is not null && room != rules.Within && _standingIn?.Joins(room) != true)
            {
                return -1.0;
            }
            else if (unit.IsHuman && room != unit.Room && game.Territory.IsClosedToHumans(room))
            {
                // 들어가지 않는 방이라도 떠밀려 들어갔으면 걸어 나올 수는 있다.
                return -1.0;
            }

            double cost = _dungeon.DoorAt(cell) is { } door && IsOnWrongSide(door, cell) ? WrongSideCost : 0.0;
            if (cell == _left)
                cost += TurnBackCost;
            if (isBreach)
                cost += BreachCost;
            if (game.Traps.IsKnownAt(unit, cell))
                cost += TrapCost;
            else if (game.Routes._besideTraps.Contains(cell))
                cost += TrapSideCost;
            if (_dungeon.UnitAt(cell) is { } other && other != unit)
            {
                if (other.IsEnemyOf(unit) && !rules.PastEnemies)
                    return -1.0;
                if (other.Walk.IsMoving)
                    cost += WalkingAllyCost;
                else if (rules.AvoidUnits)
                    return -1.0;
                else
                    cost += StandingAllyCost;
            }
            return cost;
        }

        public bool IsSolid(Cell cell) => IsClosed(cell);

        public bool CanStop(CellRect body) => CanRest(game, unit, body);

        /// <summary>지나는 쪽에서 볼 때 문의 왼쪽 줄인지.</summary>
        private bool IsOnWrongSide(Door door, Cell cell)
        {
            var area = door.Area;
            if (door.IsVertical)
                return unit.At.Y < area.Y ? cell.X * 2 >= area.X + area.Right : cell.X * 2 < area.X + area.Right - 1;
            return unit.At.X < area.X ? cell.Y * 2 < area.Y + area.Bottom - 1 : cell.Y * 2 >= area.Y + area.Bottom;
        }

        private bool IsClosed(Cell cell) => _dungeon.IsSolid(cell, rules.OpenDoors);
    }

    /// <summary>지금 비어 있는 같은 방의 칸으로만 걷는 규칙. 길을 내주느라 비켜설 때 쓴다.</summary>
    private readonly struct FreePath(Game game, Unit unit, Room? room) : IPathRules
    {
        public double Enter(Cell cell) =>
            (room is null || room.Area.Contains(cell)) && !game.Dungeon.IsBlocked(cell) && (game.Dungeon.UnitAt(cell) ?? unit) == unit
            && !game.Traps.IsKnownAt(unit, cell) ? 0.0 : -1.0;

        public bool IsSolid(Cell cell) => game.Dungeon.IsSolid(cell);

        public bool CanStop(CellRect body) => CanRest(game, unit, body);
    }
}
