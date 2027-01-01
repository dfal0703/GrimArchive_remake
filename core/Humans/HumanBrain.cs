using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Core.Humans;

/// <summary>
/// 인류 한 사람의 판단. 달아나는 일이 가장 먼저고, 문을 지나는 일, 같은 방의 싸움, 경계, 짐 챙기기, 무리의 일, 제 할 일 순이다.
/// 리더의 지시로 문을 지나거나 물러날 때가 아니면 있는 방을 떠나지 않는다.
/// </summary>
internal sealed class HumanBrain(Game game)
{
    /// <summary>조사하거나 함정을 풀다 끊기면 남는 진행의 비율.</summary>
    internal const double InterruptLoss = 0.5;

    /// <summary>소리를 한 번 확인한 뒤 이만큼은 다시 멈춰 서지 않는다(초). 옆방의 싸움이 길어져도 하던 일을 마치게 한다.</summary>
    private const double ListenInterval = 12.0;

    internal void Think(Unit unit, double dt)
    {
        var mind = unit.Mind!;
        if (unit.IsHelpless || unit.Cast is not null)
            return;
        var squad = mind.Squad;
        if (mind.IsAlone || squad.Stage == SquadStage.Withdraw)
        {
            RunAway(unit, mind, dt);
            return;
        }
        if (game.Disarming.ClearWay(unit, mind, dt))
            return;
        Act(unit, mind, squad, dt);
        game.Disarming.WatchStep(unit, mind);
    }

    private void Act(Unit unit, HumanMind mind, Squad squad, double dt)
    {
        bool isOutside = mind.EnterAt is not null || unit.Room != squad.Room;
        if (squad.Stage != SquadStage.Leave && isOutside && Cross(unit, mind, dt))
            return;
        if (Fight(unit, mind, unit.Room))
            return;
        if (unit.Alert > 0.0)
        {
            Guard(unit);
            return;
        }
        game.Scouting.Talk(unit, mind);
        if (game.Errands.Collect(unit, mind, dt) || (TakesNotice(unit, mind) && game.Senses.Listen(unit)))
            return;
        switch (squad.Stage)
        {
            case SquadStage.Gather or SquadStage.Rest:
                TakePlace(unit, mind, dt);
                break;
            case SquadStage.Breach:
                Breach(unit, mind, dt);
                break;
            case SquadStage.Leave:
                GoOut(unit, mind, dt);
                break;
            default:
                if (!game.Errands.Work(unit, mind, dt))
                    StayClose(unit, mind);
                break;
        }
    }

    // 싸움

    private bool Fight(Unit unit, HumanMind mind, Room? within)
    {
        bool wasFighting = unit.Target is not null;
        if (unit.Load.Count > 0 && unit.Awareness.HasEnemy(within))
        {
            // 두 손을 비우고 싸운다. 싸움이 끝나면 다시 들고 나서 하던 일을 잇는다.
            mind.Dropped.UnionWith(unit.Load);
            game.Goods.PutDownLoad(unit);
        }
        if (!game.Tactics.FightOrWatch(unit, within, game.Tuning.Humans.AlertSeconds))
            return false;
        if (!wasFighting)
        {
            Interrupt(mind.Chore);
            Interrupt(mind.Barrier);
        }
        return true;
    }

    /// <summary>손대던 일이 끊겨, 들인 시간의 일부를 잃는다.</summary>
    internal static void Interrupt(Chore? chore)
    {
        switch (chore)
        {
            case InvestigateChore investigate:
                investigate.Done *= InterruptLoss;
                break;
            case DisarmChore disarm:
                disarm.Done *= InterruptLoss;
                break;
        }
    }

    /// <summary>싸움이 끝난 뒤 잠시 둘러본다. 들려온 소리가 있으면 그쪽을 본다.</summary>
    private void Guard(Unit unit)
    {
        if (game.Senses.Listen(unit))
            return;
        unit.Intent = Intent.Alert;
        Glance(unit, 1.2);
    }

    /// <summary>
    /// 들려온 소리에 하던 일을 멈출지. 물건을 챙기거나 시설과 코어를 다루는 사람, 모이거나 문을 부수거나 돌아가는 무리는 하던 일을 잇는다.
    /// 하던 조사와 함정을 푸는 일은 함정이 움직인 소리로는 멈추지 않는다.
    /// </summary>
    private bool TakesNotice(Unit unit, HumanMind mind)
    {
        if (mind.Squad.Stage != SquadStage.Act || mind.Chore is not (null or LookChore or InvestigateChore or DisarmChore or AwaitChore))
            return false;
        if (unit.Intent == Intent.Listen)
            return true;
        if (unit.Awareness.Heard is not { } heard || game.Time < mind.NextListen || (heard.Kind == NoiseKind.Trap && mind.Chore is InvestigateChore or DisarmChore or AwaitChore))
            return false;
        mind.NextListen = game.Time + ListenInterval;
        // 여럿이 한꺼번에 같은 말을 하지 않는다.
        if (!mind.Squad.Members.Any(m => m.Intent == Intent.Listen))
            game.Say(unit, SpeechTopic.HeardNoise);
        return true;
    }

    private void Glance(Unit unit, double interval)
    {
        if (unit.Walk.IsMoving || game.Time < unit.NextStroll)
            return;
        unit.NextStroll = game.Time + interval * (0.7 + game.Dice.Next() * 0.6);
        unit.Facing = unit.Facing.Turn(game.Dice.Below(5) - 2);
    }

    // 달아나기와 나가기

    private void RunAway(Unit unit, HumanMind mind, double dt)
    {
        unit.Target = null;
        unit.Alert = 0.0;
        mind.Chore = null;
        mind.Barrier = null;
        if (HeadOut(unit, mind.IsFleeing ? Intent.Flee : Intent.Retreat, mind.IsFleeing ? game.Tuning.Humans.FleeHaste : 1.0, dt))
            return;
        // 적이 길을 막아섰다. 살려면 싸우는 수밖에 없다.
        if (!game.Tactics.Fight(unit, null))
            game.Movement.Stop(unit);
    }

    /// <summary>볼일을 마치고 걸어 나간다.</summary>
    private void GoOut(Unit unit, HumanMind mind, double dt)
    {
        mind.Chore = null;
        if (HeadOut(unit, Intent.Leave, mind.WalkHaste, dt))
            return;
        if (!Fight(unit, mind, null))
            game.Movement.Stop(unit);
    }

    /// <summary>
    /// 던전 밖으로 향한다. 계단을 올라, 던전 입구의 어둠 속으로 걸어 들어가면 나간 것이다. 갈 길이 없으면 거짓이다.
    /// </summary>
    private bool HeadOut(Unit unit, Intent why, double haste, double dt)
    {
        unit.Intent = why;
        if (!unit.Room.IsHall)
            return TakeStairs(unit, haste, dt);
        var outside = game.Dungeon.Definition.Hall.Outside;
        if (outside.Contains(unit.Body) && !unit.Walk.IsStepping)
        {
            game.Expeditions.Leave(unit);
            return true;
        }
        return Travel(unit, new PathGoal(outside.Grow(-1), 0, 1, Opening.Any), haste, dt);
    }

    /// <summary>계단으로 가서 다른 층으로 건너간다. 건너편이 붐비면 자리가 날 때까지 곁에서 기다린다. 갈 길이 없으면 거짓이다.</summary>
    private bool TakeStairs(Unit unit, double haste, double dt)
    {
        var stairway = game.Dungeon.Entrance;
        var stairs = stairway.On(unit.Room.Floor).Area;
        if (unit.Walk.IsStepping || unit.Body.GapTo(stairs) > 1)
            return Travel(unit, new PathGoal(stairs, 1, 1, Opening.Any), haste, dt);
        if (!game.Movement.Climb(unit, stairway))
            game.Movement.Stop(unit);
        return true;
    }

    /// <summary>
    /// 그리로 간다. 아는 길이 막혔으면 못 본 칸도 더듬어 가고, 닫힌 문이 길을 막으면 부순다. 갈 수 없으면 거짓이다.
    /// </summary>
    private bool Travel(Unit unit, PathGoal goal, double haste, double dt)
    {
        if (game.Movement.Go(unit, goal, default, haste) || game.Movement.Go(unit, goal, new WalkRules(Blind: true), haste))
            return true;
        if (game.Routes.Plan(unit, goal, new WalkRules(OpenDoors: true, Blind: true)) is not { } path
            || path.Select(game.Dungeon.DoorAt).FirstOrDefault(d => d is { IsShut: true }) is not { } door)
            return false;
        game.Demolition.Assault(unit, door, null, haste, dt);
        return true;
    }

    // 문과 계단 지나기

    /// <summary>
    /// 차례가 되면 문이나 계단을 지나 안쪽 자리까지 간다. 지나는 일은 싸움보다 먼저지만, 들어선 근접 유닛은 바로 싸워도 된다.
    /// </summary>
    private bool Cross(Unit unit, HumanMind mind, double dt)
    {
        var room = mind.Squad.Room;
        var walk = new WalkRules(Blind: true);
        if (unit.Room == room && game.Dungeon.DoorAt(unit.At) is null)
        {
            bool mustFight = !unit.Definition.IsRanged && unit.Awareness.HasEnemy(room);
            if (!mustFight && mind.Slot is { } inner && unit.At != inner && game.Movement.Go(unit, PathGoal.Exactly(inner), walk))
            {
                unit.Intent = Intent.Enter;
                return true;
            }
            mind.EnterAt = null;
            mind.Slot = null;
            return false;
        }

        bool isWaiting = mind.EnterAt is { } turn && game.Time < turn;
        if ((isWaiting && Fight(unit, mind, unit.Room)) || game.Errands.Collect(unit, mind, dt))
            return true;
        if (isWaiting)
        {
            unit.Intent = Intent.Rally;
            return true;
        }
        unit.Intent = Intent.Enter;
        if (unit.Room.Floor != room.Floor)
            return TakeStairs(unit, 1.0, dt) || Fight(unit, mind, null);
        if (mind.Slot is { } slot && game.Movement.Go(unit, PathGoal.Exactly(slot), walk))
            return true;
        // 맡은 자리가 없거나 빼앗겼으면 방 안 아무 데로나 들어간다. 문턱은 아직 방이 아니다.
        mind.Slot = null;
        var inside = new PathGoal(room.Area.Grow(-1), 0, 1, Opening.Any);
        if (game.Movement.Go(unit, inside, walk))
            return true;
        return Fight(unit, mind, null) || Travel(unit, inside, 1.0, dt);
    }

    // 무리의 일

    /// <summary>맡은 자리로 가서 모이거나 쉰다. 이미 시작한 일은 마치고 간다.</summary>
    private void TakePlace(Unit unit, HumanMind mind, double dt)
    {
        if (mind.Chore is InvestigateChore or TakeRelicChore or DisarmChore { Done: > 0.0 } && game.Errands.DoChore(unit, mind, dt))
            return;
        mind.Chore = null;
        var squad = mind.Squad;
        unit.Intent = squad.Stage == SquadStage.Rest ? Intent.Rest : Intent.Rally;
        if (mind.Slot is { } slot && unit.At != slot
            && game.Movement.Go(unit, PathGoal.Exactly(slot), new WalkRules(squad.Room), mind.WalkHaste))
            return;
        if (unit.Walk.IsMoving)
            return;
        if ((squad.Door?.Area ?? squad.Room.Stairs) is { } ahead)
            unit.Face(ahead.Center);
    }

    private void Breach(Unit unit, HumanMind mind, double dt)
    {
        var squad = mind.Squad;
        if (squad.Door is not { IsShut: true } door)
            return;
        unit.Intent = Intent.Breach;
        game.Demolition.Assault(unit, door, squad.Room, 1.0, dt);
    }

    /// <summary>할 일이 없으면 리더 가까이에서 둘러본다.</summary>
    private void StayClose(Unit unit, HumanMind mind)
    {
        unit.Intent = Intent.Idle;
        if (mind.Squad.Leader is { } leader && leader != unit && leader.Room == unit.Room && unit.Body.GapTo(leader.Body) > 3)
        {
            game.Movement.Go(unit, PathGoal.Within(leader.Body, 2), new WalkRules(unit.Room));
            return;
        }
        Glance(unit, 1.5);
    }
}
