using Grim.Core.Units;

namespace Grim.Core.Combat;

/// <summary>리더에게 강공격, 제압, 보호를 명령받은 사람이, 그 명령에 이어진 기술부터 쓰는 일. 쓸 수 있는 조건은 평소와 같다.</summary>
internal sealed class Drill(Game game, AttackChoice attacks, Support support)
{
    /// <summary>
    /// 받은 명령에 맞는 공격을 지금 할 수 있으면 한다. 기다리거나 다가가지는 않는다.
    /// 고치고 지키는 기술은 평소에도 공격보다 먼저 쓰므로 여기서 다루지 않는다.
    /// </summary>
    internal bool TryAttack(Unit unit)
    {
        if (unit.Mind?.DirectiveAt(game.Time) is not { } directive || Pick(unit, directive.Kind, directive.Target, attacksOnly: true) is not { } pick)
            return false;
        unit.Intent = Intent.Fight;
        game.Fighting.Begin(unit, pick.Slot, pick.On);
        return true;
    }

    /// <summary>그 명령에 이어진 기술 가운데 지금 쓸 수 있는 것과 쓸 상대. 차례가 앞선 것을, 차례가 같으면 평소에 더 낫게 치는 것을 고른다.</summary>
    /// <param name="marked">제압할 적</param>
    internal (int Slot, Unit On)? Pick(Unit unit, DirectiveKind kind, Unit? marked, bool attacksOnly)
    {
        (int Slot, Unit On)? best = null;
        int bestRank = int.MaxValue;
        double bestScore = 0.0;
        var skills = unit.Definition.Skills;
        for (int slot = 0; slot < skills.Count; slot++)
        {
            var skill = skills[slot];
            if (skill.Directives?.TryGetValue(kind, out int rank) != true || rank > bestRank)
                continue;
            bool isAttack = skill.Aim == SkillAim.Enemy;
            if ((attacksOnly && !isAttack) || (isAttack ? PreyOf(unit, slot, kind, marked) : WardOf(unit, slot, kind, marked)) is not { } on)
                continue;
            double score = isAttack ? attacks.Priority(unit, skill, on) : skill.Priority;
            if (rank < bestRank || score > bestScore)
                (best, bestRank, bestScore) = ((slot, on), rank, score);
        }
        return best;
    }

    /// <summary>
    /// 그 공격으로 칠 적. 강공격은 치던 적, 제압은 리더가 가리킨 적, 보호는 위험한 아군을 노리는 적이다.
    /// 방어 건물처럼 상태이상이 걸리지 않는 적은 묶으려 하지 않는다.
    /// </summary>
    private Unit? PreyOf(Unit unit, int slot, DirectiveKind kind, Unit? marked)
    {
        var enemies = kind switch
        {
            DirectiveKind.Strike => unit.Target is { } target ? [target] : [],
            DirectiveKind.Suppress => marked is not null ? [marked] : [],
            _ => support.MenacesOf(unit),
        };
        return enemies.FirstOrDefault(e => e.IsTargetable && (kind == DirectiveKind.Strike || e.Stats.Resistance < 100.0)
            && (unit.Awareness.Sees(e) || unit.Body.GapTo(e.Body) <= 1) && attacks.CanUse(unit, slot, e));
    }

    /// <summary>그 기술로 도울 아군. 제압이면 리더가 가리킨 적을 치는 아군만 친다.</summary>
    private Unit? WardOf(Unit unit, int slot, DirectiveKind kind, Unit? marked) =>
        game.Fighting.IsReady(unit, slot) && support.Patient(unit, unit.Definition.Skills[slot], unit.Room, marked) is { } ally
        && game.Dungeon.Reaches(unit.Body, ally.Body, unit.Definition.Skills[slot].Range)
        && (kind != DirectiveKind.Suppress || ally.Target == marked)
            ? ally : null;
}
