using System.Numerics;
using Grim.Core.Combat;
using Grim.Core.Humans;
using Grim.Core.World;

namespace Grim.Core.Units;

/// <summary>던전 안을 돌아다니는 몸 하나.</summary>
public sealed class Unit
{
    /// <summary>마지막으로 때리거나 맞은 지 이만큼까지는 싸우는 중으로 본다(초).</summary>
    private const double FightSeconds = 3.0;

    private readonly List<Status> _statuses = [];

    internal Unit(int id, UnitDefinition definition, Side side, Cell at, Facing facing, Room room)
    {
        Id = id;
        Definition = definition;
        Side = side;
        At = at;
        Facing = facing;
        Room = room;
        Station = room;
        Base = UnitStats.Of(definition.Stats);
        Stats = Base;
        Health = Base.MaxHealth;
        Mana = Base.MaxMana;
        Cooldowns = new double[definition.Skills.Count];
        Shells = (int)(definition.Trait(TraitKind.NestedShells)?.Value ?? 1.0);
    }

    public int Id { get; }
    public UnitDefinition Definition { get; }
    public string Name => Definition.Name;
    public Side Side { get; internal set; }

    // 자리

    /// <summary>몸의 왼쪽 위 칸.</summary>
    public Cell At { get; internal set; }

    public CellRect Body => BodyAt(At);

    /// <summary>몸의 왼쪽 위가 그 칸에 오면 차지할 칸들.</summary>
    public CellRect BodyAt(Cell cell) => new(cell, Definition.Size);

    /// <summary>걸음을 떼는 중이면 곧 디딜 칸, 아니면 선 칸.</summary>
    internal Cell Footing => Walk.IsStepping ? Walk.Next : At;

    /// <summary>지금 낼 수 있는 걸음의 빠르기(칸/초).</summary>
    internal double Pace => Math.Max(0.1, Stats.MoveSpeed * Walk.Haste);

    /// <summary>둘러보는 눈이 있는 칸.</summary>
    public Cell Eye => new(At.X + Definition.Size.Width / 2, At.Y + Definition.Size.Height / 2);

    public Facing Facing { get; internal set; }
    public Walk Walk { get; } = new();

    /// <summary>있는 방. 문턱을 지나는 동안에는 방금 나온 방이다.</summary>
    public Room Room { get; internal set; }

    /// <summary>
    /// 머무는 방. 정원은 이 방의 것을 쓴다. 옮겨 가라는 명령을 받으면 떠나기 전에 바뀌고, 잠깐 일하러 다녀오는 동안에는 그대로다.
    /// 플레이어의 명령을 따르는 유닛에게만 뜻이 있다.
    /// </summary>
    public Room Station { get; internal set; }

    /// <summary>맡은 일도 없이 머무는 방 밖에 있는지.</summary>
    internal bool IsAstray => IsCommandable && Order is null && Room != Station;

    /// <summary>시설 안에 들어가 일하고 있으면 그 시설. 모습이 보이지 않고 맞지도 않는다.</summary>
    public Structure? Inside { get; internal set; }

    /// <summary>걸음을 부드럽게 이은 몸 한가운데의 자리(칸).</summary>
    public Vector2 Position
    {
        get
        {
            var here = Body.Center;
            if (Walk.Slide is { } start)
                return Vector2.Lerp(start, here, (float)Math.Clamp(Walk.SlideElapsed / Walk.SlideSeconds, 0.0, 1.0));
            if (Walk.From is not { } from)
                return here;
            var behind = BodyAt(from).Center;
            var ahead = BodyAt(Walk.Next).Center;
            return Vector2.Lerp(behind, ahead, (float)Walk.Progress);
        }
    }

    /// <summary>그 방향으로 돌아선다. 방향이랄 것이 없으면 보던 쪽을 그대로 본다.</summary>
    internal void Turn(Vector2 way) => Facing = Facings.Of(way) ?? Facing;

    /// <summary>그곳을 바라본다.</summary>
    internal void Face(Vector2 point) => Turn(point - Position);

    // 몸 상태

    /// <summary>연구와 성장까지 더한 능력치. 잠깐 걸리는 상태는 들어 있지 않다.</summary>
    public UnitStats Base { get; internal set; }

    /// <summary>걸린 상태까지 모두 적용한 지금의 능력치.</summary>
    public UnitStats Stats { get; internal set; }

    public double Health { get; internal set; }
    public double HealthRatio => Health / Base.MaxHealth;
    public double Mana { get; internal set; }

    /// <summary>남은 보호막.</summary>
    public double Shield { get; internal set; }

    public double ShieldSeconds { get; internal set; }

    /// <summary>남은 겹. 겹이 하나면 보통 몸이다.</summary>
    public int Shells { get; internal set; }

    /// <summary>언제까지만 있는 소환수면 남은 시간(초). 아니면 null이다.</summary>
    public double? Lifetime { get; internal set; }

    /// <summary>불러낸 유닛. 이 유닛이 죽으면 함께 사라진다.</summary>
    public Unit? Summoner { get; internal init; }

    /// <summary>방어 건물의 몸이면 그 건물.</summary>
    public Structure? Tower { get; internal init; }

    /// <summary>연구한 방해로 약해진 채 온 침입자의 최대 체력 배율.</summary>
    internal double HealthScale { get; set; } = 1.0;

    /// <summary>던전을 떠났거나 소환이 끝나 사라졌는지.</summary>
    public bool IsGone { get; internal set; }

    public bool IsAlive => Health > 0.0 && !IsGone;

    /// <summary>그 유닛이 불러낸 일반 인형인지. 필살기로 부른 골렘은 스스로 싸우고, 대신 맞지도 않는다.</summary>
    internal bool IsDollOf(Unit master) => IsAlive && Summoner == master && Lifetime is not null;

    // 걸린 상태

    public IReadOnlyList<Status> Statuses => _statuses;

    public Status? Status(StatusKind kind)
    {
        foreach (var status in _statuses)
        {
            if (status.Kind == kind)
                return status;
        }
        return null;
    }

    public bool Has(StatusKind kind) => Status(kind) is not null;

    /// <summary>맞을 수 있는 몸이 던전에 나와 있는지.</summary>
    public bool IsPresent => IsAlive && Inside is null;

    /// <summary>적이 노릴 수 있는지. 죽은 척하면 아무도 노리지 않는다.</summary>
    public bool IsTargetable => IsPresent && !Has(StatusKind.PlayDead);

    /// <summary>경직이나 기절처럼 아무것도 할 수 없는 상태인지.</summary>
    public bool IsHelpless => Has(StatusKind.Stagger) || Has(StatusKind.Stun) || Has(StatusKind.Caught) || Has(StatusKind.PlayDead);

    /// <summary>한동안 꼼짝 못 하는 상태인지. 잠깐 멎는 경직은 치지 않는다.</summary>
    internal bool IsDisabled => Has(StatusKind.Stun) || Has(StatusKind.Caught);

    public bool CanMove => !IsHelpless && Cast is null && Recovery <= 0.0 && Inside is null
        && !Has(StatusKind.Root) && !Has(StatusKind.Lock) && Stats.MoveSpeed > 0.0;

    public bool CanAct => !IsHelpless && Cast is null && Recovery <= 0.0 && Inside is null && !Has(StatusKind.Lock);

    internal void Apply(Status status)
    {
        if (Status(status.Kind) is { } current)
        {
            current.Remaining = Math.Max(current.Remaining, status.Remaining);
            current.Duration = current.Remaining;
            current.Value = status.Value;
            current.Source = status.Source;
            return;
        }
        _statuses.Add(status);
    }

    internal void ClearStatuses() => _statuses.Clear();

    internal int RemoveExpired() => _statuses.RemoveAll(s => s.Remaining <= 0.0);

    // 싸움

    public bool IsEnemyOf(Unit other) => Side != other.Side;

    /// <summary>기술마다 남은 쿨타임(초).</summary>
    public double[] Cooldowns { get; }

    /// <summary>지금 쓰고 있는 기술.</summary>
    public Cast? Cast { get; internal set; }

    /// <summary>기술을 마치고 몸을 추스르는 시간(초).</summary>
    public double Recovery { get; internal set; }

    /// <summary>싸우고 있는 상대. 쓰러진 뒤에도 다음에 생각할 때까지는 남아 있다.</summary>
    public Unit? Target
    {
        get;
        internal set
        {
            if (field == value)
                return;
            // 상대가 쓰러져 새로 고르는 것은 싸우던 상대를 두고 바꾸는 것이 아니다.
            if (value is null || field is { IsAlive: false })
                SwitchedAt = null;
            field = value;
            HasStruck = false;
        }
    }

    /// <summary>지금 상대를 고른 뒤로 한 번이라도 공격했는지.</summary>
    internal bool HasStruck { get; private set; }

    /// <summary>싸우던 상대를 두고 다른 상대로 바꾼 뒤로 아직 공격하지 못했으면, 바꾸던 때까지 뗀 걸음 수.</summary>
    internal int? SwitchedAt { get; set; }

    /// <summary>공격을 실제로 했다.</summary>
    internal void OnStruck() => (HasStruck, SwitchedAt) = (true, null);

    /// <summary>싸움이 끝나고 둘러보며 경계하는 남은 시간(초).</summary>
    public double Alert { get; internal set; }

    /// <summary>마지막으로 때리거나 맞은 때.</summary>
    public double LastFought { get; internal set; } = double.NegativeInfinity;

    /// <summary>방금 때리거나 맞아, 아직 싸우는 중인지.</summary>
    internal bool IsFighting(double time) => time - LastFought < FightSeconds;

    /// <summary>그 상대에게 기술을 썼다. 적에게 썼으면 그쪽도 싸우는 중이 된다.</summary>
    internal void NoteFight(Unit? target, double time)
    {
        LastFought = time;
        if (target is not null && target.IsEnemyOf(this))
            target.LastFought = time;
    }

    /// <summary>마지막으로 다친 때.</summary>
    public double LastHurt { get; internal set; } = double.NegativeInfinity;

    /// <summary>마지막으로 이 유닛을 다치게 한 유닛.</summary>
    internal Unit? LastAttacker { get; set; }

    /// <summary>마지막으로 치료받은 때.</summary>
    public double LastHealed { get; internal set; } = double.NegativeInfinity;

    /// <summary>갈 길이 막혀 포기한 상대들과, 다시 노려도 되는 때.</summary>
    internal Dictionary<Unit, double> OutOfReach { get; } = [];

    /// <summary>붙은 적에게서 물러난 뒤로 아직 한 번도 공격하지 않았는지. 공격 한 번에 한 걸음만 물러난다.</summary>
    internal bool HasBackedOff { get; set; }

    /// <summary>싸우러 갈 길을 내려고 부수는 중인 칸.</summary>
    internal Cell? Obstacle { get; set; }

    /// <summary>한자리에서 이어 쏜 횟수.</summary>
    internal int SteadyShots { get; set; }

    internal Cell SteadyAt { get; set; }

    /// <summary>싸움마다 한 번만 쓰는 기술 가운데 이미 쓴 것.</summary>
    internal HashSet<string> Spent { get; } = [];

    internal bool HasPlayedDead { get; set; }

    /// <summary>알고 있는 적들.</summary>
    public Awareness Awareness { get; } = new();

    // 하는 일

    /// <summary>지금 하는 일.</summary>
    public Intent Intent { get; internal set; }

    /// <summary>플레이어의 명령을 따르는지. 불러낸 인형과 방어 건물은 스스로 움직인다.</summary>
    public bool IsCommandable => this is { Side: Side.Dungeon, IsAlive: true, Summoner: null, Definition.Structure: false };

    /// <summary>맡은 일도 싸우는 상대도 없어, 불러서 일을 맡길 수 있는지.</summary>
    public bool IsSpare => this is { IsCommandable: true, Order: null, Target: null, Inside: null };

    /// <summary>할 일 없이 서 있어 길을 비켜 줄 수 있는지.</summary>
    internal bool IsIdle => this is { Target: null, Cast: null, Walk.IsMoving: false }
        && Intent is Intent.Idle or Intent.Guard or Intent.Alert or Intent.Listen or Intent.Rest or Intent.Rally;

    /// <summary>플레이어가 내린 명령.</summary>
    public Order? Order { get; internal set; }

    /// <summary>그 물건을 가지러 가는 중인지.</summary>
    internal bool IsFetching(Item item) =>
        (Order is CollectOrder collect && collect.Item == item)
        || (Order is BuildOrder { Site: Structure { Move.Pack: { } pack } } && pack == item) || (Mind?.Chore is PickUpChore pick && pick.Item == item);

    /// <summary>배치모드에서 정한 지킬 자리. 일을 마치면 이리로 돌아온다.</summary>
    public Post? Post { get; internal set; }

    /// <summary>지금 머물기로 한 자리. 싸우러 나섰다가 싸움이 끝나거나, 잠깐 일하러 다녀오면 돌아온다.</summary>
    public Post? Home { get; internal set; }

    /// <summary>하던 일을 접고 그 자리를 지킬 곳으로 삼는다. 머무는 방 밖에 있으면 그 방으로 돌아간다.</summary>
    internal void Settle(Post post)
    {
        Order = null;
        Home = Room == Station ? post : null;
        Facing = post.Facing;
        Intent = Intent.Idle;
    }

    /// <summary>아군에게 길을 비켜 준 때부터 제자리로 돌아가지 않고 기다리는 때까지.</summary>
    internal double AsideUntil { get; set; }

    /// <summary>들고 있는 물건.</summary>
    public List<Item> Load { get; } = [];

    /// <summary>다음에 생각할 때까지 남은 시간(초).</summary>
    internal double Think { get; set; }

    /// <summary>다음에 둘러볼 때까지 남은 시간(초).</summary>
    internal double Look { get; set; }

    /// <summary>문이나 시설을 두드릴 때 다음에 내려칠 때까지 쌓인 시간(초).</summary>
    internal double Swing { get; set; }

    /// <summary>하던 일에 들인 시간(초). 물건을 집을 때 쓴다.</summary>
    internal double Effort { get; set; }

    /// <summary>한가할 때 다음에 두리번거리거나 서성일 때.</summary>
    internal double NextStroll { get; set; }

    /// <summary>소리가 난 쪽을 이때까지 바라본다.</summary>
    internal double ListensUntil { get; set; }

    /// <summary>지금 바라보고 있는 소리의 종류.</summary>
    internal NoiseKind ListensTo { get; set; }

    // 인류

    /// <summary>정신력(−100~+100). 인류에게만 있다.</summary>
    public double Morale { get; internal set; }

    /// <summary>지금 정신력의 단계.</summary>
    public MoraleStage Mood => Combat.Morale.StageOf(Morale);

    /// <summary>인류로서의 기억과 파티. 몬스터에게는 없다.</summary>
    public HumanMind? Mind { get; internal set; }

    public bool IsHuman => Side == Side.Human;

    /// <summary>보고 알아보는 거리와 반응의 배율. 한자리에서 무언가를 조사하거나 함정을 푸는 동안에는 거기에 정신이 팔려 절반이다.</summary>
    internal double Alertness => Intent is Intent.Investigate or Intent.Disarm && !Walk.IsMoving ? 0.5 : 1.0;

    public override string ToString() => $"{Name}#{Id}";
}
