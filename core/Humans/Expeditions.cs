using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Core.Humans;

/// <summary>던전을 오가는 파티들. 던전 입구에 줄을 세우고, 들여보내고, 나가는 사람이 가져온 것과 임무의 성과를 기록한다.</summary>
public sealed class Expeditions
{
    /// <summary>리더가 상황을 다시 살피는 간격(초).</summary>
    private const double Interval = 0.2;

    /// <summary>던전 입구에서 앞줄과 뒷줄 사이의 거리(칸).</summary>
    private const int RowGap = 2;

    /// <summary>던전 입구에서 앞 파티와 뒤 파티 사이의 거리(칸).</summary>
    private const int LineGap = 5;

    /// <summary>시설의 조각 하나를 가져가 알게 되는 이해도.</summary>
    private const double SalvageLesson = 10.0;

    private readonly Game _game;
    private readonly LeaderBrain _leaders;
    private readonly Captain _captain;
    private readonly List<Party> _parties = [];
    private double _next;

    internal Expeditions(Game game)
    {
        _game = game;
        _leaders = new LeaderBrain(game);
        _captain = new Captain(game);
    }

    /// <summary>던전에 있거나 던전 입구에 온 파티들.</summary>
    public IReadOnlyList<Party> Parties => _parties;

    /// <summary>어느 파티가 함께 치기로 한 적인지.</summary>
    public bool IsMarked(Unit unit) => _parties.Any(p => p.Squads.Any(s => s.Battle?.Focus == unit));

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
        party.Tackled.UnionWith(party.Briefing.Tackled);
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
        _game.Units.Refresh(unit);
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
            _game.Succession.Step(party);
            foreach (var squad in party.Squads.ToList())
            {
                _leaders.Lead(squad, Interval);
                _captain.Command(squad);
            }
            if (!party.IsActive)
            {
                _parties.RemoveAt(i--);
                if (party.Survivors == 0)
                    _game.Archive.NoteWipe(Tuning.WipeDanger);
            }
        }
    }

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
            if (_game.Dungeon.NearestFree(start, kind.Size, hall) is not { } cell)
                return;
            party.Coming.Dequeue();
            var unit = _game.Units.Spawn(kind, Side.Human, cell, Facing.East);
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
            party.Squads[^1].Take(unit);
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
        foreach (var row in Enumerable.Range(0, members.Count).GroupBy(i => members[i].IsRanged))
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
        _game.Units.Vanish(unit);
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

    /// <summary>임무를 마친 파티가 처음 돌아왔다. 다음 침공은 그 경험을 갖고 온다.</summary>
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

    /// <summary>몬스터를 쓰러뜨렸다. 본 사람이 기억하고, 임무의 몫으로 센다.</summary>
    internal void OnKill(Unit killer, Unit victim)
    {
        if (victim.Definition.Structure)
            return;
        var party = killer.Mind!.Party;
        _game.Scouting.Record(ExperienceKind.MonsterKilled, victim.Definition.Id, killer, victim.At);
        foreach (var unit in _game.Units)
        {
            if (unit is { IsHuman: true, IsPresent: true, Mind: { } mind } && (unit == killer || _game.Senses.CanWitness(unit, victim.At)))
                mind.NoteSlain(victim, _game.Time);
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
}
