namespace Grim.Core.Units;

/// <summary>
/// 지금 적용되는 세부 능력치와, 거기서 나오는 여덟 가지 전투 능력치(전투 연산 공식 1.3).
/// 세부 능력치를 기준값으로 나눠 100을 곱한 점수를 섞는다.
/// </summary>
public readonly record struct UnitStats(
    double MaxHealth,
    double MaxMana,
    double Attack,
    double Magic,
    double Defense,
    double MagicDefense,
    double Regeneration,
    double AttackSpeed,
    double MoveSpeed,
    double Reaction,
    double Critical,
    double Haste,
    double Resistance,
    double Sense,
    double Leadership,
    double Stealth)
{
    private const double HealthBase = 150.0;
    private const double ManaBase = 30.0;
    private const double AttackBase = 20.0;
    private const double DefenseBase = 10.0;
    private const double RegenerationBase = 0.5;
    private const double MoveSpeedBase = 3.0;
    private const double PercentBase = 10.0;
    private const double SenseBase = 80.0;

    public static UnitStats Of(StatBlock block) => new(
        block.Health, block.Mana, block.Attack, block.Magic, block.Defense, block.MagicDefense, block.Regeneration,
        block.AttackSpeed, block.MoveSpeed, block.Reaction, block.Critical, block.Haste, block.Resistance, block.Sense,
        block.Leadership, block.Stealth);

    /// <summary>근력</summary>
    public double Strength => Score(Attack, AttackBase);

    /// <summary>내구</summary>
    public double Toughness =>
        0.45 * Score(MaxHealth, HealthBase) + 0.45 * Score(Defense, DefenseBase) + 0.10 * Score(Regeneration, RegenerationBase);

    /// <summary>민첩</summary>
    public double Agility => 0.35 * Score(AttackSpeed, 100.0) + 0.25 * Score(MoveSpeed, MoveSpeedBase) + 0.40 * Score(Reaction, 100.0);

    /// <summary>집중</summary>
    public double Focus => 0.60 * Score(Critical, PercentBase) + 0.40 * Score(Haste, PercentBase);

    /// <summary>마력</summary>
    public double Arcana => 0.60 * Score(Magic, AttackBase) + 0.40 * Score(MaxMana, ManaBase);

    /// <summary>감각</summary>
    public double Perception => Score(Sense, SenseBase);

    /// <summary>저항. 인류는 정신력이 함께 버티고, 몬스터는 정신력이 없어 나머지 둘만 센다.</summary>
    /// <param name="morale">인류의 정신력(−100~+100). 몬스터면 null</param>
    public double Fortitude(double? morale) => morale is { } mind
        ? 0.35 * Score(MagicDefense, DefenseBase) + 0.35 * Score(Resistance, 100.0) + 0.30 * Math.Clamp((mind + 100.0) / 2.0, 0.0, 100.0)
        : 0.50 * Score(MagicDefense, DefenseBase) + 0.50 * Score(Resistance, 100.0);

    /// <summary>체력과 마나를 뺀 나머지에 같은 배율을 곱한다.</summary>
    public UnitStats Scaled(double factor) => this with
    {
        Attack = Attack * factor,
        Magic = Magic * factor,
        Defense = Defense * factor,
        MagicDefense = MagicDefense * factor,
        Regeneration = Regeneration * factor,
        AttackSpeed = AttackSpeed * factor,
        MoveSpeed = MoveSpeed * factor,
        Reaction = Reaction * factor,
        Critical = Critical * factor,
        Haste = Haste * factor,
        Resistance = Resistance * factor,
        Sense = Sense * factor,
        Leadership = Leadership * factor,
    };

    public UnitStats Plus(UnitStatKind kind, double amount) => kind switch
    {
        UnitStatKind.Health => this with { MaxHealth = MaxHealth + amount },
        UnitStatKind.Attack => this with { Attack = Attack + amount },
        UnitStatKind.Defense => this with { Defense = Defense + amount },
        UnitStatKind.MagicDefense => this with { MagicDefense = MagicDefense + amount },
        UnitStatKind.AttackSpeed => this with { AttackSpeed = AttackSpeed + amount },
        UnitStatKind.MoveSpeed => this with { MoveSpeed = MoveSpeed + amount },
        UnitStatKind.Reaction => this with { Reaction = Reaction + amount },
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    private static double Score(double value, double standard) => Math.Max(0.0, value / standard * 100.0);
}
