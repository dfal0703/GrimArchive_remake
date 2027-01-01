using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Core.Economy;

/// <summary>시설이 생기고 사라지는 일과, 일할 유닛이 그 안을 드나드는 일.</summary>
internal sealed class Facilities(Game game)
{
    internal Structure Create(StructureDefinition definition, CellRect area, Facing facing, Room room, Side owner)
    {
        var structure = new Structure(game.NextId(), definition, area, facing, room, owner)
        {
            Line = definition.Kind == StructureKind.Production ? new ProductionLine() : null,
            Workplace = definition switch
            {
                { Resource: { } resource } => new Workplace(resource.Workers),
                { Kind: StructureKind.Research } => new Workplace(1),
                _ => null,
            },
            Refinery = definition.Refinery is { } refinery ? new Refinery(refinery.Storage) : null,
        };
        game.Dungeon.Add(structure);
        return structure;
    }

    /// <summary>방어 건물이면 싸울 몸을 세운다. 다 지은 뒤에 부른다.</summary>
    internal void RaiseTurret(Structure structure)
    {
        if (structure.Definition.Turret is { } id)
            structure.Turret = game.Units.Spawn(game.Data.Unit(id), structure.Owner, structure.Area.Corner, structure.Facing, tower: structure);
    }

    /// <summary>한 번 쓰고 사라지는 함정을 치운다.</summary>
    internal void Spend(Structure trap)
    {
        game.Dungeon.Remove(trap);
        game.Emit(new StructureLost(trap, Dismantled: false));
    }

    /// <summary>플레이어가 허물었다. 만들던 유닛의 값은 돌려받는다.</summary>
    internal void Dismantle(Structure structure)
    {
        Close(structure, refund: true);
        if (structure.Turret is { } turret)
        {
            structure.Turret = null;
            game.Units.Vanish(turret);
        }
        game.Dungeon.Remove(structure);
        game.Emit(new StructureLost(structure, Dismantled: true));
    }

    /// <summary>적의 손에 부서졌다. 비전투 시설이면 인류가 노리는 조각이 남는다.</summary>
    internal void Collapse(Structure structure)
    {
        Close(structure, refund: false);
        if (structure.Job is { Started: false } job)
            game.Treasury.Free(job.Cost);
        structure.Job = null;
        structure.Turret = null;
        game.Dungeon.Remove(structure);
        game.Emit(new StructureLost(structure, Dismantled: false));
        if (!structure.IsBuilt || structure.Definition.Kind is StructureKind.Trap or StructureKind.Wall or StructureKind.Relic)
            return;
        double load = structure.Definition.Size is { Width: >= 2, Height: >= 2 } ? 2.0 : 1.0;
        game.Goods.Drop(new Item(game.NextId(), ItemKind.Salvage, load) { From = structure.Definition }, structure.Area.Corner, structure.Room);
    }

    /// <summary>시설을 닫는다. 안에서 일하던 유닛은 나오고, 만들던 것과 보관하던 것은 치운다.</summary>
    private void Close(Structure structure, bool refund)
    {
        foreach (var worker in structure.Workplace?.Workers.ToList() ?? [])
            Leave(worker);
        game.Industry.Abandon(structure, refund);
        game.Laboratory.Abandon(structure);
        structure.Refinery?.Bodies.Clear();
    }

    /// <summary>시설에 들어가 일한다. 몸은 던전에서 보이지 않게 된다.</summary>
    internal void Enter(Unit unit, Structure place)
    {
        game.Movement.Stop(unit);
        game.Movement.Leave(unit);
        unit.Inside = place;
        unit.Target = null;
        place.Workplace!.Crew.Add(unit);
    }

    /// <summary>일하던 시설에서, 방 밖까지 걸어 나갈 수 있는 자리로 나온다. 그런 자리가 없어 안에 남았으면 거짓이다.</summary>
    internal bool Leave(Unit unit)
    {
        if (unit.Inside is not { } place)
            return true;
        if (game.Passage.NearestWithWayOut(unit.At, unit.Definition.Size, place.Room) is not { } cell)
            return false;
        place.Workplace?.Crew.Remove(unit);
        unit.Inside = null;
        unit.At = cell;
        unit.Room = place.Room;
        unit.Turn(cell.Center - place.Area.Center);
        game.Dungeon.Occupy(unit.Body, unit);
        return true;
    }
}
