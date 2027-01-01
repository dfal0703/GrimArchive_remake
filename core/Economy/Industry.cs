using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Core.Economy;

/// <summary>시설이 돌아가는 일. 유닛 생산, 생명 에너지 생산, 시체 정제를 맡는다.</summary>
public sealed class Industry
{
    private readonly Game _game;
    private readonly HashSet<string> _unlockedUnits = [];
    private readonly HashSet<string> _unlockedStructures = [];

    internal Industry(Game game) => _game = game;

    private Tuning.EconomyTuning Tuning => _game.Tuning.Economy;

    /// <summary>만들 수 있게 된 유닛들. 데이터에 적힌 순서다.</summary>
    public IEnumerable<UnitDefinition> UnlockedUnits => _game.Data.Units.Values.Where(u => _unlockedUnits.Contains(u.Id));

    public IEnumerable<StructureDefinition> UnlockedStructures =>
        _game.Data.Structures.Values.Where(s => _unlockedStructures.Contains(s.Id));

    public bool IsUnlocked(UnitDefinition unit) => _unlockedUnits.Contains(unit.Id);

    public bool IsUnlocked(StructureDefinition structure) => _unlockedStructures.Contains(structure.Id);

    internal void Unlock(UnitDefinition unit)
    {
        if (unit.Production is not null && _unlockedUnits.Add(unit.Id))
            _game.Emit(new UnitUnlocked(unit));
    }

    internal void Unlock(StructureDefinition structure)
    {
        if (structure.IsBuildable && _unlockedStructures.Add(structure.Id))
            _game.Emit(new StructureUnlocked(structure));
    }

    /// <summary>유닛 한 기를 만드는 값. 연구로 싸진 만큼 뺀다.</summary>
    public Cost CostOf(UnitDefinition unit)
    {
        var production = unit.Production ?? throw new InvalidOperationException($"{unit.Name}은(는) 만들 수 없다.");
        double scale = 1.0 - _game.Laboratory.Bonus(OperationKind.ProductionCost);
        return new Cost(Math.Ceiling(production.Energy * scale), Math.Ceiling(production.Shards * scale));
    }

    /// <summary>시체를 정제하면 나오는 자원.</summary>
    public Cost ValueOf(Item corpse)
    {
        var unit = corpse.Of!;
        var whole = unit.Corpse is { } value
            ? new Cost(value.Energy, value.Shards)
            : new Cost((unit.Production?.Energy ?? 0) * Tuning.RefineRatio, (unit.Production?.Shards ?? 0) * Tuning.RefineRatio);
        if (corpse.Side == Side.Dungeon)
            whole = whole with { Shards = 0.0 };
        return whole * (corpse.Share * (1.0 + _game.Laboratory.Bonus(OperationKind.RefineOutput)));
    }

    /// <summary>그 시체를 받아 줄 정제 시설. 이미 오고 있는 시체의 자리는 비워 둔다.</summary>
    internal Structure? FreeRefinery(Item corpse)
    {
        double coming = _game.Units.Where(u => u.Order is CollectOrder).SelectMany(u => u.Load).Where(i => i != corpse).Sum(i => i.Share);
        return _game.Dungeon.Structures.FirstOrDefault(s => s is { Refinery: { } refinery, Owner: Side.Dungeon, IsBuilt: true, IsBeingMoved: false }
            && refinery.Used + coming + corpse.Share <= refinery.Capacity + 1e-6);
    }

    internal Refusal? Enqueue(Structure structure, UnitDefinition unit, int count)
    {
        if (structure is not { Line: { } line, Owner: Side.Dungeon, IsBuilt: true } || !IsUnlocked(unit) || count is < 1 or > 99)
            return Refusal.NotAvailable;
        if (structure.IsBeingMoved)
            return Refusal.BeingMoved;
        if (unit.Production!.Shards > 0 && !_game.Core.WasActivated)
            return Refusal.NeedsCore;
        if (IsUnique(unit) && (count > 1 || CountOwned(unit) > 0))
            return Refusal.AlreadyExists;
        var each = CostOf(unit);
        if (_game.Treasury.Check(each * count) is { } shortage)
            return shortage;
        _game.Treasury.Hold(each * count);
        if (line.Waiting.LastOrDefault() is { } last && last.Unit == unit && last.Each == each)
            last.Left += count;
        else
            line.Waiting.Add(new ProductionOrder(unit, count, each));
        return null;
    }

    /// <summary>줄에서 하나를 뺀다. 번호가 −1이면 지금 만드는 것을 그만둔다.</summary>
    internal Refusal? Dequeue(Structure structure, int index)
    {
        if (structure is not { Line: { } line, Owner: Side.Dungeon })
            return Refusal.NotAvailable;
        if (structure.IsBeingMoved)
            return Refusal.BeingMoved;
        if (index < 0)
        {
            if (line.Current is null)
                return Refusal.NotAvailable;
            _game.Treasury.Refund(line.Paid);
            line.Clear();
            return null;
        }
        if (index >= line.Waiting.Count)
            return Refusal.NotAvailable;
        var order = line.Waiting[index];
        _game.Treasury.Free(order.Each);
        if (--order.Left <= 0)
            line.Waiting.RemoveAt(index);
        return null;
    }

    /// <summary>시설을 잃거나 허물 때 줄을 비운다. 허문 것이면 만들던 유닛의 값을 돌려받는다.</summary>
    internal void Abandon(Structure structure, bool refund)
    {
        if (structure.Line is not { } line)
            return;
        foreach (var order in line.Waiting)
            _game.Treasury.Free(order.Each * order.Left);
        line.Waiting.Clear();
        if (refund)
            _game.Treasury.Refund(line.Paid);
        line.Clear();
    }

    /// <summary>이름이 하나뿐인 유닛인지. 보스였던 유닛은 온 던전에 한 기만 둔다.</summary>
    private static bool IsUnique(UnitDefinition unit) => unit.Boss;

    private int CountOwned(UnitDefinition unit) =>
        _game.Units.Count(u => u.IsAlive && u.Side == Side.Dungeon && u.Definition == unit)
        + _game.Dungeon.Structures.Count(s => s.Line?.Current == unit || s.Line?.Waiting.Any(o => o.Unit == unit) == true);

    internal void Step(double dt)
    {
        // 코어가 부서져 있으면 시설이 모두 멈춘다. 하던 일은 그대로 남는다.
        bool works = _game.Core.LetsFacilitiesRun;
        foreach (var structure in _game.Dungeon.Structures)
        {
            if (!structure.IsBuilt || structure.IsHalted || (structure.Owner == Side.Dungeon && !works) || structure.Owner == Side.Human)
                continue;
            if (structure.Line is { } line)
                StepLine(structure, line, dt);
            if (structure.Refinery is { } refinery && structure.Owner == Side.Dungeon)
                StepRefinery(structure, refinery, dt);
            if (structure is { Workplace: { } workplace, Definition.Resource: { } resource })
                StepResource(structure, workplace, resource, dt);
        }
    }

    private void StepLine(Structure structure, ProductionLine line, double dt)
    {
        if (line.Current is null)
        {
            if (line.Waiting.Count == 0)
                return;
            var order = line.Waiting[0];
            _game.Treasury.PayHeld(order.Each);
            line.Current = order.Unit;
            line.Paid = order.Each;
            line.Seconds = order.Unit.Production!.Seconds;
            line.Elapsed = 0.0;
            if (--order.Left <= 0)
                line.Waiting.RemoveAt(0);
        }
        line.Elapsed = Math.Min(line.Seconds, line.Elapsed + dt * structure.Efficiency * Boost(structure));
        if (line.Elapsed < line.Seconds)
            return;

        // 정원은 던전의 유닛에게만 있다. 야생의 시설은 침입자가 방을 가득 메워도 유닛을 내보낸다.
        line.IsStuck = structure.Owner == Side.Dungeon && !_game.Population.CanAdmit(structure.Room, line.Current.Population);
        if (line.IsStuck || Outlet(structure, line.Current) is not { } cell)
        {
            line.IsStuck = true;
            return;
        }
        var unit = _game.Units.Spawn(line.Current, structure.Owner, cell, structure.Facing);
        line.Clear();
        _game.Emit(new UnitProduced(unit));
        if (unit.Side == Side.Wild)
            unit.Home = new Post(cell, structure.Facing);
    }

    /// <summary>만든 유닛이 나올 자리. 방 밖까지 걸어 나갈 수 있는, 시설의 앞쪽에서 가까운 빈 칸이다.</summary>
    private Cell? Outlet(Structure structure, UnitDefinition unit)
    {
        var front = structure.Area.Center + structure.Facing.Step().ToVector() * (Math.Max(structure.Area.Width, structure.Area.Height) / 2f + 0.5f);
        var cell = Cell.At(front);
        return _game.Passage.NearestWithWayOut(cell, unit.Size, structure.Room);
    }

    private void StepRefinery(Structure structure, Refinery refinery, double dt)
    {
        if (refinery.Bodies.Count == 0)
            return;
        refinery.Progress += dt * structure.Efficiency * Boost(structure)
            / (structure.Definition.Refinery!.Seconds * refinery.Bodies[0].Share);
        if (refinery.Progress < 1.0)
            return;
        refinery.Progress = 0.0;
        var corpse = refinery.Bodies[0];
        refinery.Bodies.RemoveAt(0);
        var value = ValueOf(corpse) * structure.Efficiency;
        if (corpse.Side == Side.Dungeon)
            _game.Treasury.Refund(value);
        else
            _game.Treasury.Earn(value);
        _game.Emit(new ResourceGained(structure.Area.Center, value));

        // 파편이 많이 나오는 시체부터, 같으면 생명 에너지가 많은 시체부터 정제한다.
        refinery.Bodies.Sort((a, b) =>
        {
            var (x, y) = (ValueOf(a), ValueOf(b));
            int byShards = y.Shards.CompareTo(x.Shards);
            int byEnergy = y.Energy.CompareTo(x.Energy);
            return byShards != 0 ? byShards : byEnergy != 0 ? byEnergy : a.Id.CompareTo(b.Id);
        });
    }

    private void StepResource(Structure structure, Workplace workplace, ResourceWork resource, double dt)
    {
        if (workplace.Crew.Count == 0 || structure.Owner != Side.Dungeon)
            return;
        double speed = Workplace.TeamSpeed(workplace.Crew.Select(_ => 1.0));
        workplace.Progress += dt * speed * structure.Efficiency / resource.Seconds;
        if (workplace.Progress < 1.0)
            return;
        workplace.Progress -= 1.0;
        double amount = resource.Amount * structure.Efficiency * Boost(structure)
            * (1.0 + _game.Laboratory.Bonus(OperationKind.ResourceOutput));
        _game.Treasury.Earn(new Cost(amount));
        _game.Emit(new ResourceGained(structure.Area.Center, new Cost(amount)));
    }

    /// <summary>강화한 시설이 더 일하는 배율.</summary>
    internal double Boost(Structure structure) => structure.IsUpgraded ? Tuning.UpgradeOutput : 1.0;
}
