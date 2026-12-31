using System.Text.Json;

namespace Grim.Adapter;

/// <summary>야전도감 한 쪽에 실리는 글.</summary>
/// <param name="Feature">생김새</param>
/// <param name="Pages">이해가 깊어질 때마다 이어지는 글</param>
public sealed record FieldText(string Feature, IReadOnlyList<string> Pages);

/// <summary>야전도감의 원고. 유닛이나 시설의 id로 찾는다.</summary>
public static class FieldTexts
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <exception cref="JsonException">원고의 형식이 틀렸다</exception>
    public static IReadOnlyDictionary<string, FieldText> Load(string path) =>
        JsonSerializer.Deserialize<Dictionary<string, FieldText>>(File.ReadAllText(path), Options) ?? [];
}
