using Grim.Core.Units;

namespace Grim.Core.Combat;

/// <summary>공격을 막아 내는 네 가지 방법.</summary>
public enum Defense
{
    Guard,
    Evade,
    Blink,
    Parry,
}

/// <summary>
/// 전투 연산 공식의 식들. 상태를 갖지 않는다. 식 옆의 번호는 기획 문서 '02_전투연산공식'의 항목이다.
/// </summary>
public static class CombatMath
{
    public const double AmbushScale = 1.5;
    public const double CriticalScale = 1.5;
    public const double BlinkArcana = 80.0;
    public const double BlinkManaRatio = 0.30;
    public const double StaggerSeconds = 1.0;
    private const double MaxHaste = 50.0;

    /// <summary>피해를 주기까지의 준비 시간(초). 2.6</summary>
    public static double Windup(SkillDefinition skill, UnitStats stats, double moraleScale = 1.0)
    {
        if (skill.Windup <= 0.0)
            return 0.0;
        double milliseconds = skill.Nature == DamageNature.Magic
            ? Math.Max(250.0, skill.Windup * (100.0 / Math.Max(1.0, stats.Arcana)) * moraleScale)
            : Math.Max(200.0, skill.Windup * (100.0 / Math.Max(1.0, stats.AttackSpeed)) * moraleScale);
        return milliseconds / 1000.0;
    }

    /// <summary>쿨타임(초). 2.4</summary>
    public static double Cooldown(SkillDefinition skill, UnitStats stats) =>
        skill.Cooldown * (1.0 - Math.Min(stats.Haste, MaxHaste) / 100.0);

    /// <summary>위협을 알아차리고 몸이 움직일 때까지의 시간(초). 3.1</summary>
    public static double ReactionSeconds(UnitStats stats, double moraleScale = 1.0) =>
        30.0 / Math.Max(1.0, stats.Reaction) * moraleScale;

    /// <summary>방어 방법마다의 수비 점수. 3.3</summary>
    public static double DefenseScore(Defense defense, UnitStats stats, double? morale) => defense switch
    {
        Defense.Guard => stats.Toughness * 0.65 + stats.Fortitude(morale) * 0.35,
        Defense.Evade => stats.Agility * 0.75 + stats.Perception * 0.25,
        Defense.Blink => stats.Arcana * 0.80 + stats.Agility * 0.20,
        Defense.Parry => stats.Focus * 0.60 + stats.Perception * 0.30 + stats.Agility * 0.10,
        _ => throw new ArgumentOutOfRangeException(nameof(defense)),
    };

    /// <summary>
    /// 고를 수 있는 방어들의 비중. 점수가 가장 높은 방어는 두 배로 센다. 3.3
    /// </summary>
    public static double[] DefenseWeights(IReadOnlyList<double> scores)
    {
        double best = scores.Count == 0 ? 0.0 : scores.Max();
        return [.. scores.Select(s => s == best ? s * 2.0 : s)];
    }

    /// <summary>막기 성공률(%). 그대로 피해를 줄이는 비율이 된다. 3.4</summary>
    public static double GuardChance(double score, double attackerStrength, double moraleBonus = 0.0) =>
        Math.Clamp(50.0 + (score - attackerStrength) * 0.35 + 5.0 + moraleBonus, 5.0, 95.0);

    /// <summary>막고 난 피해. 3.4</summary>
    public static double GuardedDamage(double damage, double guardChance) =>
        Math.Max(1.0, Drop(damage * (1.0 - Math.Clamp(guardChance / 100.0, 0.01, 1.0))));

    /// <summary>알아차린 뒤 피해가 들어올 때까지 물러설 수 있는 거리(칸). 3.5</summary>
    /// <param name="leeway">남은 시간에서 반응 시간을 뺀 값(초)</param>
    public static double EvadeReach(UnitStats stats, double leeway) =>
        stats.MoveSpeed * (1.0 + stats.Agility / 200.0) * Math.Max(0.0, leeway);

    /// <summary>회피 성공률(%). 3.5</summary>
    public static double EvadeChance(double score, double attackerStrength, double spareDistance, double moraleBonus = 0.0) =>
        Math.Clamp(50.0 + (score - attackerStrength) * 0.35 + Math.Clamp(spareDistance * 10.0, 0.0, 20.0) + moraleBonus, 5.0, 95.0);

    /// <summary>점멸 성공률(%). 3.6</summary>
    public static double BlinkChance(double score, double attackerStrength, double moraleBonus = 0.0) =>
        Math.Clamp(50.0 + (score - attackerStrength) * 0.35 + moraleBonus, 5.0, 95.0);

    /// <summary>점멸에 드는 마나. 실패하면 두 배까지 잃는다. 3.6</summary>
    public static double BlinkMana(double maxMana, double mana, bool success) =>
        success ? maxMana * BlinkManaRatio : Math.Min(mana, maxMana * BlinkManaRatio * 2.0);

    /// <summary>패링 성공률(%). 3.7</summary>
    /// <param name="leeway">남은 시간에서 반응 시간을 뺀 값(초)</param>
    public static double ParryChance(double score, UnitStats attacker, double leeway, double moraleBonus = 0.0)
    {
        double technique = attacker.Strength * 0.60 + attacker.Focus * 0.40;
        double timing = Math.Clamp(leeway * 1000.0 / 20.0, 0.0, 15.0);
        return Math.Clamp(45.0 + (score - technique) * 0.30 + timing + moraleBonus, 3.0, 85.0);
    }

    /// <summary>방어력만 뺀 피해. 4</summary>
    public static double RawDamage(double power, double coefficient, double defense) =>
        Math.Max(1.0, Drop(power * coefficient - defense));

    /// <summary>그 공격이 방어력만 뺀 채로 주는 피해. 마법은 마력과 마법 방어력으로 셈한다. 4</summary>
    public static double RawDamage(DamageNature nature, double coefficient, UnitStats attacker, UnitStats target) => nature == DamageNature.Magic
        ? RawDamage(attacker.Magic, coefficient, target.MagicDefense)
        : RawDamage(attacker.Attack, coefficient, target.Defense);

    /// <summary>배율을 모두 곱한 뒤 한 번만 버린다. 4</summary>
    public static double ScaledDamage(double raw, double scale) => Math.Max(1.0, Drop(raw * scale));

    /// <summary>소수점 아래를 버린다. 딱 떨어져야 할 45가 44.999…로 셈되어 44가 되지 않게 한다.</summary>
    private static double Drop(double value) => Math.Floor(value + 1e-9);

    /// <summary>피격으로 흔들리는 정신력. 단계 보정을 하기 전의 값이다. 6</summary>
    /// <param name="before">맞기 전의 체력 비율</param>
    /// <param name="after">맞은 뒤의 체력 비율</param>
    /// <param name="lowest">이번 침공에서 지금까지 가장 낮았던 체력 비율</param>
    public static double MoraleDamage(double damage, double maxHealth, bool critical, double lowest, double after)
    {
        double share = damage / maxHealth * 100.0;
        double loss = Drop(share);
        if (critical)
            loss += Math.Max(1.0, Drop(loss * 0.25));
        if (lowest > 0.70 && after <= 0.70)
            loss += 2.0;
        if (lowest > 0.40 && after <= 0.40)
            loss += 4.0;
        if (lowest > 0.20 && after <= 0.20)
            loss += 6.0;
        loss += share switch
        {
            >= 35.0 => 6.0,
            >= 20.0 => 3.0,
            _ => 0.0,
        };
        return loss;
    }

    /// <summary>낮은 체력으로 버티는 동안 5초마다 잃는 정신력. 6</summary>
    public static double LowHealthDread(double healthRatio) => healthRatio switch
    {
        <= 0.10 => 3.0,
        <= 0.20 => 2.0,
        <= 0.30 => 1.0,
        _ => 0.0,
    };

    /// <summary>처치할 수 있으면 더하고, 마나를 많이 쓰면 뺀다. 2.3</summary>
    /// <remarks>문서는 다가가야 하는 칸마다 5점을 빼지만, 선 자리에서 쓸 수 있는 기술만 견주므로 그 차이는 생기지 않는다.</remarks>
    public static double SkillPriority(SkillDefinition skill, bool kills, double maxMana, double typeBonus) =>
        skill.Priority + typeBonus + (kills ? 20.0 : 0.0) - skill.Mana / Math.Max(maxMana, 1.0) * 10.0;

    /// <summary>한 명을 노리는 기술의 보정. 남은 체력을 많이 깎을수록 크다. 2.3</summary>
    public static double SingleBonus(double expectedDamage, double targetHealth) =>
        Math.Min(20.0, expectedDamage / Math.Max(1.0, targetHealth) * 40.0);

    /// <summary>넓게 때리는 기술의 보정. 2.3</summary>
    public static double AreaBonus(int cells, int targets) => cells * 2.0 + targets * 10.0;

    /// <summary>물러나며 쓰는 기술의 보정. 2.3</summary>
    public static double EvasiveBonus(int distance, double healthRatio, double? morale)
    {
        double danger = distance <= 1 ? 20.0 : distance == 2 ? 10.0 : 0.0;
        double wounded = healthRatio <= 0.20 ? 25.0 : healthRatio <= 0.40 ? 15.0 : 0.0;
        double shaken = morale is { } mind ? (mind <= -31.0 ? 20.0 : mind < 0.0 ? 10.0 : 0.0) : 0.0;
        return danger + Math.Max(wounded, shaken);
    }

    /// <summary>파고드는 기술의 보정. 2.3</summary>
    public static double BreakthroughBonus(int distance, bool straight) =>
        (distance is 2 or 3 ? 15.0 : distance is 4 or 5 ? 10.0 : 0.0) + (straight ? 15.0 : 0.0);
}

/// <summary>정신력의 일곱 단계(전투 연산 공식 6).</summary>
public enum MoraleStage
{
    /// <summary>공황</summary>
    Panic,

    /// <summary>공포</summary>
    Fear,

    /// <summary>긴장</summary>
    Tense,

    /// <summary>평범</summary>
    Plain,

    /// <summary>안정</summary>
    Steady,

    /// <summary>냉정</summary>
    Calm,

    /// <summary>흥분</summary>
    Thrilled,
}

/// <summary>단계마다 전투에 미치는 영향.</summary>
public static class Morale
{
    public static MoraleStage StageOf(double morale) => morale switch
    {
        > 70.0 => MoraleStage.Thrilled,
        > 40.0 => MoraleStage.Calm,
        > 10.0 => MoraleStage.Steady,
        >= -10.0 => MoraleStage.Plain,
        >= -40.0 => MoraleStage.Tense,
        >= -70.0 => MoraleStage.Fear,
        _ => MoraleStage.Panic,
    };

    public static double AttackScale(MoraleStage stage) => stage switch
    {
        MoraleStage.Thrilled => 1.10,
        MoraleStage.Fear => 0.90,
        MoraleStage.Panic => 0.80,
        _ => 1.0,
    };

    public static double WindupScale(MoraleStage stage) => stage == MoraleStage.Thrilled ? 0.95 : 1.0;

    public static double ReactionScale(MoraleStage stage) => stage switch
    {
        MoraleStage.Calm => 0.95,
        MoraleStage.Tense => 1.05,
        MoraleStage.Panic => 1.15,
        _ => 1.0,
    };

    public static double DefenseBonus(MoraleStage stage) => stage switch
    {
        MoraleStage.Thrilled => -5.0,
        MoraleStage.Calm => 5.0,
        MoraleStage.Fear => -10.0,
        MoraleStage.Panic => -20.0,
        _ => 0.0,
    };

    /// <summary>정신력이 줄 때 곱하는 값. 안정된 사람은 덜 흔들린다.</summary>
    public static double LossScale(MoraleStage stage) => stage == MoraleStage.Steady ? 0.95 : 1.0;

    /// <summary>−100~+100을 0~1의 비율로.</summary>
    public static double Ratio(double morale) => (morale + 100.0) / 200.0;
}
