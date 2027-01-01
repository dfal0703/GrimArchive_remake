using System.Text.Json.Serialization;

namespace Grim.Core.Data;

/// <summary>기술의 종류. 고를 때의 우선도 보정이 달라진다(전투 연산 공식 2.3).</summary>
public enum SkillKind
{
    Basic,
    Single,
    Area,
    Evasive,
    Breakthrough,
    Support,
}

public enum DamageNature
{
    Physical,
    Magic,
}

/// <summary>누구에게 쓰는 기술인지.</summary>
public enum SkillAim
{
    Enemy,
    Ally,
    Self,

    /// <summary>아군의 방어 건물</summary>
    Tower,
}

/// <summary>효과가 닿는 칸.</summary>
public enum SkillArea
{
    /// <summary>대상이 서 있는 칸</summary>
    Target,

    /// <summary>대상 쪽으로 맞닿은 한 칸. 방향을 정한 뒤에는 바꾸지 않는다</summary>
    Front,

    /// <summary>둘러싼 여덟 칸을 대상 쪽부터 시계 방향으로 차례차례</summary>
    Ring,

    /// <summary>대상 쪽으로 곧게 뻗은 칸들</summary>
    Line,

    /// <summary>몸의 앞면에 맞닿은 한 줄</summary>
    FrontRow,

    /// <summary>둘러싼 칸 전부를 한꺼번에</summary>
    Around,
}

/// <summary>기술에 딸린 움직임.</summary>
public enum SkillMotion
{
    None,

    /// <summary>대상의 등 뒤로 돌아간다. 때리기 전에 움직인다</summary>
    Behind,

    /// <summary>대상에게서 멀어지는 쪽으로 뛴다</summary>
    LeapBack,

    /// <summary>대상을 지나 뒤 칸으로 나아간다</summary>
    PassThrough,

    /// <summary>아군과 자리를 바꾼다</summary>
    Swap,
}

/// <summary>기술을 쓰기 알맞은 때.</summary>
public enum SkillUse
{
    /// <summary>쓸 수 있으면 언제든. 공격끼리는 우선도 점수로 고른다</summary>
    Always,

    /// <summary>붙은 적이 이만큼 있을 때</summary>
    Crowd,

    /// <summary>대상이 이 칸 수보다 멀리 있을 때</summary>
    FarTarget,

    /// <summary>대상이 바로 붙었을 때</summary>
    CloseTarget,

    /// <summary>적이 붙었고 내 체력 비율이 이 값 이하일 때</summary>
    SelfHurt,

    /// <summary>대상 아군의 체력 비율이 이 값 이하일 때</summary>
    AllyHurt,

    /// <summary>대상 아군이 공격받고 있고 체력 비율이 이 값 이하일 때</summary>
    AllyThreatened,

    /// <summary>붙은 아군이 공격받고 있을 때</summary>
    AllyBeside,

    /// <summary>대상 아군이 싸우고 있고 아직 힘을 북돋우지 않았을 때</summary>
    AllyFighting,

    /// <summary>파티의 리더가 공격받고 있을 때</summary>
    LeaderThreatened,

    /// <summary>붙은 적 가운데 나를 노리지 않는 적이 있을 때</summary>
    Unnoticed,

    /// <summary>대상 건물의 체력 비율이 이 값 이하일 때</summary>
    TowerHurt,

    /// <summary>대상 적이 최근에 치료받았을 때</summary>
    TargetHealed,

    /// <summary>싸우는 동안 한 번, 내 체력 비율이 이 값 이하일 때</summary>
    Rage,
}

public sealed record SkillCondition(SkillUse Use, double Value = 0.0);

public enum StatusKind
{
    /// <summary>경직. 하던 행동이 멈췄다가 풀리면 이어진다</summary>
    Stagger,

    /// <summary>기절. 하던 행동이 끊긴다</summary>
    Stun,

    /// <summary>속박. 칸을 벗어나지 못하지만 공격은 한다</summary>
    Root,

    /// <summary>붙잡힘. 움직이지도 때리지도 못한 채 맞기만 한다</summary>
    Caught,

    /// <summary>도발. 건 상대만 공격한다</summary>
    Taunt,

    /// <summary>느려짐. 값은 이동 속도 배율</summary>
    Slow,

    /// <summary>받는 회복량 배율</summary>
    HealCut,

    /// <summary>1초마다 값만큼 피해</summary>
    Poison,

    /// <summary>1초마다 값만큼 회복</summary>
    Mend,

    /// <summary>받는 피해 배율</summary>
    Guard,

    /// <summary>몸을 잠가 움직이지도 때리지도 못하는 대신 피해를 덜 받는다. 값은 받는 피해 배율</summary>
    Lock,

    /// <summary>공격력 증가율</summary>
    AttackUp,

    /// <summary>죽은 척. 아무도 노리지 않는다</summary>
    PlayDead,

    /// <summary>리더를 잃은 충격. 세부 능력치가 값만큼 줄어든다</summary>
    Shock,
}

/// <summary>기술이 일으키는 효과 하나.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(DamageEffect), "damage")]
[JsonDerivedType(typeof(HealEffect), "heal")]
[JsonDerivedType(typeof(ShieldEffect), "shield")]
[JsonDerivedType(typeof(StatusEffect), "status")]
[JsonDerivedType(typeof(PushEffect), "push")]
[JsonDerivedType(typeof(SummonEffect), "summon")]
[JsonDerivedType(typeof(CommandEffect), "command")]
[JsonDerivedType(typeof(MoraleEffect), "morale")]
public abstract record SkillEffect;

/// <param name="Power">공격력에 곱하는 계수</param>
/// <param name="Hits">이어서 때리는 횟수</param>
/// <param name="Ambush">언제나 기습으로 친다</param>
/// <param name="FinishBelow">대상의 체력 비율이 이 값 이하이면 피해에 FinishBonus를 곱한다</param>
public sealed record DamageEffect(
    double Power, int Hits = 1, bool Ambush = false, double FinishBelow = 0.0, double FinishBonus = 1.0) : SkillEffect
{
    /// <summary>체력이 그 비율만큼 남은 대상에게 곱하는 배율.</summary>
    public double FinishScale(double healthRatio) => FinishBelow > 0.0 && healthRatio <= FinishBelow ? FinishBonus : 1.0;
}

public sealed record HealEffect(double Amount) : SkillEffect;

/// <summary>최대 체력과 따로 닳는 보호막.</summary>
public sealed record ShieldEffect(double Amount, double Seconds) : SkillEffect;

/// <param name="Self">대상이 아니라 쓴 유닛에게 건다</param>
public sealed record StatusEffect(StatusKind Status, double Seconds, double Value = 0.0, bool Self = false) : SkillEffect;

/// <param name="Collision">밀리다 부딪힌 적이 받는 피해 계수</param>
public sealed record PushEffect(int Cells, double Collision = 0.0) : SkillEffect;

/// <param name="Limit">같은 종류가 함께 있을 수 있는 수</param>
/// <param name="Seconds">이만큼 지나면 사라진다. 0이면 죽을 때까지 남는다</param>
public sealed record SummonEffect(string Unit, double Seconds, int Limit) : SkillEffect;

/// <summary>소환한 인형들이 대상 하나를 함께 공격하게 한다.</summary>
public sealed record CommandEffect : SkillEffect;

public sealed record MoraleEffect(double Change) : SkillEffect;

/// <param name="Windup">공격 속도(마법은 마력) 100일 때의 준비 시간(밀리초)</param>
/// <param name="Cooldown">효과가 끝난 뒤 다시 쓸 때까지의 시간(초)</param>
/// <param name="Range">대상까지의 거리(칸). 맞닿으면 1이다</param>
/// <param name="Priority">쓸 수 있는 기술 가운데 고를 때의 기본 점수</param>
/// <param name="Reach">Line은 뻗는 칸 수, Around는 둘레의 칸 수</param>
/// <param name="MotionCells">딸린 움직임의 칸 수</param>
/// <param name="Projectile">날아가 맞는다. 날아가는 동안 대상을 따라간다</param>
/// <param name="Critical">치명타가 나는지</param>
/// <param name="Directives">인류가 리더에게 그 명령을 받으면 먼저 쓰는 기술과 그 차례. 작을수록 먼저다</param>
public sealed record SkillDefinition(
    string Id,
    string Name,
    string Description,
    SkillKind Kind,
    SkillAim Aim,
    double Windup,
    double Cooldown,
    IReadOnlyList<SkillEffect> Effects,
    int Range = 1,
    double Mana = 0.0,
    double Priority = 50.0,
    DamageNature Nature = DamageNature.Physical,
    SkillArea Area = SkillArea.Target,
    int Reach = 1,
    SkillMotion Motion = SkillMotion.None,
    int MotionCells = 0,
    bool Projectile = false,
    bool Critical = true,
    SkillCondition? When = null,
    IReadOnlyDictionary<DirectiveKind, int>? Directives = null)
{
    public DamageEffect? Damage { get; } = Effects.OfType<DamageEffect>().FirstOrDefault();

    /// <summary>떨어진 상대에게 곧게 뻗어 닿는 기술인지. 눈에 보여도 그 사이를 곧게 이은 길이 벽에 걸리면 쓰지 못한다.</summary>
    public bool IsStraight { get; } = Projectile
        || (Range > 1 && Area == SkillArea.Target && Motion == SkillMotion.None && Effects.Any(e => e is DamageEffect));
}
