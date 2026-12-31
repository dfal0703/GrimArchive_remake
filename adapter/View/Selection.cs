using Grim.Core;
using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Adapter.View;

/// <summary>플레이어가 고른 것. 유닛 여럿이거나, 시설이나 문이나 물건 하나다.</summary>
internal sealed class Selection
{
    private readonly List<Unit> _units = [];

    public IReadOnlyList<Unit> Units => _units;

    public Structure? Structure { get; private set; }
    public Door? Door { get; private set; }
    public Item? Item { get; private set; }

    public bool IsEmpty => _units.Count == 0 && Structure is null && Door is null && Item is null;

    /// <summary>고른 유닛 가운데 명령을 내릴 수 있는 것들의 번호.</summary>
    public int[] Commandable => [.. _units.Where(u => u.IsCommandable).Select(u => u.Id)];

    public bool Contains(Unit unit) => _units.Contains(unit);

    public void Clear()
    {
        _units.Clear();
        Structure = null;
        Door = null;
        Item = null;
    }

    public void Pick(IEnumerable<Unit> units)
    {
        Clear();
        _units.AddRange(units);
    }

    /// <summary>이미 골랐으면 빼고, 아니면 더한다.</summary>
    public void Toggle(Unit unit)
    {
        Structure = null;
        Door = null;
        Item = null;
        if (!_units.Remove(unit))
            _units.Add(unit);
    }

    public void Pick(Structure structure)
    {
        Clear();
        Structure = structure;
    }

    public void Pick(Door door)
    {
        Clear();
        Door = door;
    }

    public void Pick(Item item)
    {
        Clear();
        Item = item;
    }

    /// <summary>죽거나 사라진 것을 뺀다.</summary>
    public void Refresh(Game game)
    {
        _units.RemoveAll(u => !u.IsAlive || !game.Territory.CanSee(u));
        if (Structure is { } structure && !game.Dungeon.Structures.Contains(structure))
            Structure = null;
        if (Item is { } item && !game.Dungeon.Items.Contains(item))
            Item = null;
    }
}
