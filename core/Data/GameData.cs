namespace Grim.Core.Data;

/// <summary>읽어 들인 데이터 파일 전부. 게임이 도는 동안 바뀌지 않는다.</summary>
/// <param name="Stamp">내용이 같으면 같은 값. 저장한 게임이 같은 데이터로 만든 것인지 견준다</param>
public sealed record GameData(
    IReadOnlyDictionary<string, UnitDefinition> Units,
    IReadOnlyDictionary<string, StructureDefinition> Structures,
    IReadOnlyDictionary<string, ResearchDefinition> Research,
    FloorDefinition Floor,
    InvasionPlan Invasions,
    Tuning Tuning,
    string Stamp)
{
    public UnitDefinition Unit(string id) => Units[id];

    public StructureDefinition Structure(string id) => Structures[id];
}
