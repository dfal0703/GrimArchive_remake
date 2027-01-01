using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Core.Economy;

/// <summary>연구. 연구 시설마다 줄이 따로 있고, 마친 연구는 시설을 잃어도 남는다.</summary>
public sealed class Laboratory
{
    private readonly Game _game;
    private readonly HashSet<string> _finished = [];
    private readonly Dictionary<string, double> _done = [];
    private readonly HashSet<string> _paid = [];

    internal Laboratory(Game game) => _game = game;

    public bool IsFinished(ResearchDefinition research) => _finished.Contains(research.Id);

    /// <summary>목록에 나타날 때가 되었는지. 그 유닛이나 시설을 얻어야 보인다.</summary>
    public bool IsRevealed(ResearchDefinition research) =>
        research.Reveal is not { } id
        || (_game.Data.Units.TryGetValue(id, out var unit) && _game.Industry.IsUnlocked(unit))
        || (_game.Data.Structures.TryGetValue(id, out var structure) && _game.Industry.IsUnlocked(structure));

    /// <summary>지금까지 나아간 비율(0~1).</summary>
    public double Progress(ResearchDefinition research) =>
        IsFinished(research) ? 1.0 : Math.Clamp(_done.GetValueOrDefault(research.Id) / research.Seconds, 0.0, 1.0);

    /// <summary>그 연구가 걸린 시설.</summary>
    public Structure? PlaceOf(ResearchDefinition research) => _game.Dungeon.Structures.FirstOrDefault(s => s.Queue.Contains(research));

    public Refusal? Check(ResearchDefinition research)
    {
        if (IsFinished(research) || PlaceOf(research) is not null)
            return Refusal.AlreadyWorking;
        if (!IsRevealed(research))
            return Refusal.NotAvailable;
        if (research.Requires?.Any(id => !_finished.Contains(id)) == true)
            return Refusal.NeedsResearch;
        if (HasChosenOther(research))
            return Refusal.ChoseOther;
        return _game.Treasury.Check(CostOf(research));
    }

    /// <summary>함께 할 수 없는 반대쪽 특화를 이미 시작했거나 마쳤는지.</summary>
    private bool HasChosenOther(ResearchDefinition research) =>
        research.Excludes is { } other && (_finished.Contains(other) || _paid.Contains(other));

    /// <summary>앞으로 낼 자원. 이미 낸 연구를 이어 하면 더 들지 않는다.</summary>
    public Cost CostOf(ResearchDefinition research) => _paid.Contains(research.Id) ? Cost.Free : PriceOf(research);

    private static Cost PriceOf(ResearchDefinition research) => new(research.Energy, research.Shards);

    internal Refusal? Enqueue(Structure structure, ResearchDefinition research)
    {
        if (structure is not { Definition.Kind: StructureKind.Research, IsBuilt: true, Owner: Side.Dungeon })
            return Refusal.NotAvailable;
        if (structure.IsBeingMoved)
            return Refusal.BeingMoved;
        if (Check(research) is { } refusal)
            return refusal;
        _game.Treasury.Hold(CostOf(research));
        structure.Queue.Add(research);
        return null;
    }

    /// <summary>연구를 그만둔다. 낸 자원은 돌려받고 나아간 만큼은 남는다.</summary>
    internal Refusal? Cancel(ResearchDefinition research)
    {
        if (PlaceOf(research) is not { } structure)
            return Refusal.NotAvailable;
        if (structure.IsBeingMoved)
            return Refusal.BeingMoved;
        structure.Queue.Remove(research);
        if (_paid.Remove(research.Id))
            _game.Treasury.Refund(PriceOf(research));
        else
            _game.Treasury.Free(PriceOf(research));
        return null;
    }

    /// <summary>그 시설의 줄에서 차례를 바꾼다. 하던 연구를 뒤로 미루어도 낸 자원과 나아간 만큼은 남는다.</summary>
    internal Refusal? Reorder(ResearchDefinition research, int index)
    {
        if (PlaceOf(research) is not { } structure || index < 0 || index >= structure.Queue.Count)
            return Refusal.NotAvailable;
        if (structure.IsBeingMoved)
            return Refusal.BeingMoved;
        structure.Queue.Remove(research);
        structure.Queue.Insert(index, research);
        return null;
    }

    /// <summary>시설을 잃었다. 시작하지 않은 연구는 자원이 풀리고, 시작한 연구는 낸 자원과 진행이 남는다.</summary>
    internal void Abandon(Structure structure)
    {
        foreach (var research in structure.Queue)
        {
            if (!_paid.Contains(research.Id))
                _game.Treasury.Free(PriceOf(research));
        }
        structure.Queue.Clear();
    }

    internal void Step(double dt)
    {
        if (!_game.Core.LetsFacilitiesRun)
            return;
        foreach (var structure in _game.Dungeon.Structures)
        {
            if (structure is not { Workplace: { } workplace, Definition.Kind: StructureKind.Research, IsBuilt: true, IsHalted: false }
                || workplace.Crew.Count == 0 || structure.Queue.Count == 0)
                continue;
            var research = structure.Queue[0];
            if (HasChosenOther(research))
            {
                Cancel(research);
                continue;
            }
            if (_paid.Add(research.Id))
                _game.Treasury.PayHeld(PriceOf(research));
            double done = _done.GetValueOrDefault(research.Id)
                + dt * Workplace.TeamSpeed(workplace.Crew.Select(_ => 1.0)) * structure.Efficiency * _game.Industry.Boost(structure);
            _done[research.Id] = done;
            workplace.Progress = Math.Clamp(done / research.Seconds, 0.0, 1.0);
            if (done < research.Seconds)
                continue;
            structure.Queue.RemoveAt(0);
            workplace.Progress = 0.0;
            Finish(research);
        }
    }

    internal void Finish(ResearchDefinition research)
    {
        _finished.Add(research.Id);
        _game.Emit(new ResearchFinished(research));
        if (research.Effects.Any(e => e is UnitStatResearch))
        {
            foreach (var unit in _game.Units)
            {
                if (unit.Side != Side.Dungeon)
                    continue;
                double before = unit.Base.MaxHealth;
                _game.Units.Refresh(unit);
                // 최대 체력이 오르면 지금 체력도 같은 만큼 오른다.
                if (unit.IsAlive)
                    unit.Health += Math.Max(0.0, unit.Base.MaxHealth - before);
            }
        }
    }

    // 마친 연구의 효과

    private IEnumerable<T> Effects<T>() where T : ResearchEffect =>
        _game.Data.Research.Values.Where(IsFinished).SelectMany(r => r.Effects).OfType<T>();

    internal UnitStats Improve(UnitDefinition unit, UnitStats stats)
    {
        foreach (var effect in Effects<UnitStatResearch>())
        {
            if (effect.Units.Contains(unit.Id))
                stats = stats.Plus(effect.Stat, effect.Amount);
        }
        return stats;
    }

    /// <summary>작업이 좋아진 비율의 합.</summary>
    public double Bonus(OperationKind kind) => Effects<OperationResearch>().Where(e => e.Operation == kind).Sum(e => e.Ratio);

    internal int ExtraLimit(StructureDefinition structure) =>
        Effects<LimitResearch>().Where(e => e.Structures.Contains(structure.Id)).Sum(e => e.Amount);

    public bool CanUpgrade(StructureDefinition structure) => Effects<UpgradeResearch>().Any(e => e.Structures.Contains(structure.Id));

    public bool Has(HumanInsight insight) => Effects<InsightResearch>().Any(e => e.Insight == insight);
}
