namespace Grim.Core.Humans;

/// <summary>탐색에 거듭 성공한 인류가 익힌 것.</summary>
/// <param name="Sight">싸우지 않을 때 더 멀리 보는 거리(칸)</param>
/// <param name="Talk">싸우지 않을 때 말이 더 멀리 닿는 거리(칸)</param>
/// <param name="Haste">기록된 길을 걸을 때 빨라지는 비율</param>
public readonly record struct ScoutPerks(int Sight, int Talk, double Haste);

/// <summary>임무의 목표량과 보상. 기획 문서 '파티 임무 – 달성 결과'의 표다.</summary>
public static class MissionMath
{
    private static readonly int[] SightSteps = [1, 6, 15];
    private static readonly int[] TalkSteps = [2, 9, 18, 27];
    private static readonly int[] HasteSteps = [3, 12, 21, 30];
    private static readonly double[] HuntLessons = [5.0, 6.0, 7.0, 7.0, 7.0, 8.0];

    /// <summary>정해지지 않은 종을 쓰러뜨렸을 때 특정 소탕이 치는 몫.</summary>
    public const double OtherKindWorth = 0.5;

    /// <summary>그 임무의 목표량. 성공할 때마다 조금씩 커진다.</summary>
    public static double GoalOf(MissionKind mission, int successes) => mission switch
    {
        MissionKind.Explore => 60.0 + 10.0 * Math.Min(successes, 5),
        MissionKind.Hunt => 5.0 + Math.Min(successes, 5),
        MissionKind.HuntKind => 3.0 + Math.Min(successes, 5),
        MissionKind.Salvage => 5.0 + Math.Min(successes, 2),
        _ => 0.0,
    };

    public static ScoutPerks PerksOf(int explored) => new(
        SightSteps.Count(s => s <= explored), TalkSteps.Count(s => s <= explored), HasteSteps.Count(s => s <= explored) * 0.05);

    /// <summary>소탕에 성공했을 때 덤으로 알게 되는 이해도.</summary>
    /// <param name="successes">이번 성공을 세기 전의 성공 횟수</param>
    public static double HuntLesson(int successes) => HuntLessons[Math.Min(successes, HuntLessons.Length - 1)];
}
