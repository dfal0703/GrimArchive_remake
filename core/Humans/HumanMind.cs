using System.Collections;
using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Core.Humans;

/// <summary>혼자 하는 일. 집결하거나 싸우면 그만둔다.</summary>
public abstract record Chore;

/// <summary>못 본 곳이 보이는 자리로 간다.</summary>
public sealed record LookChore(Cell From) : Chore;

/// <summary>처음 보는 시설을 살핀다.</summary>
public sealed record InvestigateChore(Structure Structure) : Chore
{
    public double Done { get; set; }
}

/// <summary>물건을 집는다.</summary>
public sealed record PickUpChore(Item Item) : Chore
{
    public double Done { get; set; }
}

/// <summary>시설을 부숴 조각을 얻는다.</summary>
public sealed record BreakChore(Structure Structure) : Chore;

/// <summary>한 사람의 기억. 스스로 본 것과 동료에게 들은 것만 안다.</summary>
public sealed class HumanMind
{
    private readonly Dungeon _dungeon;
    private readonly Dictionary<Cell, (string? Trap, double Time)> _traps = [];
    private readonly Dictionary<int, (double Time, HashSet<UnitDefinition> Monsters)> _rooms = [];
    private readonly HashSet<Experience> _experiences = [];

    internal HumanMind(Dungeon dungeon, Party party, Briefing briefing, double now)
    {
        _dungeon = dungeon;
        Party = party;
        Briefing = briefing;
        Seen = new BitArray(briefing.Seen);
        foreach (var (cell, trap) in briefing.Traps)
            _traps[cell] = (trap, double.NegativeInfinity);
        StartedAt = now;
    }

    public Party Party { get; }

    /// <summary>떠날 때 받은 기록.</summary>
    public Briefing Briefing { get; }

    public double StartedAt { get; }

    /// <summary>지형을 아는 칸.</summary>
    internal BitArray Seen { get; }

    internal IReadOnlyDictionary<Cell, (string? Trap, double Time)> TrapNotes => _traps;

    internal IReadOnlyDictionary<int, (double Time, HashSet<UnitDefinition> Monsters)> RoomNotes => _rooms;

    internal IReadOnlyCollection<Experience> Experiences => _experiences;

    /// <summary>지나쳐 버린 함정. 다시 눈에 들어올 때까지는 거기 있는 줄 모른다.</summary>
    internal HashSet<Structure> Overlooked { get; } = [];

    /// <summary>지금 혼자 하는 일.</summary>
    public Chore? Chore { get; internal set; }

    /// <summary>다가서거나 닿지 못해 이번 방에서는 그만둔 것들.</summary>
    internal HashSet<object> GivenUp { get; } = [];

    /// <summary>던전에 들어와 겪은 가장 낮은 체력 비율.</summary>
    internal double LowestHealth { get; set; } = 1.0;

    /// <summary>낮은 체력으로 버틴 시간(초).</summary>
    internal double DreadSeconds { get; set; }

    /// <summary>공황에 빠진 뒤로 더 잃은 정신력. 5가 쌓일 때마다 달아날지 정해진다.</summary>
    internal double PanicLoss { get; set; }

    /// <summary>다음에 달아날 확률(%).</summary>
    internal double FleeChance { get; set; } = 50.0;

    /// <summary>파티를 버리고 달아나는 중인지. 한번 달아나기 시작하면 돌이키지 않는다.</summary>
    public bool IsFleeing { get; internal set; }

    /// <summary>리더 없이 크게 다쳐 혼자 나가는 중인지.</summary>
    public bool IsWithdrawing { get; internal set; }

    /// <summary>쓰러지거나 달아난 것을 이미 아는 동료.</summary>
    internal HashSet<Unit> Mourned { get; } = [];

    /// <summary>나간 뒤에는 파티와 함께 움직이지 않는다.</summary>
    public bool IsAlone => IsFleeing || IsWithdrawing;

    /// <summary>문을 지나갈 차례가 된 때. 차례가 오지 않았으면 null이다.</summary>
    internal double? EnterAt { get; set; }

    /// <summary>모이거나 들어갈 때 맡은 자리.</summary>
    internal Cell? Slot { get; set; }

    /// <summary>같은 말을 되풀이하지 않게, 말한 때를 적어 둔다.</summary>
    internal Dictionary<SpeechTopic, double> Spoken { get; } = [];

    public bool HasSeen(int cell) => Seen[cell];

    /// <summary>함정이 있다고 아는 칸인지.</summary>
    public bool KnowsTrapAt(Cell cell) => _traps.TryGetValue(cell, out var note) && note.Trap is not null;

    /// <summary>그 칸을 보았다. 처음 본 칸이면 참이다.</summary>
    internal bool See(int cell)
    {
        if (Seen[cell])
            return false;
        Seen[cell] = true;
        return true;
    }

    /// <summary>그 칸에 함정이 있거나(이름) 없다는(null) 것을 확인했다.</summary>
    internal void NoteTrap(Cell cell, string? trap, double time) => _traps[cell] = (trap, time);

    internal void NoteMonster(Room room, UnitDefinition monster, double time)
    {
        if (!_rooms.TryGetValue(room.Index, out var note))
            note = (time, []);
        note.Monsters.Add(monster);
        _rooms[room.Index] = (time, note.Monsters);
    }

    internal void NoteRoom(Room room, double time)
    {
        if (!_rooms.ContainsKey(room.Index))
            _rooms[room.Index] = (time, []);
    }

    internal void Note(Experience experience) => _experiences.Add(experience);

    /// <summary>동료가 아는 지형과 함정과 겪은 일을 전해 듣는다.</summary>
    internal void Hear(HumanMind other)
    {
        Seen.Or(other.Seen);
        foreach (var (cell, note) in other._traps)
        {
            if (!_traps.TryGetValue(cell, out var known) || known.Time < note.Time)
                _traps[cell] = note;
        }
        foreach (var (room, note) in other._rooms)
        {
            if (!_rooms.TryGetValue(room, out var known) || known.Time < note.Time)
                _rooms[room] = (note.Time, [.. note.Monsters]);
        }
        foreach (var experience in other._experiences)
        {
            if (experience.Witness != Witness.Told)
                _experiences.Add(experience with { Witness = Witness.Told });
        }
    }

    /// <summary>아는 문. 한 칸이라도 보았으면 안다.</summary>
    public bool Knows(Door door)
    {
        foreach (var cell in door.Area.Cells())
        {
            if (Seen[_dungeon.Index(cell)])
                return true;
        }
        return false;
    }
}
