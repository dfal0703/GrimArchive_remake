namespace Grim.Core.Data;

/// <summary>파티가 던전에 온 까닭.</summary>
public enum MissionKind
{
    /// <summary>숨을 곳을 찾아 들어온다. 첫 침입자만 갖는다</summary>
    Hide,

    /// <summary>못 본 곳을 밝힌다</summary>
    Explore,

    /// <summary>시체와 유물, 부순 시설의 조각을 가져간다</summary>
    Salvage,

    /// <summary>몬스터를 처치한다</summary>
    Hunt,

    /// <summary>정해진 종류의 몬스터를 처치한다</summary>
    HuntKind,

    /// <summary>파괴된 코어에 장치를 결합하고 방을 거점으로 만든다</summary>
    Occupy,
}

/// <summary>던전에 오는 무리의 성격. 누가 오는지와 어떤 임무를 맡는지가 다르다.</summary>
/// <param name="CalmWeight">위험도가 0일 때의 뽑힐 비중</param>
/// <param name="DangerWeight">위험도가 1000일 때의 뽑힐 비중. 그 사이는 곧은 선으로 잇는다</param>
/// <param name="Sizes">인원별 비중</param>
/// <param name="Leaders">리더로 올 수 있는 유닛 id별 비중</param>
/// <param name="Members">나머지 자리에 올 수 있는 유닛 id별 비중</param>
/// <param name="Missions">임무별 비중</param>
/// <param name="Directives">싸움에서 강공격, 제압, 보호 가운데 리더가 먼저 내리는 차례</param>
/// <param name="Fears">리더가 더 위험하게 여기는 적의 역할</param>
public sealed record ConceptDefinition(
    string Id,
    string Name,
    double CalmWeight,
    double DangerWeight,
    IReadOnlyDictionary<int, double> Sizes,
    IReadOnlyDictionary<string, double> Leaders,
    IReadOnlyDictionary<string, double> Members,
    IReadOnlyDictionary<MissionKind, double> Missions,
    IReadOnlyList<DirectiveKind> Directives,
    UnitRole? Fears = null)
{
    public double Weight(double danger) => CalmWeight + (DangerWeight - CalmWeight) * Math.Clamp(danger / 1000.0, 0.0, 1.0);
}

/// <summary>누가 올지 미리 정해 둔 침공.</summary>
/// <param name="Members">유닛 id. 맨 앞이 리더다</param>
/// <param name="HasLeader">거짓이면 리더 없이 저마다 움직인다</param>
/// <param name="SkipsHall">던전 입구에서 줄을 서지 않고, 때가 되면 계단 앞에 나타나 바로 내려온다. 시작하자마자 오는 첫 침입자가 그렇다</param>
/// <param name="Concept">어떤 성격의 무리인지. 리더가 있으면 꼭 적는다</param>
public sealed record FixedParty(
    string Name, MissionKind Mission, IReadOnlyList<string> Members, bool HasLeader = true, bool SkipsHall = false, string? Concept = null);

/// <summary>위험도가 이만큼일 때 한 번에 오는 파티 수의 비중. 맨 앞이 한 파티다.</summary>
public sealed record PartyCountRow(double Danger, IReadOnlyList<double> Weights);

/// <param name="FirstDelay">시작하고 첫 침공까지(초)</param>
/// <param name="Interval">한 침공이 끝난 뒤 다음 침공까지의 시간(초)</param>
/// <param name="Longest">한 침공이 이만큼 길어지면, 남은 사람이 있어도 다음 침공까지의 시간이 흐른다(초)</param>
/// <param name="Opening">처음 몇 번의 침공. 차례대로 온다</param>
/// <param name="StrongRatio">위험도 1000에서 강한 유닛이 차지하는 비율. 위험도에 비례한다</param>
/// <param name="Occupiers">코어 잔해를 가져간 뒤에 오는 점령 파티</param>
/// <param name="OccupyAfter">잔해가 나간 뒤 몇 번째 침공에 점령 파티가 오는지</param>
public sealed record InvasionPlan(
    double FirstDelay,
    double Interval,
    double Longest,
    IReadOnlyList<FixedParty> Opening,
    IReadOnlyList<ConceptDefinition> Concepts,
    IReadOnlyList<PartyCountRow> PartyCounts,
    double StrongRatio,
    FixedParty Occupiers,
    int OccupyAfter)
{
    /// <summary>위험도에 맞는 파티 수의 비중. 표에 없는 위험도는 두 줄 사이를 곧은 선으로 잇는다.</summary>
    public IReadOnlyList<double> PartyCountWeights(double danger)
    {
        var row = PartyCounts.Last(r => r.Danger <= danger || r == PartyCounts[0]);
        var next = PartyCounts.FirstOrDefault(r => r.Danger > danger && r != row);
        if (next is null)
            return row.Weights;
        double t = Math.Clamp((danger - row.Danger) / (next.Danger - row.Danger), 0.0, 1.0);
        int count = Math.Max(row.Weights.Count, next.Weights.Count);
        return [.. Enumerable.Range(0, count).Select(i =>
            row.Weights.ElementAtOrDefault(i) * (1.0 - t) + next.Weights.ElementAtOrDefault(i) * t)];
    }
}
