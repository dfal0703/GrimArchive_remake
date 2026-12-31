using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Core.Humans;

/// <summary>
/// 인류 한 사람의 판단. 달아나는 일이 가장 먼저고, 문을 지나는 일, 같은 방의 싸움, 경계, 무리의 일, 제 할 일 순이다.
/// 리더의 지시로 문을 지나거나 물러날 때가 아니면 있는 방을 떠나지 않는다.
/// </summary>
internal sealed class HumanBrain(Game game)
{
    /// <summary>아는 것을 동료에게 전하는 간격(초).</summary>
    private const double TalkInterval = 1.0;

    /// <summary>한 파티가 적을 보았다고 다시 외칠 때까지의 시간(초).</summary>
    private const double ShoutInterval = 6.0;

    /// <summary>눈앞에 두고도 보이지 않으면 그만두는 시간(초).</summary>
    private const double PeerSeconds = 0.8;

    /// <summary>조사하다 끊기면 잃는 진행의 비율.</summary>
    private const double InterruptLoss = 0.5;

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
        if (TakesNotice(unit, mind) && game.Senses.Listen(unit))
            return;

        Talk(unit, mind);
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
                Work(unit, mind, dt);
                break;
        }
    }

    // 싸움

    private bool Fight(Unit unit, HumanMind mind, Room? within)
    {
        bool wasFighting = unit.Target is not null;
        if (unit.Load.Count > 0 && unit.Awareness.Enemies.Keys.Any(e => e.IsTargetable && (within is null || e.Room == within)))
        {
            // 두 손을 비우고 싸운다. 싸움이 끝나면 다시 든다.
            mind.Dropped.UnionWith(unit.Load);
            game.PutDownLoad(unit);
        }
        if (game.Tactics.Fight(unit, within))
        {
            unit.Alert = 0.0;
            if (!wasFighting && mind.Chore is InvestigateChore investigation)
                investigation.Done *= InterruptLoss;
            return true;
        }
        if (wasFighting)
        {
            unit.Alert = game.Tuning.Humans.AlertSeconds;
            game.Movement.Stop(unit);
        }
        return false;
    }

    /// <summary>싸움이 끝난 뒤 잠시 둘러본다. 들려온 소리가 있으면 그쪽을 본다.</summary>
    private void Guard(Unit unit)
    {
        if (game.Senses.Listen(unit))
            return;
        unit.Intent = new Intent(IntentKind.Alert);
        Glance(unit, 1.2);
    }

    /// <summary>
    /// 들려온 소리에 하던 일을 멈출지. 물건을 챙기거나 시설과 코어를 다루는 사람, 모이거나 문을 부수거나 돌아가는 무리는 하던 일을 잇는다.
    /// 하던 조사는 함정이 움직인 소리로는 멈추지 않는다.
    /// </summary>
    private bool TakesNotice(Unit unit, HumanMind mind)
    {
        if (mind.Squad.Stage != SquadStage.Act || mind.Chore is not (null or LookChore or InvestigateChore))
            return false;
        if (unit.Intent.Kind == IntentKind.Listen)
            return true;
        if (unit.Awareness.Heard is not { } heard || game.Time < mind.NextListen || (heard.Kind == NoiseKind.Trap && mind.Chore is InvestigateChore))
            return false;
        mind.NextListen = game.Time + ListenInterval;
        // 여럿이 한꺼번에 같은 말을 하지 않는다.
        if (!mind.Squad.Members.Any(m => m.Intent.Kind == IntentKind.Listen))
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
        if (HeadOut(unit, mind.IsFleeing ? IntentKind.Flee : IntentKind.Retreat, mind.IsFleeing ? game.Tuning.Humans.FleeHaste : 1.0, dt))
            return;
        // 적이 길을 막아섰다. 살려면 싸우는 수밖에 없다.
        if (!game.Tactics.Fight(unit, null))
            game.Movement.Stop(unit);
    }

    /// <summary>볼일을 마치고 걸어 나간다. 싸우느라 내려놓은 것은 다시 든다.</summary>
    private void GoOut(Unit unit, HumanMind mind, double dt)
    {
        if (mind.Chore is PickUpChore chore ? DoPickUp(unit, mind, chore, dt) : FindDropped(unit, mind) is { } item && Start(mind, new PickUpChore(item)))
            return;
        mind.Chore = null;
        if (HeadOut(unit, IntentKind.Leave, WalkHaste(mind), dt))
            return;
        if (!Fight(unit, mind, null))
            game.Movement.Stop(unit);
    }

    private static bool Start(HumanMind mind, Chore chore)
    {
        mind.Chore = chore;
        return true;
    }

    /// <summary>
    /// 던전 밖으로 향한다. 계단을 올라, 던전 입구의 어둠 속으로 걸어 들어가면 나간 것이다. 갈 길이 없으면 거짓이다.
    /// </summary>
    private bool HeadOut(Unit unit, IntentKind why, double haste, double dt)
    {
        if (!unit.Room.IsHall)
        {
            unit.Intent = new Intent(why, null, game.Dungeon.Entrance.On(unit.Room.Floor).Area.Corner);
            return TakeStairs(unit, haste, dt);
        }
        var outside = game.Dungeon.Definition.Hall.Outside;
        unit.Intent = new Intent(why, null, new Cell(outside.Right - 1, unit.At.Y));
        if (outside.Contains(unit.Body) && !unit.Walk.IsStepping)
        {
            game.Expeditions.Leave(unit);
            return true;
        }
        return Travel(unit, new PathGoal(outside.Grow(-1), 0, 1, false), haste, dt);
    }

    /// <summary>계단으로 가서 다른 층으로 건너간다. 건너편이 붐비면 자리가 날 때까지 곁에서 기다린다. 갈 길이 없으면 거짓이다.</summary>
    private bool TakeStairs(Unit unit, double haste, double dt)
    {
        var stairway = game.Dungeon.Entrance;
        var stairs = stairway.On(unit.Room.Floor).Area;
        if (unit.Walk.IsStepping || unit.Body.GapTo(stairs) > 1)
            return Travel(unit, new PathGoal(stairs, 1, 1, false), haste, dt);
        if (!game.Movement.Climb(unit, stairway))
            game.Movement.Stop(unit);
        return true;
    }

    /// <summary>
    /// 그리로 간다. 아는 길이 막혔으면 못 본 칸도 더듬어 가고, 닫힌 문이 길을 막으면 부순다. 갈 수 없으면 거짓이다.
    /// </summary>
    private bool Travel(Unit unit, PathGoal goal, double haste, double dt)
    {
        if (game.Movement.Go(unit, goal, default, haste) || game.Movement.Go(unit, goal, new Movement.Rules(Blind: true), haste))
            return true;
        if (game.Movement.Plan(unit, goal, new Movement.Rules(OpenDoors: true, Blind: true)) is not { } path
            || path.Select(game.Dungeon.DoorAt).FirstOrDefault(d => d is { IsShut: true }) is not { } door)
            return false;
        StrikeAt(unit, door, door.Area, null, haste, dt);
        return true;
    }

    /// <summary>맞닿을 자리를 찾아가 두드린다. 자리가 없으면 뒤에서 기다린다.</summary>
    private void StrikeAt(Unit unit, IWorkSite site, CellRect area, Room? within, double haste, double dt)
    {
        if (!unit.Walk.IsStepping && game.Dungeon.Reaches(unit.Body, area, 1))
        {
            game.Movement.Stop(unit);
            game.Demolition.Strike(unit, site, dt);
            return;
        }
        var goal = PathGoal.Within(area, 1);
        if (!game.Movement.Go(unit, goal, new Movement.Rules(within, AvoidUnits: true), haste) && unit.Body.GapTo(area) > 3)
            game.Movement.Go(unit, goal, new Movement.Rules(within), haste);
    }

    /// <summary>지도에 적힌 길을 따라 걸을 때 빨라지는 배율.</summary>
    private static double WalkHaste(HumanMind mind) => 1.0 + mind.Briefing.Perks.Haste;

    // 문과 계단 지나기

    /// <summary>
    /// 차례가 되면 문이나 계단을 지나 안쪽 자리까지 간다. 지나는 일은 싸움보다 먼저지만, 들어선 근접 유닛은 바로 싸워도 된다.
    /// </summary>
    private bool Cross(Unit unit, HumanMind mind, double dt)
    {
        var room = mind.Squad.Room;
        var walk = new Movement.Rules(Blind: true);
        if (unit.Room == room && game.Dungeon.DoorAt(unit.At) is null)
        {
            bool mustFight = !unit.Definition.IsRanged && unit.Awareness.Enemies.Keys.Any(e => e.IsTargetable && e.Room == room);
            if (!mustFight && mind.Slot is { } inner && unit.At != inner && game.Movement.Go(unit, PathGoal.Exactly(inner), walk))
            {
                unit.Intent = new Intent(IntentKind.Enter, null, inner);
                return true;
            }
            mind.EnterAt = null;
            mind.Slot = null;
            return false;
        }

        if (mind.EnterAt is { } turn && game.Time < turn)
        {
            if (Fight(unit, mind, unit.Room))
                return true;
            unit.Intent = new Intent(IntentKind.Rally);
            return true;
        }
        if (unit.Room.Floor != room.Floor)
        {
            unit.Intent = new Intent(IntentKind.Enter, null, game.Dungeon.Entrance.On(unit.Room.Floor).Area.Corner);
            return TakeStairs(unit, 1.0, dt) || Fight(unit, mind, null);
        }
        unit.Intent = new Intent(IntentKind.Enter, null, mind.Slot);
        if (mind.Slot is { } slot && game.Movement.Go(unit, PathGoal.Exactly(slot), walk))
            return true;
        // 맡은 자리를 빼앗겼으면 방 안 아무 데로나 들어간다.
        mind.Slot = null;
        if (game.Movement.Go(unit, new PathGoal(room.Area, 0, 1, false), walk) && !game.Movement.IsAt(unit, new PathGoal(room.Area, 0, 1, false)))
            return true;
        if (Fight(unit, mind, null))
            return true;
        return Travel(unit, new PathGoal(room.Area, 0, 1, false), 1.0, dt);
    }

    // 무리의 일

    /// <summary>맡은 자리로 가서 모이거나 쉰다. 이미 시작한 일은 마치고 간다.</summary>
    private void TakePlace(Unit unit, HumanMind mind, double dt)
    {
        if (mind.Chore is InvestigateChore or PickUpChore or TakeRelicChore && DoChore(unit, mind, dt))
            return;
        mind.Chore = null;
        var squad = mind.Squad;
        unit.Intent = new Intent(squad.Stage == SquadStage.Rest ? IntentKind.Rest : IntentKind.Rally, null, mind.Slot);
        if (mind.Slot is { } slot && unit.At != slot
            && game.Movement.Go(unit, PathGoal.Exactly(slot), new Movement.Rules(squad.Room), WalkHaste(mind)))
            return;
        if (unit.Walk.IsMoving)
            return;
        if ((squad.Door?.Area ?? squad.Room.Stairs) is { } ahead)
            unit.Facing = Facings.Of(ahead.Center - unit.Position) ?? unit.Facing;
    }

    private void Breach(Unit unit, HumanMind mind, double dt)
    {
        var squad = mind.Squad;
        if (squad.Door is not { IsShut: true } door)
            return;
        unit.Intent = new Intent(IntentKind.Breach, null, door.Area.Corner);
        StrikeAt(unit, door, door.Area, squad.Room, 1.0, dt);
    }

    // 제 할 일

    private void Work(Unit unit, HumanMind mind, double dt)
    {
        if (DealWithCore(unit, mind, dt))
            return;
        if (mind.Chore is null || !DoChore(unit, mind, dt))
        {
            mind.Chore = ChooseChore(unit, mind);
            if (mind.Chore is null)
                StayClose(unit, mind);
        }
    }

    private Chore? ChooseChore(Unit unit, HumanMind mind)
    {
        if ((FindDropped(unit, mind) ?? FindItem(unit, mind)) is { } item)
        {
            item.ClaimedBy = unit;
            return new PickUpChore(item);
        }
        bool isSalvager = mind.Party.Mission == MissionKind.Salvage;
        if (isSalvager && Nearest(unit, mind, s => s.Definition.Kind == StructureKind.Relic && RoomLeft(unit) >= 1.0) is { } relic)
            return new TakeRelicChore(relic);
        if (Nearest(unit, mind, s => IsNovel(mind, s)) is { } novelty)
        {
            game.Say(unit, SpeechTopic.Investigate, novelty.Name);
            return new InvestigateChore(novelty);
        }
        if (isSalvager && FindPrey(unit, mind) is { } prey)
            return new BreakChore(prey);
        if (FindUnseen(unit, mind) is { } cell)
        {
            mind.Peering = 0.0;
            return new LookChore(cell);
        }
        return mind.Party.Mission is MissionKind.Explore or MissionKind.Hunt or MissionKind.HuntKind && FindPrey(unit, mind) is { } spare
            ? new BreakChore(spare)
            : null;
    }

    /// <summary>하던 일을 잇는다. 끝났거나 할 수 없게 되었으면 거짓이다.</summary>
    private bool DoChore(Unit unit, HumanMind mind, double dt) => mind.Chore switch
    {
        LookChore look => DoLook(unit, mind, look, dt),
        PickUpChore pick => DoPickUp(unit, mind, pick, dt),
        InvestigateChore investigate => DoInvestigate(unit, mind, investigate, dt),
        TakeRelicChore take => DoTakeRelic(unit, mind, take, dt),
        BreakChore smash => DoBreak(unit, mind, smash, dt),
        _ => false,
    };

    private bool DoLook(Unit unit, HumanMind mind, LookChore look, double dt)
    {
        if (mind.HasSeen(game.Dungeon.Index(look.From)))
            return false;
        unit.Intent = new Intent(IntentKind.Explore, null, look.From);
        int range = (int)Senses.SightOf(unit) - 1;
        var goal = new PathGoal(new CellRect(look.From.X, look.From.Y, 1, 1), 0, range, true);
        if (!game.Movement.IsAt(unit, goal))
        {
            if (game.Movement.Go(unit, goal, new Movement.Rules(mind.Squad.Room), WalkHaste(mind)))
                return true;
            mind.GivenUp.Add(look.From);
            return false;
        }
        game.Movement.Stop(unit);
        unit.Facing = Facings.Of(look.From.Center - unit.Position) ?? unit.Facing;
        mind.Peering += dt;
        if (mind.Peering < PeerSeconds)
            return true;
        mind.GivenUp.Add(look.From);
        return false;
    }

    /// <summary>맞닿을 때까지 다가간다. 다 왔으면 참, 갈 수 없으면 null이다.</summary>
    private bool? Reach(Unit unit, HumanMind mind, CellRect area, object what)
    {
        if (!unit.Walk.IsStepping && game.Dungeon.Reaches(unit.Body, area, 1))
        {
            game.Movement.Stop(unit);
            unit.Facing = Facings.Of(area.Center - unit.Position) ?? unit.Facing;
            return true;
        }
        var room = mind.Squad.Stage == SquadStage.Leave ? null : mind.Squad.Room;
        if (game.Movement.Go(unit, PathGoal.Within(area, 1), new Movement.Rules(room), WalkHaste(mind)))
            return false;
        mind.GivenUp.Add(what);
        return null;
    }

    private bool DoPickUp(Unit unit, HumanMind mind, PickUpChore pick, double dt)
    {
        var item = pick.Item;
        if (item.At is not { } at || (item.ClaimedBy is { } other && other != unit) || item.Load > RoomLeft(unit) + 1e-6)
        {
            mind.Dropped.Remove(item);
            mind.Items.Remove(item);
            mind.Chore = null;
            return false;
        }
        unit.Intent = new Intent(IntentKind.Collect, null, at);
        if (Reach(unit, mind, new CellRect(at.X, at.Y, 1, 1), item) is not { } arrived)
            return false;
        if (!arrived)
            return true;
        pick.Done += dt;
        if (pick.Done < game.Tuning.Humans.PickUpSeconds)
            return true;
        if (!mind.Dropped.Remove(item))
            game.Say(unit, SpeechTopic.PickUp, NameOf(item));
        mind.Items.Remove(item);
        mind.Chore = null;
        game.PickUp(unit, item);
        return false;
    }

    /// <summary>물건을 부르는 이름.</summary>
    private static string NameOf(Item item) => item.Kind switch
    {
        ItemKind.Corpse => item.Of!.Name,
        ItemKind.Salvage => item.From!.Name,
        _ => "",
    };

    private bool DoInvestigate(Unit unit, HumanMind mind, InvestigateChore investigate, double dt)
    {
        var target = investigate.Structure;
        if (game.FindStructure(target.Id) is null || !IsNovel(mind, target))
            return false;
        unit.Intent = new Intent(IntentKind.Investigate, null, target.Area.Corner);
        if (Reach(unit, mind, target.Area, target) is not { } arrived)
            return false;
        if (!arrived)
            return true;
        investigate.Done += dt;
        if (investigate.Done < game.Tuning.Humans.InvestigateSeconds)
            return true;
        mind.Party.Investigated.Add(target.Definition.Id);
        game.Learn(unit, ExperienceKind.Investigated, target.Definition.Id);
        return false;
    }

    private bool DoTakeRelic(Unit unit, HumanMind mind, TakeRelicChore take, double dt)
    {
        var relic = take.Relic;
        if (game.FindStructure(relic.Id) is null || RoomLeft(unit) < 1.0)
            return false;
        unit.Intent = new Intent(IntentKind.Collect, null, relic.Area.Corner);
        if (Reach(unit, mind, relic.Area, relic) is not { } arrived)
            return false;
        if (!arrived)
            return true;
        take.Done += dt;
        if (take.Done < game.Tuning.Humans.PickUpSeconds * 2.0)
            return true;
        game.Say(unit, SpeechTopic.PickUp, relic.Name);
        game.TakeRelic(unit, relic);
        return false;
    }

    private bool DoBreak(Unit unit, HumanMind mind, BreakChore smash, double dt)
    {
        var target = smash.Structure;
        if (game.FindStructure(target.Id) is null || RoomLeft(unit) < 1.0)
            return false;
        unit.Intent = new Intent(IntentKind.Demolish, null, target.Area.Corner);
        StrikeAt(unit, target, target.Area, mind.Squad.Room, 1.0, dt);
        return true;
    }

    /// <summary>할 일이 없으면 리더 가까이에서 둘러본다.</summary>
    private void StayClose(Unit unit, HumanMind mind)
    {
        unit.Intent = Intent.Idle;
        if (mind.Squad.Leader is { } leader && leader != unit && leader.Room == unit.Room && unit.Body.GapTo(leader.Body) > 3)
        {
            game.Movement.Go(unit, PathGoal.Within(leader.Body, 2), new Movement.Rules(unit.Room));
            return;
        }
        Glance(unit, 1.5);
    }

    // 할 일 찾기

    /// <summary>더 들 수 있는 몫.</summary>
    internal double RoomLeft(Unit unit) => game.Tuning.Humans.Capacity - unit.Load.Sum(i => i.Load);

    /// <summary>싸우느라 내려놓은 물건 가운데 같은 방에 아직 있는 것.</summary>
    private Item? FindDropped(Unit unit, HumanMind mind) => mind.Dropped.Count == 0 ? null : mind.Dropped
        .Where(i => IsPickable(unit, mind, i, unit.Room))
        .OrderBy(i => unit.Body.GapTo(i.At!.Value)).ThenBy(i => i.Id)
        .FirstOrDefault();

    private Item? FindItem(Unit unit, HumanMind mind) => mind.Items
        .Where(i => IsWanted(mind.Party.Mission, i) && IsPickable(unit, mind, i, unit.Room))
        .OrderBy(i => unit.Body.GapTo(i.At!.Value)).ThenBy(i => i.Id)
        .FirstOrDefault();

    private bool IsPickable(Unit unit, HumanMind mind, Item item, Room room) =>
        item.At is { } at && game.Dungeon.RoomAt(at) == room && (item.ClaimedBy is null || item.ClaimedBy == unit)
        && item.Load <= RoomLeft(unit) + 1e-6 && !mind.GivenUp.Contains(item);

    /// <summary>맡은 임무에서 챙길 물건인지. 코어의 잔해는 누구나 챙긴다.</summary>
    private static bool IsWanted(MissionKind mission, Item item) => item.Kind switch
    {
        ItemKind.CoreShard => mission != MissionKind.Occupy,
        ItemKind.Device => mission == MissionKind.Occupy,
        _ => mission == MissionKind.Salvage,
    };

    private static bool IsNovel(HumanMind mind, Structure structure) =>
        structure.Definition.Kind is StructureKind.Production or StructureKind.Resource or StructureKind.Refinery or StructureKind.Research
            or StructureKind.Relic
        && structure.IsSolid && !mind.Party.Investigated.Contains(structure.Definition.Id);

    /// <summary>부수면 조각이 나오는, 이미 조사해 본 종류의 시설.</summary>
    private Structure? FindPrey(Unit unit, HumanMind mind) => RoomLeft(unit) < 1.0 ? null : Nearest(unit, mind, s =>
        s.Definition.Kind is StructureKind.Production or StructureKind.Resource or StructureKind.Refinery or StructureKind.Research
        && s.IsSolid && mind.Party.Investigated.Contains(s.Definition.Id));

    /// <summary>같은 방에서 본 시설 가운데 가장 가까운 것. 같은 종류를 이미 조사하는 동료가 있으면 고르지 않는다.</summary>
    private Structure? Nearest(Unit unit, HumanMind mind, Func<Structure, bool> wanted)
    {
        Structure? best = null;
        int bestGap = int.MaxValue;
        foreach (var structure in mind.Structures)
        {
            if (structure.Room != unit.Room || mind.GivenUp.Contains(structure) || game.FindStructure(structure.Id) is null || !wanted(structure))
                continue;
            if (mind.Squad.Members.Any(m => m != unit && m.Mind!.Chore is InvestigateChore i && i.Structure.Definition == structure.Definition
                || m != unit && m.Mind!.Chore is TakeRelicChore t && t.Relic == structure))
                continue;
            int gap = unit.Body.GapTo(structure.Area);
            if (gap < bestGap || (gap == bestGap && structure.Id < best!.Id))
                (best, bestGap) = (structure, gap);
        }
        return best;
    }

    /// <summary>무리의 누구도 못 본 칸 가운데 가까운 곳. 동료가 보러 가는 곳과는 떨어진 쪽을 고른다.</summary>
    private Cell? FindUnseen(Unit unit, HumanMind mind)
    {
        var squad = mind.Squad;
        Cell? best = null;
        double bestScore = double.MaxValue;
        foreach (var cell in squad.Room.Area.Cells())
        {
            if (mind.GivenUp.Contains(cell) || IsSeen(squad, game.Dungeon.Index(cell)))
                continue;
            double score = System.Numerics.Vector2.Distance(cell.Center, unit.Position);
            foreach (var mate in squad.Members)
            {
                if (mate != unit && mate.Mind!.Chore is LookChore look && new CellRect(look.From.X, look.From.Y, 1, 1).GapTo(cell) <= 3)
                    score += 6.0;
            }
            if (score < bestScore)
                (best, bestScore) = (cell, score);
        }
        return best;
    }

    internal static bool IsSeen(Squad squad, int cell)
    {
        foreach (var member in squad.Members)
        {
            if (member.Mind!.HasSeen(cell))
                return true;
        }
        return false;
    }

    // 코어

    /// <summary>
    /// 깨어난 코어를 찾으면 리더가 살펴본 뒤 모두가 부순다. 부서진 코어에는 장치를 가져온 사람이 결합한다.
    /// </summary>
    private bool DealWithCore(Unit unit, HumanMind mind, double dt)
    {
        var squad = mind.Squad;
        var core = game.Core;
        var heart = core.Heart;
        if (squad.Leader is not { } leader || heart.Room != squad.Room || !core.IsKnownTo(mind))
            return false;

        if (core.State == CoreState.Broken && !core.IsRestoring)
        {
            if (mind.Party.Mission != MissionKind.Occupy || !unit.Load.Any(i => i.Kind == ItemKind.Device))
                return false;
            unit.Intent = new Intent(IntentKind.Work, null, heart.Area.Corner);
            if (Reach(unit, mind, heart.Area, heart) == true)
                core.Attach(unit, dt);
            return true;
        }
        if (!core.IsVulnerable)
            return false;

        if (!squad.KnowsCore)
        {
            if (unit != leader)
                return false;
            unit.Intent = new Intent(IntentKind.Investigate, null, heart.Area.Corner);
            if (Reach(unit, mind, heart.Area, heart) != true)
                return true;
            unit.Effort += dt;
            if (unit.Effort < game.Tuning.Humans.InvestigateSeconds)
                return true;
            unit.Effort = 0.0;
            squad.KnowsCore = true;
            mind.Party.Investigated.Add(heart.Definition.Id);
            game.Learn(unit, ExperienceKind.Investigated, heart.Definition.Id);
            game.Say(unit, SpeechTopic.StrikeCore);
            return true;
        }
        unit.Intent = new Intent(IntentKind.Demolish, null, heart.Area.Corner);
        StrikeAt(unit, heart, heart.Area, squad.Room, 1.0, dt);
        return true;
    }

    // 보고 알리기

    /// <summary>눈에 들어온 지형과 시설과 물건을 기억한다.</summary>
    internal void LookAround(Unit unit, HumanMind mind)
    {
        double range = Senses.SightOf(unit);
        double recognition = Senses.RecognitionRange(unit.Stats.Sense);
        int reach = (int)range;
        var eye = unit.Eye;
        for (int y = eye.Y - reach; y <= eye.Y + reach; y++)
        {
            for (int x = eye.X - reach; x <= eye.X + reach; x++)
            {
                var cell = new Cell(x, y);
                if (game.Dungeon.IsRock(cell) || !game.Senses.CanSee(unit, cell, range))
                    continue;
                See(mind, cell);
                if (game.Dungeon.ItemAt(cell) is not null)
                    mind.Items.UnionWith(game.Dungeon.ItemsAt(cell));
                if (game.Dungeon.StructureAt(cell) is { IsSolid: true, Definition.IsTrap: false } structure && mind.Structures.Add(structure))
                    OnFound(unit, mind, structure);
                if (mind.KnowsTrapAt(cell) && game.Dungeon.StructureAt(cell) is not { Definition.IsTrap: true }
                    && game.Senses.CanSee(unit, cell, recognition))
                    mind.NoteTrap(cell, null, game.Time);
                if (mind.KnowsBuildingAt(cell) && game.Dungeon.StructureAt(cell)?.Area.Corner != cell)
                    mind.NoteBuilding(cell, null, game.Time);
            }
        }
    }

    private void See(HumanMind mind, Cell cell)
    {
        int index = game.Dungeon.Index(cell);
        if (!mind.See(index))
            return;
        var party = mind.Party;
        if (!party.Briefing.Seen[index] && party.Discovered.Add(index) && party.Mission is MissionKind.Explore or MissionKind.Hide)
            party.Done = party.Discovered.Count;
    }

    /// <summary>시설을 처음 보았다. 어느 한쪽만 보아도 어디까지가 그 시설인지는 안다.</summary>
    private void OnFound(Unit unit, HumanMind mind, Structure structure)
    {
        foreach (var cell in structure.Area.Cells())
            See(mind, cell);
        mind.NoteBuilding(structure.Area.Corner, structure.Definition.Id, game.Time);
        if (structure == game.Core.Heart && game.Core.IsVulnerable && mind.Squad.Leader is not null && !mind.Squad.KnowsCore)
            game.Say(unit, SpeechTopic.CoreFound);
        else if (structure.Definition.Kind == StructureKind.Relic && mind.Party.Mission == MissionKind.Salvage)
            game.Say(unit, SpeechTopic.FoundTarget, structure.Name);
    }

    /// <summary>적을 처음 알아보았다. 가까운 동료에게 곧바로 알린다.</summary>
    internal void OnSpotted(Unit unit, HumanMind mind, Unit enemy)
    {
        var room = game.Dungeon.RoomAt(enemy.At) ?? enemy.Room;
        mind.NoteMonster(room, enemy, game.Time);
        var party = mind.Party;
        // 기록으로 아는 종은 처음 만났을 때 꼭 말하고, 그 밖에는 여럿이 한꺼번에 외치지 않는다.
        bool isRemembered = mind.Briefing.Knows(enemy.Definition, Insight.Role) && party.Remembered.Add(enemy.Definition.Id);
        if (!mind.IsAlone && (isRemembered || game.Time >= party.NextShout))
        {
            party.NextShout = game.Time + ShoutInterval;
            game.Say(unit, isRemembered ? SpeechTopic.KindRemembered : SpeechTopic.EnemySpotted, enemy.Name);
        }
        foreach (var ally in game.Units)
        {
            if (ally == unit || ally is not { IsHuman: true, IsPresent: true, Mind: { } other } || !game.Senses.CanTell(unit, ally))
                continue;
            other.NoteMonster(room, enemy, game.Time);
            if (ally.Awareness.Note(enemy, enemy.At, game.Time, game.Senses.CanSee(ally, enemy)))
                ally.Think = 0.0;
        }
    }

    /// <summary>싸우지 않을 때 가까운 동료와 아는 것을 나눈다.</summary>
    private void Talk(Unit unit, HumanMind mind)
    {
        if (game.Time < mind.NextTalk)
            return;
        mind.NextTalk = game.Time + TalkInterval;
        foreach (var ally in game.Units)
        {
            if (ally != unit && ally is { IsHuman: true, IsPresent: true, Target: null, Mind: { } other } && game.Senses.CanTell(unit, ally))
                other.Hear(mind);
        }
    }
}
