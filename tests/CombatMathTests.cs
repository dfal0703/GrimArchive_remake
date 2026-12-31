using Grim.Core.Combat;
using Grim.Core.Data;
using Grim.Core.Units;

namespace Grim.Tests;

/// <summary>기획 문서 '전투 연산 공식'의 식과 표가 그대로 계산되는지.</summary>
public class CombatMathTests
{
    private static UnitStats Stats(string unit) => UnitStats.Of(Stage.Data.Unit(unit).Stats);

    [Fact]
    public void 가장_높은_수비_점수만_두_배로_세어_방어를_고른다()
    {
        // 문서의 예: 점수 100, 120, 60, 50이면 22.2%, 53.3%, 13.3%, 11.1%.
        double[] weights = CombatMath.DefenseWeights([100.0, 120.0, 60.0, 50.0]);
        double sum = weights.Sum();
        Assert.Equal([22.2, 53.3, 13.3, 11.1], weights.Select(w => Math.Round(w / sum * 100.0, 1)));
    }

    [Fact]
    public void 방어력을_빼고도_적어도_1은_깎는다()
    {
        Assert.Equal(21.0, CombatMath.RawDamage(20.0, 1.55, 10.0));
        Assert.Equal(1.0, CombatMath.RawDamage(5.0, 1.0, 100.0));
    }

    [Fact]
    public void 배율은_모두_곱한_뒤_한_번만_버린다()
    {
        // 정신 공격 12 × 1.25에 기습 1.5를 곱하면 22다. 15 × 1.5를 먼저 버린 값이 아니다.
        Assert.Equal(22.0, CombatMath.ScaledDamage(12.0, 1.25 * CombatMath.AmbushScale));
        Assert.Equal(15.0, CombatMath.ScaledDamage(12.0, 1.25));
    }

    [Theory]
    [InlineData(100.0, 100.0, 55.0)]
    [InlineData(500.0, 100.0, 95.0)]
    [InlineData(0.0, 500.0, 5.0)]
    public void 막기_성공률은_5에서_95_사이다(double score, double strength, double expected) =>
        Assert.Equal(expected, CombatMath.GuardChance(score, strength), 6);

    [Fact]
    public void 막은_만큼_피해가_줄고_적어도_1은_맞는다()
    {
        Assert.Equal(45.0, CombatMath.GuardedDamage(100.0, 55.0));
        Assert.Equal(1.0, CombatMath.GuardedDamage(3.0, 95.0));
    }

    [Fact]
    public void 회피는_남는_거리만큼_쉬워진다()
    {
        Assert.Equal(50.0, CombatMath.EvadeChance(100.0, 100.0, 0.0), 6);
        Assert.Equal(60.0, CombatMath.EvadeChance(100.0, 100.0, 1.0), 6);
        Assert.Equal(70.0, CombatMath.EvadeChance(100.0, 100.0, 9.0), 6);
    }

    [Fact]
    public void 점멸은_마나를_삼할_쓰고_실패하면_두_배까지_잃는다()
    {
        Assert.Equal(30.0, CombatMath.BlinkMana(100.0, 100.0, success: true), 6);
        Assert.Equal(60.0, CombatMath.BlinkMana(100.0, 100.0, success: false), 6);
        Assert.Equal(40.0, CombatMath.BlinkMana(100.0, 40.0, success: false), 6);
    }

    [Fact]
    public void 반응_속도가_100이면_위협을_알아차리는_데_300밀리초가_걸린다()
    {
        var stats = Stats("tumbler") with { Reaction = 100.0 };
        Assert.Equal(0.3, CombatMath.ReactionSeconds(stats), 6);
    }

    [Fact]
    public void 준비_시간은_공격_속도로_나누고_물리는_200_마법은_250밀리초보다_짧아지지_않는다()
    {
        var swing = Stage.Data.Unit("tumbler").Basic with { Windup = 550.0, Nature = DamageNature.Physical };
        var slow = Stats("tumbler") with { AttackSpeed = 100.0 };
        Assert.Equal(0.55, CombatMath.Windup(swing, slow), 6);
        Assert.Equal(0.2, CombatMath.Windup(swing, slow with { AttackSpeed = 1000.0 }), 6);
    }

    [Fact]
    public void 쿨타임_감소는_절반까지만_먹는다()
    {
        var skill = Stage.Data.Unit("tumbler").Skills[1] with { Cooldown = 8.0 };
        Assert.Equal(4.0, CombatMath.Cooldown(skill, Stats("tumbler") with { Haste = 90.0 }), 6);
    }

    [Fact]
    public void 마나를_많이_쓰는_기술과_다가가야_하는_기술은_뒤로_밀린다()
    {
        var skill = Stage.Data.Unit("tumbler").Basic with { Priority = 50.0, Mana = 0.0 };
        double here = CombatMath.SkillPriority(skill, kills: false, extraSteps: 0, maxMana: 100.0, typeBonus: 0.0);
        Assert.Equal(60.0, here, 6);
        Assert.Equal(80.0, CombatMath.SkillPriority(skill, kills: true, extraSteps: 0, maxMana: 100.0, typeBonus: 0.0), 6);
        // 추가로 다가가는 칸마다 5점씩 빠져 음수가 되어도 그대로 둔다.
        Assert.Equal(40.0, CombatMath.SkillPriority(skill, kills: false, extraSteps: 4, maxMana: 100.0, typeBonus: 0.0), 6);
        Assert.Equal(57.0, CombatMath.SkillPriority(skill with { Mana = 30.0 }, kills: false, extraSteps: 0, maxMana: 100.0, typeBonus: 0.0), 6);
    }

    [Fact]
    public void 물러나며_쓰는_기술은_다친_것과_흔들린_것_가운데_큰_쪽만_센다()
    {
        // 위험 거리 20 + max(낮은 체력 25, 낮은 정신력 20).
        Assert.Equal(45.0, CombatMath.EvasiveBonus(1, 0.15, -50.0), 6);
        Assert.Equal(20.0, CombatMath.EvasiveBonus(9, 1.0, -50.0), 6);
        Assert.Equal(0.0, CombatMath.EvasiveBonus(9, 1.0, null), 6);
    }
}
