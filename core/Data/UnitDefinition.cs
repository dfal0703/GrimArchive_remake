namespace Grim.Core.Data;

/// <summary>세 진영. 서로 모두 적이다.</summary>
public enum Side
{
    /// <summary>플레이어의 던전</summary>
    Dungeon,

    /// <summary>아직 확보하지 않은 방에 사는 야생 몬스터</summary>
    Wild,

    Human,
}

/// <summary>전투에서 맡는 역할. 누구를 먼저 노릴지와 어디에 설지가 달라진다.</summary>
public enum UnitRole
{
    MeleeTank,
    MeleeFighter,
    RangedAttacker,
    MeleeSupport,
    RangedSupport,
}

/// <summary>인류의 병종 갈래. 정규 침공의 편성 비율에 쓴다.</summary>
public enum HumanClass
{
    Warrior,
    Archer,
    Mage,
    Healer,
}

/// <summary>세부 스테이터스 한 벌. 단위는 전투 연산 공식 1.2를 따른다.</summary>
/// <param name="Regeneration">1초에 회복하는 체력</param>
/// <param name="MoveSpeed">1초에 걷는 칸 수</param>
/// <param name="AttackSpeed">100이면 기술에 적힌 준비 시간 그대로 때린다</param>
/// <param name="Reaction">반응 시간은 30000 ÷ 이 값(밀리초)이다</param>
/// <param name="Critical">치명타 확률(%)</param>
/// <param name="Haste">쿨타임 감소율(%). 50까지만 적용한다</param>
/// <param name="Resistance">상태이상을 버티는 힘(%)</param>
/// <param name="Sense">감지. 시야와 인지의 거리와 각도를 정한다</param>
/// <param name="Leadership">기본 통솔력(0~100)</param>
/// <param name="Stealth">은신. 클수록 눈에 띄지 않는다</param>
public sealed record StatBlock(
    double Health,
    double Attack,
    double Defense,
    double MagicDefense,
    double MoveSpeed,
    double Magic = 0.0,
    double Mana = 0.0,
    double Regeneration = 1.0,
    double AttackSpeed = 100.0,
    double Reaction = 90.0,
    double Critical = 5.0,
    double Haste = 0.0,
    double Resistance = 0.0,
    double Sense = 60.0,
    double Leadership = 0.0,
    double Stealth = 0.0);

/// <summary>늘 적용되는 특성(패시브).</summary>
public enum TraitKind
{
    /// <summary>기습을 받아도 배율이 1이고 방어를 시도한다</summary>
    AmbushGuard,

    /// <summary>건설에 더 많이 기여한다</summary>
    SkilledBuilder,

    /// <summary>한자리에서 이어 쏘면 평타 간격이 짧아진다</summary>
    SteadyAim,

    /// <summary>전투 중 붙은 적이 없으면 빨라진다</summary>
    LightStep,

    /// <summary>여러 겹이라 한 번 맞을 때 한 겹까지만 깨진다</summary>
    NestedShells,

    /// <summary>치료할 아군에게 갈 때 빨라진다</summary>
    EmergencyDispatch,

    /// <summary>가장 가까운 소환 인형이 피해의 일부를 대신 받는다</summary>
    StandIn,

    /// <summary>늘 묶여 있어 느리다. 이동 속도에 이미 반영돼 있다</summary>
    Shackled,

    /// <summary>아군과 붙어 있으면 근접 피해를 덜 받는다</summary>
    Paired,

    /// <summary>정면에서 오는 피해를 덜 받는다</summary>
    WoodenShield,

    /// <summary>경험을 더 많이 얻는다</summary>
    QuickLearner,

    /// <summary>치유한 대상 곁의 아군도 조금 회복한다</summary>
    SpillingLight,

    /// <summary>쓰러질 피해를 받으면 한 번 죽은 척한다</summary>
    PlayDead,
}

/// <param name="Value">특성마다 뜻이 다른 세기. 데이터 파일의 주석에 적는다</param>
public sealed record TraitDefinition(TraitKind Kind, string Name, string Description, double Value = 0.0);

/// <summary>행진 시계탑에서 한 기를 만드는 값.</summary>
public sealed record ProductionCost(int Energy, double Seconds, int Shards = 0);

/// <summary>시체 한 구를 정제해 얻는 양.</summary>
public sealed record CorpseValue(int Energy, int Shards);

/// <summary>그림. 시트 이름과, 1×1칸 몸을 기준으로 한 크기.</summary>
public sealed record UnitLook(string Sheet, double Scale = 1.0);

/// <param name="Boss">방의 주인인 보스</param>
/// <param name="Structure">움직이지 않는 방어 건물의 몸. 방을 클리어할 때 세지 않는다</param>
/// <param name="Danger">인류가 처음부터 짐작하는 위험도(0~999)</param>
/// <param name="Strong">위험도가 오를수록 자주 오는 강한 유닛</param>
/// <param name="Corpse">시체의 값. 만들 수 있는 유닛이면 적지 않고 생산비에서 셈한다</param>
/// <param name="Population">방 정원에서 차지하는 몫</param>
public sealed record UnitDefinition(
    string Id,
    string Name,
    Side Side,
    UnitRole Role,
    CellSize Size,
    StatBlock Stats,
    UnitLook Look,
    IReadOnlyList<SkillDefinition> Skills,
    IReadOnlyList<TraitDefinition> Traits,
    ProductionCost? Production,
    HumanClass? Class,
    bool Boss,
    bool Structure,
    bool Strong,
    double Danger,
    int Population,
    CorpseValue? Corpse)
{
    /// <summary>늘 쓸 수 있는 평타.</summary>
    public SkillDefinition Basic { get; } = Skills.First(s => s.Kind == SkillKind.Basic);

    /// <summary>시체를 나눠 드는 몫의 수.</summary>
    public int Portions => Size.Area;

    public bool IsRanged => Role is UnitRole.RangedAttacker or UnitRole.RangedSupport;

    /// <summary>평소에 서서 싸우는 거리(칸). 떨어져 싸우는데 평타가 짧으면 쏘는 기술의 사거리에 맞춘다.</summary>
    public int FightingRange { get; } = RangeOf(Role, Skills);

    public TraitDefinition? Trait(TraitKind kind)
    {
        foreach (var trait in Traits)
        {
            if (trait.Kind == kind)
                return trait;
        }
        return null;
    }

    private static int RangeOf(UnitRole role, IReadOnlyList<SkillDefinition> skills)
    {
        int basic = skills.First(s => s.Kind == SkillKind.Basic).Range;
        if (basic > 1 || role is not (UnitRole.RangedAttacker or UnitRole.RangedSupport))
            return basic;
        return skills.Where(s => s is { Aim: SkillAim.Enemy, Damage: not null, Projectile: true })
            .Select(s => s.Range).DefaultIfEmpty(1).Max();
    }
}
