using Grim.Core.Economy;
using Grim.Core.Units;

namespace Grim.Core.World;

/// <summary>바닥에 떨어지고 누군가 들고 다니는 물건들. 시체와 시설의 조각, 옮기려고 분해한 시설, 유물, 코어의 잔해다.</summary>
internal sealed class Goods(Game game)
{
    /// <summary>유물이 처음 놓여 있던 자리.</summary>
    internal StructurePlacement RelicPlace =>
        game.Data.Floor.Structures.First(s => game.Data.Structure(s.Structure).Kind == StructureKind.Relic);

    /// <summary>던전이 거둘 수 있는 물건인지. 시체는 넣을 정제 시설이 있어야 한다.</summary>
    internal bool CanCollect(Item item) => item.Kind switch
    {
        ItemKind.Corpse => game.Industry.FreeRefinery(item) is not null,
        ItemKind.Salvage or ItemKind.Relic => true,
        _ => false,
    };

    /// <summary>물건은 한 칸을 막으므로, 문이나 계단 앞이 아니고 방 안의 길이 끊기지 않는 칸에만 놓는다.</summary>
    private bool CanPutItem(Cell cell, Room room) =>
        game.Dungeon.IsBare(cell) && !game.Dungeon.IsReserved(cell) && game.Dungeon.UnitAt(cell) is null
        && !room.Gates.Any(g => g.Contains(cell)) && game.Passage.KeepsOpen(room, cell.ToRect());

    /// <summary>
    /// 그 유닛이 떨어뜨린 것이 놓일 곳. 몬스터는 던전 입구에 갈 수 없으므로, 거기서 떨어뜨린 것은 계단 아래에 놓아 거둘 수 있게 한다.
    /// </summary>
    private (Cell Near, Room Room) FootOf(Unit unit, Cell at)
    {
        if (!unit.Room.IsHall)
            return (at, unit.Room);
        var (room, stairs) = game.Dungeon.Entrance.Lower;
        return (new Cell(stairs.X + stairs.Width / 2, stairs.Y + stairs.Height / 2), room);
    }

    /// <summary>
    /// 물건을 그 칸 가까이에 놓는다. 물건이 방의 일정 몫을 차지했으면 가장 가까운 더미 위에 겹쳐 쌓아, 방이 메워지지 않게 한다.
    /// 분해한 시설은 잃어버리면 안 되므로, 마땅한 자리가 없으면 다른 것과 겹치더라도 바로 그 자리에 놓는다.
    /// </summary>
    /// <returns>놓을 자리가 없었으면 거짓</returns>
    internal bool Drop(Item item, Cell near, Room room)
    {
        var size = new CellSize(1, 1);
        bool isCrowded = item.Kind != ItemKind.Pack && game.Dungeon.HeapsIn(room) >= room.Area.Size.Area * game.Tuning.Economy.HeapShare;
        var cell = isCrowded ? room.Nearest(near, size, body => game.Dungeon.ItemAt(body.Corner) is not null) : null;
        cell ??= room.Nearest(near, size, body => CanPutItem(body.Corner, room));
        if (item.Kind == ItemKind.Pack)
            cell ??= room.Nearest(near, size, body => !game.Dungeon.IsSolid(body.Corner));
        if (cell is not { } spot)
            return false;
        game.Dungeon.Put(item, spot);
        return true;
    }

    /// <summary>들고 있던 것을 가까운 칸에 모두 내려놓는다. 놓을 자리가 없으면 계속 들고 있는다.</summary>
    internal void PutDownLoad(Unit unit)
    {
        if (unit.Load.Count == 0)
            return;
        var (near, room) = FootOf(unit, unit.At);
        for (int i = unit.Load.Count - 1; i >= 0; i--)
        {
            var item = unit.Load[i];
            if (!Drop(item, near, room))
                break;
            unit.Load.RemoveAt(i);
        }
        game.Units.Refresh(unit);
    }

    /// <summary>바로 맞아서, 들고 있던 시설을 떨어뜨린다. 시체와 달리 싸우러 나서지 않더라도 놓친다.</summary>
    internal void DropPack(Unit unit)
    {
        if (unit.Load.Any(i => i.Kind == ItemKind.Pack))
            PutDownLoad(unit);
    }

    internal void PickUp(Unit unit, Item item)
    {
        game.Dungeon.Take(item);
        item.ClaimedBy = null;
        unit.Load.Add(item);
        game.Units.Refresh(unit);
    }

    /// <summary>인류가 유물을 뜯어내 든다.</summary>
    internal void TakeRelic(Unit unit, Structure relic)
    {
        game.Dungeon.Remove(relic);
        game.Emit(new RelicSeized(relic));
        unit.Load.Add(new Item(game.NextId(), ItemKind.Relic, 1.0));
        game.Units.Refresh(unit);
    }

    /// <summary>유물을 제자리에 돌려놓는다. 그 자리가 막혔으면 바닥에 둔다.</summary>
    internal void ReturnRelic(Item relic, Unit unit)
    {
        var place = RelicPlace;
        var definition = game.Data.Structure(place.Structure);
        var area = Construction.AreaOf(definition, place.At, place.Facing);
        if (game.Dungeon.IsFree(area) && game.Dungeon.StructureAt(place.At) is null)
            game.Facilities.Create(definition, area, place.Facing, game.Dungeon.RoomAt(place.At)!, Side.Dungeon);
        else
            Drop(relic, unit.At, unit.Room);
    }

    /// <summary>쓰러진 자리에 시체를 남긴다. 몸이 크면 여럿으로 나뉜다.</summary>
    internal void LeaveCorpse(Unit unit)
    {
        int portions = unit.IsHuman ? 1 : unit.Definition.Portions;
        var cells = unit.Body.Cells().ToList();
        for (int i = 0; i < portions; i++)
        {
            var (near, room) = FootOf(unit, cells[i % cells.Count]);
            Drop(new Item(game.NextId(), ItemKind.Corpse, game.Tuning.Humans.Capacity)
            {
                Of = unit.Definition,
                Side = unit.Side,
                Share = 1.0 / portions,
                Body = unit,
            }, near, room);
        }
    }
}
