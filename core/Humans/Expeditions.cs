using System.Numerics;
using Grim.Core.Combat;
using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Core.Humans;

/// <summary>
/// 던전에 들어온 파티들을 이끄는 일. 리더의 눈으로 방을 옮기고, 모으고, 문을 부수고, 물러나게 한다.
/// 리더가 없는 사람은 저마다 한 무리가 되어 같은 차례를 혼자 밟는다.
/// </summary>
public sealed class Expeditions
{
    /// <summary>리더가 상황을 다시 살피는 간격(초).</summary>
    private const double Interval = 0.2;

    /// <summary>방에 들어서서 적어도 이만큼은 둘러본 뒤에 다음 일을 정한다(초).</summary>
    private const double ShortestStay = 1.0;

    /// <summary>한 방에서 아무 일 없이 이만큼 지나면 볼일이 끝난 것으로 친다(초).</summary>
    private const double LongestStay = 40.0;

    /// <summary>문 하나에 매달리는 가장 긴 시간(초).</summary>
    private const double LongestBreach = 45.0;

    /// <summary>뒤에 오는 사람을 기다려 주는 시간(초).</summary>
    private const double StragglerSeconds = 12.0;

    /// <summary>리더가 될 수 있는 가장 낮은 기본 통솔력.</summary>
    private const double LeaderLeadership = 10.0;

    /// <summary>던전 입구에서 앞줄과 뒷줄 사이의 거리(칸).</summary>
    private const int RowGap = 2;

    /// <summary>던전 입구에서 앞 파티와 뒤 파티 사이의 거리(칸).</summary>
    private const int LineGap = 5;

    private readonly Game _game;
    private readonly List<Party> _parties = [];
    private double _next;

    internal Expeditions(Game game) => _game = game;

    /// <summary>던전에 있거나 던전 입구에 온 파티들.</summary>
    public IReadOnlyList<Party> Parties => _parties;

    private Tuning.HumanTuning Tuning => _game.Tuning.Humans;

    /// <summary>파티가 던전 입구로 떠난다. 이때까지의 기록을 받아 간다. 거기서 줄을 서서, 내려가도 될 때를 기다린다.</summary>
    /// <param name="line">함께 온 파티들 가운데 몇 번째로 줄을 서는지. 맨 앞이 0이다</param>
    internal Party Send(PartyPlan plan, int wave, int line)
    {
        double goal = MissionMath.GoalOf(plan.Mission, _game.Archive.Successes(plan.Mission));
        var party = new Party(_game.NextId(), wave, line, plan, goal, _game.Archive.Brief()) { StartMorale = Tuning.Morale };
        foreach (var member in plan.Members)
            party.Coming.Enqueue(member);
        party.Investigated.UnionWith(party.Briefing.Investigated);
        _parties.Add(party);
        return party;
    }

    /// <summary>파티에게 1층으로 내려가도 되는 때를 정해 준다. 던전의 방해가 있었으면 그만큼 약해진 채 내려간다.</summary>
    internal void Launch(Party party, double at, double healthScale, double morale)
    {
        party.EntersAt = at;
        party.HealthScale = healthScale;
        party.StartMorale = morale;
        foreach (var unit in party.Present)
            Ready(unit, party);
    }

    /// <summary>1층에 내려가기 전의 몸과 마음으로 맞춘다.</summary>
    private void Ready(Unit unit, Party party)
    {
        unit.HealthScale = party.HealthScale;
        unit.Morale = party.StartMorale;
        _game.Refresh(unit);
        unit.Health = unit.Base.MaxHealth;
    }

    internal void Step(double dt)
    {
        _next -= dt;
        if (_next > 0.0)
            return;
        _next += Interval;
        for (int i = 0; i < _parties.Count; i++)
        {
            var party = _parties[i];
            MoveUp(party);
            Admit(party);
            NoticeFlight(party);
            FindSuccessor(party);
            foreach (var squad in party.Squads.ToList())
                Lead(squad);
            if (!party.IsActive)
            {
                _parties.RemoveAt(i--);
                Close(party);
            }
        }
    }

    // 들어오고 나가기

    /// <summary>던전 밖의 어둠 속에서 줄을 맞춰 걸어 나온다. 줄을 서지 않는 파티는 내려갈 때가 되어서야 계단 앞에 나타난다.</summary>
    private void Admit(Party party)
    {
        if (party.Coming.Count == 0 || (party.Plan.SkipsHall && !(_game.Time >= party.EntersAt)))
            return;
        var hall = _game.Dungeon.Hall;
        var (_, outside, stairs) = _game.Dungeon.Definition.Hall;
        var places = PlacesOf(party.Plan.Members, party.Line);
        // 맨 앞줄이 어둠의 끝에서 나타나도록 모두 같은 거리만큼 물러난 곳에서 시작한다.
        var march = new Cell(FrontRow - (outside.Right - 2), 0);
        while (party.Coming.TryPeek(out var kind))
        {
            var place = places[party.Members.Count];
            var start = party.Plan.SkipsHall ? new Cell(stairs.X - 1, place.Y) : place - march;
            if (_game.NearestFree(start, kind.Size, hall) is not { } cell)
                return;
            party.Coming.Dequeue();
            var unit = _game.Spawn(kind, Side.Human, cell, Facing.East);
            unit.Mind = new HumanMind(_game.Dungeon, party, party.Briefing) { Slot = party.Plan.SkipsHall ? null : place };
            Ready(unit, party);
            bool isFirst = party.Members.Count == 0;
            party.Members.Add(unit);
            if (isFirst && party.Plan.HasLeader)
                party.Leader = unit;
            if (isFirst && party.Mission == MissionKind.Occupy)
                unit.Load.Add(new Item(_game.NextId(), ItemKind.Device, Tuning.Capacity));

            if (party.Leader is null || isFirst)
                party.Squads.Add(new Squad(party, party.Leader, hall) { Stage = SquadStage.Gather });
            Join(party.Squads[^1], unit);
        }
    }

    /// <summary>앞에 섰던 파티가 계단으로 떠나면 그 자리로 나와 선다.</summary>
    private void MoveUp(Party party)
    {
        if (party.Line == 0 || !party.IsInLine)
            return;
        int line = _parties.TakeWhile(p => p != party).Count(p => p.Wave == party.Wave && p.IsInLine);
        if (line >= party.Line)
            return;
        party.Line = line;
        var places = PlacesOf(party.Plan.Members, line);
        for (int i = 0; i < party.Members.Count; i++)
            party.Members[i].Mind!.Slot = places[i];
    }

    /// <summary>맨 앞 파티의 앞줄이 서는 세로줄. 던전 입구를 볼 때 화면의 한가운데다.</summary>
    private int FrontRow => (int)_game.Dungeon.Hall.Floor.Area.Center.X;

    /// <summary>
    /// 던전 입구에서 저마다 설 자리. 앞에서 싸우는 사람이 앞줄에, 멀리서 싸우는 사람이 뒷줄에 계단을 가운데 두고 늘어선다.
    /// </summary>
    private Cell[] PlacesOf(IReadOnlyList<UnitDefinition> members, int line)
    {
        var area = _game.Dungeon.Hall.Area;
        int middle = (int)_game.Dungeon.Entrance.Upper.Area.Center.Y - 1;
        var places = new Cell[members.Count];
        foreach (var row in Enumerable.Range(0, members.Count).GroupBy(i => members[i].Role is UnitRole.RangedAttacker or UnitRole.RangedSupport))
        {
            int x = FrontRow - line * LineGap - (row.Key ? RowGap : 0);
            int gap = row.Count() * 2 <= area.Height ? 2 : 1;
            int y = middle - (row.Count() - 1) * gap / 2;
            foreach (int i in row)
            {
                places[i] = new Cell(x, y);
                y += gap;
            }
        }
        return places;
    }

    private static void Join(Squad squad, Unit unit)
    {
        squad.Members.Add(unit);
        unit.Mind!.Squad = squad;
    }

    /// <summary>한 사람이 던전 밖으로 나갔다. 아는 것을 전하고 가져온 것을 내려놓는다.</summary>
    internal void Leave(Unit unit)
    {
        var mind = unit.Mind!;
        var party = mind.Party;
        party.Survivors++;
        foreach (var item in unit.Load)
            BringOut(party, item);
        unit.Load.Clear();
        _game.Archive.Receive(mind);
        if (party is { IsGoalMet: true, HasReported: false })
        {
            party.HasReported = true;
            Reward(party);
        }
        _game.Emit(new ReportDelivered(unit, party));
        _game.Vanish(unit);
    }

    private void BringOut(Party party, Item item)
    {
        switch (item.Kind)
        {
            case ItemKind.Device:
                return;
            case ItemKind.CoreShard:
                _game.Emit(new CoreChanged(CoreChange.ShardTaken));
                _game.Invasions.NoteShardTaken();
                break;
            case ItemKind.Corpse:
                _game.Archive.StudyCorpse(item);
                break;
            case ItemKind.Salvage:
                _game.Archive.Learn(item.From!.Id, SalvageLesson);
                break;
            case ItemKind.Relic:
                _game.Emit(new RelicTaken());
                break;
        }
        if (party.Mission == MissionKind.Salvage)
            party.Done++;
    }

    /// <summary>시설의 조각 하나를 가져가 알게 되는 이해도.</summary>
    private const double SalvageLesson = 10.0;

    private void Reward(Party party)
    {
        int before = _game.Archive.Successes(party.Mission);
        _game.Archive.NoteSuccess(party.Mission);
        if (party.Mission == MissionKind.HuntKind && party.Quarry is { } quarry)
        {
            _game.Archive.Learn(quarry.Id, MissionMath.HuntLesson(before));
        }
        else if (party.Mission == MissionKind.Hunt)
        {
            double all = party.Slain.Values.Sum();
            foreach (var (kind, count) in party.Slain)
                _game.Archive.Learn(kind.Id, MissionMath.HuntLesson(before) * count / all);
        }
    }

    private void Close(Party party)
    {
        if (party.Survivors == 0)
            _game.Archive.NoteWipe(Tuning.WipeDanger);
        _game.Emit(new PartyGone(party));
    }

    // 쓰러지고 달아나기

    internal void OnKill(Unit killer, Unit victim)
    {
        if (victim.Definition.Structure)
            return;
        var party = killer.Mind!.Party;
        _game.Witness(ExperienceKind.MonsterKilled, victim.Definition.Id, killer, victim.At);
        foreach (var human in Humans())
        {
            if (human == killer || CanSeeAt(human, victim))
                human.Mind!.NoteSlain(victim, _game.Time);
        }
        if (victim.Summoner is not null)
            return;
        party.Slain[victim.Definition] = party.Slain.GetValueOrDefault(victim.Definition) + 1;
        party.Done += party.Mission switch
        {
            MissionKind.Hunt => 1.0,
            MissionKind.HuntKind => victim.Definition == party.Quarry ? 1.0 : MissionMath.OtherKindWorth,
            _ => 0.0,
        };
    }

    internal void OnDeath(Unit unit, Unit? killer)
    {
        var party = unit.Mind!.Party;
        bool wasLeader = party.Leader == unit;
        if (killer is { IsHuman: false })
            _game.Witness(ExperienceKind.HumanKilled, killer.Definition.Id, null, unit.At);

        var mates = party.Present.Where(m => m != unit).ToList();
        var witnesses = mates.Where(m => CanSeeAt(m, unit)).ToList();
        if (witnesses.Where(w => !w.Mind!.IsAlone).MinBy(w => w.Body.GapTo(unit.Body)) is { } nearest)
            _game.Say(nearest, wasLeader ? SpeechTopic.LeaderLost : SpeechTopic.AllyLost, unit.Name);
        foreach (var mate in mates)
        {
            bool seen = witnesses.Contains(mate);
            if (seen || witnesses.Any(w => _game.Senses.CanTell(w, mate)))
                _game.Nerve.Mourn(mate, unit, wasLeader, seen);
        }
        if (!wasLeader)
            return;
        party.Leader = null;
        party.SuccessionAt = _game.Time + Tuning.SuccessionSeconds;
        Disband(party);
    }

    internal void OnFled(Unit unit)
    {
        var mind = unit.Mind!;
        var party = mind.Party;
        if (party.Leader == unit)
        {
            // 명령은 곧바로 끝나지만, 다음 리더는 누군가 달아난 것을 알아챈 뒤에야 나선다.
            party.Leader = null;
            party.Deserter = unit;
            party.SuccessionAt = null;
            Disband(party);
        }
        Part(unit);
    }

    /// <summary>혼자 달아나거나 물러나는 사람을 무리에서 뺀다.</summary>
    private void Part(Unit unit)
    {
        var mind = unit.Mind!;
        mind.Squad.Members.Remove(unit);
        mind.EnterAt = null;
        mind.Slot = null;
        var alone = new Squad(mind.Party, null, unit.Room) { Stage = SquadStage.Withdraw };
        mind.Party.Squads.Add(alone);
        Join(alone, unit);
    }

    /// <summary>달아나는 동료를 보면 흔들린다. 리더가 달아난 것을 알면 다음 리더를 기다리기 시작한다.</summary>
    private void NoticeFlight(Party party)
    {
        foreach (var runaway in party.Members)
        {
            if (runaway.Mind is not { IsFleeing: true })
                continue;
            bool wasLeader = party.Deserter == runaway;
            foreach (var mate in party.Members)
            {
                if (mate == runaway || !mate.IsPresent || !runaway.IsPresent || !_game.Senses.CanSee(mate, runaway))
                    continue;
                _game.Nerve.Mourn(mate, runaway, wasLeader, seen: true);
                if (wasLeader)
                    party.SuccessionAt ??= _game.Time + Tuning.SuccessionSeconds;
            }
            // 아무도 보지 못한 채 사라졌으면 그때 알게 된 것으로 친다.
            if (wasLeader && !runaway.IsAlive)
                party.SuccessionAt ??= _game.Time + Tuning.SuccessionSeconds;
            if (wasLeader && party.SuccessionAt is not null)
                party.Deserter = null;
        }
    }

    /// <summary>리더를 잃은 무리는 흩어져, 다음 리더가 나설 때까지 저마다 판단한다.</summary>
    private void Disband(Party party)
    {
        foreach (var squad in party.Squads.ToList())
        {
            if (squad.Leader is null)
                continue;
            party.Squads.Remove(squad);
            foreach (var member in squad.Members)
            {
                if (!member.IsAlive)
                    continue;
                var own = new Squad(party, null, HeadingOf(member));
                party.Squads.Add(own);
                Join(own, member);
            }
        }
    }

    /// <summary>일하던 방. 문이나 계단을 지나던 중이거나 야생의 방으로 떠밀렸으면, 무리가 들어서려거나 머물던 방이다.</summary>
    private Room HeadingOf(Unit unit) =>
        unit.Mind!.EnterAt is not null || _game.Territory.IsClosedToHumans(unit.Room) ? unit.Mind.Squad.Room : unit.Room;

    private void FindSuccessor(Party party)
    {
        if (party.Leader is not null || party.SuccessionAt is not { } at || _game.Time < at)
            return;
        var next = party.Members
            .Where(m => m.IsPresent && !m.Mind!.IsAlone && m.Base.Leadership >= LeaderLeadership)
            .OrderByDescending(m => m.Base.Leadership).ThenBy(m => m.Id)
            .FirstOrDefault();
        if (next is null)
        {
            party.SuccessionAt = null;
            return;
        }
        if (IsFighting(next))
            return;

        party.SuccessionAt = null;
        party.Leader = next;
        var squad = new Squad(party, next, HeadingOf(next));
        foreach (var old in party.Squads.ToList())
        {
            foreach (var member in old.Members.Where(m => m.IsAlive && !m.Mind!.IsAlone).ToList())
            {
                member.Mind!.EnterAt = null;
                member.Mind.Slot = null;
                old.Members.Remove(member);
                Join(squad, member);
            }
            if (old.Members.Count == 0)
                party.Squads.Remove(old);
        }
        party.Squads.Add(squad);
        _game.Say(next, SpeechTopic.Promoted);
    }

    // 이끌기

    private void Lead(Squad squad)
    {
        squad.Members.RemoveAll(m => !m.IsAlive);
        if (squad.Members.Count == 0)
        {
            squad.Party.Squads.Remove(squad);
            return;
        }
        if (squad.Stage == SquadStage.Withdraw || ShouldWithdraw(squad) || squad.Stage == SquadStage.Leave)
            return;

        if (squad.Members.Any(IsEngaged))
        {
            // 싸우는 동안에는 기다리는 시간이 흐르지 않고, 쉬던 일은 그만둔다.
            if (squad.Stage == SquadStage.Rest)
                Begin(squad, SquadStage.Gather);
            return;
        }
        squad.Elapsed += Interval;
        switch (squad.Stage)
        {
            case SquadStage.Gather when squad.Room.IsHall:
                WaitInLine(squad);
                break;
            case SquadStage.Act when squad.Room.IsHall:
                // 돌아 나오던 길에 이끄는 사람을 잃었다. 다시 내려가지 않고 그대로 떠난다.
                GoHome(squad);
                break;
            case SquadStage.Act:
                Act(squad);
                break;
            case SquadStage.Gather or SquadStage.Rest when squad.Members.Any(IsUnderFire):
                // 문 너머에서 날아오는 것을 맞고 서 있느니 곧바로 들어간다.
                OpenWay(squad);
                break;
            case SquadStage.Gather:
                if (squad.Members.All(m => IsInPlace(m) && !_game.People.HasDropped(m)) || squad.Elapsed >= squad.Patience)
                    AfterGathering(squad);
                break;
            case SquadStage.Rest:
                // 무슨 소리가 나면 그대로 일어난다. 남은 휴식은 다시 이어지지 않는다.
                if (IsRestored(squad) || squad.Elapsed >= Tuning.RestSeconds || squad.Members.Any(m => m.Awareness.Heard is { Kind: not NoiseKind.Trap }))
                    OpenWay(squad);
                break;
            case SquadStage.Breach:
                if (squad.Door is not { IsShut: true })
                {
                    PassThrough(squad);
                }
                else if (squad.Elapsed >= LongestBreach)
                {
                    squad.Abandoned.Add(squad.Door);
                    Begin(squad, SquadStage.Act);
                }
                break;
        }
    }

    private static void Begin(Squad squad, SquadStage stage)
    {
        squad.Stage = stage;
        squad.Elapsed = 0.0;
    }

    /// <summary>던전 입구에서 줄을 서 있다가, 침공할 때가 되면 계단을 내려간다. 늦는 사람을 마냥 기다리지는 않는다.</summary>
    private void WaitInLine(Squad squad)
    {
        // 어둠에서 걸어 나온 뒤에 외쳐야 보인다.
        if (!squad.HasCalled && _game.Territory.CanSee(squad.Scout))
        {
            squad.HasCalled = true;
            Command(squad, SpeechTopic.Gather);
        }
        if (squad.Party.EntersAt is not { } at || _game.Time < at)
            return;
        if (!squad.Members.All(IsInPlace) && _game.Time - at < Tuning.GatherSeconds)
            return;
        var (room, stairs) = _game.Dungeon.Entrance.Lower;
        GoIn(squad, room, stairs, SpeechTopic.SetForth);
    }

    private void Act(Squad squad)
    {
        if (squad.Elapsed < ShortestStay)
            return;
        if (squad.Members.Any(m => m.Mind!.EnterAt is not null || m.Room != squad.Room) && squad.Elapsed < StragglerSeconds)
            return;
        if (!IsWorkDone(squad) && squad.Elapsed < LongestStay)
        {
            if (!squad.HasCalled && !HasCoreWork(squad) && squad.Leader?.Room == squad.Room)
                Command(squad, SpeechTopic.Search);
            squad.HasCalled = true;
            return;
        }

        var room = squad.Room;
        if (squad.Visited.Add(room))
        {
            foreach (var member in squad.Members)
            {
                if (member.Room == room)
                    member.Mind!.NoteRoom(room, member.Awareness.Enemies.Keys.Where(e => e.IsAlive && e.Room == room), _game.Time);
            }
        }
        if (WantsHome(squad))
        {
            GoHome(squad);
            return;
        }
        if (ChooseWay(squad) is { } door)
            Gather(squad, door);
        else if (squad.Party.Mission != MissionKind.Hide)
            GoHome(squad);
    }

    /// <summary>이 방에서 할 일을 마쳤는지. 임무마다 기준이 다르다.</summary>
    private bool IsWorkDone(Squad squad)
    {
        var room = squad.Room;
        bool isBusy = squad.Members.Any(m => m.Mind!.Chore is InvestigateChore or PickUpChore or TakeRelicChore
            || (m.Room == room && _game.People.HasLoot(m)));
        if (isBusy || HasCoreWork(squad))
            return false;
        bool isSeen = room.Area.Cells().All(c => HumanBrain.IsSeen(squad, _game.Dungeon.Index(c)) || squad.Scout.Mind!.GivenUp.Contains(c));
        return squad.Party.Mission switch
        {
            MissionKind.Salvage => !squad.Members.Any(m => m.Mind!.Chore is BreakChore) && (isSeen || ChooseWay(squad) is not null),
            MissionKind.Hunt or MissionKind.HuntKind => isSeen || ChooseWay(squad) is not null,
            _ => isSeen,
        };
    }

    private bool HasCoreWork(Squad squad)
    {
        var core = _game.Core;
        if (squad.Leader is null || core.Heart.Room != squad.Room || !squad.Members.Any(m => core.IsKnownTo(m.Mind!)))
            return false;
        return core.IsVulnerable
            || (squad.Party.Mission == MissionKind.Occupy && core is { State: CoreState.Broken, IsRestoring: false }
                && squad.Members.Any(m => m.Load.Any(i => i.Kind == ItemKind.Device)));
    }

    private bool WantsHome(Squad squad)
    {
        if (squad.Members.Any(m => m.Load.Any(i => i.Kind == ItemKind.CoreShard)))
            return true;
        if (squad.Party.Mission == MissionKind.Salvage && squad.Members.All(m => m.Load.Sum(i => i.Load) > Tuning.Capacity - 1.0))
            return true;
        return squad.Party.IsGoalMet && !IsRestored(squad);
    }

    private void GoHome(Squad squad)
    {
        Begin(squad, SquadStage.Leave);
        Command(squad, SpeechTopic.GoHome);
    }

    // 물러나기

    /// <summary>파티가 너무 지쳤으면 모두 물러난다. 리더가 없는 사람은 제 몸만 보고 정한다.</summary>
    private bool ShouldWithdraw(Squad squad)
    {
        if (squad.Leader is null)
        {
            var unit = squad.Members[0];
            if (squad.Party.Mission == MissionKind.Hide || unit.HealthRatio > Tuning.WithdrawHealth)
                return false;
            unit.Mind!.IsWithdrawing = true;
            Begin(squad, SquadStage.Withdraw);
            return true;
        }
        if (!MustRetreat(Condition(squad.Members), squad.Party.Mission, Tuning))
            return false;
        Begin(squad, SquadStage.Withdraw);
        foreach (var member in squad.Members)
        {
            member.Mind!.Chore = null;
            member.Mind.EnterAt = null;
        }
        Command(squad, SpeechTopic.Withdraw);
        return true;
    }

    /// <summary>파티가 물러날 만큼 지쳤는지. 점령 파티는 더 일찍 물러난다.</summary>
    public static bool MustRetreat((double Health, double Morale) condition, MissionKind mission, Tuning.HumanTuning tuning)
    {
        var (health, morale) = mission == MissionKind.Occupy
            ? (tuning.OccupierHealth, tuning.OccupierMorale)
            : (tuning.RetreatHealth, tuning.RetreatMorale);
        return condition.Health <= health + 1e-9 || condition.Morale <= morale + 1e-9;
    }

    /// <summary>한 사람마다 셈한 체력 비율과 정신력 비율의 평균.</summary>
    public static (double Health, double Morale) Condition(IReadOnlyCollection<Unit> members) =>
        (members.Average(m => m.HealthRatio), members.Average(m => Morale.Ratio(m.Morale)));

    private bool IsRestored(Squad squad)
    {
        var (health, morale) = Condition(squad.Members);
        return IsRestored(health, morale, Tuning);
    }

    /// <summary>쉬기를 마쳐도 되는지. 평균 체력과 평균 정신력이 모두 돌아와야 한다.</summary>
    public static bool IsRestored(double health, double morale, Tuning.HumanTuning tuning) =>
        health >= tuning.RestHealth - 1e-9 && morale >= tuning.RestMorale - 1e-9;

    // 다음 방으로

    /// <summary>
    /// 아는 문만 지나 갈 수 있는 방들 가운데 임무에 쓸모 있으면서 가까운 방을 고르고, 그리로 가는 첫 문을 돌려준다. 야생의 방은 고르지 않는다.
    /// </summary>
    private Door? ChooseWay(Squad squad)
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
                if (squad.Abandoned.Contains(door) || _game.Territory.IsClosedToHumans(next)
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

    private double InterestOf(Squad squad, Room room)
    {
        var mind = squad.Scout.Mind!;
        var mission = squad.Party.Mission;
        // 살아 나간 사람이 코어를 보았다고 전했으면, 리더가 이끄는 파티는 코어부터 노린다.
        if (room.IsCoreRoom && squad.Leader is not null && !squad.Visited.Contains(room)
            && (mission == MissionKind.Occupy || mind.Briefing.Investigated.Contains(_game.Core.Heart.Definition.Id)))
            return CoreInterest;
        // 일을 마친 방에는 다시 가지 않는다. 시설에 가려 끝내 못 본 칸이 남아 있어도 그 때문에 되돌아오지 않는다.
        if (squad.Visited.Contains(room))
            return 0.0;
        if (mission is MissionKind.Explore or MissionKind.Hide)
        {
            // 지도에 다 그려진 방도 탐색하러 왔으면 한 번은 들러 본다. 못 본 칸이 있는 방이 언제나 먼저다.
            return room.Area.Cells().Count(c => !HumanBrain.IsSeen(squad, _game.Dungeon.Index(c))) * UnseenInterest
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

    /// <summary>못 본 칸 하나의 흥미도. 기획 문서의 값이다.</summary>
    private const double UnseenInterest = 5.0;

    /// <summary>지도에 다 그려진 방에 들러 볼 만큼의 흥미도. 못 본 칸 하나보다 작다.</summary>
    private const double KnownInterest = 1.0;

    private const double RoomInterest = 100.0;
    private const double QuarryInterest = 400.0;
    private const double CoreInterest = 5000.0;

    private void Gather(Squad squad, Door door)
    {
        squad.Door = door;
        Begin(squad, SquadStage.Gather);
        if (squad.Leader is null)
        {
            // 혼자서는 모일 것이 없다. 바로 문으로 간다.
            OpenWay(squad);
            return;
        }
        AssignPlaces(squad, door);
        double latest = 0.0;
        foreach (var member in squad.Members)
        {
            if (member.Mind!.Slot is not { } slot || _game.Movement.Plan(member, PathGoal.Exactly(slot)) is not { } path)
                continue;
            latest = Math.Max(latest, Movement.Length(member.At, path) / Math.Max(0.1, member.Stats.MoveSpeed));
        }
        squad.Patience = PatienceFor(latest, Tuning);
        Command(squad, SpeechTopic.Advance);
    }

    /// <summary>모이라고 한 뒤 기다리는 시간(초). 늦는 사람이 있으면 그 사람이 올 때보다 조금 더 기다린다.</summary>
    /// <param name="latest">가장 늦은 사람이 도착할 때까지의 시간(초)</param>
    public static double PatienceFor(double latest, Tuning.HumanTuning tuning) => Math.Max(tuning.GatherSeconds, latest + tuning.GatherGrace);

    /// <summary>문 앞 두 줄을 비우고, 앞에서 싸우는 사람부터 문 가까이에 선다.</summary>
    private void AssignPlaces(Squad squad, Door door)
    {
        var clear = door.Threshold(2);
        var center = door.Area.Center;
        var cells = squad.Room.Area.Cells()
            .Where(c => !clear.Contains(c) && !_game.Dungeon.IsBlocked(c) && _game.Dungeon.StructureAt(c) is null
                && HumanBrain.IsSeen(squad, _game.Dungeon.Index(c)))
            .OrderBy(c => Vector2.DistanceSquared(c.Center, center)).ThenBy(c => c.Y).ThenBy(c => c.X)
            .ToList();
        foreach (var member in squad.Members.OrderBy(OrderOf).ThenBy(m => m.Id))
        {
            member.Mind!.Slot = cells.Count == 0 ? null : cells[0];
            if (cells.Count > 0)
                cells.RemoveAt(0);
        }
    }

    private static bool IsInPlace(Unit unit) =>
        unit.Mind!.Slot is not { } slot || (unit.At == slot && !unit.Walk.IsStepping);

    private void AfterGathering(Squad squad)
    {
        if (!IsRestored(squad))
        {
            if (squad.Party.IsGoalMet)
            {
                GoHome(squad);
                return;
            }
            if (squad.Rested.Add(squad.Room))
            {
                Begin(squad, SquadStage.Rest);
                Command(squad, SpeechTopic.Rest);
                return;
            }
        }
        OpenWay(squad);
    }

    private void OpenWay(Squad squad)
    {
        if (squad.Door is { IsShut: true })
        {
            Begin(squad, SquadStage.Breach);
            Command(squad, SpeechTopic.BreakDoor);
            return;
        }
        PassThrough(squad);
    }

    /// <summary>문이 열렸다. 다음 방으로 들어간다.</summary>
    private void PassThrough(Squad squad)
    {
        var door = squad.Door!;
        GoIn(squad, door.Other(squad.Room), door.Area, SpeechTopic.EnterRoom);
    }

    /// <summary>문이나 계단으로, 앞에서 싸우는 사람부터 한 명씩 지나 안쪽 자리부터 채운다.</summary>
    /// <param name="gate">들어서는 방의 벽에 난 문이나 계단</param>
    private void GoIn(Squad squad, Room room, CellRect gate, SpeechTopic order)
    {
        var line = squad.Members.Where(m => m.Room == squad.Room).OrderBy(OrderOf).ThenByDescending(m => m.HealthRatio).ThenBy(m => m.Id).ToList();
        var cells = gate.Thicken(3).Cells()
            .Where(c => room.Area.Contains(c) && !_game.Dungeon.IsBlocked(c) && _game.Dungeon.StructureAt(c) is null)
            .OrderByDescending(c => new CellRect(c.X, c.Y, 1, 1).GapTo(gate))
            .ThenBy(c => Vector2.DistanceSquared(c.Center, gate.Center)).ThenBy(c => c.Y).ThenBy(c => c.X)
            .ToList();
        for (int i = 0; i < line.Count; i++)
        {
            var mind = line[i].Mind!;
            mind.EnterAt = _game.Time + i * Tuning.EntryInterval;
            mind.Slot = i < cells.Count ? cells[i] : null;
        }
        foreach (var member in squad.Members)
        {
            member.Mind!.Chore = null;
            member.Mind.GivenUp.Clear();
        }
        squad.Room = room;
        squad.HasCalled = false;
        Begin(squad, SquadStage.Act);
        Announce(squad, room, order);
    }

    /// <summary>방에 들어서며 명령을 내린다. 기록으로 이미 아는 방이면 그 사실을 말해, 던전이 배워 온 인류를 눈으로 보게 한다.</summary>
    private void Announce(Squad squad, Room room, SpeechTopic order)
    {
        var briefing = squad.Party.Briefing;
        var speaker = squad.Scout;
        if (briefing.Traps.Keys.Any(room.Area.Contains))
            _game.Say(speaker, SpeechTopic.TrapRemembered, room.Name);
        else if (room.Area.Cells().All(c => briefing.Seen[_game.Dungeon.Index(c)]))
            _game.Say(speaker, SpeechTopic.WayRemembered, room.Name);
        else
            Command(squad, order);
    }

    private void Command(Squad squad, SpeechTopic topic)
    {
        if (squad.Leader is { } leader)
            _game.Say(leader, topic);
    }

    /// <summary>좁은 곳을 지나는 차례. 앞에서 싸우는 사람이 먼저다.</summary>
    private static int OrderOf(Unit unit) => unit.Definition.Role switch
    {
        UnitRole.MeleeTank or UnitRole.MeleeFighter => 0,
        UnitRole.MeleeSupport => 1,
        UnitRole.RangedAttacker => 2,
        _ => 3,
    };

    private static bool IsFighting(Unit unit) => unit.Target is not null || unit.Alert > 0.0 || unit.Cast is not null;

    /// <summary>같은 방에서 싸우는 중이거나 막 싸움을 마쳤는지. 옆방의 적을 쏘고 있을 뿐이면 무리의 걸음을 붙잡지 않는다.</summary>
    private static bool IsEngaged(Unit unit) => unit.Alert > 0.0 || unit.Target?.Room == unit.Room;

    /// <summary>방금 맞았는지.</summary>
    private bool IsUnderFire(Unit unit) => _game.Time - unit.LastHurt < 2.0;

    private IEnumerable<Unit> Humans() => _game.Units.Where(u => u is { IsHuman: true, IsPresent: true });

    private bool CanSeeAt(Unit viewer, Unit body) =>
        _game.Senses.CanSee(viewer, body.At, Senses.SightRange(viewer.Stats.Sense));
}
