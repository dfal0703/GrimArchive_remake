using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Core.Monsters;

/// <summary>플레이어가 맡긴 일을 하는 법. 문을 부수고, 짓고, 시설을 나르고, 그 안에서 일하고, 물건을 거둔다.</summary>
internal sealed class Labor(Game game)
{
    /// <summary>이어서 거둘 것을 고를 때 길까지 따져 보는 물건의 수.</summary>
    private const int NearbyItems = 6;

    /// <summary>맡은 일을 잇는다. 끝났거나 지금 할 수 없으면 거짓이다.</summary>
    internal bool Do(Unit unit, Order order, double dt) => order switch
    {
        BreakOrder smash => BreakDown(unit, smash.Door, dt),
        BuildOrder build => Build(unit, build, dt),
        WorkOrder work => GoInside(unit, work),
        CollectOrder collect => Collect(unit, collect, dt),
        _ => false,
    };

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
    private bool Build(Unit unit, BuildOrder build, double dt)
    {
        if (build.Site.Job is null)
        {
            game.Population.Dismiss(unit);
            return false;
        }
        if (build.Site is Structure { Move.Pack: { } pack } structure && Haul(unit, structure, pack, dt))
            return true;
        unit.Intent = Intent.Build;
        if (unit.Body.GapTo(build.Site.Area) == 1 && !unit.Walk.IsStepping)
        {
            game.Movement.Stop(unit);
            return true;
        }
        game.Movement.GoBeside(unit, build.Site.Area);
        return true;
    }

    /// <summary>
    /// 분해한 시설을 새 자리로 나른다. 드는 유닛은 한 명이고, 바닥에 떨어졌으면 맡은 이들 가운데 하나가 가지러 간다.
    /// </summary>
    /// <returns>나르거나 가지러 가는 중이면 참. 거짓이면 새 자리 곁에 가서 기다릴 차례다</returns>
    private bool Haul(Unit unit, Structure structure, Item pack, double dt)
    {
        if (unit.Load.Contains(pack))
        {
            if (unit.Body.GapTo(structure.Area) == 1 && !unit.Walk.IsStepping)
                return false;
            unit.Intent = Intent.Carry;
            if (!game.Movement.GoBeside(unit, structure.Area) && game.Routes.WhyCut(unit, PathGoal.Within(structure.Area, 1)) is not null)
            {
                // 몸이 커서 혼자만 못 지나는 길일 수도 있다. 내려놓으면 갈 수 있는 동료가 이어서 나른다.
                game.Goods.PutDownLoad(unit);
                AbandonIfCut(unit, structure, pack);
            }
            return true;
        }
        if (pack.At is not { } at)
            return false;
        if (FetcherOf(structure, pack, at) is not { } fetcher)
        {
            AbandonIfCut(unit, structure, pack);
            return false;
        }
        if (fetcher != unit)
            return false;
        pack.ClaimedBy = unit;
        unit.Intent = Intent.Collect;
        var area = at.ToRect();
        if (unit.Body.GapTo(area) > 1 || unit.Walk.IsStepping)
        {
            unit.Effort = 0.0;
            // 가던 길이 끊겼으면 다른 유닛이 가지러 갈 수 있게 놓아준다.
            if (!game.Movement.GoBeside(unit, area) && game.Routes.WhyCut(unit, PathGoal.Within(area, 1)) is not null)
                pack.ClaimedBy = null;
        }
        else if (Lift(unit, at, dt))
        {
            game.Goods.PickUp(unit, pack);
        }
        return true;
    }

    /// <summary>
    /// 바닥에 놓인 시설을 나를 수 있는 유닛이 맡은 이들 가운데 아무도 없으면 옮기기를 그만둔다. 싸우느라 못 가는 유닛은 싸움이 끝나면 갈 것이므로 기다린다.
    /// </summary>
    private void AbandonIfCut(Unit unit, Structure structure, Item pack)
    {
        var at = pack.At!.Value.ToRect();
        Refusal? WhyCut(Unit unit) => game.Routes.WhyCut(unit, PathGoal.Within(at, 1)) ?? game.Routes.WhyCut(unit, PathGoal.Within(structure.Area, 1));
        if (WhyCut(unit) is { } why && game.Units.BuildersOf(structure).All(u => WhyCut(u) is not null))
            game.Hauling.Abandon(structure, why);
    }

    /// <summary>바닥에 놓인 시설을 가지러 갈 유닛. 맡은 이들 가운데 싸우고 있지 않고 새 자리까지 갈 수 있는 가장 가까운 유닛이다.</summary>
    private Unit? FetcherOf(Structure structure, Item pack, Cell at)
    {
        static bool IsFree(Unit unit) => unit is { IsPresent: true, IsHelpless: false, Target: null, Alert: <= 0.0 };
        return pack.ClaimedBy is { } claimer && IsFree(claimer) ? claimer
            : game.Units.BuildersOf(structure).Where(IsFree).OrderBy(u => u.Body.GapTo(at)).ThenBy(u => u.Id)
                .FirstOrDefault(u => game.Routes.CanReach(u, PathGoal.Within(at.ToRect(), 1), default)
                    && game.Routes.CanReach(u, PathGoal.Within(structure.Area, 1), default));
    }

    /// <summary>곁에 놓인 물건을 집는다. 다 집었으면 참이다.</summary>
    private bool Lift(Unit unit, Cell at, double dt)
    {
        game.Movement.Stop(unit);
        unit.Face(at.Center);
        unit.Effort += dt;
        if (unit.Effort < game.Tuning.Monsters.PickUpSeconds)
            return false;
        unit.Effort = 0.0;
        return true;
    }

    /// <summary>시설로 가서 들어간다. 일감이 없거나 자리가 찼으면 일을 마친다.</summary>
    private bool GoInside(Unit unit, WorkOrder work)
    {
        var structure = work.Structure;
        if (structure is not { Workplace: { } workplace, Owner: Side.Dungeon, IsBuilt: true, IsGone: false, IsIdleStudio: false })
        {
            game.Population.Dismiss(unit);
            return false;
        }
        if (IsSuspended(unit, structure))
            return false;
        if (workplace.Crew.Count >= workplace.Capacity)
        {
            game.Population.Dismiss(unit);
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
        bool isOver = unit.Order is not WorkOrder order || order.Structure != place || place.IsGone || place.IsIdleStudio;
        if (!isOver && !IsSuspended(unit, place))
            return;
        if (game.Facilities.Leave(unit) && isOver && unit.Order is WorkOrder)
            game.Population.Dismiss(unit);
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
                game.Population.Dismiss(unit);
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
        if (!Lift(unit, at, dt))
            return true;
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
            game.Population.Dismiss(unit);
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
