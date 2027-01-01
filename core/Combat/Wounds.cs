using Grim.Core.Humans;
using Grim.Core.Units;

namespace Grim.Core.Combat;

/// <summary>다치고, 낫고, 상태가 걸리고 풀리는 일.</summary>
internal sealed class Wounds(Game game)
{
    /// <summary>체력을 깎는다. 보호막과 겹과 대신 맞는 인형을 차례로 따진다.</summary>
    internal void Hurt(Unit target, double damage, Unit? attacker, bool critical = false)
    {
        if (!target.IsAlive)
            return;
        if (target.Shield > 0.0)
        {
            double absorbed = Math.Min(target.Shield, damage);
            target.Shield -= absorbed;
            damage -= absorbed;
        }
        if (damage > 0.0 && target.Definition.Trait(TraitKind.StandIn) is { } standIn && NearestDoll(target) is { } doll)
        {
            double shared = Math.Floor(damage * standIn.Value);
            damage -= shared;
            if (shared > 0.0)
            {
                game.Emit(new Harmed(doll, shared, null));
                Hurt(doll, shared, attacker);
            }
        }
        if (damage <= 0.0)
            return;

        target.LastFought = game.Time;
        target.LastHurt = game.Time;
        target.LastAttacker = attacker ?? target.LastAttacker;
        // 독 같은 것이 조금씩 갉아먹는 피해에는 때린 사람이 없다.
        if (attacker is not null)
            game.Goods.DropPack(target);
        if (damage >= target.Base.MaxHealth * 0.1)
            game.Senses.Noise(target.Eye, NoiseKind.Cry, target);
        if (damage >= target.Health && target.Shells > 1)
        {
            // 겹이 깨지면 넘친 피해는 사라지고, 안에 있던 다음 겹이 온전한 몸으로 나온다.
            target.Shells--;
            target.Health = target.Base.MaxHealth;
            game.Emit(new ShellBroken(target));
            return;
        }
        if (damage >= target.Health && !target.HasPlayedDead && target.Definition.Trait(TraitKind.PlayDead) is { } trick)
        {
            target.HasPlayedDead = true;
            target.Health = 1.0;
            game.Fighting.Cancel(target);
            Afflict(target, new StatusEffect(StatusKind.PlayDead, trick.Value), target);
            return;
        }

        target.Health = Math.Max(0.0, target.Health - damage);
        if (target.IsHuman)
            game.Nerve.OnHurt(target, damage, critical, attacker);
        if (target.Health <= 0.0)
            game.Units.Die(target, attacker);
        else
            game.Senses.FeelBlow(target, attacker);
    }

    /// <summary>때린 사람이 없는 피해를 준다. 죽었으면 참이다.</summary>
    internal bool HurtBy(Unit target, double damage, StatusKind? status = null)
    {
        game.Emit(new Harmed(target, damage, status));
        Hurt(target, damage, null);
        return !target.IsAlive;
    }

    /// <summary>체력을 채운다. 고친 이의 특성에 따라 둘레의 아군도 조금 낫는다.</summary>
    internal void Heal(Unit target, double amount, Unit? healer)
    {
        if (!target.IsAlive)
            return;
        Restore(target, amount);
        if (healer?.Definition.Trait(TraitKind.SpillingLight) is not { } light)
            return;
        foreach (var ally in game.Units)
        {
            if (ally != target && ally.IsPresent && ally.Side == target.Side && ally.Body.GapTo(target.Body) <= 1)
                Restore(ally, amount * light.Value);
        }
    }

    private void Restore(Unit target, double amount)
    {
        double healed = Math.Min(amount * (target.Status(StatusKind.HealCut)?.Value ?? 1.0), target.Base.MaxHealth - target.Health);
        target.LastHealed = game.Time;
        if (healed < 0.5)
            return;
        target.Health += healed;
        game.Emit(new Healed(target, healed));
    }

    /// <summary>상태를 건다. 버티는 힘이 셀수록 경직이 짧다.</summary>
    internal void Afflict(Unit target, StatusEffect effect, Unit source)
    {
        if (!target.IsAlive)
            return;
        double seconds = effect.Status == StatusKind.Stagger
            ? effect.Seconds * 100.0 / (100.0 + target.Stats.Resistance)
            : effect.Seconds;
        target.Apply(new Status(effect.Status, seconds, effect.Value, source));
        if (target.IsHuman && target.IsEnemyOf(source))
            game.Scouting.Record(ExperienceKind.Afflicted, source.Definition.Id, target, target.At);
        if (effect.Status is StatusKind.Stun or StatusKind.Caught or StatusKind.Lock)
            game.Fighting.Cancel(target);
        game.Units.Refresh(target);
        game.Emit(new StatusApplied(target, effect.Status));
    }

    /// <summary>걸린 상태의 시간이 흐른다. 독은 1초마다 다치게 하고, 수선은 낫게 한다.</summary>
    internal void StepStatuses(Unit unit, double dt)
    {
        if (unit.Statuses.Count == 0)
            return;
        // 독으로 쓰러지는 순간 새 상태가 걸릴 수 있어서 뒤에서부터 돈다.
        for (int i = unit.Statuses.Count - 1; i >= 0; i--)
        {
            var status = unit.Statuses[i];
            status.Remaining -= dt;
            if (status.Kind is not (StatusKind.Poison or StatusKind.Mend))
                continue;
            status.Tick += dt;
            if (status.Tick < 1.0)
                continue;
            status.Tick -= 1.0;
            if (status.Kind == StatusKind.Mend)
                Heal(unit, status.Value, null);
            else if (HurtBy(unit, status.Value, StatusKind.Poison))
                return;
        }
        if (unit.RemoveExpired() > 0)
            game.Units.Refresh(unit);
    }

    /// <summary>불러낸 이 대신 맞아 줄 가장 가까운 인형.</summary>
    private Unit? NearestDoll(Unit master) => game.Units
        .Where(u => u.IsPresent && u.IsDollOf(master))
        .MinBy(u => u.Body.GapTo(master.Body));
}
