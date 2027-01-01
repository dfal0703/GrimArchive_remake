using Grim.Core.Combat;
using Grim.Core.Units;

namespace Grim.Core.Humans;

/// <summary>
/// 싸움에서 리더가 내리는 명령. 리더가 지금 제 눈으로 보는 적만 견주고, 말이 닿는 사람만 명령을 받는다.
/// 명령은 기다리게 하지 않는다. 명령이 없어도 저마다 알아서 싸운다.
/// </summary>
internal sealed class Captain(Game game)
{
    private Tuning.DirectiveTuning Tuning => game.Tuning.Humans.Directives;

    /// <summary>싸움을 살피고, 내릴 명령이 있으면 하나를 내린다.</summary>
    internal void Command(Squad squad)
    {
        if (squad.Leader is not { IsPresent: true } leader || squad.Stage == SquadStage.Withdraw
            || !squad.Members.Any(m => m.Target is not null || m.Alert > 0.0))
        {
            squad.Battle = null;
            return;
        }
        var battle = squad.Battle ??= new Battle();
        if (battle.Focus is { } old && !(old.IsTargetable && squad.Members.Any(m => m.Mind!.FocusOn(squad) == old)))
        {
            battle.Focus = null;
            battle.Dropped.Add(old);
        }
        if (leader.IsHelpless || game.Time < squad.Party.NextDirective)
            return;

        var seen = leader.Awareness.Enemies
            .Where(e => e.Value.InSight && e.Key.IsTargetable && e.Key.Room == leader.Room).Select(e => e.Key)
            .OrderBy(e => e.Body.GapTo(leader.Body)).ThenBy(e => e.Id).ToList();
        if (seen.Count == 0)
            return;
        var hands = squad.Members.Where(m => m != leader && m.IsPresent && game.Senses.CanTell(leader, m)).ToList();
        if (hands.Count == 0)
            return;
        hands.Add(leader);
        double leadership = leader.Stats.Leadership + 1e-9;
        if (leadership >= Tuning.FocusLeadership && ChooseFocus(squad, leader, battle, seen) is { } prey)
        {
            Mark(squad, leader, battle, hands, prey);
            return;
        }
        if (leadership < Tuning.ActionLeadership || squad.Party.Plan.Concept is not { } concept)
            return;
        foreach (var kind in concept.Directives)
        {
            bool isGiven = kind switch
            {
                DirectiveKind.Strike => TryStrike(squad, battle, seen, hands),
                DirectiveKind.Suppress => TrySuppress(squad, battle, seen, hands),
                _ => TryProtect(squad, hands),
            };
            if (isGiven)
                return;
        }
    }

    /// <summary>리더가 그 적을 먼저 쓰러뜨려야 한다고 보는 정도. 리더 자신의 역할은 따지지 않는다.</summary>
    private double Score(Unit leader, Unit enemy)
    {
        var mind = leader.Mind!;
        bool isFeared = !enemy.Definition.Structure && mind.Party.Plan.Concept?.Fears == enemy.Definition.Role;
        return mind.Briefing.DangerOf(enemy.Definition) * Targeting.KindScale(enemy.Definition) * (isFeared ? Tuning.FearScale : 1.0);
    }

    // 집중 공격

    /// <summary>함께 칠 적. 다른 적들보다 훨씬 위험하거나, 지금 함께 치는 적보다 더 위험해야 한다.</summary>
    private Unit? ChooseFocus(Squad squad, Unit leader, Battle battle, List<Unit> seen)
    {
        // 점수가 같으면 가까운 쪽이 앞에 남는다.
        var ranked = seen.OrderByDescending(e => Score(leader, e)).ToList();
        if (battle.Focus is { } now)
        {
            return ranked.FirstOrDefault(e => e != now) is { } other && !battle.Dropped.Contains(other)
                && Score(leader, other) >= Score(leader, now) * Tuning.SwitchFocus ? other : null;
        }
        return ranked.Count >= 2 && !battle.Dropped.Contains(ranked[0])
            && Score(leader, ranked[0]) >= Score(leader, ranked[1]) * Tuning.NewFocus ? ranked[0] : null;
    }

    private void Mark(Squad squad, Unit leader, Battle battle, List<Unit> hands, Unit prey)
    {
        battle.Focus = prey;
        battle.HasNewFocus = true;
        foreach (var hand in hands)
        {
            hand.Mind!.Focus = new FocusOrder(squad, prey);
            if (!hand.Awareness.Enemies.ContainsKey(prey))
                hand.Awareness.Note(prey, prey.At, game.Time, inSight: false);
        }
        Announce(squad, leader, SpeechTopic.FocusFire, prey.Name);
    }

    // 강공격, 제압, 보호

    /// <summary>싸움의 고비에 강공격을 명령한다. 싸움이 막 시작됐거나, 함께 칠 적을 새로 정했거나, 치던 적이 쓰러질 듯하거나 꼼짝 못 할 때다.</summary>
    private bool TryStrike(Squad squad, Battle battle, List<Unit> seen, List<Unit> hands)
    {
        var fought = seen.Where(e => squad.Members.Any(m => m.Target == e)).ToList();
        if (fought.Count == 0)
            return false;
        var weak = fought.Where(e => e.HealthRatio <= Tuning.LowHealth + 1e-9 && squad.Leader!.Mind!.Briefing.Knows(e.Definition, Insight.Health)).ToList();
        bool isTime = battle.IsFresh || (battle.HasNewFocus && battle.Focus is not null)
            || fought.Any(e => e.IsDisabled) || weak.Any(e => !battle.Weakened.Contains(e));
        if (!isTime || !hands.Any(h => game.Tactics.CanFollow(h, DirectiveKind.Strike, null)))
            return false;
        battle.IsFresh = false;
        battle.HasNewFocus = false;
        battle.Weakened.UnionWith(weak);
        Give(squad, hands, DirectiveKind.Strike, null, SpeechTopic.StrikeHard, null);
        return true;
    }

    /// <summary>
    /// 뒤에서 싸우는 아군에게 붙은 적을 먼저, 없으면 아군과 붙어 싸우는 적 하나를 제압하라고 한다.
    /// 지난번에 제압하라고 한 적이 그 가운데 있으면 그대로 두고, 아니면 가장 위험한 적을 고른다.
    /// </summary>
    private bool TrySuppress(Squad squad, Battle battle, List<Unit> seen, List<Unit> hands)
    {
        var pool = seen.Where(e => e.Target is { } prey && squad.Members.Contains(prey) && IsBackline(prey) && e.IsFighting(game.Time)
            && e.Body.GapTo(prey.Body) <= 1 && hands.Any(h => game.Tactics.CanBind(h, e))).ToList();
        if (pool.Count == 0)
        {
            pool = seen.Where(e => squad.Members.Any(m => (m.Target == e || e.Target == m) && m.Body.GapTo(e.Body) <= 1)
                && hands.Any(h => game.Tactics.CanFollow(h, DirectiveKind.Suppress, e))).ToList();
        }
        if (pool.Count == 0)
            return false;
        var enemy = battle.Suppressed is { } last && pool.Contains(last) ? last : pool.MaxBy(e => Score(squad.Leader!, e))!;
        battle.Suppressed = enemy;
        Give(squad, hands, DirectiveKind.Suppress, enemy, SpeechTopic.Suppress, enemy.Name);
        return true;
    }

    private static bool IsBackline(Unit unit) => unit.Definition.IsRanged || unit.Definition.Class == HumanClass.Healer;

    /// <summary>눈앞의 아군이나 리더 자신이 위험하면 보호를 명령한다. 누구를 도울지는 저마다 고른다.</summary>
    private bool TryProtect(Squad squad, List<Unit> hands)
    {
        var leader = squad.Leader!;
        var weakest = game.Tactics.InPeril(leader.Side).Where(a => a == leader || game.Senses.CanSee(leader, a)).MinBy(a => a.HealthRatio);
        if (weakest is null || !hands.Any(h => game.Tactics.CanFollow(h, DirectiveKind.Protect, null)))
            return false;
        Give(squad, hands, DirectiveKind.Protect, null, weakest == leader ? SpeechTopic.ProtectMe : SpeechTopic.Protect, weakest.Name);
        return true;
    }

    private void Give(Squad squad, List<Unit> hands, DirectiveKind kind, Unit? target, SpeechTopic topic, string? subject)
    {
        var directive = new Directive(kind, squad, target, game.Time + Tuning.Seconds);
        foreach (var hand in hands)
            hand.Mind!.Directive = directive;
        Announce(squad, squad.Leader!, topic, subject);
    }

    private void Announce(Squad squad, Unit leader, SpeechTopic topic, string? subject)
    {
        squad.Party.NextDirective = game.Time + Tuning.Cooldown;
        game.Say(leader, topic, subject);
    }
}
