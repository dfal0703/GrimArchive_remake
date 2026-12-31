using System.Globalization;

namespace Grim.Adapter;

/// <summary>개발용 실행 옵션. 아무것도 주지 않으면 평소대로 타이틀부터 시작한다.</summary>
/// <param name="Autoplay">타이틀을 건너뛰고 봇이 대신 한다</param>
/// <param name="Seed">타이틀을 건너뛰고 이 씨앗으로 새 판을 연다. 같은 값이면 같은 판이 나온다</param>
/// <param name="Skip">화면을 띄우기 전에 봇이 이만큼(초) 미리 해 둔다</param>
/// <param name="ShotsDirectory">창을 숨기고 화면을 PNG로 저장한다</param>
/// <param name="ShotInterval">화면을 저장하는 간격(초)</param>
/// <param name="Measure">창을 숨기고 쉬지 않고 돌려 프레임마다 걸린 시간을 잰다</param>
/// <param name="Seconds">이만큼 지나면 끝낸다</param>
/// <param name="ScriptPath">사람 대신 넣을 입력을 적은 파일</param>
/// <param name="SaveDirectory">저장 폴더를 이것으로 바꾼다. 빈 폴더를 주면 처음 켠 것과 같다</param>
public sealed record LaunchOptions(
    bool Autoplay = false,
    ulong? Seed = null,
    double Skip = 0.0,
    string? ShotsDirectory = null,
    float ShotInterval = 1f,
    bool Measure = false,
    float? Seconds = null,
    string? ScriptPath = null,
    string? SaveDirectory = null)
{
    public const string Usage =
        "사용법: GrimArchive [--autoplay] [--seed N] [--skip 초] [--shots 폴더 [--every 초]] [--measure] [--seconds 초] [--script 파일] [--save 폴더]";

    /// <summary>타이틀 없이 곧바로 판을 여는지.</summary>
    public bool StartsAtOnce => Autoplay || Seed is not null || Skip > 0.0;

    public static LaunchOptions Parse(string[] args)
    {
        var options = new LaunchOptions();
        for (int i = 0; i < args.Length; i++)
        {
            string name = args[i];
            string Value() => ++i < args.Length ? args[i] : throw new FormatException($"{name} 뒤에 값이 없다.");

            options = name switch
            {
                "--autoplay" => options with { Autoplay = true },
                "--seed" => options with { Seed = ulong.Parse(Value(), CultureInfo.InvariantCulture) },
                "--skip" => options with { Skip = double.Parse(Value(), CultureInfo.InvariantCulture) },
                "--shots" => options with { ShotsDirectory = Value() },
                "--every" => options with { ShotInterval = float.Parse(Value(), CultureInfo.InvariantCulture) },
                "--measure" => options with { Measure = true },
                "--seconds" => options with { Seconds = float.Parse(Value(), CultureInfo.InvariantCulture) },
                "--script" => options with { ScriptPath = Value() },
                "--save" => options with { SaveDirectory = Value() },
                _ => throw new FormatException($"모르는 옵션: {name}"),
            };
        }
        return options;
    }
}
