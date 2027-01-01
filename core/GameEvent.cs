using System.Numerics;
using Grim.Core.Combat;
using Grim.Core.Humans;
using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Core;

/// <summary>방금 일어난 일. 화면과 소리가 이것을 보고 반응한다.</summary>
public abstract record GameEvent;

/// <summary>공격이 어떻게 끝났는지.</summary>
public enum StrikeResult
{
    Hit,
    Guarded,
    Evaded,
    Blinked,
    Parried,
}

public sealed record CastStarted(Cast Cast) : GameEvent;

/// <summary>기술의 효과가 한 번 나갔다.</summary>
public sealed record CastReleased(Cast Cast, int Strike) : GameEvent;

/// <summary>쏜 것이 아무도 맞히지 못하고 사라졌다. 벽에 맞았거나, 노리던 상대가 먼저 쓰러졌다.</summary>
public sealed record ShotSpent(Projectile Shot) : GameEvent;

/// <param name="Damage">실제로 준 피해. 피했으면 0이다</param>
/// <param name="Ambush">알아차리지 못해 막을 틈이 없었는지</param>
public sealed record Struck(
    Unit Attacker, Unit Target, SkillDefinition Skill, StrikeResult Result, double Damage, bool Critical, bool Ambush) : GameEvent;

/// <summary>함정이나 독처럼 때린 사람이 없는 피해.</summary>
public sealed record Harmed(Unit Target, double Damage, StatusKind? Status) : GameEvent;

public sealed record Healed(Unit Target, double Amount) : GameEvent;

public sealed record StatusApplied(Unit Target, StatusKind Kind) : GameEvent;

/// <summary>겹이 깨졌다.</summary>
public sealed record ShellBroken(Unit Target) : GameEvent;

public sealed record Shifted(Unit Unit, Vector2 From, StrikeResult? Cause) : GameEvent;

public sealed record Spawned(Unit Unit) : GameEvent;

/// <summary>계단을 건너 다른 층에 나타났다.</summary>
public sealed record Climbed(Unit Unit) : GameEvent;

/// <param name="Killer">쓰러뜨린 유닛. 함정이나 독이면 null이다</param>
public sealed record Died(Unit Unit, Unit? Killer) : GameEvent;

/// <summary>죽지 않고 사라졌다. 소환이 끝났거나 던전을 떠났다.</summary>
public sealed record Vanished(Unit Unit, Vector2 At) : GameEvent;

/// <summary>무엇을 두고 하는 말인지. 말의 문장은 화면 쪽에서 고른다.</summary>
public enum SpeechTopic
{
    // 리더의 명령
    Gather,
    Advance,
    BreakDoor,
    EnterRoom,
    Search,
    StrikeCore,
    CoreFound,
    Withdraw,
    GoHome,
    Rest,
    SetForth,
    FocusFire,
    StrikeHard,
    Suppress,
    Protect,
    ProtectMe,

    // 본인의 변화
    Panicked,
    Fled,
    LeaderLost,
    Promoted,
    AllyLost,

    // 개인 반응
    HeardNoise,
    EnemySpotted,
    TrapSpotted,
    TrapRemembered,
    TrapTaken,
    WayRemembered,
    KindRemembered,
    Investigate,
    PickUp,
    FoundTarget,
}

/// <param name="Subject">말에 이름이 들어갈 때 그 이름</param>
public sealed record Said(Unit Speaker, SpeechTopic Topic, string? Subject = null) : GameEvent;

public sealed record DoorMoved(Door Door) : GameEvent;

public sealed record DoorBroken(Door Door) : GameEvent;

public sealed record DoorBuilt(Door Door) : GameEvent;

public sealed record SiteStruck(IWorkSite Site, Unit Attacker) : GameEvent;

public sealed record StructureBuilt(Structure Structure) : GameEvent;

/// <summary>시설을 새 자리에 다 옮겨 세웠다.</summary>
public sealed record StructureMoved(Structure Structure) : GameEvent;

/// <summary>나르던 길이 끊겨 시설을 내려놓고 옮기기를 그만두었다.</summary>
public sealed record MoveAbandoned(Structure Structure, Refusal Why) : GameEvent;

public sealed record StructureLost(Structure Structure, bool Dismantled) : GameEvent;

public sealed record TrapSprung(Structure Trap) : GameEvent;

/// <summary>인류가 함정을 풀어 없앴다.</summary>
public sealed record TrapDisarmed(Structure Trap, Unit By) : GameEvent;

/// <summary>인류가 함정을 풀다가 건드렸다. 함정이 쉬는 중이었으면 움직이지는 않는다.</summary>
public sealed record TrapFumbled(Structure Trap, Unit By) : GameEvent;

public sealed record RoomCleared(Room Room) : GameEvent;

/// <summary>만들 수 있는 유닛이 늘었다.</summary>
public sealed record UnitUnlocked(UnitDefinition Unit) : GameEvent;

/// <summary>지을 수 있는 시설이 늘었다.</summary>
public sealed record StructureUnlocked(StructureDefinition Structure) : GameEvent;

/// <summary>만든 유닛이 시설에서 나왔다.</summary>
public sealed record UnitProduced(Unit Unit) : GameEvent;

public sealed record ResourceGained(Vector2 At, Cost Amount) : GameEvent;

/// <summary>길을 막던 시체가 짓밟혀 사라졌다.</summary>
public sealed record ItemRuined(Cell At) : GameEvent;

public sealed record ResearchFinished(ResearchDefinition Research) : GameEvent;

/// <summary>침공해 올 파티들이 던전 입구에 나타나 줄을 서기 시작했다.</summary>
public sealed record InvasionGathered(int Number, IReadOnlyList<Party> Parties) : GameEvent;

/// <summary>기다리던 파티들이 1층으로 내려가기 시작했다.</summary>
public sealed record InvasionArrived(int Number, IReadOnlyList<Party> Parties) : GameEvent;

/// <summary>침공해 온 파티들이 모두 쓰러지거나 떠나, 다음 침공까지의 시간이 흐르기 시작했다.</summary>
public sealed record InvasionEnded(int Number) : GameEvent;

public enum CoreChange
{
    Activated,
    Destroyed,
    Restored,

    /// <summary>인류가 잔해를 던전 밖으로 가져갔다</summary>
    ShardTaken,

    /// <summary>인류가 장치를 결합하기 시작했다</summary>
    Attaching,
}

public sealed record CoreChanged(CoreChange Change) : GameEvent;

/// <summary>인류가 유물을 뜯어내 들었다. 들고 던전을 나가기 전에는 되찾을 수 있다.</summary>
public sealed record RelicSeized(Structure Relic) : GameEvent;

/// <summary>인류가 유물을 던전 밖으로 가져갔다.</summary>
public sealed record RelicTaken : GameEvent;

/// <summary>왕이 쓰러져 장난감 왕국의 환각이 걷혔다.</summary>
public sealed record IllusionLifted : GameEvent;

public sealed record GameFinished(Outcome Outcome) : GameEvent;
