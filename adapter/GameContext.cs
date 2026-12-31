using Grim.Adapter.View;
using Grim.Core.Data;

namespace Grim.Adapter;

/// <summary>모든 장면이 같이 쓰는 것: 읽어 둔 데이터, 야전도감의 원고, 실행 옵션, 저장 폴더.</summary>
public sealed record GameContext(GameData Data, IReadOnlyDictionary<string, FieldText> FieldTexts, LaunchOptions Options, SaveFolder Save)
{
    public static string Resources { get; } = Path.Combine(AppContext.BaseDirectory, "resources");
    public static string Sprites { get; } = Path.Combine(Resources, "sprites");

    public static GameContext Load(LaunchOptions options)
    {
        var data = GameDataParser.Parse(DataSources.Read(name => ReadData(name)));
        CheckDrawings(data);
        return new GameContext(data, ReadTexts(), options, SaveFolder.Open(options));
    }

    /// <summary>새 판의 씨앗. 따로 정하지 않았으면 매번 다르다.</summary>
    public ulong NewSeed() => Options.Seed ?? (ulong)Random.Shared.NextInt64();

    /// <summary>데이터가 가리키는 그림이 모두 있는지 시작할 때 본다. 없으면 그것이 처음 나올 때에야 멈추게 된다.</summary>
    private static void CheckDrawings(GameData data)
    {
        foreach (var unit in data.Units.Values)
            Need($"유닛 '{unit.Id}'", UnitSprite.PathOf(unit));
        foreach (var structure in data.Structures.Values)
        {
            Need($"시설 '{structure.Id}'", StructureLook.PathOf(structure));
            if (structure.Kind == StructureKind.Wall)
                Need($"시설 '{structure.Id}'", StructureLook.PartsOf(structure));
        }

        static void Need(string what, string picture)
        {
            if (!File.Exists(Path.Combine(Sprites, picture + ".png")))
                throw new GameDataException($"{what}의 그림 sprites/{picture}.png가 없다.");
        }
    }

    private static IReadOnlyDictionary<string, FieldText> ReadTexts()
    {
        try
        {
            return Adapter.FieldTexts.Load(Path.Combine(Resources, "texts", "fieldbook.json"));
        }
        catch (Exception e) when (e is IOException or System.Text.Json.JsonException)
        {
            throw new GameDataException($"야전도감 원고를 읽지 못했다: {e.Message}");
        }
    }

    private static string ReadData(string name)
    {
        string path = Path.Combine(Resources, "data", name + ".json");
        return File.Exists(path) ? File.ReadAllText(path) : throw new GameDataException($"데이터 파일이 없다: {path}");
    }
}
