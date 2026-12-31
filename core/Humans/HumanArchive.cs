using System.Collections;
using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Core.Humans;

/// <summary>한 종을 얼마나 알면 무엇을 할 수 있는지.</summary>
public enum Insight
{
    /// <summary>맡은 역할과 공격 거리</summary>
    Role = 20,

    /// <summary>남은 체력</summary>
    Health = 30,

    /// <summary>약점에 맞는 기술</summary>
    Weakness = 40,

    /// <summary>그 종에 맞춘 장비</summary>
    Gear = 60,

    /// <summary>그 종에 맞춘 병종</summary>
    Counter = 80,
}

/// <summary>던전으로 떠나는 파티가 받아 가는 기록. 떠난 뒤에는 새 보고가 와도 바뀌지 않는다.</summary>
public sealed class Briefing(
    BitArray seen,
    IReadOnlyDictionary<Cell, string> traps,
    IReadOnlyDictionary<Cell, string> buildings,
    IReadOnlyDictionary<int, IReadOnlyList<UnitDefinition>> monsters,
    IReadOnlyDictionary<string, double> understanding,
    IReadOnlyDictionary<string, double> danger,
    IReadOnlySet<string> investigated,
    ScoutPerks perks)
{
    /// <summary>지형을 아는 칸.</summary>
    public BitArray Seen { get; } = seen;

    /// <summary>함정이 있다고 알려진 칸과 그 종류.</summary>
    public IReadOnlyDictionary<Cell, string> Traps { get; } = traps;

    /// <summary>시설이 있다고 알려진 자리(왼쪽 위 칸)와 그 종류.</summary>
    public IReadOnlyDictionary<Cell, string> Buildings { get; } = buildings;

    /// <summary>이미 조사한 시설의 종류.</summary>
    public IReadOnlySet<string> Investigated { get; } = investigated;

    /// <summary>탐색에 거듭 성공해 익힌 것들.</summary>
    public ScoutPerks Perks { get; } = perks;

    /// <summary>그 방에서 보고된 몬스터.</summary>
    public IReadOnlyList<UnitDefinition> MonstersIn(Room room) => monsters.GetValueOrDefault(room.Index) ?? [];

    public double UnderstandingOf(string subject) => understanding.GetValueOrDefault(subject);

    public bool Knows(UnitDefinition unit, Insight insight) => UnderstandingOf(unit.Id) >= (double)insight;

    public double DangerOf(UnitDefinition unit) => Math.Max(3.0, unit.Danger + danger.GetValueOrDefault(unit.Id));
}

/// <summary>
/// 던전 밖의 인류가 함께 쌓는 기록. 살아서 나간 사람이 전한 것만 담긴다.
/// </summary>
public sealed class HumanArchive
{
    private const double MostUnderstanding = 100.0;

    /// <summary>야전도감의 기본 설명, 2단계, 3단계 글이 열리는 이해도.</summary>
    private static readonly double[] PageThresholds = [20.0, 40.0, 60.0];

    private readonly Dungeon _dungeon;
    private readonly double _learningScale;
    private readonly BitArray _seen;
    // 없다고 확인한 자리도 본 때와 함께 남긴다. 지워 버리면 그보다 먼저 본 말이 뒤늦게 도착해 되살린다.
    private readonly Dictionary<Cell, (string? Trap, double Time)> _traps = [];
    private readonly Dictionary<Cell, (string? Structure, double Time)> _buildings = [];
    private readonly Dictionary<string, double> _understanding = [];
    private readonly Dictionary<string, double> _danger = [];
    private readonly HashSet<string> _investigated = [];
    private readonly HashSet<string> _registered = [];
    private readonly HashSet<string> _named = [];
    private readonly Dictionary<string, int> _pages = [];
    private readonly Dictionary<int, (double Time, IReadOnlyList<UnitDefinition> Monsters)> _sightings = [];
    private readonly Dictionary<(long, ExperienceKind, string), Reported> _reported = [];
    private readonly Dictionary<MissionKind, int> _successes = [];
    private readonly Dictionary<Unit, double> _corpses = [];

    internal HumanArchive(Dungeon dungeon, double learningScale)
    {
        _dungeon = dungeon;
        _learningScale = learningScale;
        _seen = new BitArray(dungeon.Width * dungeon.Height);
        // 던전 입구는 누구나 드나들어 처음부터 안다.
        foreach (var cell in dungeon.Hall.Area.Cells())
            _seen[dungeon.Index(cell)] = true;
    }

    /// <summary>한 가지 일에 대해 지금까지 들어온 말과, 그것으로 이미 바꾼 값.</summary>
    private sealed class Reported
    {
        public HashSet<Witness> Witnesses { get; } = [];
        public double Understanding { get; set; }
        public double Danger { get; set; }
    }

    /// <summary>전멸한 파티 때문에 오른 위험도.</summary>
    public double WipeDanger { get; private set; }

    public bool HasSeen(int cell) => _seen[cell];

    public IEnumerable<KeyValuePair<Cell, string>> Traps => Standing(_traps);

    /// <summary>보고된 시설. 왼쪽 위 칸과 시설의 id다. 지금 그 자리에 정말 있는지는 알 수 없다.</summary>
    public IEnumerable<KeyValuePair<Cell, string>> Buildings => Standing(_buildings);

    public double UnderstandingOf(string subject) => _understanding.GetValueOrDefault(subject);

    public bool Knows(UnitDefinition unit, Insight insight) => UnderstandingOf(unit.Id) >= (double)insight;

    public double DangerOf(UnitDefinition unit) => Math.Max(unit.Boss ? 10.0 : 3.0, unit.Danger + _danger.GetValueOrDefault(unit.Id));

    /// <summary>그 방에서 마지막으로 보고된 몬스터.</summary>
    public IReadOnlyList<UnitDefinition> SeenIn(Room room) => _sightings.GetValueOrDefault(room.Index).Monsters ?? [];

    /// <summary>야전도감에 생김새가 실렸는지. 본 사람이 살아서 돌아와야 한다.</summary>
    /// <param name="subject">유닛이나 시설의 id</param>
    public bool IsRegistered(string subject) => _registered.Contains(subject);

    /// <summary>야전도감에 이름이 실렸는지. 쓰러뜨리거나 부수거나 걸려 본 일이 전해져야 한다.</summary>
    public bool IsNamed(string subject) => _named.Contains(subject);

    /// <summary>야전도감의 글이 열린 단계(0~3). 이해도가 내려가도 한 번 연 글은 다시 잠기지 않는다.</summary>
    public int PagesOf(string subject) => _registered.Contains(subject) ? _pages.GetValueOrDefault(subject) : 0;

    /// <summary>그 방의 지형이 알려진 비율(0~1).</summary>
    public double KnownRatio(Room room)
    {
        int known = 0;
        foreach (var cell in room.Area.Cells())
        {
            if (_seen[_dungeon.Index(cell)])
                known++;
        }
        return (double)known / (room.Area.Width * room.Area.Height);
    }

    /// <summary>인류가 생각하는 던전의 위험도. 이 값으로 다음에 보낼 파티의 수를 정한다.</summary>
    public double DungeonDanger
    {
        get
        {
            double danger = WipeDanger;
            foreach (var room in _dungeon.Rooms)
            {
                if (room.IsHall)
                    continue;
                double known = KnownRatio(room);
                double unknown = room.IsCoreRoom ? 70.0 : 20.0;
                danger += known <= 0.0 ? unknown : known < 0.95 ? unknown / 2.0 : 0.0;
                danger += SeenIn(room).Sum(DangerOf);
            }
            return danger;
        }
    }

    /// <summary>그 임무를 지금까지 성공한 횟수. 거듭할수록 목표가 커진다.</summary>
    public int Successes(MissionKind mission) => _successes.GetValueOrDefault(mission);

    internal void NoteSuccess(MissionKind mission) => _successes[mission] = Successes(mission) + 1;

    /// <summary>떠나는 파티에게 줄 지금까지의 기록.</summary>
    public Briefing Brief() => new(
        new BitArray(_seen),
        new Dictionary<Cell, string>(Traps),
        new Dictionary<Cell, string>(Buildings),
        _sightings.ToDictionary(s => s.Key, s => s.Value.Monsters),
        new Dictionary<string, double>(_understanding),
        new Dictionary<string, double>(_danger),
        new HashSet<string>(_investigated),
        MissionMath.PerksOf(Successes(MissionKind.Explore)));

    /// <summary>살아 나온 한 사람의 말을 받아 적는다.</summary>
    internal void Receive(HumanMind mind)
    {
        _seen.Or(mind.Seen);
        Merge(_traps, mind.TrapNotes);
        Merge(_buildings, mind.BuildingNotes);
        _registered.UnionWith(mind.TrapNotes.Values.Select(note => note.Trap).OfType<string>());
        foreach (var (room, sighting) in mind.RoomNotes)
        {
            if (!_sightings.TryGetValue(room, out var known) || known.Time < sighting.Time)
                _sightings[room] = (sighting.Time, [.. sighting.Monsters.Select(m => m.Definition)]);
            foreach (var monster in sighting.Monsters)
                _registered.Add(monster.Definition.Id);
        }
        foreach (var experience in mind.Experiences)
            Receive(experience);
    }

    /// <summary>같은 자리를 두고 말이 다르면 나중에 본 쪽을 믿는다.</summary>
    private static void Merge(Dictionary<Cell, (string? Name, double Time)> known, IReadOnlyDictionary<Cell, (string? Name, double Time)> told)
    {
        foreach (var (cell, note) in told)
        {
            if (!known.TryGetValue(cell, out var before) || before.Time < note.Time)
                known[cell] = note;
        }
    }

    /// <summary>지금도 있다고 아는 것만.</summary>
    private static IEnumerable<KeyValuePair<Cell, string>> Standing(Dictionary<Cell, (string? Name, double Time)> known)
    {
        foreach (var (cell, note) in known)
        {
            if (note.Name is { } name)
                yield return KeyValuePair.Create(cell, name);
        }
    }

    private void Receive(Experience experience)
    {
        if (experience.Kind == ExperienceKind.Investigated)
        {
            if (!_investigated.Add(experience.Subject))
                return;
        }
        if (experience.Kind is not ExperienceKind.HumanKilled)
            _registered.Add(experience.Subject);
        if (experience.Kind is ExperienceKind.MonsterKilled or ExperienceKind.TowerBroken or ExperienceKind.TrapHit or ExperienceKind.Investigated)
            _named.Add(experience.Subject);
        var key = (experience.Incident, experience.Kind, experience.Subject);
        if (!_reported.TryGetValue(key, out var reported))
            _reported[key] = reported = new Reported();
        if (!reported.Witnesses.Add(experience.Witness))
            return;
        var (understanding, danger) = ExperienceMath.Combine(experience.Kind, reported.Witnesses);
        double scale = experience.Kind == ExperienceKind.Investigated ? 1.0 : _learningScale;
        Learn(experience.Subject, (understanding - reported.Understanding) * scale);
        _danger[experience.Subject] = _danger.GetValueOrDefault(experience.Subject) + danger - reported.Danger;
        reported.Understanding = understanding;
        reported.Danger = danger;
    }

    /// <summary>그만큼 더 알게 된다.</summary>
    internal void Learn(string subject, double understanding)
    {
        double now = Math.Clamp(UnderstandingOf(subject) + understanding, 0.0, MostUnderstanding);
        _understanding[subject] = now;
        int page = PageThresholds.Count(threshold => now >= threshold);
        _pages[subject] = Math.Max(_pages.GetValueOrDefault(subject), page);
    }

    /// <summary>
    /// 몬스터의 시체를 가져와 살펴본다. 한 구의 일부만 가져오면 절반, 다 모으면 온전히 알게 된다.
    /// </summary>
    internal void StudyCorpse(Item corpse)
    {
        if (corpse is not { Of: { } kind, Body: { } body } || corpse.Side == Side.Human)
            return;
        double before = _corpses.GetValueOrDefault(body);
        double after = Math.Min(1.0, before + corpse.Share);
        _corpses[body] = after;
        static double Worth(double share) => share <= 0.0 ? 0.0 : share >= 1.0 - 1e-6 ? 1.0 : 0.5;
        Learn(kind.Id, (Worth(after) - Worth(before)) * _learningScale);
    }

    /// <summary>한 사람도 돌아오지 못했다. 무엇이 있는지는 몰라도 위험하다는 것은 안다.</summary>
    internal void NoteWipe(double danger) => WipeDanger += danger;
}
