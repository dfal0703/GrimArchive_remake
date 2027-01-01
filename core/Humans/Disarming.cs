using Grim.Core.Data;
using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Core.Humans;

/// <summary>
/// 인류가 알아본 함정을 푸는 일. 풀 사람을 정해 기다리고, 그 사람이 다가가 푼다. 지날 길을 막는데 풀 수 없으면 부순다.
/// 기획 문서 '탐색 반응' 9를 따른다.
/// </summary>
public sealed class Disarming
{
    /// <summary>함정을 찾은 사람이 동료의 답을 기다리는 시간(초).</summary>
    private const double ReplySeconds = 2.0;

    /// <summary>풀러 오기로 한 사람이 올 때보다 더 기다려 주는 시간(초).</summary>
    private const double LateSeconds = 3.0;

    /// <summary>이미 겪어 본 종류의 함정은 성공할 확률이 이보다 높아야 푼다(%).</summary>
    private const double EnoughChance = 50.0;

    private const double LeastChance = 5.0;
    private const double MostChance = 95.0;

    private readonly Game _game;

    internal Disarming(Game game) => _game = game;

    /// <summary>누군가 그 함정을 풀고 있으면 얼마나 했는지(0~1).</summary>
    public double? ProgressOn(Structure trap)
    {
        foreach (var unit in _game.Units)
        {
            if (unit.Intent == Intent.Disarm && WorkOn(unit, trap) is { Done: > 0.0 } work)
                return Math.Min(1.0, work.Done / _game.Tuning.Humans.Disarm.Seconds);
        }
        return null;
    }

    /// <summary>그 사람이 그 함정을 풀기로 했으면 그 일.</summary>
    private static DisarmChore? WorkOn(Unit unit, Structure trap) =>
        unit.Mind?.Chore is DisarmChore chore && chore.Trap == trap ? chore
        : unit.Mind?.Barrier is DisarmChore barrier && barrier.Trap == trap ? barrier
        : null;

    /// <summary>그 사람이 그 종류의 함정을 푸는 데 성공할 확률(%).</summary>
    internal double ChanceOf(Unit unit, StructureDefinition trap)
    {
        var tuning = _game.Tuning.Humans.Disarm;
        double chance = tuning.BaseOf(unit.Definition.Class!.Value) + unit.Mind!.Briefing.UnderstandingOf(trap.Id) * tuning.PerUnderstanding;
        return Math.Clamp(chance, LeastChance, MostChance);
    }

    /// <summary>풀어 볼 만한지. 파티가 겪어 보지 못한 종류는 누구든 한 번은 풀어 본다.</summary>
    private bool IsWorthTrying(Unit unit, StructureDefinition trap) =>
        !unit.Mind!.Party.Tackled.Contains(trap.Id) || ChanceOf(unit, trap) > EnoughChance;

    /// <summary>
    /// 둘러보다가 풀 함정을 찾았으면 할 일을 돌려준다. 파티에서 가장 잘 푸는 사람이면 곧바로 풀고, 아니면 동료의 답을 기다린다. 풀 사람이 없으면 내버려 둔다.
    /// </summary>
    internal Chore? Notice(Unit unit, HumanMind mind)
    {
        // 기록으로만 알던 함정은 둘러보아 그 칸까지 눈에 익힌 뒤에 다가간다. 그 전에는 길을 찾지 못한다.
        Structure? best = null;
        int bestGap = int.MaxValue;
        foreach (var trap in _game.Dungeon.Structures)
        {
            if (!trap.Definition.IsTrap || trap.Room != unit.Room || mind.GivenUp.Contains(trap) || !IsStanding(unit, trap) || IsTaken(mind.Party, trap)
                || !mind.HasSeen(_game.Dungeon.Index(trap.Area.Corner)) || !_game.Senses.CanSee(unit, trap.Area.Corner, Senses.RecognitionRange(unit.Stats.Sense))
                || !Helpers(unit, trap).Any(h => IsWorthTrying(h, trap.Definition)))
                continue;
            int gap = unit.Body.GapTo(trap.Area);
            if (gap < bestGap)
                (best, bestGap) = (trap, gap);
        }
        if (best is null)
            return null;
        double chance = ChanceOf(unit, best.Definition);
        bool isBest = mind.Party.Members.All(m => ChanceOf(m, best.Definition) <= chance);
        return isBest ? new DisarmChore(best) : new AwaitChore(best) { Heard = [.. Helpers(unit, best)], Until = _game.Time + ReplySeconds };
    }

    /// <summary>아직 거기 서 있다고 아는 함정인지.</summary>
    private bool IsStanding(Unit unit, Structure trap) =>
        trap is { IsGone: false, IsPlan: false } && trap.Owner != unit.Side && _game.Traps.Knows(unit, trap);

    /// <summary>파티의 누군가가 이미 그 함정을 맡았는지.</summary>
    private static bool IsTaken(Party party, Structure trap) =>
        party.Present.Any(m => WorkOn(m, trap) is not null || (m.Mind!.Chore is AwaitChore wait && wait.Trap == trap));

    /// <summary>함정을 찾은 사람과, 그 말을 듣고 하던 일을 바꿀 수 있는 같은 방의 동료들.</summary>
    private IEnumerable<Unit> Helpers(Unit finder, Structure trap) => finder.Mind!.Party.Present.Where(m => m == finder
        || (CanHelp(m, trap) && _game.Traps.Knows(m, trap) && _game.Senses.CanTell(finder, m)));

    private static bool CanHelp(Unit unit, Structure trap) => unit.Room == trap.Room && IsFree(unit) && !unit.Mind!.GivenUp.Contains(trap);

    private static bool IsFree(Unit unit) =>
        unit is { IsPresent: true, IsHelpless: false, Target: null, Cast: null, Alert: <= 0.0, Mind: { IsAlone: false, EnterAt: null } mind }
        && mind.Squad.Stage == SquadStage.Act && mind.Chore is null or LookChore or BreakChore or InvestigateChore { Done: 0.0 };

    /// <summary>답이나 사람을 기다린다. 기다리기를 마쳤으면 거짓이다.</summary>
    internal bool Await(Unit unit, HumanMind mind, AwaitChore wait)
    {
        var trap = wait.Trap;
        if (!IsStanding(unit, trap) || (wait.Worker is { } comer && WorkOn(comer, trap) is { Done: > 0.0 }))
            return false;
        unit.Intent = Intent.Alert;
        _game.Movement.Stop(unit);
        if (!unit.Walk.IsStepping)
            unit.Face(trap.Area.Center);
        if (_game.Time < wait.Until)
            return true;

        if (wait.Worker is { } late)
        {
            // 오기로 한 사람이 늦는다. 그 사람은 빼고 다시 정한다.
            wait.Heard.Remove(late);
            if (late.Mind!.Chore is DisarmChore { Done: 0.0 } idle && idle.Trap == trap)
                late.Mind.Chore = null;
        }
        if (ChooseWorker(unit, wait) is not { } chosen)
        {
            mind.GivenUp.Add(trap);
            return false;
        }
        if (chosen.Unit == unit)
        {
            mind.Chore = new DisarmChore(trap);
            return true;
        }
        chosen.Unit.Mind!.Chore = new DisarmChore(trap);
        _game.Say(chosen.Unit, SpeechTopic.TrapTaken);
        wait.Worker = chosen.Unit;
        wait.Until = _game.Time + chosen.Seconds + LateSeconds;
        return true;
    }

    /// <summary>말을 들은 사람들 가운데 가장 잘 푸는 사람과, 그 사람이 함정 곁에 닿을 때까지의 시간(초). 솜씨가 같으면 먼저 닿는 사람이다.</summary>
    private (Unit Unit, double Seconds)? ChooseWorker(Unit finder, AwaitChore wait)
    {
        var trap = wait.Trap;
        (Unit Unit, double Seconds)? best = null;
        double bestChance = 0.0;
        foreach (var helper in wait.Heard)
        {
            if ((helper != finder && !CanHelp(helper, trap)) || !IsWorthTrying(helper, trap.Definition)
                || _game.Routes.Plan(helper, PathGoal.Within(trap.Area, 1), new WalkRules(helper.Room)) is not { } path)
                continue;
            double chance = ChanceOf(helper, trap.Definition);
            double seconds = Routes.Length(helper.At, path) / helper.Pace;
            if (best is null || chance > bestChance || (chance == bestChance && seconds < best.Value.Seconds))
                (best, bestChance) = ((helper, seconds), chance);
        }
        return best;
    }

    /// <summary>함정 곁으로 가서 푼다. 마쳤거나 할 수 없게 되었으면 거짓이다.</summary>
    internal bool Disarm(Unit unit, HumanMind mind, DisarmChore work, double dt)
    {
        var trap = work.Trap;
        if (!IsStanding(unit, trap))
            return false;
        unit.Intent = Intent.Disarm;
        if (_game.Errands.Reach(unit, mind, trap.Area, trap) is not { } arrived)
            return false;
        if (!arrived)
            return true;
        work.Done += dt;
        if (work.Done < _game.Tuning.Humans.Disarm.Seconds)
            return true;

        string kind = trap.Definition.Id;
        bool isDone = _game.Dice.Chance(ChanceOf(unit, trap.Definition));
        // 길을 치우던 것이면 하던 일은 그대로 둔다.
        if (mind.Chore is DisarmChore)
            mind.Chore = null;
        mind.Barrier = null;
        mind.Party.Tackled.Add(kind);
        _game.Scouting.Record(isDone ? ExperienceKind.TrapDisarmed : ExperienceKind.TrapFumbled, kind, unit, trap.Area.Corner);
        if (isDone)
        {
            _game.Emit(new TrapDisarmed(trap, unit));
            _game.Facilities.Collapse(trap);
            return true;
        }
        _game.Emit(new TrapFumbled(trap, unit));
        _game.Nerve.Shake(unit, _game.Tuning.Humans.Disarm.FumbleDread);
        _game.Traps.Fumble(trap, unit);
        return true;
    }

    /// <summary>함정이 움직였다. 그것을 풀던 사람은 들인 시간의 일부를 잃는다.</summary>
    internal void OnSprung(Structure trap)
    {
        foreach (var unit in _game.Units)
            HumanBrain.Interrupt(WorkOn(unit, trap));
    }

    // 길을 막는 함정

    /// <summary>
    /// 돌아갈 길이 없어 지나야 하는 함정을 치운다. 풀 만하면 풀고, 아니면 부순다. 동료가 이미 푸는 중이면 기다린다. 싸움이 나면 미룬다.
    /// </summary>
    internal bool ClearWay(Unit unit, HumanMind mind, double dt)
    {
        if (mind.Barrier is null)
            return false;
        if (unit.Target is not null || unit.Alert > 0.0 || unit.Awareness.HasEnemy(unit.Room))
        {
            // 싸우고 나면 갈 길이 달라질 수 있다. 이미 풀던 것만 기억해 둔다.
            if (mind.Barrier is not DisarmChore { Done: > 0.0 })
                mind.Barrier = null;
            return false;
        }
        // 떼던 걸음은 마친다.
        if (unit.Walk.IsStepping)
            return true;
        bool isGoing = mind.Barrier switch
        {
            DisarmChore work => IsBeside(unit, work.Trap) && Disarm(unit, mind, work, dt),
            AwaitChore wait => IsBeside(unit, wait.Trap) && StandBy(unit, mind, wait),
            BreakChore smash => IsBeside(unit, smash.Structure) && Smash(unit, smash.Structure, dt),
            _ => false,
        };
        if (!isGoing)
            mind.Barrier = null;
        return isGoing;
    }

    /// <summary>떠밀리지 않고 아직 그 함정 바로 앞에 서 있는지.</summary>
    private bool IsBeside(Unit unit, Structure trap) => _game.Dungeon.Reaches(unit.Body, trap.Area, 1);

    /// <summary>다음 걸음이 아는 함정을 밟게 되면 멈추고 치우기로 한다.</summary>
    internal void WatchStep(Unit unit, HumanMind mind)
    {
        if (mind.Barrier is not null || unit.Target is not null || unit.Alert > 0.0 || unit.Awareness.HasEnemy(unit.Room) || TrapAhead(unit) is not { } trap)
            return;
        mind.Barrier = FindWorker(unit, trap) is not null ? new AwaitChore(trap) { Until = _game.Time + _game.Tuning.Humans.Disarm.Seconds + LateSeconds }
            : IsWorthTrying(unit, trap.Definition) ? new DisarmChore(trap)
            : new BreakChore(trap);
        _game.Movement.Stop(unit);
    }

    private Structure? TrapAhead(Unit unit)
    {
        if (unit.Walk.Path.Count == 0)
            return null;
        foreach (var cell in unit.BodyAt(unit.Walk.Path[0]).Cells())
        {
            if (_game.Traps.IsKnownAt(unit, cell))
                return _game.Dungeon.StructureAt(cell);
        }
        return null;
    }

    /// <summary>그 함정을 풀고 있는 동료.</summary>
    private static Unit? FindWorker(Unit unit, Structure trap) =>
        unit.Mind!.Party.Present.FirstOrDefault(m => m != unit && WorkOn(m, trap) is not null);

    /// <summary>동료가 길을 치워 주기를 기다린다. 너무 오래 걸리면 직접 부순다. 서로 상대가 치워 주기만 기다리는 일이 없게 한다.</summary>
    private bool StandBy(Unit unit, HumanMind mind, AwaitChore wait)
    {
        if (!IsStanding(unit, wait.Trap) || FindWorker(unit, wait.Trap) is null)
            return false;
        if (_game.Time >= wait.Until)
            mind.Barrier = new BreakChore(wait.Trap);
        unit.Intent = Intent.Alert;
        _game.Movement.Stop(unit);
        return true;
    }

    private bool Smash(Unit unit, Structure trap, double dt)
    {
        if (!IsStanding(unit, trap))
            return false;
        unit.Intent = Intent.Demolish;
        _game.Demolition.Assault(unit, trap, null, 1.0, dt);
        if (trap.IsGone)
            _game.Scouting.Record(ExperienceKind.TrapBroken, trap.Definition.Id, unit, trap.Area.Corner);
        return true;
    }
}
