using System.Text.Json.Serialization;
using Grim.Core.Dev;
using Grim.Core.World;

namespace Grim.Core.Commands;

/// <summary>문이나 시설 하나를 가리킨다.</summary>
public readonly record struct SiteId(bool IsDoor, int Id)
{
    public static SiteId Of(IWorkSite site) => site switch
    {
        Door door => new(true, door.Id),
        Structure structure => new(false, structure.Id),
        _ => throw new ArgumentException("문이나 시설이 아니다.", nameof(site)),
    };
}

/// <summary>
/// 플레이어가 던전에 시키는 일. 번호로만 가리켜, 순서대로 적어 두면 같은 게임을 그대로 다시 돌릴 수 있다.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "do")]
[JsonDerivedType(typeof(MoveCommand), "move")]
[JsonDerivedType(typeof(AttackCommand), "attack")]
[JsonDerivedType(typeof(StopCommand), "stop")]
[JsonDerivedType(typeof(WorkCommand), "work")]
[JsonDerivedType(typeof(AssistCommand), "assist")]
[JsonDerivedType(typeof(CollectCommand), "collect")]
[JsonDerivedType(typeof(DoorCommand), "door")]
[JsonDerivedType(typeof(BreakCommand), "break")]
[JsonDerivedType(typeof(PlanCommand), "plan")]
[JsonDerivedType(typeof(JobCommand), "job")]
[JsonDerivedType(typeof(CancelJobCommand), "cancelJob")]
[JsonDerivedType(typeof(MoveStructureCommand), "moveStructure")]
[JsonDerivedType(typeof(QueueUnitCommand), "queueUnit")]
[JsonDerivedType(typeof(DequeueUnitCommand), "dequeueUnit")]
[JsonDerivedType(typeof(SetPostCommand), "setPost")]
[JsonDerivedType(typeof(ClearPostCommand), "clearPost")]
[JsonDerivedType(typeof(ApplyPostsCommand), "applyPosts")]
[JsonDerivedType(typeof(ActivateCoreCommand), "activateCore")]
[JsonDerivedType(typeof(ResearchCommand), "research")]
[JsonDerivedType(typeof(CancelResearchCommand), "cancelResearch")]
[JsonDerivedType(typeof(ReorderResearchCommand), "reorderResearch")]
[JsonDerivedType(typeof(DisruptCommand), "disrupt")]
[JsonDerivedType(typeof(DebugCommand), "debug")]
[JsonDerivedType(typeof(DebugStockCommand), "debugStock")]
public abstract record Command;

/// <summary>고른 유닛들을 그 칸 둘레로 보낸다.</summary>
public sealed record MoveCommand(IReadOnlyList<int> Units, Cell To) : Command;

public sealed record AttackCommand(IReadOnlyList<int> Units, int Target) : Command;

/// <summary>하던 일을 그만두고 그 자리에 선다. 시설 안에 있으면 나온다.</summary>
public sealed record StopCommand(IReadOnlyList<int> Units) : Command;

/// <summary>시설 안에 들어가 일한다.</summary>
public sealed record WorkCommand(IReadOnlyList<int> Units, int Structure) : Command;

/// <summary>걸려 있는 현장 작업을 거든다.</summary>
public sealed record AssistCommand(IReadOnlyList<int> Units, SiteId Site) : Command;

/// <summary>바닥의 물건을 거둔다. 여럿이면 가까운 다른 것도 나눠 거둔다.</summary>
public sealed record CollectCommand(IReadOnlyList<int> Units, int Item) : Command;

/// <summary>우리 문을 열거나 닫는다.</summary>
public sealed record DoorCommand(int Door, bool Open) : Command;

/// <summary>남의 문을 부순다.</summary>
public sealed record BreakCommand(IReadOnlyList<int> Units, int Door) : Command;

/// <summary>시설을 짓기로 한다.</summary>
/// <param name="Workers">지을 유닛들. 비어 있으면 가까이에서 쉬는 유닛이 간다</param>
public sealed record PlanCommand(string Structure, Cell At, Facing Facing, IReadOnlyList<int> Workers) : Command;

/// <summary>이미 있는 문이나 시설을 고치거나 강화하거나 허물기로 한다.</summary>
public sealed record JobCommand(SiteId Site, JobKind Kind, IReadOnlyList<int> Workers) : Command;

/// <summary>걸어 둔 작업을 그만둔다. 시설을 옮기는 중이면 옮기기만 그만둔다.</summary>
/// <param name="Scrap">다 짓지 않은 시설을 옮기는 중이면, 건설까지 그만두고 값을 돌려받는다</param>
public sealed record CancelJobCommand(SiteId Site, bool Scrap = false) : Command;

/// <summary>시설을 같은 층의 다른 자리로 옮기거나, 제자리에서 돌린다. 옮기는 중이면 목적지를 바꾼다.</summary>
/// <param name="Workers">옮길 유닛들. 비어 있고 맡은 유닛도 없으면 가까이에서 쉬는 유닛이 간다</param>
public sealed record MoveStructureCommand(int Structure, Cell At, Facing Facing, IReadOnlyList<int> Workers) : Command;

public sealed record QueueUnitCommand(int Structure, string Unit, int Count) : Command;

/// <param name="Index">줄의 번호. −1이면 지금 만드는 것을 그만둔다</param>
public sealed record DequeueUnitCommand(int Structure, int Index) : Command;

/// <summary>배치모드에서 지킬 자리와 바라볼 쪽을 정한다. 아직 움직이지는 않는다.</summary>
public sealed record SetPostCommand(int Unit, Cell Cell, Facing Facing) : Command;

public sealed record ClearPostCommand(int Unit) : Command;

/// <summary>정해 둔 자리로 보낸다.</summary>
public sealed record ApplyPostsCommand(IReadOnlyList<int> Units) : Command;

/// <summary>코어를 완전히 활성화한다.</summary>
public sealed record ActivateCoreCommand : Command;

public sealed record ResearchCommand(int Structure, string Research) : Command;

public sealed record CancelResearchCommand(string Research) : Command;

/// <summary>걸어 둔 연구를 같은 시설의 줄에서 다른 차례로 옮긴다.</summary>
/// <param name="Index">옮겨 갈 차례. 0이면 지금 하는 연구보다 먼저 한다</param>
public sealed record ReorderResearchCommand(string Research, int Index) : Command;

/// <summary>연구해 둔 방법으로 다음 침공을 방해한다.</summary>
public sealed record DisruptCommand(HumanInsight Way) : Command;

/// <summary>디버그 메뉴에서 고른 일.</summary>
public sealed record DebugCommand(DebugAction Action) : Command;

/// <summary>디버그 메뉴에서 자원을 바꾼다. 걸어 둔 일에 묶인 것을 빼고 쓸 수 있는 양을 적는다.</summary>
public sealed record DebugStockCommand(double Energy, double Shards) : Command;
