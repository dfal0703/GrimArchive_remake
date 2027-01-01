using Grim.Core.Economy;
using Grim.Core.Units;

namespace Grim.Core.World;

/// <summary>방 안에 놓인 시설이나 함정 하나.</summary>
public sealed class Structure : IWorkSite
{
    private double _health;
    private double _maxHealth;

    internal Structure(int id, StructureDefinition definition, CellRect area, Facing facing, Room room, Side owner)
    {
        Id = id;
        Definition = definition;
        Area = area;
        Facing = facing;
        Room = room;
        Owner = owner;
        _maxHealth = definition.Health;
        _health = definition.Health;
        IsBuilt = true;
    }

    public int Id { get; }
    public StructureDefinition Definition { get; }
    public string Name => Definition.Name;

    /// <summary>차지한 칸. 분해해서 나르는 동안에는 새로 설 칸이다.</summary>
    public CellRect Area { get; internal set; }

    public Facing Facing { get; internal set; }
    public Room Room { get; internal set; }
    public Side Owner { get; internal set; }

    /// <summary>남은 체력. 방어 건물이면 싸우는 몸의 체력이다.</summary>
    public double Health
    {
        get => Turret?.Health ?? _health;
        internal set
        {
            if (Turret is { } body)
                body.Health = value;
            else
                _health = value;
        }
    }

    public double MaxHealth
    {
        get => Turret?.Base.MaxHealth ?? _maxHealth;
        internal set => _maxHealth = value;
    }

    /// <summary>다 지어졌는지. 아니면 계획만 세웠거나 짓는 중이다.</summary>
    public bool IsBuilt { get; internal set; }

    /// <summary>허물리거나 부서져 던전에서 사라졌는지.</summary>
    public bool IsGone { get; internal set; }

    public bool IsUpgraded { get; internal set; }
    public Job? Job { get; set; }

    /// <summary>옮기기로 했거나 옮기는 중이면 그 사정.</summary>
    public Relocation? Move { get; internal set; }

    /// <summary>자리만 정해 두고 아직 세우기 시작하지 않았는지. 이때는 길을 막지 않는다. 분해해서 나르는 중인 시설도 그렇다.</summary>
    public bool IsPlan => Move is { } move ? move.Stage == MoveStage.Packed : !IsBuilt && Job is not { Started: true };

    /// <summary>분해해 두기만 하고 새로 설 자리를 정하지 않았는지. 이때는 어느 칸에도 없다.</summary>
    public bool IsAway => Move is { Stage: MoveStage.Packed, Target: null };

    /// <summary>실제로 분해하기 시작해, 새 자리에 다 서기까지의 사이인지. 가동을 멈추고 예약도 고칠 수 없다.</summary>
    public bool IsBeingMoved => Move is { } move && (move.Stage != MoveStage.TakingApart || Job is { Started: true });

    /// <summary>방어 건물이 싸울 때의 몸.</summary>
    public Unit? Turret { get; internal set; }

    /// <summary>유닛 생산 줄. 생산 시설만 갖는다.</summary>
    public ProductionLine? Line { get; internal init; }

    /// <summary>안에서 일하는 곳. 자원 시설과 연구 시설만 갖는다.</summary>
    public Workplace? Workplace { get; internal init; }

    /// <summary>시체를 보관하고 정제하는 곳.</summary>
    public Refinery? Refinery { get; internal init; }

    /// <summary>연구할 차례를 기다리는 줄.</summary>
    public List<ResearchDefinition> Queue { get; } = [];

    /// <summary>연구할 것을 아직 정하지 않은 연구 시설인지. 일꾼을 넣어도 할 일이 없다.</summary>
    internal bool IsIdleStudio => Definition.Kind == StructureKind.Research && Queue.Count == 0;

    /// <summary>함정이 다시 움직일 때까지 남은 시간(초).</summary>
    public double Rearm { get; internal set; }

    /// <summary>남은 체력이 적을수록 느리고 적게 일한다. 1에서 0.5까지 떨어진다.</summary>
    public double Efficiency => MaxHealth <= 0.0 ? 1.0 : 0.5 + 0.5 * Health / MaxHealth;

    /// <summary>수리나 철거처럼 가동을 멈추는 작업이 실제로 진행되고 있는지.</summary>
    public bool IsHalted => Job is { Started: true } || IsBeingMoved;

    /// <summary>짓고 있거나 다 지어져, 자리를 차지하고 있는지.</summary>
    public bool IsSolid => !IsPlan;

    public override string ToString() => $"{Name}#{Id}";
}
