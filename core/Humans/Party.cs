using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Core.Humans;

/// <summary>누가 무엇을 하러 올지. 떠나기 전에 정해진다.</summary>
/// <param name="Quarry">정해진 종을 사냥하러 오면 그 종</param>
/// <param name="Members">맨 앞이 리더다</param>
/// <param name="SkipsHall">던전 입구에서 줄을 서지 않고, 때가 되면 계단 앞에 나타나 바로 내려온다</param>
/// <param name="Concept">무리의 성격. 리더가 싸움에서 어떤 명령을 먼저 내리는지가 다르다</param>
public sealed record PartyPlan(
    string Name, MissionKind Mission, UnitDefinition? Quarry, IReadOnlyList<UnitDefinition> Members, bool HasLeader, bool SkipsHall = false,
    ConceptDefinition? Concept = null);

/// <summary>한 임무를 받아 함께 던전에 들어온 사람들.</summary>
public sealed class Party
{
    internal Party(int id, int wave, int line, PartyPlan plan, double goal, Briefing briefing)
    {
        Id = id;
        Wave = wave;
        Line = line;
        Plan = plan;
        Goal = goal;
        Briefing = briefing;
    }

    public int Id { get; }

    /// <summary>몇 번째 침공에 왔는지. 1부터 센다.</summary>
    public int Wave { get; }

    /// <summary>함께 온 파티들 가운데 던전 입구에서 몇 번째로 서 있는지. 맨 앞이 0이고, 앞 파티가 내려가면 하나씩 당겨진다.</summary>
    internal int Line { get; set; }

    public PartyPlan Plan { get; }
    public string Name => Plan.Name;
    public MissionKind Mission => Plan.Mission;
    public UnitDefinition? Quarry => Plan.Quarry;

    /// <summary>떠날 때 함께 받은 기록.</summary>
    public Briefing Briefing { get; }

    /// <summary>해내야 하는 양. 0이면 수를 세지 않는 임무다.</summary>
    public double Goal { get; }

    /// <summary>지금까지 해낸 양.</summary>
    public double Done { get; internal set; }

    public bool IsGoalMet => Goal > 0.0 && Done >= Goal;

    /// <summary>던전 입구에 나타난 사람 모두. 죽거나 나간 사람도 남아 있다.</summary>
    public List<Unit> Members { get; } = [];

    /// <summary>아직 던전에 있는 사람들.</summary>
    public IEnumerable<Unit> Present => Members.Where(m => m.IsAlive);

    /// <summary>이끄는 사람. 리더를 잃고 다음 리더가 나서기 전이거나 이끌 사람이 없으면 null이다.</summary>
    public Unit? Leader { get; internal set; }

    /// <summary>살아서 나간 사람의 수.</summary>
    public int Survivors { get; internal set; }

    /// <summary>아직 던전 입구에 나타나지 않은 사람들.</summary>
    internal Queue<UnitDefinition> Coming { get; } = [];

    internal List<Squad> Squads { get; } = [];

    /// <summary>이 파티가 처음 본 칸들. 여럿이 보아도 한 번만 센다.</summary>
    internal HashSet<int> Discovered { get; } = [];

    /// <summary>조사를 마친 시설의 종류. 떠날 때 받은 기록에서 시작한다.</summary>
    internal HashSet<string> Investigated { get; } = [];

    /// <summary>한 번이라도 풀어 본 함정의 종류. 떠날 때 받은 기록에서 시작한다.</summary>
    internal HashSet<string> Tackled { get; } = [];

    /// <summary>이번에 만나, 기록에서 보았다고 이미 말한 종.</summary>
    internal HashSet<string> Remembered { get; } = [];

    /// <summary>적을 보았다고 다시 외칠 수 있는 때.</summary>
    internal double NextShout { get; set; }

    /// <summary>1층으로 내려가도 되는 때. 침공이 시작되기 전에는 null이다.</summary>
    internal double? EntersAt { get; set; }

    /// <summary>던전의 방해로 약해진 채 오면 1보다 작다.</summary>
    internal double HealthScale { get; set; } = 1.0;

    internal double StartMorale { get; set; }

    /// <summary>쓰러뜨린 종과 그 수.</summary>
    internal Dictionary<UnitDefinition, int> Slain { get; } = [];

    /// <summary>다음 리더가 나설 수 있는 때. 리더를 잃지 않았거나 아직 아무도 모르면 null이다.</summary>
    internal double? SuccessionAt { get; set; }

    /// <summary>리더가 싸움에서 다음 명령을 내릴 수 있는 때. 리더가 바뀌어도 남은 시간은 그대로 이어진다.</summary>
    internal double NextDirective { get; set; }

    /// <summary>파티를 버리고 달아났지만 아직 아무도 그 사실을 모르는 리더.</summary>
    internal Unit? Deserter { get; set; }

    internal bool HasReported { get; set; }

    /// <summary>한 명이라도 남았거나 들어올 사람이 있는지.</summary>
    internal bool IsActive => Coming.Count > 0 || Members.Any(m => m.IsAlive);

    /// <summary>아직 내려갈 차례를 기다리는지.</summary>
    internal bool IsInLine => Coming.Count > 0 || Squads.Any(s => s is { Stage: SquadStage.Gather, Room.IsHall: true });

    /// <summary>
    /// 아직 쳐들어오는 중인지. 볼일을 마치고 계단을 올라간 사람은 세지 않는다. 점령 파티는 모두 내려오고 나면 눌러앉은 것으로 친다.
    /// </summary>
    internal bool IsRaiding => IsInLine || Members.Any(m => m.IsAlive && (m.Room.IsHall ? !m.Mind!.IsHomebound : Mission != MissionKind.Occupy));
}

/// <summary>무리가 지금 함께 하는 일.</summary>
public enum SquadStage
{
    /// <summary>방 안에서 저마다 할 일을 한다</summary>
    Act,

    /// <summary>다음 문 앞에 모인다. 던전 입구에서는 계단을 보고 줄을 선다</summary>
    Gather,

    /// <summary>모인 자리에서 쉰다</summary>
    Rest,

    /// <summary>문을 부순다</summary>
    Breach,

    /// <summary>볼일을 마치고 나간다. 적을 만나면 싸운다</summary>
    Leave,

    /// <summary>싸움을 버리고 물러난다</summary>
    Withdraw,
}

/// <summary>한 리더를 따라 함께 움직이는 사람들. 리더가 없으면 한 명이 한 무리다.</summary>
public sealed class Squad
{
    internal Squad(Party party, Unit? leader, Room room)
    {
        Party = party;
        Leader = leader;
        Room = room;
    }

    public Party Party { get; }
    public Unit? Leader { get; }
    public List<Unit> Members { get; } = [];
    public SquadStage Stage { get; internal set; }

    /// <summary>지금 일하는 방. 문을 지나기 시작하면 다음 방으로 바뀐다.</summary>
    public Room Room { get; internal set; }

    /// <summary>다음에 지날 문.</summary>
    public Door? Door { get; internal set; }

    /// <summary>길을 정하고 앞장서는 사람.</summary>
    internal Unit Scout => Leader ?? Members[0];

    /// <summary>지금 하는 일을 시작하고 흐른 시간(초). 싸우는 동안에는 멈춘다.</summary>
    internal double Elapsed { get; set; }

    /// <summary>모이는 데 줄 시간(초).</summary>
    internal double Patience { get; set; }

    /// <summary>이미 한 번 쉰 방들.</summary>
    internal HashSet<Room> Rested { get; } = [];

    /// <summary>이번에 볼일을 마친 방들.</summary>
    internal HashSet<Room> Visited { get; } = [];

    /// <summary>뚫지 못해 그만둔 문들.</summary>
    internal HashSet<Door> Abandoned { get; } = [];

    /// <summary>리더가 코어를 살펴보고 부수기로 했는지.</summary>
    internal bool KnowsCore { get; set; }

    /// <summary>지금 방에서 무엇을 할지 리더가 이미 외쳤는지.</summary>
    internal bool HasCalled { get; set; }

    /// <summary>지금 치르는 싸움. 리더가 없거나 싸우지 않으면 null이다.</summary>
    internal Battle? Battle { get; set; }

    /// <summary>이 무리에 들어온다.</summary>
    internal void Take(Unit unit)
    {
        Members.Add(unit);
        unit.Mind!.Squad = this;
    }

    /// <summary>한 사람이라도 지형을 아는 칸인지.</summary>
    internal bool HasSeen(int cell)
    {
        foreach (var member in Members)
        {
            if (member.Mind!.HasSeen(cell))
                return true;
        }
        return false;
    }
}
