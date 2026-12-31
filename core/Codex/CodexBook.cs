using System.Text.Json;

namespace Grim.Core.Codex;

/// <summary>야전도감에서 옮겨 적은 한 쪽.</summary>
/// <param name="IsNamed">이름까지 알려졌는지</param>
/// <param name="Pages">열린 글의 단계(0~3)</param>
public readonly record struct FieldEntry(bool IsNamed, int Pages);

/// <summary>
/// 여러 판에 걸쳐 쌓이는 도감. 파일로 남긴다.
/// 하던 판을 불러오면 그 판을 처음부터 다시 돌리므로, 지금 판에서 센 것은 지난 판의 것과 따로 적어 두 번 세지 않게 한다.
/// </summary>
public sealed class CodexBook
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <summary>지난 판들에서 겪은 인류.</summary>
    public HumanTally Past { get; init; } = new();

    /// <summary>마지막 판의 씨앗.</summary>
    public ulong Seed { get; set; }

    /// <summary>마지막 판에서 겪은 인류.</summary>
    public HumanTally Run { get; set; } = new();

    /// <summary>연구를 마쳐 읽을 수 있었던 야전도감. 유닛이나 시설의 id로 찾는다.</summary>
    public Dictionary<string, FieldEntry> Field { get; init; } = [];

    /// <summary>한 번이라도 만들 수 있게 되었던 유닛과 시설의 id.</summary>
    public HashSet<string> Unlocked { get; init; } = [];

    /// <summary>판을 시작하거나 이어 한다. 이 판에 더해 줄, 지난 판들의 기록을 돌려준다.</summary>
    public HumanTally Open(ulong seed)
    {
        if (seed != Seed)
        {
            Past.Add(Run);
            Run = new HumanTally();
            Seed = seed;
        }
        return Past;
    }

    /// <summary>지금까지의 판을 옮겨 적는다.</summary>
    public void Write(Game game, HumanCodex codex)
    {
        Run = codex.Run;
        foreach (var unit in game.Industry.UnlockedUnits)
            Unlocked.Add(unit.Id);
        foreach (var structure in game.Industry.UnlockedStructures)
            Unlocked.Add(structure.Id);
        if (!game.Laboratory.Has(HumanInsight.Fieldbook))
            return;
        foreach (string subject in game.Data.Units.Keys.Concat(game.Data.Structures.Keys).Where(game.Archive.IsRegistered))
        {
            var before = Field.GetValueOrDefault(subject);
            Field[subject] = new FieldEntry(before.IsNamed || game.Archive.IsNamed(subject), Math.Max(before.Pages, game.Archive.PagesOf(subject)));
        }
    }

    /// <summary>지난 판들과 마지막 판을 합친 것.</summary>
    public HumanTally Everything()
    {
        var all = new HumanTally();
        all.Add(Past);
        all.Add(Run);
        return all;
    }

    public string ToJson() => JsonSerializer.Serialize(this, Options);

    /// <exception cref="JsonException">도감이 아니거나 깨졌다</exception>
    public static CodexBook Parse(string json) => JsonSerializer.Deserialize<CodexBook>(json, Options) ?? new CodexBook();
}
