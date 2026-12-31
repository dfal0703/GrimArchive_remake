using System.Numerics;
using Grim.Core.Combat;
using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Core.Humans;

/// <summary>
/// 무리를 이끄는 판단. 리더의 눈으로 방을 옮기고, 모으고, 문을 부수고, 물러나게 한다. 리더가 없는 사람은 저마다 한 무리가 되어 같은 차례를 혼자 밟는다.
/// </summary>
internal sealed class LeaderBrain(Game game)
{
    /// <summary>방에 들어서서 적어도 이만큼은 둘러본 뒤에 다음 일을 정한다(초).</summary>
    private const double ShortestStay = 1.0;

    /// <summary>한 방에서 아무 일 없이 이만큼 지나면 볼일이 끝난 것으로 친다(초).</summary>
    private const double LongestStay = 40.0;

    /// <summary>문 하나에 매달리는 가장 긴 시간(초).</summary>
    private const double LongestBreach = 45.0;

    /// <summary>뒤에 오는 사람을 기다려 주는 시간(초).</summary>
    private const double StragglerSeconds = 12.0;

    private readonly RoomChoice _rooms = new(game);

    private Tuning.HumanTuning Tuning => game.Tuning.Humans;

    /// <summary>무리가 하던 일을 살피고, 마쳤거나 할 수 없으면 다음 일을 시킨다.</summary>
    /// <param name="dt">지난번에 살핀 뒤로 흐른 시간(초)</param>
    internal void Lead(Squad squad, double dt)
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
        squad.Elapsed += dt;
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
                if (squad.Members.All(m => IsInPlace(m) && !game.Errands.HasDropped(m)) || squad.Elapsed >= squad.Patience)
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
        if (!squad.HasCalled && game.Territory.CanSee(squad.Scout))
        {
            squad.HasCalled = true;
            Command(squad, SpeechTopic.Gather);
        }
        if (squad.Party.EntersAt is not { } at || game.Time < at)
            return;
        if (!squad.Members.All(IsInPlace) && game.Time - at < Tuning.GatherSeconds)
            return;
        var (room, stairs) = game.Dungeon.Entrance.Lower;
        GoIn(squad, room, stairs, SpeechTopic.SetForth);
    }

    /// <summary>방에서 할 일을 다 했으면 다음 방으로 가거나 돌아간다.</summary>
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
                    member.Mind!.NoteRoom(room, member.Awareness.Enemies.Keys.Where(e => e.IsAlive && e.Room == room), game.Time);
            }
        }
        if (WantsHome(squad))
        {
            GoHome(squad);
            return;
        }
        if (_rooms.Choose(squad) is { } door)
            Gather(squad, door);
        else if (squad.Party.Mission != MissionKind.Hide)
            GoHome(squad);
    }

    /// <summary>이 방에서 할 일을 마쳤는지. 임무마다 기준이 다르다.</summary>
    private bool IsWorkDone(Squad squad)
    {
        var room = squad.Room;
        bool isBusy = squad.Members.Any(m => m.Mind!.Chore is InvestigateChore or PickUpChore or TakeRelicChore
            || (m.Room == room && game.Errands.HasLoot(m)));
        if (isBusy || HasCoreWork(squad))
            return false;
        bool isSeen = room.Area.Cells().All(c => squad.HasSeen(game.Dungeon.Index(c)) || squad.Scout.Mind!.GivenUp.Contains(c));
        return squad.Party.Mission switch
        {
            MissionKind.Salvage => !squad.Members.Any(m => m.Mind!.Chore is BreakChore) && (isSeen || _rooms.Choose(squad) is not null),
            MissionKind.Hunt or MissionKind.HuntKind => isSeen || _rooms.Choose(squad) is not null,
            _ => isSeen,
        };
    }

    /// <summary>이 방의 코어를 부수거나 장치를 결합하는 일이 남았는지.</summary>
    private bool HasCoreWork(Squad squad)
    {
        var core = game.Core;
        if (squad.Leader is null || core.Heart.Room != squad.Room || !squad.Members.Any(m => core.IsKnownTo(m.Mind!)))
            return false;
        return core.IsVulnerable
            || (squad.Party.Mission == MissionKind.Occupy && core is { State: CoreState.Broken, IsRestoring: false }
                && squad.Members.Any(m => m.Load.Any(i => i.Kind == ItemKind.Device)));
    }

    /// <summary>볼일을 마쳤거나 더 들 수 없어 돌아가려는지.</summary>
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
    internal static bool MustRetreat((double Health, double Morale) condition, MissionKind mission, Tuning.HumanTuning tuning)
    {
        var (health, morale) = mission == MissionKind.Occupy
            ? (tuning.OccupierHealth, tuning.OccupierMorale)
            : (tuning.RetreatHealth, tuning.RetreatMorale);
        return condition.Health <= health + 1e-9 || condition.Morale <= morale + 1e-9;
    }

    /// <summary>한 사람마다 셈한 체력 비율과 정신력 비율의 평균.</summary>
    internal static (double Health, double Morale) Condition(IReadOnlyCollection<Unit> members) =>
        (members.Average(m => m.HealthRatio), members.Average(m => Morale.Ratio(m.Morale)));

    private bool IsRestored(Squad squad)
    {
        var (health, morale) = Condition(squad.Members);
        return IsRestored(health, morale, Tuning);
    }

    /// <summary>쉬기를 마쳐도 되는지. 평균 체력과 평균 정신력이 모두 돌아와야 한다.</summary>
    internal static bool IsRestored(double health, double morale, Tuning.HumanTuning tuning) =>
        health >= tuning.RestHealth - 1e-9 && morale >= tuning.RestMorale - 1e-9;

    // 다음 방으로

    /// <summary>다음 문 앞에 모은다.</summary>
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
            if (member.Mind!.Slot is not { } slot || game.Routes.Plan(member, PathGoal.Exactly(slot)) is not { } path)
                continue;
            latest = Math.Max(latest, Routes.Length(member.At, path) / Math.Max(0.1, member.Stats.MoveSpeed));
        }
        squad.Patience = PatienceFor(latest, Tuning);
        Command(squad, SpeechTopic.Advance);
    }

    /// <summary>모이라고 한 뒤 기다리는 시간(초). 늦는 사람이 있으면 그 사람이 올 때보다 조금 더 기다린다.</summary>
    /// <param name="latest">가장 늦은 사람이 도착할 때까지의 시간(초)</param>
    internal static double PatienceFor(double latest, Tuning.HumanTuning tuning) => Math.Max(tuning.GatherSeconds, latest + tuning.GatherGrace);

    /// <summary>문 앞 두 줄을 비우고, 앞에서 싸우는 사람부터 문 가까이에 선다.</summary>
    private void AssignPlaces(Squad squad, Door door)
    {
        var clear = door.Threshold(2);
        var center = door.Area.Center;
        var cells = squad.Room.Area.Cells()
            .Where(c => !clear.Contains(c) && !game.Dungeon.IsBlocked(c) && game.Dungeon.StructureAt(c) is null
                && squad.HasSeen(game.Dungeon.Index(c)))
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

    /// <summary>다 모였다. 지쳤으면 그 자리에서 한 번 쉬고, 아니면 문을 연다.</summary>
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
            .Where(c => room.Area.Contains(c) && !game.Dungeon.IsBlocked(c) && game.Dungeon.StructureAt(c) is null)
            .OrderByDescending(gate.GapTo)
            .ThenBy(c => Vector2.DistanceSquared(c.Center, gate.Center)).ThenBy(c => c.Y).ThenBy(c => c.X)
            .ToList();
        for (int i = 0; i < line.Count; i++)
        {
            var mind = line[i].Mind!;
            mind.EnterAt = game.Time + i * Tuning.EntryInterval;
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
            game.Say(speaker, SpeechTopic.TrapRemembered, room.Name);
        else if (room.Area.Cells().All(c => briefing.Seen[game.Dungeon.Index(c)]))
            game.Say(speaker, SpeechTopic.WayRemembered, room.Name);
        else
            Command(squad, order);
    }

    private void Command(Squad squad, SpeechTopic topic)
    {
        if (squad.Leader is { } leader)
            game.Say(leader, topic);
    }

    /// <summary>좁은 곳을 지나는 차례. 앞에서 싸우는 사람이 먼저다.</summary>
    private static int OrderOf(Unit unit) => unit.Definition.Role switch
    {
        UnitRole.MeleeTank or UnitRole.MeleeFighter => 0,
        UnitRole.MeleeSupport => 1,
        UnitRole.RangedAttacker => 2,
        _ => 3,
    };

    /// <summary>같은 방에서 싸우는 중이거나 막 싸움을 마쳤는지. 옆방의 적을 쏘고 있을 뿐이면 무리의 걸음을 붙잡지 않는다.</summary>
    private static bool IsEngaged(Unit unit) => unit.Alert > 0.0 || unit.Target?.Room == unit.Room;

    /// <summary>방금 맞았는지.</summary>
    private bool IsUnderFire(Unit unit) => game.Time - unit.LastHurt < 2.0;
}
