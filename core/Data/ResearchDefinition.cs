using System.Text.Json.Serialization;

namespace Grim.Core.Data;

public enum ResearchCategory
{
    Unit,
    Building,
    Operation,
    Human,
}

/// <summary>연구로 오르는 유닛의 능력치.</summary>
public enum UnitStatKind
{
    Health,
    Attack,
    Defense,
    MagicDefense,
    AttackSpeed,
    MoveSpeed,
    Reaction,
}

/// <summary>연구로 좋아지는 작업.</summary>
public enum OperationKind
{
    /// <summary>자원 시설의 산출량</summary>
    ResourceOutput,

    /// <summary>시체를 정제해 얻는 양</summary>
    RefineOutput,

    /// <summary>유닛 생산 비용</summary>
    ProductionCost,

    /// <summary>건설·수리·철거를 하는 빠르기</summary>
    BuildSpeed,
}

/// <summary>인류에 대해 새로 알게 되거나 할 수 있게 되는 것.</summary>
public enum HumanInsight
{
    /// <summary>인류가 보고받은 야전도감을 읽는다</summary>
    Fieldbook,

    /// <summary>인류가 그린 던전 지도를 본다</summary>
    Map,

    /// <summary>다가오는 파티의 인원과 임무를 미리 안다</summary>
    Dispatch,

    /// <summary>다음 침공을 늦춘다</summary>
    DelayRaid,

    /// <summary>다음 침공의 체력을 깎는다</summary>
    WeakenRaid,

    /// <summary>다음 침공의 정신력을 깎는다</summary>
    UnsettleRaid,
}

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(UnitStatResearch), "unitStat")]
[JsonDerivedType(typeof(LimitResearch), "limit")]
[JsonDerivedType(typeof(UpgradeResearch), "upgrade")]
[JsonDerivedType(typeof(OperationResearch), "operation")]
[JsonDerivedType(typeof(InsightResearch), "insight")]
public abstract record ResearchEffect;

/// <summary>적은 유닛들의 능력치를 그만큼 더한다. 살아 있는 유닛과 앞으로 만들 유닛 모두에게 적용한다.</summary>
public sealed record UnitStatResearch(IReadOnlyList<string> Units, UnitStatKind Stat, double Amount) : ResearchEffect;

/// <summary>층마다 지을 수 있는 수를 늘린다.</summary>
public sealed record LimitResearch(IReadOnlyList<string> Structures, int Amount) : ResearchEffect;

/// <summary>고른 시설 하나를 강화할 수 있게 한다.</summary>
public sealed record UpgradeResearch(IReadOnlyList<string> Structures) : ResearchEffect;

/// <summary>작업을 비율만큼 좋게 한다. 0.2면 20%다.</summary>
public sealed record OperationResearch(OperationKind Operation, double Ratio) : ResearchEffect;

public sealed record InsightResearch(HumanInsight Insight) : ResearchEffect;

/// <param name="Seconds">작업자 한 명이 연구하는 시간(초)</param>
/// <param name="Reveal">이 유닛이나 시설을 얻어야 목록에 나타난다</param>
/// <param name="Excludes">함께 할 수 없는 반대쪽 특화</param>
public sealed record ResearchDefinition(
    string Id,
    string Name,
    string Description,
    ResearchCategory Category,
    int Energy,
    int Shards,
    double Seconds,
    IReadOnlyList<ResearchEffect> Effects,
    IReadOnlyList<string>? Requires = null,
    string? Reveal = null,
    string? Excludes = null);
