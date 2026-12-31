using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Core.Combat;

/// <summary>싸우려고 서는 자리를 셈한다.</summary>
public static class Stance
{
    /// <summary>
    /// 그 적과 싸우려고 서는 자리. 떨어져 싸우는 유닛은 쏜 것이 벽에 걸리지 않는 곳에, 앞면으로 휩쓰는 유닛은 그 적을 앞면에 두는 곳에 선다.
    /// </summary>
    public static PathGoal Against(Unit unit, CellRect enemy)
    {
        int range = unit.Definition.FightingRange;
        var opening = range > 1 ? Opening.Shot : unit.Definition.Basic.Area == SkillArea.FrontRow ? Opening.Face : Opening.Sight;
        return PathGoal.Within(enemy, range, opening);
    }

    /// <summary>그 자리에 서면 평소 싸우는 거리에서 칠 수 있는지.</summary>
    internal static bool CanHitFrom(Dungeon dungeon, Unit unit, CellRect body, CellRect enemy)
    {
        var stance = Against(unit, enemy);
        return dungeon.Reaches(body, enemy, stance.Far, stance.Opening);
    }

    /// <summary>적이 곁에 붙어 있는지.</summary>
    internal static bool HasEnemyBeside(Dungeon dungeon, Unit unit) => EnemiesBeside(dungeon, unit, unit.Body) > 0;

    /// <summary>그 자리에 서면 곁에 있을, 아는 적의 수.</summary>
    internal static int EnemiesBeside(Dungeon dungeon, Unit unit, CellRect body)
    {
        int count = 0;
        foreach (var enemy in unit.Awareness.Enemies.Keys)
        {
            if (enemy.IsTargetable && enemy.Body.GapTo(body) <= 1 && dungeon.HasSight(body, enemy.Body))
                count++;
        }
        return count;
    }
}
