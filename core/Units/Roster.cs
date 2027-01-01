using System.Collections;
using Grim.Core.Combat;
using Grim.Core.Humans;
using Grim.Core.World;

namespace Grim.Core.Units;

/// <summary>던전 안에 있는 유닛들의 명단. 유닛이 나타나고, 능력치가 정해지고, 쓰러지거나 떠나는 일을 맡는다.</summary>
public sealed class Roster : IReadOnlyList<Unit>
{
    private readonly Game _game;
    private readonly List<Unit> _units = [];
    private bool _hasLosses;

    internal Roster(Game game) => _game = game;

    public int Count => _units.Count;

    public Unit this[int index] => _units[index];

    public List<Unit>.Enumerator GetEnumerator() => _units.GetEnumerator();

    IEnumerator<Unit> IEnumerable<Unit>.GetEnumerator() => _units.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => _units.GetEnumerator();

    internal Unit? Find(int id) => _units.Find(u => u.Id == id);

    /// <summary>그 현장의 작업을 맡은 유닛들. 아직 가는 중이어도 든다.</summary>
    public IEnumerable<Unit> BuildersOf(IWorkSite site) => _units.Where(u => u.Order is BuildOrder order && order.Site == site);

    /// <summary>그 시설의 일을 맡은 유닛들. 아직 가는 중이어도 든다.</summary>
    public IEnumerable<Unit> WorkersOf(Structure place) => _units.Where(u => u.Order is WorkOrder order && order.Structure == place);

    /// <summary>그 물건을 들고 있는 유닛.</summary>
    public Unit? HolderOf(Item item) => _units.Find(u => u.Load.Contains(item));

    internal Unit Spawn(
        UnitDefinition definition, Side side, Cell at, Facing facing, Unit? summoner = null, double? lifetime = null, Structure? tower = null)
    {
        int id = _game.NextId();
        var room = _game.Dungeon.RoomAt(at) ?? throw new InvalidOperationException($"{at}은(는) 방 안이 아니다.");
        var unit = new Unit(id, definition, side, at, facing, room)
        {
            Summoner = summoner,
            Lifetime = lifetime,
            Tower = tower,
            // 한꺼번에 생각하지 않도록 조금씩 엇갈리게 한다.
            Think = id % 6 * Game.StepSeconds,
            Look = id % 12 * Game.StepSeconds,
        };
        _units.Add(unit);
        Refresh(unit);
        unit.Health = unit.Base.MaxHealth;
        unit.Mana = unit.Base.MaxMana;
        _game.Dungeon.Occupy(unit.Body, unit);
        _game.Emit(new Spawned(unit));
        _game.Territory.OnEntered(unit, room);
        return unit;
    }

    /// <summary>능력치를 다시 계산한다. 연구를 마치거나 상태가 걸리고 풀릴 때 부른다.</summary>
    internal void Refresh(Unit unit)
    {
        var stats = UnitStats.Of(unit.Definition.Stats);
        if (unit.Side == Side.Dungeon)
            stats = _game.Laboratory.Improve(unit.Definition, stats);
        if (unit.Tower is { IsUpgraded: true })
            stats = stats with { MaxHealth = stats.MaxHealth * _game.Tuning.Building.UpgradeHealth, Attack = stats.Attack * _game.Tuning.Economy.UpgradeOutput };
        stats = stats with { MaxHealth = stats.MaxHealth * unit.HealthScale };
        unit.Base = stats;
        unit.Health = Math.Min(unit.Health, stats.MaxHealth);

        if (unit.Status(StatusKind.Shock) is { } shock)
            stats = stats.Scaled(1.0 - shock.Value);
        double power = (1.0 + (unit.Status(StatusKind.AttackUp)?.Value ?? 0.0)) * (unit.IsHuman ? Morale.AttackScale(unit.Mood) : 1.0);
        if (unit.Load.Count > 0)
        {
            double speed = stats.MoveSpeed;
            stats = stats.Scaled(_game.Tuning.Monsters.BurdenScale) with { MoveSpeed = speed };
        }
        unit.Stats = stats with
        {
            Attack = stats.Attack * power,
            Magic = stats.Magic * power,
            MoveSpeed = stats.MoveSpeed * (unit.Status(StatusKind.Slow)?.Value ?? 1.0),
        };
    }

    /// <summary>방을 확보해, 야생의 방어 건물이 던전의 것이 된다.</summary>
    internal void TakeOver(Unit unit)
    {
        unit.Side = Side.Dungeon;
        unit.Target = null;
        unit.Cast = null;
        unit.Awareness.Clear();
        foreach (var other in _units)
            other.Awareness.Forget(unit);
        Refresh(unit);
    }

    /// <summary>한 번에 한 기를 불러낸다. 이미 정해진 수만큼 있거나 설 자리가 없으면 아무도 나오지 않는다.</summary>
    internal void Summon(Unit master, SummonEffect effect)
    {
        var definition = _game.Data.Unit(effect.Unit);
        if (_units.Count(u => u.IsAlive && u.Summoner == master && u.Definition == definition) >= effect.Limit
            || _game.Dungeon.NearestFree(master.At + master.Facing.Step(), definition.Size, master.Room) is not { } cell)
            return;
        var unit = Spawn(definition, master.Side, cell, master.Facing, master, effect.Seconds > 0.0 ? effect.Seconds : null);
        foreach (var (enemy, sighting) in master.Awareness.Enemies)
            unit.Awareness.Note(enemy, sighting.Cell, sighting.Time, sighting.InSight);
        _game.Scouting.Record(ExperienceKind.SummonSeen, master.Definition.Id, null, master.At);
    }

    internal void Die(Unit unit, Unit? killer)
    {
        unit.Health = 0.0;
        unit.Cast = null;
        unit.ClearStatuses();
        _game.Movement.Leave(unit);
        _hasLosses = true;
        _game.Senses.Noise(unit.Eye, NoiseKind.Death, unit);
        _game.Goods.PutDownLoad(unit);
        _game.Emit(new Died(unit, killer));

        if (unit.Tower is { } tower)
        {
            _game.Scouting.Record(ExperienceKind.TowerBroken, unit.Definition.Id, killer is { IsHuman: true } ? killer : null, unit.At);
            _game.Facilities.Collapse(tower);
        }
        else if (unit.Lifetime is null)
        {
            _game.Goods.LeaveCorpse(unit);
        }
        if (unit.Side == Side.Wild && killer is null or { Side: Side.Dungeon })
            _game.Industry.Unlock(unit.Definition);
        if (killer is { IsHuman: true })
            _game.Expeditions.OnKill(killer, unit);
        if (unit.IsHuman)
            _game.Succession.OnDeath(unit, killer);

        // 불러낸 이가 쓰러지면 인형들도 함께 사라진다.
        foreach (var doll in _units.Where(u => u.IsAlive && u.Summoner == unit).ToList())
            Vanish(doll);
        if (unit.Definition.Boss && unit.Side == Side.Wild)
            _game.Emit(new IllusionLifted());
    }

    /// <summary>죽지 않고 던전에서 사라진다. 소환이 끝났거나 인류가 던전 밖으로 나갔다.</summary>
    internal void Vanish(Unit unit)
    {
        var at = unit.Position;
        _game.Movement.Leave(unit);
        unit.Cast = null;
        unit.IsGone = true;
        _hasLosses = true;
        _game.Emit(new Vanished(unit, at));
    }

    /// <summary>
    /// 죽거나 떠난 유닛을 명단에서 지운다. 노리던 쪽의 상대는 비우지 않는다. 다음에 생각할 때 상대가 사라진 것을 보고 싸움을 마친다.
    /// </summary>
    /// <returns>지난번에 부른 뒤로 사라진 유닛이 있었으면 참</returns>
    internal bool Bury()
    {
        if (!_hasLosses)
            return false;
        _hasLosses = false;
        foreach (var unit in _units)
        {
            if (unit.IsAlive)
                continue;
            _game.Traps.Forget(unit);
            foreach (var other in _units)
                other.Awareness.Forget(unit);
            unit.Inside?.Workplace?.Crew.Remove(unit);
        }
        _units.RemoveAll(u => !u.IsAlive);
        return true;
    }
}
