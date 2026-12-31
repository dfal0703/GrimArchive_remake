using Grim.Core;
using Grim.Core.Combat;
using Grim.Core.Data;
using Grim.Core.Geometry;
using Grim.Core.Humans;
using Grim.Core.Units;

namespace Grim.Tests;

/// <summary>인류의 정신력과 도주. 기획 문서 '전투 연산 공식' 6과 '후퇴·도주'의 검증 사례다.</summary>
public class MoraleTests
{
    [Theory]
    [InlineData(100.0, MoraleStage.Thrilled)]
    [InlineData(70.0, MoraleStage.Calm)]
    [InlineData(40.0, MoraleStage.Steady)]
    [InlineData(10.0, MoraleStage.Plain)]
    [InlineData(-10.0, MoraleStage.Plain)]
    [InlineData(-10.1, MoraleStage.Tense)]
    [InlineData(-40.0, MoraleStage.Tense)]
    [InlineData(-70.0, MoraleStage.Fear)]
    [InlineData(-70.1, MoraleStage.Panic)]
    public void 단계의_경계는_문서의_표를_따른다(double morale, MoraleStage expected) =>
        Assert.Equal(expected, Morale.StageOf(morale));

    [Fact]
    public void 맞으면_잃은_체력의_비율만큼_흔들리고_큰_피해와_처음_떨어진_체력이_더해진다()
    {
        // 최대 체력의 10%를 맞았다.
        Assert.Equal(10.0, CombatMath.MoraleDamage(10.0, 100.0, critical: false, lowest: 1.0, after: 0.9));
        // 20% 이상이면 3, 35% 이상이면 6이 더해진다. 70% 아래로 처음 떨어지면 2가 더해진다.
        Assert.Equal(23.0, CombatMath.MoraleDamage(20.0, 100.0, critical: false, lowest: 1.0, after: 0.8));
        Assert.Equal(43.0, CombatMath.MoraleDamage(35.0, 100.0, critical: false, lowest: 1.0, after: 0.65));
        // 이미 그 아래까지 떨어진 적이 있으면 다시 세지 않는다.
        Assert.Equal(10.0, CombatMath.MoraleDamage(10.0, 100.0, critical: false, lowest: 0.5, after: 0.6));
    }

    [Fact]
    public void 안정된_사람이_동료의_도주를_처음_보면_30에서_25점_25가_된다()
    {
        var (game, party) = TwoFighters();
        party[1].Morale = 30.0;
        game.Nerve.Mourn(party[1], Runaway(party[0]), wasLeader: false, seen: true);
        Assert.Equal(25.25, party[1].Morale, 6);
    }

    [Fact]
    public void 같은_도주를_다시_알려도_더_흔들리지_않고_다른_사람의_도주는_따로_센다()
    {
        var game = Stage.Empty();
        var party = game.Send(MissionKind.Explore, ("squire", 10, 41), ("novice_swordsman", 11, 41), ("novice_swordsman", 12, 41));
        party[0].Morale = 0.0;
        // 리더는 통솔력만큼 덜 흔들리므로 리더가 아닌 사람으로 잰다.
        var witness = party[2];
        witness.Morale = 0.0;
        game.Nerve.Mourn(witness, Runaway(party[1]), wasLeader: false, seen: true);
        game.Nerve.Mourn(witness, party[1], wasLeader: false, seen: true);
        Assert.Equal(-5.0, witness.Morale, 6);
        game.Nerve.Mourn(witness, Runaway(party[0]), wasLeader: false, seen: true);
        Assert.Equal(-10.0, witness.Morale, 6);
    }

    [Fact]
    public void 공황에서_5를_잃을_때마다_한_번씩_달아날지_정하고_나머지는_남는다()
    {
        var (_, party) = TwoFighters();
        var mind = party[1].Mind!;
        // 첫 판정에 실패하는 씨앗을 찾아, 판정 뒤에 남는 양과 다음 확률을 본다.
        for (ulong seed = 1; seed < 100; seed++)
        {
            var game = Stage.Empty(seed);
            var pair = game.Send(MissionKind.Explore, ("squire", 10, 41), ("novice_swordsman", 11, 41));
            var unit = pair[1];
            mind = unit.Mind!;
            unit.Morale = -75.0;
            game.Nerve.Shake(unit, 4.75);
            Assert.Equal(4.75, mind.PanicLoss, 6);
            game.Nerve.Shake(unit, 0.95);
            if (mind.IsFleeing)
                continue;
            Assert.Equal(0.70, mind.PanicLoss, 6);
            Assert.Equal(60.0, mind.FleeChance, 6);
            return;
        }
        Assert.Fail("달아나지 않는 판이 없다.");
    }

    [Fact]
    public void 정신력이_바닥나면_반드시_달아나고_리더의_명령은_끝난다()
    {
        var (game, party) = TwoFighters();
        var leader = party[0];
        leader.Morale = -99.0;
        game.Nerve.Shake(leader, 50.0);
        Assert.Equal(-100.0, leader.Morale);
        Assert.True(leader.Mind!.IsFleeing);
        Assert.Null(leader.Mind.Party.Leader);
        // 남은 사람은 저마다 판단한다. 도주한 사람의 무리에 끌려가지 않는다.
        Assert.NotEqual(leader.Mind.Squad, party[1].Mind!.Squad);
        Assert.False(party[1].Mind!.IsAlone);
    }

    [Fact]
    public void 한번_달아나기_시작하면_마음을_추슬러도_돌아오지_않는다()
    {
        var (game, party) = TwoFighters();
        var unit = party[1];
        unit.Morale = -100.0;
        game.Nerve.Shake(unit, 1.0);
        unit.Morale = 80.0;
        game.Run(0.5);
        Assert.True(unit.Mind!.IsFleeing);
    }

    [Fact]
    public void 리더를_잃은_것을_안_때부터_10초_동안_능력치가_이할_준다()
    {
        var (game, party) = TwoFighters();
        double attack = party[1].Stats.Attack;
        party[1].Facing = Facing.West;
        game.Fighting.HurtBy(party[0], 1e9);
        Assert.True(party[1].Has(StatusKind.Shock));
        Assert.Equal(attack * 0.8, party[1].Stats.Attack, 6);
        Assert.Null(party[1].Mind!.Party.Leader);
        party[1].Freeze();
        game.Run(10.1);
        Assert.False(party[1].Has(StatusKind.Shock));
    }

    private static (Game Game, List<Unit> Party) TwoFighters()
    {
        var game = Stage.Empty();
        return (game, game.Send(MissionKind.Explore, ("squire", 10, 41), ("novice_swordsman", 11, 41)));
    }

    private static Unit Runaway(Unit unit)
    {
        unit.Mind!.IsFleeing = true;
        return unit;
    }
}
