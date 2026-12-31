using Grim.Core.Combat;
using Grim.Core.Units;

namespace Grim.Core.Humans;

/// <summary>
/// 인류의 정신력. 맞고, 동료를 잃고, 궁지에 몰리면 흔들리고, 공황에 빠지면 파티를 버리고 달아난다.
/// 기획 문서 '전투 연산 공식' 6과 '후퇴·도주'를 따른다.
/// </summary>
internal sealed class Nerve(Game game)
{
    /// <summary>낮은 체력으로 버티는 두려움이 쌓이는 간격(초).</summary>
    private const double DreadInterval = 5.0;

    /// <summary>공황에서 이만큼 더 잃을 때마다 달아날지 정한다.</summary>
    private const double PanicStep = 5.0;

    private const double PanicEdge = -70.0;
    private const double FirstFleeChance = 50.0;
    private const double FleeChanceStep = 10.0;

    /// <summary>리더를 잃은 충격이 이어지는 시간(초)과 줄어드는 능력치의 비율.</summary>
    private const double ShockSeconds = 10.0;

    private const double ShockRatio = 0.2;

    /// <summary>큰 피해로 치는 최대 체력의 비율.</summary>
    private const double HeavyHit = 0.2;

    internal void Step(Unit unit, double dt)
    {
        var mind = unit.Mind!;
        if (mind.Squad.Stage == SquadStage.Rest && unit.Target is null && !mind.IsAlone)
            Recover(unit, mind, dt);

        if (CombatMath.LowHealthDread(unit.HealthRatio) is > 0.0 and var dread)
        {
            mind.DreadSeconds += dt;
            if (mind.DreadSeconds < DreadInterval)
                return;
            mind.DreadSeconds -= DreadInterval;
            Shake(unit, dread);
        }
        else
        {
            mind.DreadSeconds = 0.0;
        }
    }

    internal void OnHurt(Unit unit, double damage, bool critical, Unit? attacker)
    {
        var mind = unit.Mind!;
        double loss = CombatMath.MoraleDamage(damage, unit.Base.MaxHealth, critical, mind.LowestHealth, unit.HealthRatio);
        mind.LowestHealth = Math.Min(mind.LowestHealth, unit.HealthRatio);
        if (attacker is not null && damage >= unit.Base.MaxHealth * HeavyHit)
            game.Scouting.Record(ExperienceKind.HeavyHit, attacker.Definition.Id, unit, unit.At);
        if (unit.IsAlive)
            Shake(unit, loss);
    }

    /// <summary>정신력이 준다. 안정된 사람과 리더는 덜 흔들린다.</summary>
    internal void Shake(Unit unit, double loss)
    {
        if (loss <= 0.0 || unit.Mind is not { } mind || !unit.IsAlive)
            return;
        double scale = Morale.LossScale(Morale.StageOf(unit.Morale));
        if (unit.Mind.Party.Leader == unit)
            scale *= 1.0 - unit.Stats.Leadership * 0.005;
        Set(unit, mind, unit.Morale - loss * scale);
    }

    private void Recover(Unit unit, HumanMind mind, double amount)
    {
        if (unit.Morale >= 100.0)
            return;
        // 조금이라도 마음을 추스르면 달아날 마음은 처음으로 돌아간다.
        mind.FleeChance = FirstFleeChance;
        mind.PanicLoss = 0.0;
        Set(unit, mind, unit.Morale + amount);
    }

    private void Set(Unit unit, HumanMind mind, double morale)
    {
        double before = unit.Morale;
        var stage = Morale.StageOf(before);
        unit.Morale = Math.Clamp(morale, -100.0, 100.0);
        if (Morale.StageOf(unit.Morale) != stage)
        {
            game.Units.Refresh(unit);
            if (Morale.StageOf(unit.Morale) == MoraleStage.Panic && stage != MoraleStage.Panic)
                game.Say(unit, SpeechTopic.Panicked);
        }
        if (mind.IsFleeing)
            return;
        if (unit.Morale <= -100.0)
        {
            Flee(unit, mind);
            return;
        }
        if (unit.Morale >= PanicEdge || unit.Morale >= before)
            return;
        mind.PanicLoss += Math.Min(before, PanicEdge) - unit.Morale;
        while (mind.PanicLoss >= PanicStep)
        {
            mind.PanicLoss -= PanicStep;
            if (game.Dice.Chance(mind.FleeChance))
            {
                Flee(unit, mind);
                return;
            }
            mind.FleeChance = Math.Min(100.0, mind.FleeChance + FleeChanceStep);
        }
    }

    /// <summary>모든 것을 내던지고 달아난다. 돌이키지 않는다.</summary>
    private void Flee(Unit unit, HumanMind mind)
    {
        mind.IsFleeing = true;
        mind.Chore = null;
        game.Fighting.Cancel(unit);
        game.Goods.PutDownLoad(unit);
        game.Say(unit, SpeechTopic.Fled);
        game.Expeditions.OnFled(unit);
    }

    /// <summary>동료를 잃은 것을 알게 되었다. 같은 일로는 한 번만 흔들린다.</summary>
    /// <param name="seen">직접 보았는지. 거짓이면 전해 들었다</param>
    internal void Mourn(Unit unit, Unit lost, bool wasLeader, bool seen)
    {
        var mind = unit.Mind!;
        if (!mind.Mourned.Add(lost))
            return;
        bool fled = lost.Mind!.IsFleeing;
        double loss = (fled, wasLeader, seen) switch
        {
            (true, true, _) => 10.0,
            (true, false, _) => 5.0,
            (false, true, true) => 20.0,
            (false, true, false) => 10.0,
            (false, false, true) => 10.0,
            _ => 5.0,
        };
        if (wasLeader && !fled)
        {
            unit.Apply(new Status(StatusKind.Shock, ShockSeconds, ShockRatio, null));
            game.Units.Refresh(unit);
            game.Emit(new StatusApplied(unit, StatusKind.Shock));
        }
        Shake(unit, loss);
    }
}
