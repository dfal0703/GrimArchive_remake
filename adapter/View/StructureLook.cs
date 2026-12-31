using Grim.Core.Data;

namespace Grim.Adapter.View;

/// <summary>시설마다 어떤 그림을 얼마나 크게 그릴지.</summary>
internal static class StructureLook
{
    public static string PathOf(StructureDefinition structure) => structure.Kind switch
    {
        StructureKind.Tower => $"units/{structure.Look}",
        StructureKind.Stairs => $"tiles/{structure.Look}",
        _ => $"objects/{structure.Look}",
    };

    /// <summary>이웃한 성벽과 이어지는 조각들의 그림.</summary>
    public static string PartsOf(StructureDefinition wall) => $"objects/{wall.Look}_parts";

    /// <summary>차지하는 폭에 견준 그림의 폭.</summary>
    public static float WidthOf(StructureDefinition structure) => structure.Kind switch
    {
        StructureKind.Trap => 0.96f,
        StructureKind.Stairs => 1f,
        StructureKind.Core => 1.12f,
        StructureKind.Relic => 1.12f,
        _ => 1.04f,
    };
}
