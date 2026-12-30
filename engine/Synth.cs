using System.Text;

namespace Grim.Engine;

/// <summary>음 하나의 설정. 주파수는 From에서 To로 미끄러진다.</summary>
/// <param name="Noise">잡음의 비율(0~1). 바람이나 폭발 소리에 쓴다</param>
/// <param name="Square">네모파의 비율(0~1). 높을수록 오락기 같은 소리가 난다</param>
/// <param name="Attack">커지는 데 걸리는 시간(초). 나머지 시간 동안 서서히 줄어든다</param>
/// <param name="Delay">시작을 늦추는 시간(초). 여러 음을 이어 붙일 때 쓴다</param>
public readonly record struct Tone(
    float From, float To, float Seconds, float Volume,
    float Noise = 0f, float Square = 0f, float Attack = 0.005f, float Delay = 0f);

/// <summary>음을 섞어 WAV를 만든다. 음원 파일이 없어 효과음을 코드로 만든다.</summary>
public static class Synth
{
    private const int SampleRate = 44100;

    public static byte[] Render(params Tone[] tones)
    {
        float length = tones.Max(t => t.Delay + t.Seconds);
        var mix = new float[(int)(length * SampleRate) + 1];
        var random = new Random(1);
        foreach (var tone in tones)
            Mix(mix, tone, random);
        return ToWav(mix);
    }

    private static void Mix(float[] mix, Tone tone, Random random)
    {
        int start = (int)(tone.Delay * SampleRate);
        int count = Math.Min((int)(tone.Seconds * SampleRate), mix.Length - start);
        float phase = 0f;
        float smoothNoise = 0f;
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)count;
            float seconds = i / (float)SampleRate;
            float frequency = tone.From * MathF.Pow(tone.To / tone.From, t);
            phase += frequency / SampleRate;

            float sine = MathF.Sin(MathF.Tau * phase);
            float square = sine >= 0f ? 0.6f : -0.6f;
            // 잡음은 주파수가 낮을수록 더 뭉개서 묵직하게 만든다.
            float cutoff = Math.Clamp(frequency / 8000f, 0.01f, 1f);
            smoothNoise += ((random.NextSingle() * 2f - 1f) - smoothNoise) * cutoff;
            float noise = smoothNoise / MathF.Sqrt(cutoff);

            float tonal = sine + (square - sine) * tone.Square;
            float envelope = Math.Min(1f, seconds / tone.Attack) * (1f - t) * (1f - t);
            mix[start + i] += (tonal + (noise - tonal) * tone.Noise) * envelope * tone.Volume;
        }
    }

    private static byte[] ToWav(float[] samples)
    {
        int dataBytes = samples.Length * sizeof(short);
        using var stream = new MemoryStream(44 + dataBytes);
        using var writer = new BinaryWriter(stream);
        writer.Write(Encoding.ASCII.GetBytes("RIFF"));
        writer.Write(36 + dataBytes);
        writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(SampleRate);
        writer.Write(SampleRate * sizeof(short));
        writer.Write((short)sizeof(short));
        writer.Write((short)16);
        writer.Write(Encoding.ASCII.GetBytes("data"));
        writer.Write(dataBytes);
        foreach (float sample in samples)
            writer.Write((short)(Math.Clamp(sample, -1f, 1f) * short.MaxValue));
        writer.Flush();
        return stream.ToArray();
    }
}
