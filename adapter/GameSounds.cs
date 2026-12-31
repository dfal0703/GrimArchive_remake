using Grim.Engine;

namespace Grim.Adapter;

/// <summary>효과음의 이름과 만드는 법. 음원 파일이 생기면 여기만 바꾼다. 장난감 왕국이라 나무와 태엽 소리가 많다.</summary>
public static class GameSounds
{
    // 싸움
    public const string Slash = "slash";
    public const string Thrust = "thrust";
    public const string Swing = "swing";
    public const string HeavySwing = "heavy_swing";
    public const string Smash = "smash";
    public const string Gather = "gather";
    public const string Gun = "gun";
    public const string Bow = "bow";
    public const string Cannon = "cannon";
    public const string Pluck = "pluck";
    public const string Magic = "magic";
    public const string Bless = "bless";
    public const string Shout = "shout";
    public const string Whistle = "whistle";
    public const string Call = "call";
    public const string Hit = "hit";
    public const string HeavyHit = "heavy_hit";
    public const string Guard = "guard";
    public const string Evade = "evade";
    public const string Parry = "parry";
    public const string Crack = "crack";
    public const string ToyDown = "toy_down";
    public const string HumanDown = "human_down";

    // 던전
    public const string DoorOpen = "door_open";
    public const string DoorShut = "door_shut";
    public const string DoorKnock = "door_knock";
    public const string DoorBreak = "door_break";
    public const string Chop = "chop";
    public const string Collapse = "collapse";
    public const string Blast = "blast";
    public const string Snap = "snap";
    public const string Spring = "spring";
    public const string Built = "built";
    public const string Produced = "produced";
    public const string Gain = "gain";

    // 큰일
    public const string Raid = "raid";
    public const string RoomCleared = "room_cleared";
    public const string Unlock = "unlock";
    public const string Research = "research";
    public const string CoreOn = "core_on";
    public const string CoreDown = "core_down";
    public const string Win = "win";
    public const string Lose = "lose";

    // 화면
    public const string Hover = "hover";
    public const string Select = "select";
    public const string Order = "order";
    public const string Open = "open";
    public const string Close = "close";
    public const string Denied = "denied";
    public const string Pause = "pause";
    public const string Resume = "resume";

    public static void Register(SoundBank bank)
    {
        bank.Add(Slash, Synth.Render(new Tone(5200, 1400, 0.16f, 0.34f, Noise: 1f, Attack: 0.01f)));
        bank.Add(Thrust, Synth.Render(new Tone(3600, 6400, 0.12f, 0.3f, Noise: 1f, Attack: 0.02f)));
        bank.Add(Swing, Synth.Render(new Tone(1500, 500, 0.18f, 0.34f, Noise: 1f, Attack: 0.03f)));
        bank.Add(HeavySwing, Synth.Render(new Tone(1000, 220, 0.34f, 0.55f, Noise: 1f, Attack: 0.06f), new Tone(120, 60, 0.3f, 0.3f)));
        bank.Add(Smash, Synth.Render(
            new Tone(150, 38, 0.42f, 0.75f, Attack: 0.001f), new Tone(1500, 160, 0.3f, 0.5f, Noise: 1f, Attack: 0.001f)));
        bank.Add(Gather, Synth.Render(Ratchet(9, 0.075f, 900f, 1500f, 0.16f)));
        bank.Add(Gun, Synth.Render(
            new Tone(2800, 240, 0.18f, 0.62f, Noise: 1f, Attack: 0.001f), new Tone(260, 60, 0.12f, 0.5f, Square: 0.4f, Attack: 0.001f)));
        bank.Add(Bow, Synth.Render(
            new Tone(520, 170, 0.12f, 0.34f, Square: 0.3f, Attack: 0.001f), new Tone(5200, 2600, 0.16f, 0.2f, Noise: 1f, Delay: 0.02f)));
        bank.Add(Cannon, Synth.Render(
            new Tone(190, 60, 0.26f, 0.6f, Attack: 0.001f), new Tone(1900, 1300, 0.1f, 0.24f, Square: 0.2f, Delay: 0.02f)));
        bank.Add(Pluck, Synth.Render(
            new Tone(740, 700, 0.35f, 0.3f, Square: 0.25f, Attack: 0.001f), new Tone(1480, 1400, 0.25f, 0.14f, Attack: 0.001f)));
        bank.Add(Magic, Synth.Render(
            new Tone(880, 1760, 0.25f, 0.24f), new Tone(1320, 2640, 0.3f, 0.16f, Delay: 0.05f)));
        bank.Add(Bless, Synth.Render(
            new Tone(784, 784, 0.3f, 0.18f), new Tone(1175, 1175, 0.4f, 0.16f, Delay: 0.08f), new Tone(1568, 1568, 0.45f, 0.1f, Delay: 0.16f)));
        bank.Add(Shout, Synth.Render(
            new Tone(260, 190, 0.3f, 0.35f, Square: 0.7f, Attack: 0.02f), new Tone(900, 500, 0.25f, 0.2f, Noise: 1f, Attack: 0.02f)));
        bank.Add(Whistle, Synth.Render(
            new Tone(2100, 2100, 0.1f, 0.24f, Square: 0.1f), new Tone(2100, 2500, 0.24f, 0.26f, Square: 0.1f, Delay: 0.13f)));
        bank.Add(Call, Synth.Render(MusicBox(0.2f, 0.09f, 1047, 1319, 1568, 2093)));
        bank.Add(Hit, Synth.Render(
            new Tone(320, 110, 0.1f, 0.5f, Square: 0.3f, Attack: 0.001f), new Tone(2200, 500, 0.08f, 0.4f, Noise: 1f, Attack: 0.001f)));
        bank.Add(HeavyHit, Synth.Render(
            new Tone(220, 50, 0.24f, 0.75f, Square: 0.2f, Attack: 0.001f), new Tone(1800, 260, 0.18f, 0.55f, Noise: 1f, Attack: 0.001f)));
        bank.Add(Guard, Synth.Render(
            new Tone(420, 360, 0.12f, 0.4f, Square: 0.5f, Attack: 0.001f), new Tone(900, 780, 0.1f, 0.2f, Square: 0.4f, Attack: 0.001f)));
        bank.Add(Evade, Synth.Render(new Tone(1800, 4200, 0.13f, 0.22f, Noise: 1f, Attack: 0.02f)));
        bank.Add(Parry, Synth.Render(
            new Tone(2600, 2500, 0.32f, 0.26f, Attack: 0.001f), new Tone(3900, 3800, 0.26f, 0.16f, Attack: 0.001f),
            new Tone(5000, 2000, 0.06f, 0.4f, Noise: 1f, Attack: 0.001f)));
        bank.Add(Crack, Synth.Render(
            new Tone(700, 300, 0.09f, 0.5f, Square: 0.4f, Attack: 0.001f), new Tone(3400, 900, 0.2f, 0.5f, Noise: 1f, Attack: 0.001f),
            new Tone(500, 240, 0.1f, 0.3f, Square: 0.4f, Attack: 0.001f, Delay: 0.07f)));
        // 장난감은 태엽이 풀리며, 사람은 무겁게 쓰러진다.
        bank.Add(ToyDown, Synth.Render(
            [.. Ratchet(6, 0.055f, 1300f, 500f, 0.2f), new Tone(300, 80, 0.3f, 0.4f, Square: 0.3f, Delay: 0.3f)]));
        bank.Add(HumanDown, Synth.Render(
            new Tone(240, 90, 0.34f, 0.4f, Square: 0.4f, Attack: 0.01f), new Tone(110, 45, 0.3f, 0.6f, Attack: 0.001f, Delay: 0.18f)));

        bank.Add(DoorOpen, Synth.Render(
            new Tone(180, 260, 0.3f, 0.2f, Square: 0.7f, Attack: 0.05f), new Tone(110, 70, 0.14f, 0.5f, Attack: 0.001f, Delay: 0.24f)));
        bank.Add(DoorShut, Synth.Render(
            new Tone(260, 170, 0.18f, 0.2f, Square: 0.7f, Attack: 0.03f), new Tone(120, 45, 0.28f, 0.7f, Attack: 0.001f, Delay: 0.16f)));
        bank.Add(DoorKnock, Synth.Render(
            new Tone(170, 80, 0.16f, 0.6f, Square: 0.15f, Attack: 0.001f), new Tone(900, 300, 0.07f, 0.3f, Noise: 1f, Attack: 0.001f)));
        bank.Add(DoorBreak, Synth.Render(
            new Tone(160, 40, 0.5f, 0.8f, Attack: 0.001f), new Tone(2400, 300, 0.5f, 0.6f, Noise: 1f, Attack: 0.001f),
            new Tone(420, 200, 0.12f, 0.3f, Square: 0.4f, Delay: 0.12f), new Tone(360, 160, 0.14f, 0.3f, Square: 0.4f, Delay: 0.24f)));
        bank.Add(Chop, Synth.Render(
            new Tone(260, 120, 0.12f, 0.5f, Square: 0.3f, Attack: 0.001f), new Tone(1600, 500, 0.08f, 0.3f, Noise: 1f, Attack: 0.001f)));
        bank.Add(Collapse, Synth.Render(
            new Tone(120, 32, 0.8f, 0.8f, Attack: 0.001f), new Tone(1300, 120, 0.8f, 0.55f, Noise: 1f, Attack: 0.002f)));
        bank.Add(Blast, Synth.Render(
            new Tone(130, 28, 0.7f, 0.95f, Attack: 0.001f), new Tone(2600, 140, 0.55f, 0.7f, Noise: 1f, Attack: 0.001f)));
        bank.Add(Snap, Synth.Render(
            new Tone(900, 300, 0.07f, 0.5f, Square: 0.5f, Attack: 0.001f), new Tone(150, 60, 0.22f, 0.6f, Attack: 0.001f, Delay: 0.05f)));
        bank.Add(Spring, Synth.Render(
            new Tone(260, 900, 0.16f, 0.4f, Square: 0.4f), new Tone(900, 420, 0.16f, 0.28f, Square: 0.4f, Delay: 0.14f),
            new Tone(420, 700, 0.14f, 0.18f, Square: 0.4f, Delay: 0.28f)));
        bank.Add(Built, Synth.Render(
            new Tone(300, 160, 0.09f, 0.5f, Square: 0.2f, Attack: 0.001f), new Tone(340, 180, 0.09f, 0.5f, Square: 0.2f, Attack: 0.001f, Delay: 0.12f),
            new Tone(1047, 1047, 0.4f, 0.2f, Delay: 0.24f)));
        bank.Add(Produced, Synth.Render(MusicBox(0.16f, 0.1f, 784, 1047, 1319)));
        bank.Add(Gain, Synth.Render(new Tone(1319, 1319, 0.12f, 0.14f), new Tone(1760, 1760, 0.24f, 0.14f, Delay: 0.06f)));

        // 침공을 알리는 뿔피리
        bank.Add(Raid, Synth.Render(
            new Tone(220, 220, 0.5f, 0.28f, Square: 0.6f, Attack: 0.06f), new Tone(330, 330, 0.9f, 0.3f, Square: 0.6f, Attack: 0.08f, Delay: 0.42f),
            new Tone(165, 165, 0.9f, 0.18f, Square: 0.6f, Attack: 0.08f, Delay: 0.42f)));
        bank.Add(RoomCleared, Synth.Render(MusicBox(0.22f, 0.12f, 784, 988, 1175, 1568, 1976)));
        bank.Add(Unlock, Synth.Render(MusicBox(0.2f, 0.09f, 1175, 1568)));
        bank.Add(Research, Synth.Render(MusicBox(0.2f, 0.1f, 880, 1109, 1319, 1760)));
        bank.Add(CoreOn, Synth.Render(
            [.. Ratchet(12, 0.09f, 600f, 1500f, 0.2f), .. MusicBox(0.24f, 0.14f, 523, 659, 784, 1047, 1319, 1568).Select(t => t with { Delay = t.Delay + 1.0f }),
                new Tone(65, 130, 1.6f, 0.4f, Attack: 0.6f)]));
        bank.Add(CoreDown, Synth.Render(
            new Tone(110, 26, 1.4f, 0.95f, Attack: 0.001f), new Tone(2200, 90, 1.1f, 0.7f, Noise: 1f, Attack: 0.001f),
            new Tone(880, 220, 1.0f, 0.2f, Square: 0.4f, Delay: 0.1f)));
        bank.Add(Win, Synth.Render(MusicBox(0.26f, 0.15f, 523, 659, 784, 1047, 784, 1047, 1319, 1568)));
        bank.Add(Lose, Synth.Render(
            new Tone(392, 370, 0.45f, 0.3f, Square: 0.4f), new Tone(311, 294, 0.45f, 0.3f, Square: 0.4f, Delay: 0.4f),
            new Tone(233, 110, 1.2f, 0.36f, Square: 0.4f, Delay: 0.8f)));

        bank.Add(Hover, Synth.Render(new Tone(1200, 1240, 0.03f, 0.06f, Square: 0.2f)));
        bank.Add(Select, Synth.Render(new Tone(880, 900, 0.05f, 0.18f, Square: 0.3f), new Tone(1320, 1320, 0.08f, 0.12f, Delay: 0.03f)));
        bank.Add(Order, Synth.Render(new Tone(520, 520, 0.05f, 0.2f, Square: 0.4f), new Tone(700, 700, 0.09f, 0.2f, Square: 0.4f, Delay: 0.05f)));
        bank.Add(Open, Synth.Render(new Tone(500, 800, 0.1f, 0.16f, Square: 0.2f), new Tone(2600, 3600, 0.1f, 0.1f, Noise: 1f)));
        bank.Add(Close, Synth.Render(new Tone(760, 460, 0.1f, 0.15f, Square: 0.2f), new Tone(3000, 1800, 0.1f, 0.1f, Noise: 1f)));
        bank.Add(Denied, Synth.Render(new Tone(190, 150, 0.16f, 0.28f, Square: 0.6f)));
        bank.Add(Pause, Synth.Render(new Tone(700, 350, 0.16f, 0.18f)));
        bank.Add(Resume, Synth.Render(new Tone(350, 700, 0.16f, 0.18f)));
    }

    /// <summary>태엽 톱니가 걸리는 소리. 하나씩 이어지며 높이가 바뀐다.</summary>
    private static Tone[] Ratchet(int teeth, float gap, float from, float to, float volume) =>
        [.. Enumerable.Range(0, teeth).Select(i =>
        {
            float pitch = from + (to - from) * i / Math.Max(1, teeth - 1);
            return new Tone(pitch, pitch * 0.6f, 0.035f, volume, Noise: 0.35f, Square: 0.6f, Attack: 0.001f, Delay: i * gap);
        })];

    /// <summary>오르골. 맑은 음마다 한 옥타브 위를 옅게 얹는다.</summary>
    private static Tone[] MusicBox(float volume, float gap, params float[] notes) =>
        [.. notes.SelectMany((note, i) => (Tone[])
        [
            new Tone(note, note, 0.55f, volume, Attack: 0.002f, Delay: i * gap),
            new Tone(note * 2f, note * 2f, 0.3f, volume * 0.35f, Attack: 0.002f, Delay: i * gap),
        ])];
}
