using Grim.Core.Data;
using Grim.Engine;

namespace Grim.Adapter.View;

/// <summary>유닛마다 어떤 그림을 얼마나 크게 그릴지. 원본 그림은 모두 왼쪽을 본다.</summary>
internal static class UnitSprite
{
    /// <summary>한 칸짜리 몸의 그림 한 칸이 차지하는 크기(칸).</summary>
    private const float SheetSize = 1.46f;

    public static string PathOf(UnitDefinition unit) => $"units/{unit.Look.Sheet}";

    public static SpriteSheet SheetOf(this SpriteBank sprites, UnitDefinition unit) => sprites.Sheet(PathOf(unit));

    /// <summary>던전에 선 그림 한 칸의 크기(칸).</summary>
    public static float SizeOf(UnitDefinition unit) => SheetSize * (float)unit.Look.Scale * unit.Size.Width;

    /// <summary>그쪽을 볼 때 그림을 뒤집어야 하는지.</summary>
    public static bool IsMirrored(Facing facing) => facing.Step().X > 0;
}
