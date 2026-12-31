using System.Numerics;
using Raylib_cs;

namespace Grim.Engine;

/// <summary>그림에 단색을 덧씌우는 셰이더. 맞았을 때의 번쩍임과 윤곽선에 쓴다.</summary>
internal sealed class TintShader : IDisposable
{
    private const string Fragment = """
        #version 330
        in vec2 fragTexCoord;
        in vec4 fragColor;
        uniform sampler2D texture0;
        uniform vec4 overlay;
        out vec4 finalColor;
        void main()
        {
            vec4 pixel = texture(texture0, fragTexCoord) * fragColor;
            finalColor = vec4(mix(pixel.rgb, overlay.rgb, overlay.a), pixel.a);
        }
        """;

    private readonly Shader _shader = Raylib.LoadShaderFromMemory(null, Fragment);
    private readonly int _overlay;

    public TintShader() => _overlay = Raylib.GetShaderLocation(_shader, "overlay");

    public void Begin(Color color)
    {
        Raylib.BeginShaderMode(_shader);
        Raylib.SetShaderValue(_shader, _overlay, new Vector4(color.R, color.G, color.B, color.A) / 255f, ShaderUniformDataType.Vec4);
    }

    /// <summary>모양만 단색으로 그리기 시작한다. 그림에 줄 색을 돌려준다. 색의 알파는 그림의 옅기가 된다.</summary>
    public Color BeginShape(Color color)
    {
        Begin(color with { A = 255 });
        return Color.White.WithAlpha(color.A / 255f);
    }

    public static void End() => Raylib.EndShaderMode();

    public void Dispose() => Raylib.UnloadShader(_shader);
}
