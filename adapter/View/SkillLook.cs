using Grim.Core.Data;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.View;

/// <summary>기술이 나갈 때 그리는 움직임의 종류.</summary>
internal enum Swing
{
    None,

    /// <summary>날로 베는 초승달</summary>
    Slash,

    /// <summary>한 바퀴 휘두르기</summary>
    Spin,

    /// <summary>곧게 찌르기</summary>
    Thrust,

    /// <summary>몸이나 뭉툭한 것으로 들이받기</summary>
    Bash,

    /// <summary>칸을 내려찍기</summary>
    Smash,

    /// <summary>멀리서 쏘기</summary>
    Shot,

    /// <summary>인형실처럼 곧은 줄로 치기</summary>
    String,

    /// <summary>아군이나 자신에게 거는 빛</summary>
    Bless,

    /// <summary>둘레로 퍼지는 외침</summary>
    Shout,

    /// <summary>적 하나를 가리키기</summary>
    Point,

    /// <summary>불러내기</summary>
    Call,
}

/// <summary>날아가는 것의 모양.</summary>
internal enum Missile
{
    Bullet,
    Arrow,
    Marble,
    Bottle,
    Light,
}

/// <summary>기술마다의 자세와 색. 게임의 판정과는 상관없다.</summary>
/// <param name="Windup">준비하는 자세. 시트에 없으면 ready를 쓴다</param>
/// <param name="Weight">흔들림과 불꽃의 크기. 1이 평타다</param>
internal sealed record SkillLook(Swing Swing, uint Hex, string Windup = "ready", float Weight = 1f, Missile Missile = Missile.Arrow)
{
    public Color Color => Canvas.Rgb(Hex);

    private const uint Steel = 0xeef2ff;
    private const uint Gold = 0xffd98a;
    private const uint Rose = 0xffb3cf;
    private const uint Heal = 0x9be08a;

    private static readonly Dictionary<string, SkillLook> All = new()
    {
        ["tumbler_strike"] = new(Swing.Bash, Gold),
        ["tumbler_smash"] = new(Swing.Smash, 0xffb45a, "ready2", 1.8f),
        ["tumbler_spin"] = new(Swing.Spin, Gold, "ready3", 1.3f),
        ["signalman_strike"] = new(Swing.Slash, 0xff9a4d),
        ["signalman_repair"] = new(Swing.Bless, 0xffc84d, "ready3"),
        ["signalman_halt"] = new(Swing.Point, 0xff5a48, "ready2", 1.4f),
        ["nutcracker_shot"] = new(Swing.Shot, 0xffe0a0, Missile: Missile.Bullet),
        ["nutcracker_double"] = new(Swing.Shot, 0xffc070, "ready2", 1.2f, Missile.Bullet),
        ["nutcracker_kick"] = new(Swing.Bash, 0xffe0a0, "ready3", 1.3f),
        ["ballerina_kick"] = new(Swing.Slash, Rose),
        ["ballerina_backstab"] = new(Swing.Slash, 0xff7fb0, "ready2", 1.6f),
        ["ballerina_leap"] = new(Swing.None, Rose, "ready3"),
        ["matryoshka_bash"] = new(Swing.Bash, 0xf0a0a0),
        ["matryoshka_taunt"] = new(Swing.Shout, 0xff7a5a),
        ["matryoshka_lock"] = new(Swing.Bless, 0xd8c8a0),
        ["ambulance_ram"] = new(Swing.Bash, Gold, Weight: 1.4f),
        ["ambulance_bandage"] = new(Swing.Bless, Heal),
        ["ambulance_shield"] = new(Swing.Bless, 0x9fd4ff),
        ["king_string"] = new(Swing.String, 0xffe2a8),
        ["king_call_matryoshka"] = new(Swing.Call, 0xe8b0ff, "ready3", 1.4f),
        ["king_call_nutcracker"] = new(Swing.Call, 0xe8b0ff, "ready3", 1.4f),
        ["king_call_ballerina"] = new(Swing.Call, 0xe8b0ff, "ready3", 1.4f),
        ["king_command"] = new(Swing.Point, 0xffd050, "ready2"),
        ["king_call_golem"] = new(Swing.Call, 0xff8ac0, "ready3", 3f),
        ["golem_sweep"] = new(Swing.Slash, 0xffc9a0, "ready2", 2.4f),
        ["tower_marble"] = new(Swing.Shot, 0x9fd0ff, Missile: Missile.Marble),

        ["fugitive_cuffs"] = new(Swing.Bash, Steel, "ready3"),
        ["escort_poke"] = new(Swing.Thrust, Steel),
        ["escort_thrust"] = new(Swing.Thrust, 0xbfe0ff, "ready2", 1.4f),
        ["shieldbearer_bash"] = new(Swing.Bash, 0xe0c090),
        ["shieldbearer_cover"] = new(Swing.Bless, 0xe0c090, "ready3"),
        ["swordsman_slash"] = new(Swing.Slash, Steel),
        ["swordsman_parry"] = new(Swing.Slash, 0xbfe0ff, "ready3"),
        ["swordsman_double"] = new(Swing.Slash, 0xffe0a0, "ready2", 1.2f),
        ["archer_shot"] = new(Swing.Shot, Steel),
        ["archer_headshot"] = new(Swing.Shot, 0xffd050, "ready2", 1.8f),
        ["boss_axe"] = new(Swing.Slash, 0xffd0a0, Weight: 1.3f),
        ["boss_chop"] = new(Swing.Smash, 0xffa060, "ready2", 1.9f),
        ["clubman_swing"] = new(Swing.Bash, 0xe0b080, "ready2", 1.2f),
        ["bandit_shot"] = new(Swing.Shot, Steel),
        ["bandit_ankle"] = new(Swing.Shot, 0xa0e0a0, "ready3", 1.2f),
        ["herbalist_poison"] = new(Swing.Shot, 0x9be04a, Missile: Missile.Bottle),
        ["herbalist_medicine"] = new(Swing.Bless, Heal),
        ["lord_stab"] = new(Swing.Thrust, Steel),
        ["lord_finish"] = new(Swing.Thrust, Gold, Weight: 1.5f),
        ["lord_hurry"] = new(Swing.Shout, Gold),
        ["squire_slash"] = new(Swing.Slash, Steel),
        ["squire_swap"] = new(Swing.None, Steel, "ready3"),
        ["squire_pierce"] = new(Swing.Thrust, 0xbfe0ff, "ready2", 1.5f),
        ["healer_mace"] = new(Swing.Bash, 0xfff0c0),
        ["healer_prayer"] = new(Swing.Bless, Heal),
        ["healer_arrow"] = new(Swing.Shot, 0xfff0a0, Missile: Missile.Light),
        ["crossbow_shot"] = new(Swing.Shot, Steel, Weight: 1.2f),
        ["crossbow_barb"] = new(Swing.Shot, 0xff8080, "ready2", 1.4f),
        ["scimitar_slash"] = new(Swing.Slash, Steel),
        ["scimitar_rush"] = new(Swing.Slash, 0xffe0a0, "ready2", 1.5f),
    };

    private static readonly SkillLook Plain = new(Swing.Slash, Steel);
    private static readonly SkillLook PlainShot = new(Swing.Shot, Steel);

    /// <summary>표에 없는 기술도 기술의 성격에 맞는 모습으로 그린다.</summary>
    public static SkillLook Of(SkillDefinition skill) =>
        All.GetValueOrDefault(skill.Id) ?? (skill.Projectile ? PlainShot : Plain);
}
