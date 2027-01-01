using Grim.Core.Data;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.View;

/// <summary>던전의 바닥과 벽에 곱하는 색, 진영의 색, 던전 위에 겹쳐 그리는 표시의 색.</summary>
internal static class Tints
{
    public static readonly Color Wall = Canvas.Rgb(0xb09abd);

    /// <summary>한 번 본 뒤 지금은 보이지 않는 방의 밝기.</summary>
    public static readonly Color Remembered = Canvas.Rgb(0x3c4056);

    /// <summary>고른 것</summary>
    public static readonly Color Picked = Canvas.Rgb(0xfff0b0);

    /// <summary>지을 자리와 현장 작업</summary>
    public static readonly Color Plan = Canvas.Rgb(0x7fd4ff);

    /// <summary>걸어갈 곳과 지킬 자리</summary>
    public static readonly Color Goal = Canvas.Rgb(0x8fe0ff);

    /// <summary>일하러 갈 곳</summary>
    public static readonly Color Errand = Canvas.Rgb(0xffd27a);

    /// <summary>방마다 다른 바닥. 두 색을 한 칸씩 번갈아 깐다.</summary>
    public static (Color A, Color B) FloorOf(string room) => room switch
    {
        "hall" => (Canvas.Rgb(0x747986), Canvas.Rgb(0x6c717e)),
        "start" => (Canvas.Rgb(0x95806c), Canvas.Rgb(0x8a7663)),
        "workyard" => (Canvas.Rgb(0x8f8265), Canvas.Rgb(0x84775c)),
        "mending" => (Canvas.Rgb(0x76867f), Canvas.Rgb(0x6d7c75)),
        "gate" => (Canvas.Rgb(0x827a92), Canvas.Rgb(0x777087)),
        "treasure" => (Canvas.Rgb(0x8d758f), Canvas.Rgb(0x816a83)),
        "palace" => (Canvas.Rgb(0x8d6c72), Canvas.Rgb(0x7d5d63)),
        _ => (Canvas.Rgb(0x857d78), Canvas.Rgb(0x7a736e)),
    };

    /// <summary>방을 채우는 은은한 빛.</summary>
    public static Color AmbientOf(string room) => room switch
    {
        "hall" => Canvas.Rgb(0x9aa4c2),
        "palace" => Canvas.Rgb(0xc8b0ba),
        "treasure" => Canvas.Rgb(0xbaacca),
        _ => Canvas.Rgb(0xc0b5b7),
    };

    public static Color Of(Side side) => side switch
    {
        Side.Dungeon => Canvas.Rgb(0x6fb3e8),
        Side.Wild => Canvas.Rgb(0xd06fd8),
        _ => Canvas.Rgb(0xe0584a),
    };
}
