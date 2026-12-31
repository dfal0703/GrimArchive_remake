using System.Text.Json;

namespace Grim.Core.Codex;

/// <summary>
/// 여러 판에 걸쳐 쌓이는 인류 도감. 파일로 남긴다.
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

    public string ToJson() => JsonSerializer.Serialize(this, Options);

    /// <exception cref="JsonException">도감이 아니거나 깨졌다</exception>
    public static CodexBook Parse(string json) => JsonSerializer.Deserialize<CodexBook>(json, Options) ?? new CodexBook();
}
