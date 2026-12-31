using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Core.Monsters;

/// <summary>플레이어가 맡긴 일을 하는 법. 문을 부수고, 짓고, 시설에서 일하고, 물건을 거둔다.</summary>
internal sealed class Labor(Game game)
{
    /// <summary>이어서 거둘 것을 고를 때 길까지 따져 보는 물건의 수.</summary>
    private const int NearbyItems = 6;

    /// <summary>맡은 일을 잇는다. 끝났거나 지금 할 수 없으면 거짓이다.</summary>
    internal bool Do(Unit unit, Order order, double dt) => order switch
    {
        BreakOrder smash => BreakDown(unit, smash.Door, dt),
        BuildOrder build => Build(unit, build),
        WorkOrder work => GoInside(unit, work),
        CollectOrder collect => Collect(unit, collect, dt),
        _ => false,
    };

    /// <summary>맡은 일이 끝났다. 정해 둔 지킬 자리가 있으면 그리로 돌아간다.</summary>
    private static void Finish(Unit unit)
    {
        unit.Order = null;
        unit.Effort = 0.0;
        unit.Home = unit.Post;
    }

    /// <summary>남의 문이 부서질 때까지 두드린다. 부서지면 그 앞을 지킨다.</summary>
    private bool BreakDown(Unit unit, Door door, double dt)
    {
        if (door is not { IsStanding: true, Owner: not Side.Dungeon })
        {
            unit.Settle(new Post(unit.Footing, unit.Facing));
            return false;
        }
        unit.Intent = Intent.Breach;
        game.Demolition.Assault(unit, door, null, 1.0, dt);
        return true;
    }

    /// <summary>짓는 곳에 붙어 선다. 얼마나 지었는지는 <see cref="Economy.Construction"/>이 붙어 선 유닛을 세어 더한다.</summary>
    private bool Build(Unit unit, BuildOrder build)
    {
        if (build.Site.Job is null)
        {
            Finish(unit);
            return false;
        }
        unit.Intent = Intent.Build;
        if (unit.Body.GapTo(build.Site.Area) == 1 && !unit.Walk.IsStepping)
        {
            game.Movement.Stop(unit);
            return true;
        }
        game.Movement.GoBeside(unit, build.Site.Area);
        return true;
    }

    /// <summary>시설로 가서 들어간다. 일감이 없거나 자리가 찼으면 일을 마친다.</summary>
    private bool GoInside(Unit unit, WorkOrder work)
    {
        var structure = work.Structure;
        if (structure is not { Workplace: { } workplace, Owner: Side.Dungeon, IsBuilt: true, IsGone: false, IsIdleStudio: false })
        {
            Finish(unit);
            return false;
        }
        if (IsSuspended(unit, structure))
            return false;
        if (workplace.Crew.Count >= workplace.Capacity)
        {
            Finish(unit);
            return false;
        }
        unit.Intent = Intent.Work;
        if (unit.Body.GapTo(structure.Area) > 1 || unit.Walk.IsStepping)
        {
            game.Movement.GoBeside(unit, structure.Area);
            return true;
        }
        game.Facilities.Enter(unit, structure);
        return true;
    }

    /// <summary>시설 안에서 일한다. 일이 끝났거나 미루어야 하면 나온다.</summary>
    internal void WorkInside(Unit unit, Structure place)
    {
        unit.Intent = Intent.Work;
        bool isOver = unit.Order is not WorkOrder order || order.Structure != place || place.IsIdleStudio;
        if (!isOver && !IsSuspended(unit, place))
            return;
        if (game.Facilities.Leave(unit) && isOver && unit.Order is WorkOrder)
            Finish(unit);
    }

    /// <summary>그 시설의 일을 잠시 미루어야 하는지. 멈춰 두었거나, 코어가 부서졌거나, 방에 적이 들어와 있다.</summary>
    private bool IsSuspended(Unit unit, Structure place) => place.IsHalted || !game.Core.LetsFacilitiesRun
        || game.Units.Any(u => u.IsEnemyOf(unit) && u.IsTargetable && u.Room == place.Room && !u.Definition.Structure);

    /// <summary>물건을 집어 든다. 이미 들고 있으면 나른다.</summary>
    private bool Collect(Unit unit, CollectOrder collect, double dt)
    {
        if (unit.Load.Count > 0)
            return Deliver(unit, collect);

        var item = collect.Item;
        if (item.At is not { } at || (item.ClaimedBy is { } other && other != unit) || !game.Goods.CanCollect(item))
        {
            // 먼저 거둬 갔으면 같은 방에 남은 다른 시체를 찾는다.
            if (NextItem(unit, collect.Room) is not { } next)
            {
                Finish(unit);
                return false;
            }
            next.ClaimedBy = unit;
            unit.Order = collect with { Item = next };
            return true;
        }
        item.ClaimedBy = unit;
        unit.Intent = Intent.Collect;
        var area = at.ToRect();
        if (unit.Body.GapTo(area) > 1 || unit.Walk.IsStepping)
        {
            unit.Effort = 0.0;
            // 다른 시체에 가려 닿지 않으면 닿는 것부터 치운다.
            if (!game.Movement.GoBeside(unit, area) && NextItem(unit, collect.Room) is { } nearer)
                unit.Order = collect with { Item = nearer };
            return true;
        }
        game.Movement.Stop(unit);
        unit.Face(at.Center);
        unit.Effort += dt;
        if (unit.Effort < game.Tuning.Monsters.PickUpSeconds)
            return true;
        unit.Effort = 0.0;
        if (item.Kind == ItemKind.Salvage)
        {
            // 조각은 그 자리에서 자원으로 되돌린다.
            game.Dungeon.Take(item);
            var value = new Cost(Math.Floor(item.From!.Cost * game.Tuning.Economy.SalvageRatio));
            game.Treasury.Refund(value);
            game.Emit(new ResourceGained(at.Center, value));
            return true;
        }
        game.Goods.PickUp(unit, item);
        return true;
    }

    /// <summary>그 방에서 이어서 거둘, 닿을 수 있는 가장 가까운 시체나 조각.</summary>
    private Item? NextItem(Unit unit, Room room) => game.Dungeon.Items
        .Where(i => i.Kind is ItemKind.Corpse or ItemKind.Salvage && i.At is { } at && game.Dungeon.RoomAt(at) == room && i.ClaimedBy is null && game.Goods.CanCollect(i))
        .OrderBy(i => unit.Body.GapTo(i.At!.Value)).ThenBy(i => i.Id).Take(NearbyItems)
        .FirstOrDefault(i => game.Routes.CanReach(unit, PathGoal.Within(i.At!.Value.ToRect(), 1), default));

    /// <summary>들고 있는 것을 넣을 곳으로 나른다. 시체는 정제 시설에 넣고, 유물은 제자리에 돌려놓는다.</summary>
    private bool Deliver(Unit unit, CollectOrder collect)
    {
        var item = unit.Load[0];
        CellRect area;
        Structure? refinery = null;
        if (item.Kind == ItemKind.Relic)
        {
            area = game.Goods.RelicPlace.At.ToRect();
        }
        else if (game.Industry.FreeRefinery(item) is { } found)
        {
            refinery = found;
            area = found.Area;
        }
        else
        {
            // 넣을 곳이 없어졌다. 그 자리에 내려놓고 일을 마친다.
            game.Goods.PutDownLoad(unit);
            Finish(unit);
            return false;
        }
        unit.Intent = Intent.Carry;
        if (unit.Body.GapTo(area) > 1 || unit.Walk.IsStepping)
        {
            game.Movement.GoBeside(unit, area);
            return true;
        }
        game.Movement.Stop(unit);
        unit.Load.RemoveAt(0);
        game.Units.Refresh(unit);
        if (refinery is not null)
        {
            refinery.Refinery!.Bodies.Add(item);
            return true;
        }
        game.Goods.ReturnRelic(item, unit);
        unit.Order = collect with { Item = item };
        return true;
    }
}
