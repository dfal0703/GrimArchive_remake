namespace Grim.Core.Codex;

/// <summary>한 병종을 겪으며 센 것들.</summary>
public sealed class HumanRecord
{
    private const int BattlesForStats = 2;
    private const int KillsForStats = 1;
    private const int UsesForSkill = 5;
    private const int VictimsForSkill = 2;

    /// <summary>끝까지 치른 전투의 수.</summary>
    public int Battles { get; set; }

    /// <summary>쓰러뜨린 수.</summary>
    public int Kills { get; set; }

    /// <summary>기술 id마다 쓰는 것을 본 횟수.</summary>
    public Dictionary<string, int> Uses { get; init; } = [];

    /// <summary>기술 id마다 그 기술에 쓰러진 아군의 수.</summary>
    public Dictionary<string, int> Victims { get; init; } = [];

    /// <summary>기본 능력치가 실렸는지.</summary>
    public bool ShowsStats() => Battles >= BattlesForStats || Kills >= KillsForStats;

    /// <summary>그 기술이 실렸는지.</summary>
    public bool Shows(SkillDefinition skill) =>
        Uses.GetValueOrDefault(skill.Id) >= UsesForSkill || Victims.GetValueOrDefault(skill.Id) >= VictimsForSkill;

    internal void Add(HumanRecord other)
    {
        Battles += other.Battles;
        Kills += other.Kills;
        foreach (var (skill, count) in other.Uses)
            Uses[skill] = Uses.GetValueOrDefault(skill) + count;
        foreach (var (skill, count) in other.Victims)
            Victims[skill] = Victims.GetValueOrDefault(skill) + count;
    }
}

/// <summary>병종 id마다의 기록.</summary>
public sealed class HumanTally
{
    public Dictionary<string, HumanRecord> Units { get; init; } = [];

    /// <summary>그 병종의 기록. 전투를 끝까지 치른 적이 없으면 null이다.</summary>
    public HumanRecord? Find(UnitDefinition unit) => Units.TryGetValue(unit.Id, out var record) && record.Battles > 0 ? record : null;

    internal HumanRecord Of(string unit)
    {
        if (!Units.TryGetValue(unit, out var record))
            Units[unit] = record = new HumanRecord();
        return record;
    }

    public void Add(HumanTally other)
    {
        foreach (var (unit, record) in other.Units)
            Of(unit).Add(record);
    }
}
