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

/// <summary>유물을 제자리에서 뜯어낸다.</summary>
public sealed record TakeRelicChore(Structure Relic) : Chore
{
    public double Done { get; set; }
}

/// <summary>알아본 함정을 푼다.</summary>
public sealed record DisarmChore(Structure Trap) : Chore
{
    public double Done { get; set; }
}

/// <summary>함정 앞에서 풀 사람의 답을 듣고, 그 사람이 올 때까지 기다린다.</summary>
public sealed record AwaitChore(Structure Trap) : Chore
{
    /// <summary>언제까지 기다리는지.</summary>
    internal double Until { get; set; }

    /// <summary>풀러 오기로 한 사람.</summary>
    internal Unit? Worker { get; set; }

    /// <summary>함정을 찾았다는 말을 들은 사람들. 찾은 사람도 든다. 오기로 하고 늦은 사람은 빠진다.</summary>
    internal List<Unit> Heard { get; init; } = [];
}

/// <summary>한 사람의 기억. 스스로 본 것과 동료에게 들은 것만 안다.</summary>
public sealed class HumanMind
{
    private readonly Dungeon _dungeon;
    private readonly Dictionary<int, (double Time, HashSet<Unit> Monsters)> _rooms = [];
    private readonly HashSet<Experience> _experiences = [];

    internal HumanMind(Dungeon dungeon, Party party, Briefing briefing)
    {
        _dungeon = dungeon;
        Party = party;
        Briefing = briefing;
        Seen = new BitArray(briefing.Seen);
        foreach (var (cell, trap) in briefing.Traps)
            Traps.Note(cell, trap, double.NegativeInfinity);
        foreach (var (corner, structure) in briefing.Buildings)
            Buildings.Note(corner, structure, double.NegativeInfinity);
    }

    public Party Party { get; }

    /// <summary>지금 함께 움직이는 무리. 리더가 없으면 혼자다.</summary>
    public Squad Squad { get; internal set; } = null!;

    /// <summary>떠날 때 받은 기록.</summary>
    public Briefing Briefing { get; }

    /// <summary>지형을 아는 칸.</summary>
    internal BitArray Seen { get; }

    /// <summary>함정이 있다고 아는 칸.</summary>
    internal SiteNotes Traps { get; } = new();

    /// <summary>시설이 있다고 아는 자리. 시설의 왼쪽 위 칸으로 적는다.</summary>
    internal SiteNotes Buildings { get; } = new();

    internal IReadOnlyDictionary<int, (double Time, HashSet<Unit> Monsters)> RoomNotes => _rooms;

    internal IReadOnlyCollection<Experience> Experiences => _experiences;

    /// <summary>바닥에서 본 물건들.</summary>
    internal HashSet<Item> Items { get; } = [];

    /// <summary>본 시설들.</summary>
    internal HashSet<Structure> Structures { get; } = [];

    /// <summary>싸우느라 내려놓아, 싸움이 끝나면 다시 들 물건들.</summary>
    internal HashSet<Item> Dropped { get; } = [];

    /// <summary>지금 혼자 하는 일.</summary>
    public Chore? Chore { get; internal set; }

    /// <summary>길을 막아서 먼저 치우기로 한 함정을 두고 하는 일. 마치면 하던 일로 돌아간다.</summary>
    internal Chore? Barrier { get; set; }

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

    /// <summary>싸우지 않고 걸을 때의 배율. 지도에 적힌 길이라 빨라진다.</summary>
    internal double WalkHaste => 1.0 + Briefing.Perks.Haste;

    /// <summary>던전 밖으로 나가는 길인지.</summary>
    internal bool IsHomebound => IsAlone || Squad.Stage is SquadStage.Leave or SquadStage.Withdraw;

    /// <summary>함께 치라고 명령받은 적. 그만 따르기로 했으면 null이다.</summary>
    internal FocusOrder? Focus { get; set; }

    /// <summary>마지막으로 받은 강공격, 제압, 보호 명령.</summary>
    internal Directive? Directive { get; set; }

    /// <summary>지금 따르는 강공격, 제압, 보호 명령. 시간이 지났거나, 명령한 리더를 잃었거나, 물러나는 중이면 null이다.</summary>
    public Directive? DirectiveAt(double time) =>
        Directive is { } directive && time < directive.Until && IsUnder(directive.By) ? directive : null;

    /// <summary>지금 따르는 명령 모두.</summary>
    public IEnumerable<DirectiveKind> DirectivesAt(double time)
    {
        if (FocusOn(Squad) is not null)
            yield return DirectiveKind.Focus;
        if (DirectiveAt(time) is { } directive)
            yield return directive.Kind;
    }

    /// <summary>그 무리의 리더가 함께 치라고 해서 지금 따르고 있는 적.</summary>
    internal Unit? FocusOn(Squad squad) => Focus is { } focus && focus.By == squad && IsUnder(squad) ? focus.Target : null;

    private bool IsUnder(Squad squad) => Squad == squad && squad.Stage != SquadStage.Withdraw;

    /// <summary>문을 지나갈 차례가 된 때. 차례가 오지 않았으면 null이다.</summary>
    internal double? EnterAt { get; set; }

    /// <summary>모이거나 들어갈 때 맡은 자리.</summary>
    internal Cell? Slot { get; set; }

    /// <summary>다음에 동료에게 아는 것을 전할 때.</summary>
    internal double NextTalk { get; set; }

    /// <summary>이때까지는 들려오는 소리를 흘려듣는다.</summary>
    internal double NextListen { get; set; }

    /// <summary>못 본 곳을 보러 갔는데도 보이지 않은 채 흐른 시간(초).</summary>
    internal double Peering { get; set; }

    public bool HasSeen(int cell) => Seen[cell];

    /// <summary>그 칸을 보았다. 처음 본 칸이면 참이다.</summary>
    internal bool See(int cell)
    {
        if (Seen[cell])
            return false;
        Seen[cell] = true;
        return true;
    }

    internal void NoteMonster(Room room, Unit monster, double time)
    {
        if (!_rooms.TryGetValue(room.Index, out var note))
            note = (time, []);
        note.Monsters.Add(monster);
        _rooms[room.Index] = (time, note.Monsters);
    }

    /// <summary>방을 다 둘러보았다. 거기 있던 몬스터가 이제 없으면 없다고 적는다.</summary>
    internal void NoteRoom(Room room, IEnumerable<Unit> monsters, double time) => _rooms[room.Index] = (time, [.. monsters]);

    /// <summary>쓰러지는 것을 보았다.</summary>
    internal void NoteSlain(Unit monster, double time)
    {
        foreach (int room in _rooms.Keys.ToList())
        {
            if (_rooms[room].Monsters.Remove(monster))
                _rooms[room] = (time, _rooms[room].Monsters);
        }
    }

    /// <summary>그 방에 있다고 아는 몬스터들. 던전에서 본 적이 없으면 떠날 때 받은 기록을 본다.</summary>
    internal IEnumerable<UnitDefinition> MonstersIn(Room room) => _rooms.TryGetValue(room.Index, out var note)
        ? note.Monsters.Select(m => m.Definition)
        : Briefing.MonstersIn(room);

    internal void Note(Experience experience) => _experiences.Add(experience);

    /// <summary>동료가 아는 지형과 함정과 겪은 일을 전해 듣는다.</summary>
    internal void Hear(HumanMind other)
    {
        Seen.Or(other.Seen);
        Traps.Merge(other.Traps);
        Buildings.Merge(other.Buildings);
        foreach (var (room, note) in other._rooms)
        {
            if (!_rooms.TryGetValue(room, out var known) || known.Time < note.Time)
                _rooms[room] = (note.Time, [.. note.Monsters]);
        }
        Items.UnionWith(other.Items);
        Structures.UnionWith(other.Structures);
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
