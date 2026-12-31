using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Core.Humans;

/// <summary>쓰러지거나 달아난 사람을 무리에서 빼고, 리더를 잃은 무리에 다음 리더를 세우는 일.</summary>
internal sealed class Succession(Game game)
{
    /// <summary>리더가 될 수 있는 가장 낮은 기본 통솔력.</summary>
    private const double LeaderLeadership = 10.0;

    internal void Step(Party party)
    {
        NoticeFlight(party);
        FindSuccessor(party);
    }

    /// <summary>한 사람이 쓰러졌다. 본 사람과 그 말을 들은 사람이 흔들리고, 리더였으면 무리가 흩어진다.</summary>
    internal void OnDeath(Unit unit, Unit? killer)
    {
        var party = unit.Mind!.Party;
        bool wasLeader = party.Leader == unit;
        if (killer is { IsHuman: false })
            game.Scouting.Record(ExperienceKind.HumanKilled, killer.Definition.Id, null, unit.At);

        var mates = party.Present.Where(m => m != unit).ToList();
        var witnesses = mates.Where(m => game.Senses.CanWitness(m, unit.At)).ToList();
        if (witnesses.Where(w => !w.Mind!.IsAlone).MinBy(w => w.Body.GapTo(unit.Body)) is { } nearest)
            game.Say(nearest, wasLeader ? SpeechTopic.LeaderLost : SpeechTopic.AllyLost, unit.Name);
        foreach (var mate in mates)
        {
            bool seen = witnesses.Contains(mate);
            if (seen || witnesses.Any(w => game.Senses.CanTell(w, mate)))
                game.Nerve.Mourn(mate, unit, wasLeader, seen);
        }
        if (!wasLeader)
            return;
        party.Leader = null;
        party.SuccessionAt = game.Time + game.Tuning.Humans.SuccessionSeconds;
        Disband(party);
    }

    /// <summary>한 사람이 파티를 버리고 달아난다.</summary>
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
        alone.Take(unit);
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
                if (mate == runaway || !mate.IsPresent || !runaway.IsPresent || !game.Senses.CanSee(mate, runaway))
                    continue;
                game.Nerve.Mourn(mate, runaway, wasLeader, seen: true);
                if (wasLeader)
                    party.SuccessionAt ??= game.Time + game.Tuning.Humans.SuccessionSeconds;
            }
            // 아무도 보지 못한 채 사라졌으면 그때 알게 된 것으로 친다.
            if (wasLeader && !runaway.IsAlive)
                party.SuccessionAt ??= game.Time + game.Tuning.Humans.SuccessionSeconds;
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
                own.Take(member);
            }
        }
    }

    /// <summary>일하던 방. 문이나 계단을 지나던 중이거나 야생의 방으로 떠밀렸으면, 무리가 들어서려거나 머물던 방이다.</summary>
    private Room HeadingOf(Unit unit) =>
        unit.Mind!.EnterAt is not null || game.Territory.IsClosedToHumans(unit.Room) ? unit.Mind.Squad.Room : unit.Room;

    /// <summary>때가 되면 남은 사람 가운데 통솔력이 가장 높은 사람이 나서서 흩어진 무리를 모은다. 싸우는 중이면 마치고 나선다.</summary>
    private void FindSuccessor(Party party)
    {
        if (party.Leader is not null || party.SuccessionAt is not { } at || game.Time < at)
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
        if (next.Target is not null || next.Alert > 0.0 || next.Cast is not null)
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
                squad.Take(member);
            }
            if (old.Members.Count == 0)
                party.Squads.Remove(old);
        }
        party.Squads.Add(squad);
        game.Say(next, SpeechTopic.Promoted);
    }
}
