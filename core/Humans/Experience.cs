namespace Grim.Core.Humans;

/// <summary>인류가 던전에서 겪은 일의 종류.</summary>
public enum ExperienceKind
{
    /// <summary>동료가 그 종에게 쓰러졌다</summary>
    HumanKilled,

    /// <summary>그 종에게 크게 맞았다</summary>
    HeavyHit,

    /// <summary>그 종을 때렸다</summary>
    MonsterHit,

    /// <summary>그 종을 쓰러뜨렸다</summary>
    MonsterKilled,

    /// <summary>그 종의 기술에 묶이거나 휘청거렸다</summary>
    Afflicted,

    /// <summary>그 종이 부하를 불러내는 것을 보았다</summary>
    SummonSeen,

    /// <summary>함정에 걸렸다</summary>
    TrapHit,

    /// <summary>함정을 풀었다</summary>
    TrapDisarmed,

    /// <summary>함정을 풀다가 건드렸다. 배우는 것은 없어도, 풀어 본 종류로 남는다</summary>
    TrapFumbled,

    /// <summary>함정을 부쉈다</summary>
    TrapBroken,

    /// <summary>방어 건물을 부쉈다</summary>
    TowerBroken,

    /// <summary>시설을 처음 조사했다</summary>
    Investigated,
}

/// <summary>어떻게 알게 되었는지.</summary>
public enum Witness
{
    Direct,
    Seen,
    Told,
}

/// <summary>한 사람이 겪은 일 하나.</summary>
/// <param name="Incident">같은 일을 여럿이 겪으면 번호가 같다. 여러 번 보고해도 한 번만 센다</param>
/// <param name="Subject">유닛이나 시설의 id</param>
public readonly record struct Experience(long Incident, ExperienceKind Kind, string Subject, Witness Witness);

/// <summary>
/// 겪은 일이 이해도와 위험도를 바꾸는 양. 기획 문서 '대표 가중치 연산공식'의 사건 변화량 표다.
/// </summary>
public static class ExperienceMath
{
    /// <summary>직접 겪은 말, 옆에서 본 말, 전해 들은 말을 믿는 비율.</summary>
    private static readonly double[] Trust = [5.0, 3.0, 2.0];

    /// <summary>그 일 하나로 늘어나는 이해도와 위험도.</summary>
    private static (double Understanding, double Danger) Change(ExperienceKind kind, Witness witness) => (kind, witness) switch
    {
        (ExperienceKind.HumanKilled, Witness.Told) => (0.0, 1.5),
        (ExperienceKind.HumanKilled, _) => (0.0, 3.0),
        (ExperienceKind.HeavyHit, Witness.Direct) => (0.1, 0.3),
        (ExperienceKind.HeavyHit, Witness.Seen) => (0.05, 0.15),
        (ExperienceKind.HeavyHit, _) => (0.025, 0.075),
        (ExperienceKind.MonsterHit, Witness.Direct) => (0.025, 0.0),
        (ExperienceKind.MonsterHit, Witness.Seen) => (0.0125, 0.0),
        (ExperienceKind.MonsterKilled, Witness.Direct) => (1.0, -0.5),
        (ExperienceKind.MonsterKilled, Witness.Seen) => (0.5, -0.25),
        (ExperienceKind.MonsterKilled, _) => (0.25, -0.125),
        (ExperienceKind.Afflicted or ExperienceKind.TrapHit, Witness.Direct) => (0.2, 0.4),
        (ExperienceKind.Afflicted or ExperienceKind.TrapHit, Witness.Seen) => (0.1, 0.2),
        (ExperienceKind.TrapDisarmed, Witness.Direct) => (0.3, -1.0),
        (ExperienceKind.TrapDisarmed, Witness.Seen) => (0.15, -0.5),
        (ExperienceKind.TrapBroken, _) => (5.0, 0.0),
        (ExperienceKind.SummonSeen, Witness.Seen) => (0.1, 0.3),
        (ExperienceKind.TowerBroken, Witness.Direct) => (1.0, -1.0),
        (ExperienceKind.TowerBroken, Witness.Seen) => (0.5, -0.5),
        (ExperienceKind.Investigated, _) => (20.0, 0.0),
        _ => (0.0, 0.0),
    };

    /// <summary>같은 일을 여러 방식으로 전해 들었을 때의 대표값. 방식마다 한 번씩만 센다.</summary>
    public static (double Understanding, double Danger) Combine(ExperienceKind kind, IEnumerable<Witness> witnesses)
    {
        double understanding = 0.0;
        double danger = 0.0;
        double trust = 0.0;
        foreach (var witness in witnesses.Distinct())
        {
            var change = Change(kind, witness);
            double weight = Trust[(int)witness];
            understanding += change.Understanding * weight;
            danger += change.Danger * weight;
            trust += weight;
        }
        return trust <= 0.0 ? (0.0, 0.0) : (understanding / trust, danger / trust);
    }
}
