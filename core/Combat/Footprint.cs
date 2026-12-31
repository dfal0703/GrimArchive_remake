using System.Numerics;
using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Core.Combat;

/// <summary>기술이 닿는 칸을 셈한다.</summary>
internal static class Footprint
{
    /// <summary>기술이 닿을 칸들.</summary>
    internal static IReadOnlyList<Cell> Of(Dungeon dungeon, Unit unit, SkillDefinition skill, Unit? target)
    {
        var body = unit.Body;
        var toward = target is null || target == unit ? unit.Facing : Facings.Of(target.Position - unit.Position) ?? unit.Facing;
        switch (skill.Area)
        {
            case SkillArea.Target:
                return target is null ? [] : [.. AimedBody(target).Cells()];
            case SkillArea.Front:
                return [.. body.Cells().Select(c => c + toward.Step()).Where(c => !body.Contains(c)).Distinct()];
            case SkillArea.Around:
                return [.. body.Grow(skill.Reach).Cells().Where(c => !body.Contains(c) && !dungeon.IsRock(c))];
            case SkillArea.Ring:
                return [.. body.Grow(1).Cells().Where(c => !body.Contains(c)).OrderBy(c => TurnFrom(toward, c, body))];
            case SkillArea.FrontRow:
                var side = Straight(target is null ? unit.Facing.Step().ToVector() : target.Position - unit.Position);
                return [.. body.Cells().Select(c => c + side.Step()).Where(c => !body.Contains(c))];
            case SkillArea.Line:
                return Line(dungeon, unit, target, skill.Reach);
            default:
                throw new ArgumentOutOfRangeException(nameof(skill));
        }
    }

    /// <summary>움직이는 상대는 곧 들어설 칸을 노린다.</summary>
    private static CellRect AimedBody(Unit target) =>
        target.Walk.IsStepping ? new CellRect(target.Walk.Next, target.Definition.Size) : target.Body;

    /// <summary>상대 쪽으로 곧게 뻗은 칸들. 벽에 닿으면 거기서 끊긴다.</summary>
    private static List<Cell> Line(Dungeon dungeon, Unit unit, Unit? target, int reach)
    {
        var to = target is null ? unit.Facing.Step().ToVector() : target.Position - unit.Position;
        float longest = MathF.Max(MathF.Abs(to.X), MathF.Abs(to.Y));
        var cells = new List<Cell>();
        if (longest < 1e-3f)
            return cells;
        for (int i = 1; cells.Count < reach && i < reach + 4; i++)
        {
            var cell = Cell.At(unit.Body.Center + to / longest * i);
            if (unit.Body.Contains(cell))
                continue;
            if (dungeon.BlocksSight(cell))
                break;
            cells.Add(cell);
        }
        return cells;
    }

    /// <summary>그쪽에서 시계 방향으로 얼마나 돌아야 그 칸인지.</summary>
    private static float TurnFrom(Facing start, Cell cell, CellRect body)
    {
        var to = cell.Center - body.Center;
        float turn = MathF.Atan2(to.Y, to.X) - start.Angle();
        return (turn + MathF.Tau * 2f + 1e-3f) % MathF.Tau;
    }

    /// <summary>위아래와 양옆 가운데 가장 가까운 쪽.</summary>
    private static Facing Straight(Vector2 to) => MathF.Abs(to.X) >= MathF.Abs(to.Y)
        ? to.X >= 0f ? Facing.East : Facing.West
        : to.Y >= 0f ? Facing.South : Facing.North;
}
