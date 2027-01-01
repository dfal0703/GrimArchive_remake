using Grim.Core.Humans;
using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Core.Combat;

/// <summary>싸움에서 누구를 노릴지 고른다.</summary>
internal sealed class Targeting(Game game)
{
    /// <summary>맡은 역할(줄)이 적의 역할(칸)을 노리는 정도. 전투 목표 문서의 표다.</summary>
    private static readonly double[,] RoleInterest =
    {
        // 근접 탱커, 근접 공격, 원거리 공격, 근접 지원, 원거리 지원
        { 1.10, 1.20, 1.00, 1.00, 1.00 },
        { 0.90, 1.10, 1.15, 1.10, 1.20 },
        { 0.90, 1.00, 1.20, 1.15, 1.30 },
        { 1.00, 1.15, 1.00, 1.05, 1.10 },
        { 0.90, 1.00, 1.20, 1.15, 1.30 },
    };

    /// <summary>방 밖의 적을 쏘려고 비켜서는 거리(칸).</summary>
    private const int SidestepRange = 3;

    /// <summary>길이 막혀 포기한 상대를 이만큼은 다시 노리지 않는다(초). 두 상대 사이를 오가지 않게 한다.</summary>
    private const double GiveUpSeconds = 3.0;

    /// <summary>상대를 고르며 길을 따져 보는 적의 수.</summary>
    private const int MostTries = 4;

    private readonly List<Candidate> _candidates = [];

    /// <summary>노릴 만한 적.</summary>
    /// <param name="Body">그 적이 있는 것으로 아는 자리</param>
    /// <param name="Rank">이쪽을 공격하는 적이 2, 그 밖에 어디 있는지 아는 적이 1, 놓친 적이 0이다. 높은 쪽이 언제나 먼저다</param>
    /// <param name="Score">급이 같은 적끼리 견주는 점수</param>
    private readonly record struct Candidate(Unit Enemy, CellRect Body, int Rank, double Score);

    /// <summary>아는 적 가운데 지금 칠 상대. 없으면 null이다.</summary>
    /// <param name="within">이 방 안에서 칠 수 있는 적만 본다</param>
    /// <param name="only">이 조건에 맞는 적만 본다</param>
    internal Unit? Choose(Unit unit, Room? within, Func<Unit, bool>? only = null)
    {
        if (only is null && unit.Mind is { Focus: { } focus } mind && Follow(unit, mind, focus, within) is { } marked)
            return marked;

        _candidates.Clear();
        Candidate? current = null;
        foreach (var (enemy, sighting) in unit.Awareness.Enemies)
        {
            bool isTracked = game.Senses.IsTracked(sighting);
            var body = isTracked ? enemy.Body : enemy.BodyAt(sighting.Cell);
            if (!enemy.IsTargetable || !IsEngageable(unit, enemy, body, isTracked, within) || only?.Invoke(enemy) == false)
                continue;
            var candidate = new Candidate(enemy, body, !isTracked ? 0 : IsAttacking(enemy, unit.Side) ? 2 : 1, Score(unit, enemy));
            _candidates.Add(candidate);
            if (enemy == unit.Target)
                current = candidate;
        }
        if (_candidates.Count == 0)
            return null;
        if (current is not null && unit.Definition.Structure)
            return current.Value.Enemy;

        // 급과 점수가 같으면 먼저 닿을 수 있는 쪽을 친다.
        _candidates.Sort((a, b) =>
        {
            int order = b.Rank.CompareTo(a.Rank);
            if (order == 0)
                order = b.Score.CompareTo(a.Score);
            if (order == 0)
                order = a.Body.GapTo(unit.Body).CompareTo(b.Body.GapTo(unit.Body));
            return order != 0 ? order : a.Enemy.Id.CompareTo(b.Enemy.Id);
        });
        return current is { } now ? NextTarget(unit, now, within) : FirstTarget(unit, within);
    }

    /// <summary>
    /// 리더가 함께 치라고 한 적. 놓쳤으면 마지막으로 안 자리를 잠시 쫓는다.
    /// 쓰러졌거나 칠 길이 없으면, 또 쫓는 사이에 다른 적과 마주치면 명령을 그만 따르고 스스로 고른다.
    /// </summary>
    private Unit? Follow(Unit unit, HumanMind mind, FocusOrder order, Room? within)
    {
        var enemy = order.Target;
        if (mind.FocusOn(mind.Squad) == enemy && enemy.IsTargetable)
        {
            bool isKnown = unit.Awareness.Enemies.TryGetValue(enemy, out var sighting);
            bool isTracked = isKnown && game.Senses.IsTracked(sighting!);
            var body = isTracked || !isKnown ? enemy.Body : enemy.BodyAt(sighting!.Cell);
            bool isEngageable = isKnown && IsEngageable(unit, enemy, body, isTracked, within);
            if (isTracked && isEngageable)
            {
                order.LostAt = null;
                var candidate = new Candidate(enemy, body, 0, 0.0);
                if (CanHit(unit, candidate) || (!unit.Walk.IsStuck && CanApproach(unit, candidate, within)))
                    return enemy;
                // 아직 못 본 칸이 있어 길을 모를 뿐이면, 명령은 그대로 두고 그동안만 스스로 고른다.
                if (!unit.Walk.IsStuck && game.Routes.CanReach(unit, Stance.Against(unit, body), new WalkRules(within, Blind: true, Quarry: enemy)))
                    return null;
            }
            else
            {
                order.LostAt ??= game.Time;
                if (game.Time - order.LostAt < game.Tuning.Humans.Directives.ChaseSeconds && !IsMet(unit, enemy, within))
                    return isEngageable ? enemy : null;
            }
        }
        mind.Focus = null;
        return null;
    }

    /// <summary>그 적 말고 싸울 적을 마주했는지.</summary>
    private bool IsMet(Unit unit, Unit but, Room? within)
    {
        foreach (var (enemy, sighting) in unit.Awareness.Enemies)
        {
            if (enemy != but && enemy.IsTargetable && game.Senses.IsTracked(sighting) && IsEngageable(unit, enemy, enemy.Body, true, within))
                return true;
        }
        return false;
    }

    /// <summary>싸움을 시작할 상대. 앞선 몇만 길을 따져 보고, 모두 막혀 있으면 가장 앞선 적이다.</summary>
    private Unit FirstTarget(Unit unit, Room? within)
    {
        for (int i = 0; i < Math.Min(MostTries, _candidates.Count); i++)
        {
            if (CanApproach(unit, _candidates[i], within))
                return _candidates[i].Enemy;
        }
        return _candidates[0].Enemy;
    }

    /// <summary>
    /// 지금 상대를 두고 다른 적으로 바꿀지. 고른 상대는 한 번은 치고 나서 바꾼다. 치지는 않고 두 적 사이를 오가지 않게 한다.
    /// </summary>
    private Unit NextTarget(Unit unit, Candidate current, Room? within)
    {
        bool isAtHand = CanHit(unit, current);
        if (isAtHand && !unit.HasStruck)
            return current.Enemy;

        // 싸우던 상대를 떠나 옮겨 갈 수 있는 거리(전투 목표 문서). 공격을 할 때까지는 그 사이에 걸은 칸도 함께 센다.
        double farthest = unit.Definition.Role == UnitRole.MeleeFighter ? 6.0 : 4.0;
        if (unit.SwitchedAt is { } switchedAt)
            farthest -= unit.Walk.Steps - switchedAt;
        // 길이 끊기거나 아군이 메워 지금 상대에게 갈 수 없으면, 점수가 낮아도 칠 수 있는 적으로 바꾼다.
        bool isCutOff = !isAtHand && (unit.Walk.IsStuck || !CanApproach(unit, current, within));
        // 지금 상대에게 가려면 멀리 돌아야 하는데 닿아 있는 적이 있으면 그쪽부터 친다.
        bool isFar = !isAtHand && !isCutOff && unit.Walk.Path.Count > farthest;
        int tries = 0;
        foreach (var candidate in _candidates)
        {
            if (candidate.Enemy == current.Enemy)
            {
                if (!isCutOff && !isFar)
                    return current.Enemy;
                continue;
            }
            bool isBetter = candidate.Rank > current.Rank || (candidate.Rank == current.Rank && IsWorthSwitching(unit, candidate.Score, current.Score));
            if (CanHit(unit, candidate))
            {
                if (!isBetter && !isCutOff && !(isFar && candidate.Rank == current.Rank))
                    continue;
            }
            else
            {
                if (isCutOff ? IsGivenUp(unit, candidate.Enemy) : !isBetter || !(unit.HasStruck || candidate.Rank > current.Rank))
                    continue;
                if (++tries > MostTries)
                    break;
                var rules = new WalkRules(within, AvoidUnits: true, Quarry: candidate.Enemy);
                if (game.Routes.Plan(unit, Stance.Against(unit, candidate.Body), rules, isCutOff ? double.MaxValue : farthest) is null)
                    continue;
            }

            if (isCutOff)
                unit.OutOfReach[current.Enemy] = game.Time + GiveUpSeconds;
            else
                unit.SwitchedAt ??= unit.Walk.Steps;
            return candidate.Enemy;
        }
        return current.Enemy;
    }

    /// <summary>점수만 보고 바꿀 만큼 나은지. 인류는 눈에 띄게 나아야 바꾼다.</summary>
    private bool IsWorthSwitching(Unit unit, double score, double current) =>
        score > current && (!unit.IsHuman || score >= current * game.Tuning.Combat.HumanSwitchScale);

    private bool IsGivenUp(Unit unit, Unit enemy) => unit.OutOfReach.TryGetValue(enemy, out double until) && game.Time < until;

    /// <summary>선 자리에서 칠 수 있는 적인지.</summary>
    private bool CanHit(Unit unit, Candidate enemy) =>
        Stance.CanHitFrom(game.Dungeon, unit, unit.Body, enemy.Body) && (unit.Awareness.Sees(enemy.Enemy) || unit.Body.GapTo(enemy.Body) <= 1);

    /// <summary>맡은 역할이 그 적을 노리는 정도. 인류는 그 종이 얼마나 위험한지도 따진다.</summary>
    private static double Score(Unit unit, Unit enemy)
    {
        double score = RoleInterest[(int)unit.Definition.Role, (int)enemy.Definition.Role]
            * KindScale(enemy.Definition);
        return unit.IsHuman ? score * unit.Mind!.Briefing.DangerOf(enemy.Definition) : score;
    }

    /// <summary>보스와 방어 건물을 더 노리는 배율. 전투 목표 문서의 값이다.</summary>
    internal static double KindScale(UnitDefinition enemy) => enemy.Boss ? 1.5 : enemy.Structure ? 1.15 : 1.0;

    private bool IsAttacking(Unit enemy, Side side) =>
        enemy.Target is { IsAlive: true } prey && prey.Side == side && enemy.IsFighting(game.Time);

    /// <param name="body">그 적이 있는 것으로 아는 자리</param>
    /// <param name="isTracked">그 자리가 확실한지</param>
    private bool IsEngageable(Unit unit, Unit enemy, CellRect body, bool isTracked, Room? within)
    {
        // 플레이어의 몬스터는 방어 건물을 스스로 노리지 않는다. 우클릭으로 명령해야 한다.
        if (enemy.Definition.Structure && unit.Side == Side.Dungeon)
            return false;
        if (within is null || body.Overlaps(within.Area))
            return true;
        if (!isTracked)
            return false;
        // 방 밖의 적은, 떨어져 싸우는 유닛이 선 자리에서나 두어 걸음 비켜서서 쏠 수 있을 때만 상대한다.
        int range = unit.Definition.FightingRange;
        return range > 1
            ? Stance.CanHitFrom(game.Dungeon, unit, unit.Body, body)
                || (body.GapTo(unit.Body) <= range + SidestepRange
                    && game.Routes.Plan(unit, Stance.Against(unit, body), new WalkRules(within, AvoidUnits: true, Quarry: enemy), SidestepRange) is not null)
            : body.GapTo(within.Area) <= 1 && CanStandBeside(within, body);
    }

    /// <summary>문턱에 선 적을 방 안에서 칠 수 있는 칸이 있는지.</summary>
    private bool CanStandBeside(Room room, CellRect body)
    {
        foreach (var cell in body.Grow(1).Cells())
        {
            if (room.Area.Contains(cell) && !game.Dungeon.IsBlocked(cell)
                && game.Dungeon.HasSight(cell.ToRect(), body))
                return true;
        }
        return false;
    }

    private bool CanApproach(Unit unit, Candidate enemy, Room? within) =>
        Stance.CanHitFrom(game.Dungeon, unit, unit.Body, enemy.Body)
        || game.Routes.CanReach(unit, Stance.Against(unit, enemy.Body), new WalkRules(within, Quarry: enemy.Enemy));
}
