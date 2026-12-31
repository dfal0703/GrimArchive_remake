using Grim.Core.Units;

namespace Grim.Core.Combat;

/// <summary>기술과 함정이 유닛을 단숨에 옮기는 일. 밀어내고, 등 뒤로 돌아가고, 뛰어 물러난다.</summary>
internal sealed class Footwork(Game game)
{
    private const double PushSeconds = 0.22;

    /// <summary>기술을 마치며 딸린 움직임을 한다.</summary>
    internal void Follow(Cast cast)
    {
        var unit = cast.Caster;
        switch (cast.Skill.Motion)
        {
            case SkillMotion.LeapBack when cast.Target is { } from:
                LeapBack(unit, from, cast.Skill.MotionCells);
                break;
            case SkillMotion.PassThrough when cast.Target is { } through:
                PassThrough(unit, through, cast.Skill.MotionCells);
                break;
            case SkillMotion.Swap when cast.Target is { } ally:
                Swap(unit, ally);
                break;
        }
    }

    /// <summary>기술로 밀어낸다. 밀리다 다른 적과 부딪히면 그쪽도 다친다. 방어 건물과 큰 몸은 밀리지 않는다.</summary>
    internal void Push(Unit unit, Unit target, PushEffect push)
    {
        if (target.Definition.Structure || target.Definition.Size.Area > 2)
            return;
        var bumped = Shove(target, Facings.Of(target.Position - unit.Position) ?? unit.Facing, push.Cells);
        if (bumped is not null && bumped.IsEnemyOf(unit) && push.Collision > 0.0)
            game.Wounds.HurtBy(bumped, CombatMath.RawDamage(unit.Stats.Attack, push.Collision, 0.0));
    }

    /// <summary>그쪽으로 밀어낸다. 막히면 거기서 멈춘다.</summary>
    /// <returns>밀리다 부딪힌 유닛</returns>
    internal Unit? Shove(Unit target, Facing away, int cells)
    {
        var cell = target.At;
        Unit? bumped = null;
        for (int i = 0; i < cells; i++)
        {
            var body = new CellRect(cell + away.Step(), target.Definition.Size);
            if (!game.Dungeon.IsFree(body, target))
            {
                bumped = body.Cells().Select(game.Dungeon.UnitAt).FirstOrDefault(u => u is not null && u != target);
                break;
            }
            cell = body.Corner;
        }
        if (cell != target.At)
        {
            game.Fighting.Cancel(target);
            Shift(target, cell, PushSeconds, null);
        }
        return bumped;
    }

    /// <summary>그 유닛의 등 뒤 칸. 비어 있지 않으면 null이다.</summary>
    internal Cell? CellBehind(Unit unit, Unit target)
    {
        var cell = target.At + target.Facing.Turn(4).Step();
        var body = new CellRect(cell, unit.Definition.Size);
        return game.Dungeon.IsFree(body, unit) && game.Dungeon.RoomAt(cell) == game.Dungeon.RoomAt(unit.At)
            && !game.Traps.IsKnownAt(unit, body) ? cell : null;
    }

    /// <summary>대상의 등 뒤로 돌아간다. 등 뒤가 비어 있지 않으면 그 자리에서 친다.</summary>
    internal void MoveBehind(Unit unit, Unit target)
    {
        if (CellBehind(unit, target) is not { } cell)
            return;
        Shift(unit, cell, 0.12, null);
        unit.Turn(target.Position - unit.Body.Center);
    }

    /// <summary>대상에게서 멀어지는 쪽으로 뛴다. 보던 쪽은 바꾸지 않는다.</summary>
    private void LeapBack(Unit unit, Unit from, int cells)
    {
        var away = Facings.Of(unit.Position - from.Position) ?? unit.Facing.Turn(4);
        var facing = unit.Facing;
        // 곧장 뒤가 막혔으면 비스듬한 뒤쪽으로 뛴다.
        foreach (int turn in new[] { 0, 1, -1, 2, -2 })
        {
            var side = away.Turn(turn);
            var cell = unit.At;
            for (int i = 0; i < cells; i++)
            {
                var body = new CellRect(cell + side.Step(), unit.Definition.Size);
                if (!game.Dungeon.IsFree(body, unit) || game.Dungeon.RoomAt(body.Corner) != game.Dungeon.RoomAt(unit.At)
                    || game.Traps.IsKnownAt(unit, body))
                    break;
                cell = body.Corner;
            }
            if (cell == unit.At)
                continue;
            Shift(unit, cell, 0.25, null);
            unit.Facing = facing;
            return;
        }
    }

    /// <summary>대상을 지나 반대쪽으로 나아간다. 지나온 뒤에는 대상을 등지지 않는다.</summary>
    private void PassThrough(Unit unit, Unit target, int cells)
    {
        var ahead = Facings.Of(target.Position - unit.Position) ?? unit.Facing;
        for (int i = cells + 1; i >= 2; i--)
        {
            var cell = unit.At + ahead.Step() * i;
            var body = new CellRect(cell, unit.Definition.Size);
            if (!game.Dungeon.IsFree(body, unit) || game.Dungeon.RoomAt(cell) != game.Dungeon.RoomAt(unit.At)
                || !game.Dungeon.HasSight(unit.At, cell))
                continue;
            Shift(unit, cell, 0.2, null);
            unit.Turn(target.Position - unit.Body.Center);
            return;
        }
    }

    /// <summary>아군과 자리를 바꾼다. 몸집이 다르면 바꿀 수 없다.</summary>
    private void Swap(Unit unit, Unit ally)
    {
        if (unit.Definition.Size != ally.Definition.Size || !ally.IsPresent || ally.Walk.IsStepping || unit.Walk.IsStepping)
            return;
        game.Fighting.Cancel(ally);
        game.Movement.Swap(unit, ally, 0.2);
    }

    /// <summary>단숨에 그 칸으로 옮긴다.</summary>
    /// <param name="cause">공격을 피하느라 옮긴 것이면 그 결과</param>
    internal void Shift(Unit unit, Cell cell, double seconds, StrikeResult? cause)
    {
        var from = unit.Position;
        game.Movement.Shift(unit, cell, seconds);
        game.Emit(new Shifted(unit, from, cause));
    }
}
