using Raylib_cs;

namespace Grim.Engine;

/// <summary>이름으로 부르는 효과음 모음. 소리 장치가 없으면 조용히 넘어간다.</summary>
public sealed class SoundBank : IDisposable
{
    /// <summary>같은 소리를 이보다 짧은 간격으로 다시 내지 않는다(초). 여럿이 한꺼번에 싸우면 소리가 뭉개진다.</summary>
    private const double MinGap = 0.045;

    private readonly Dictionary<string, (Sound Sound, double LastPlayed)> _sounds = [];
    private readonly bool _ready;

    public SoundBank(bool enabled)
    {
        if (!enabled)
            return;
        Raylib.InitAudioDevice();
        _ready = Raylib.IsAudioDeviceReady();
    }

    /// <summary>음들을 섞어 소리를 만들어 둔다. 이미 있는 이름이면 다시 만들지 않는다.</summary>
    public void Add(string name, params Tone[] tones)
    {
        if (!_ready || _sounds.ContainsKey(name))
            return;
        var wave = Raylib.LoadWaveFromMemory(".wav", Synth.Render(tones));
        _sounds[name] = (Raylib.LoadSoundFromWave(wave), 0.0);
        Raylib.UnloadWave(wave);
    }

    /// <summary>모든 소리의 크기(0~1). 지금 나고 있는 소리에도 바로 걸린다.</summary>
    public void SetVolume(float volume)
    {
        if (_ready)
            Raylib.SetMasterVolume(Math.Clamp(volume, 0f, 1f));
    }

    public void Play(string name, float volume = 1f, float pitch = 1f)
    {
        if (!_ready || volume <= 0.01f || !_sounds.TryGetValue(name, out var entry))
            return;
        double now = Raylib.GetTime();
        if (now - entry.LastPlayed < MinGap)
            return;
        _sounds[name] = (entry.Sound, now);
        Raylib.SetSoundVolume(entry.Sound, volume);
        Raylib.SetSoundPitch(entry.Sound, pitch);
        Raylib.PlaySound(entry.Sound);
    }

    public void Dispose()
    {
        if (!_ready)
            return;
        foreach (var (sound, _) in _sounds.Values)
            Raylib.UnloadSound(sound);
        Raylib.CloseAudioDevice();
    }
}
