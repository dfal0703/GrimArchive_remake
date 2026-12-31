using Grim.Core;
using Grim.Core.Data;
using Grim.Core.Humans;
using Grim.Core.Units;

namespace Grim.Tests;

/// <summary>물러나고 쉬는 기준. 기획 문서 '후퇴·도주'의 검증 사례다.</summary>
public class RetreatTests
{
    private static readonly Tuning.HumanTuning Tuning = Stage.Data.Tuning.Humans;

    [Theory]
    [InlineData(0.60, 0.40, true)]
    [InlineData(0.599, 0.40, false)]
    [InlineData(0.60, 0.399, false)]
    public void 쉬기는_평균_체력_60과_정신력_40을_모두_채워야_끝난다(double health, double morale, bool expected) =>
        Assert.Equal(expected, Expeditions.IsRestored(health, morale, Tuning));

    [Fact]
    public void 평균은_사람마다의_비율을_낸_뒤에_낸다()
    {
        // 최대 100과 200인 두 사람이 100과 40이 남았으면 60%다. 합쳐서 나눈 46.7%가 아니다.
        var game = Stage.Empty();
        var party = game.Send(MissionKind.Explore, ("squire", 10, 41), ("squire", 11, 41));
        party[0].Health = party[0].Base.MaxHealth;
        party[1].Health = party[1].Base.MaxHealth * 0.2;
        Assert.Equal(0.6, Expeditions.Condition(party).Health, 6);
    }

    [Fact]
    public void 체력_30과_90_정신력_30과_50인_두_사람은_쉬기를_마친다()
    {
        var game = Stage.Empty();
        var party = game.Send(MissionKind.Explore, ("squire", 10, 41), ("squire", 11, 41));
        party[0].Health = party[0].Base.MaxHealth * 0.3;
        party[1].Health = party[1].Base.MaxHealth * 0.9;
        party[0].Morale = -40.0;
        party[1].Morale = 0.0;
        var (health, morale) = Expeditions.Condition(party);
        Assert.Equal((0.6, 0.4), (Math.Round(health, 6), Math.Round(morale, 6)));
        Assert.True(Expeditions.IsRestored(health, morale, Tuning));
    }

    [Theory]
    [InlineData(MissionKind.Explore, 0.21, 0.5, false)]
    [InlineData(MissionKind.Explore, 0.20, 0.5, true)]
    [InlineData(MissionKind.Explore, 0.5, 0.15, true)]
    [InlineData(MissionKind.Occupy, 0.40, 0.5, true)]
    [InlineData(MissionKind.Occupy, 0.41, 0.30, true)]
    [InlineData(MissionKind.Occupy, 0.41, 0.31, false)]
    public void 파티가_물러나는_기준은_점령_파티가_더_이르다(MissionKind mission, double health, double morale, bool expected) =>
        Assert.Equal(expected, Expeditions.MustRetreat((health, morale), mission, Tuning));

    [Theory]
    [InlineData(2.0, 8.0)]
    [InlineData(5.0, 8.0)]
    [InlineData(10.0, 13.0)]
    public void 모이는_시간은_8초이고_늦는_사람이_있으면_도착보다_3초_더_기다린다(double latest, double expected) =>
        Assert.Equal(expected, Expeditions.PatienceFor(latest, Tuning), 6);

    [Fact]
    public void 쉬는_동안에는_정신력이_1초에_1씩_체력이_두_배로_돌아온다()
    {
        var game = Stage.Empty();
        var unit = game.Send(MissionKind.Explore, ("squire", 10, 41), ("squire", 11, 41))[1];
        unit.Freeze();
        unit.Mind!.Squad.Members[0].Freeze().Morale = -70.0;
        unit.Mind.Squad.Stage = SquadStage.Rest;
        unit.Morale = -70.0;
        unit.Health = 60.0;
        for (int i = 0; i < 60 * 10; i++)
        {
            // 쉬는 시간은 방마다 10초가 끝이므로, 회복만 재려고 무리의 시계를 붙들어 둔다.
            unit.Mind.Squad.Elapsed = 0.0;
            game.Step();
        }
        Assert.Equal(-60.0, unit.Morale, 3);
        Assert.Equal(60.0 + unit.Base.Regeneration * 2.0 * 10.0, unit.Health, 3);
    }

    [Fact]
    public void 탐험하는_동안에는_정신력이_저절로_돌아오지_않는다()
    {
        var game = Stage.Empty();
        var unit = game.Send(MissionKind.Explore, ("squire", 10, 41), ("squire", 11, 41))[1];
        unit.Freeze();
        unit.Morale = 0.0;
        unit.Health = 80.0;
        game.Run(10.0);
        Assert.Equal(0.0, unit.Morale, 6);
        Assert.Equal(80.0 + unit.Base.Regeneration * 10.0, unit.Health, 3);
    }

    [Fact]
    public void 리더가_없는_사람은_체력이_이할_아래면_혼자_나가고_나아져도_돌이키지_않는다()
    {
        var game = Stage.Empty();
        var unit = game.Send(MissionKind.Explore, hasLeader: false, ("novice_swordsman", 11, 43))[0];
        unit.Health = unit.Base.MaxHealth * 0.19;
        Assert.True(game.RunUntil(() => unit.Mind!.IsWithdrawing, 1.0));
        unit.Health = unit.Base.MaxHealth * 0.25;
        Assert.True(game.RunUntil(() => unit.IsGone, 30.0));
        Assert.True(unit.Mind!.IsWithdrawing);
    }

    [Fact]
    public void 리더가_이끄는_파티는_평균_체력이_이할로_떨어지면_함께_나간다()
    {
        var game = Stage.Empty();
        var party = game.Send(MissionKind.Explore, ("squire", 10, 43), ("novice_swordsman", 11, 43));
        foreach (var unit in party)
            unit.Health = unit.Base.MaxHealth * 0.19;
        var events = game.Run(0.5);
        Assert.Contains(events, e => e is Said { Topic: SpeechTopic.Withdraw });
        Assert.True(game.RunUntil(() => party.All(u => u.IsGone), 40.0));
        Assert.Equal(2, party[0].Mind!.Party.Survivors);
    }
}
