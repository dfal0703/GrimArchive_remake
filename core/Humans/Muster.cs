namespace Grim.Core.Humans;

/// <summary>인류가 던전 밖에서 다음 파티를 짜는 일. 지금까지 쌓인 기록을 보고 정한다.</summary>
internal sealed class Muster(Game game)
{
    /// <summary>같은 무리가 이어서 올 때마다 줄어드는 비중.</summary>
    private const double RepeatScale = 0.9;

    /// <summary>한 종을 충분히 알면, 그 종에 잘 맞는 병종을 더 데려오는 배율.</summary>
    private const double CounterScale = 1.5;

    private string? _last;
    private int _repeats;

    internal PartyPlan Fixed(FixedParty party) => new(
        party.Name, party.Mission, null, [.. party.Members.Select(game.Data.Unit)], party.HasLeader, party.SkipsHall,
        game.Data.Invasions.Concepts.FirstOrDefault(c => c.Id == party.Concept));

    /// <summary>이번 침공에 보낼 파티의 수.</summary>
    internal int CountParties(double danger) =>
        Math.Max(0, game.Dice.Weighted(game.Data.Invasions.PartyCountWeights(danger))) + 1;

    internal PartyPlan Compose(double danger)
    {
        var concepts = game.Data.Invasions.Concepts;
        var concept = concepts[Math.Max(0, game.Dice.Weighted(ConceptWeights(concepts, danger, _last, _repeats)))];
        _repeats = concept.Id == _last ? _repeats + 1 : 1;
        _last = concept.Id;

        int size = Pick(concept.Sizes);
        var (mission, quarry) = ChooseMission(concept);
        var members = new List<UnitDefinition> { game.Data.Unit(Pick(concept.Leaders)) };
        double strong = game.Data.Invasions.StrongRatio * Math.Clamp(danger / 1000.0, 0.0, 1.0);
        while (members.Count < size)
        {
            bool isHealerFull = members.Count(m => m.Class == HumanClass.Healer) >= HealerCap(size);
            bool isStrong = game.Dice.Next() < strong;
            var pool = concept.Members.ToDictionary(m => m.Key, m => m.Value * CounterWeight(game.Data.Unit(m.Key)));
            var able = pool.Where(p => !isHealerFull || game.Data.Unit(p.Key).Class != HumanClass.Healer).ToDictionary();
            var wanted = able.Where(p => game.Data.Unit(p.Key).Strong == isStrong).ToDictionary();
            members.Add(game.Data.Unit(Pick(wanted.Values.Sum() > 0.0 ? wanted : able.Count > 0 ? able : pool)));
        }
        return new PartyPlan(concept.Name, mission, quarry, members, HasLeader: true, Concept: concept);
    }

    /// <summary>한 파티에 둘 수 있는 치유사의 수.</summary>
    public static int HealerCap(int total) => total == 2 ? 1 : total / 3;

    /// <summary>무리마다의 비중. 같은 무리가 이어서 왔으면 그 몫을 줄여 다른 무리에 나눠 준다.</summary>
    public static double[] ConceptWeights(IReadOnlyList<ConceptDefinition> concepts, double danger, string? last, int repeats)
    {
        double[] weights = [.. concepts.Select(c => Math.Max(0.0, c.Weight(danger)))];
        int index = -1;
        for (int i = 0; i < concepts.Count; i++)
        {
            if (concepts[i].Id == last)
                index = i;
        }
        double others = weights.Sum() - (index < 0 ? 0.0 : weights[index]);
        if (index < 0 || repeats < 2 || others <= 0.0)
            return weights;
        double cut = weights[index] * (1.0 - Math.Pow(RepeatScale, repeats - 1));
        for (int i = 0; i < weights.Length; i++)
            weights[i] = i == index ? weights[i] - cut : weights[i] + cut * weights[i] / others;
        return weights;
    }

    private (MissionKind Mission, UnitDefinition? Quarry) ChooseMission(ConceptDefinition concept)
    {
        var rooms = game.Dungeon.Rooms.Where(r => !r.IsHall && !game.Territory.IsClosedToHumans(r)).ToList();
        double unseen = rooms.Average(r => 1.0 - game.Archive.KnownRatio(r));
        var kinds = rooms.SelectMany(game.Archive.SeenIn).Where(k => !k.Structure).Distinct().OrderBy(k => k.Id, StringComparer.Ordinal).ToList();

        // 지도가 채워질수록 탐색은 뜸해지고, 본 적 있는 종이 있어야 그 종을 노리고 온다.
        var weights = concept.Missions.ToDictionary(m => m.Key, m => m.Key switch
        {
            MissionKind.Explore => m.Value * Math.Min(1.0, unseen * 2.0),
            MissionKind.HuntKind when kinds.Count == 0 => 0.0,
            _ => m.Value,
        });
        var mission = weights.Values.Sum() > 0.0 ? Pick(weights) : MissionKind.Hunt;
        var quarry = mission == MissionKind.HuntKind
            ? kinds[Math.Max(0, game.Dice.Weighted([.. kinds.Select(game.Archive.DangerOf)]))]
            : null;
        return (mission, quarry);
    }

    /// <summary>멀리서 쏘는 종을 잘 알면 파고드는 전사를, 붙어 싸우는 종을 잘 알면 쏘는 병종을 더 데려온다.</summary>
    private double CounterWeight(UnitDefinition human)
    {
        double weight = 1.0;
        bool shoots = human.Class is HumanClass.Archer or HumanClass.Mage;
        foreach (var kind in game.Data.Units.Values)
        {
            if (kind.Side == Side.Human || kind.Structure || !game.Archive.Knows(kind, Insight.Counter))
                continue;
            if (human.Class == HumanClass.Warrior && kind.IsRanged || shoots && !kind.IsRanged)
                weight = CounterScale;
        }
        return weight;
    }

    private T Pick<T>(IReadOnlyDictionary<T, double> weights)
        where T : notnull
    {
        var keys = weights.Keys.ToList();
        return keys[Math.Max(0, game.Dice.Weighted([.. keys.Select(k => weights[k])]))];
    }
}
