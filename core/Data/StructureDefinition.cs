namespace Grim.Core.Data;

/// <summary>방 안에 놓이는 것의 종류.</summary>
public enum StructureKind
{
    /// <summary>유닛을 만든다</summary>
    Production,

    /// <summary>작업자가 들어가 생명 에너지를 만든다</summary>
    Resource,

    /// <summary>시체를 저장하고 정제한다</summary>
    Refinery,

    /// <summary>작업자가 들어가 연구한다</summary>
    Research,

    /// <summary>스스로 쏘는 방어 건물</summary>
    Tower,

    /// <summary>길과 시야를 막는 내부 벽</summary>
    Wall,

    Trap,
    Core,
    Stairs,

    /// <summary>인류가 회수하러 오는 유물</summary>
    Relic,
}

/// <param name="Seconds">한 번 만드는 데 걸리는 시간(초)</param>
/// <param name="Amount">한 번에 나오는 생명 에너지</param>
/// <param name="Workers">함께 들어갈 수 있는 작업자 수</param>
public sealed record ResourceWork(double Seconds, double Amount, int Workers);

/// <param name="Storage">보관할 수 있는 시체 수</param>
/// <param name="Seconds">한 구를 정제하는 시간(초)</param>
public sealed record RefineryWork(int Storage, double Seconds);

public enum TrapKind
{
    /// <summary>덮쳐서 묶는다</summary>
    Bind,

    /// <summary>때리고 밀어낸다</summary>
    Punch,

    /// <summary>터지며, 맞닿은 같은 함정도 이어서 터진다. 한 번 터지면 없어진다</summary>
    Blast,
}

/// <param name="Seconds">묶는 시간(초)</param>
/// <param name="Rearm">다시 움직일 때까지의 시간(초)</param>
/// <param name="Push">밀어내는 칸 수</param>
/// <param name="Visibility">눈에 띄는 정도(0~100). 낮을수록 알아채기 어렵다</param>
public sealed record TrapWork(
    TrapKind Kind, double Damage = 0.0, double Seconds = 0.0, double Rearm = 0.0, int Push = 0, double Visibility = 50.0);

/// <param name="Cost">건설에 드는 생명 에너지. 0이면 지을 수 없는 것이다</param>
/// <param name="BuildSeconds">작업자 한 명이 짓는 시간(초)</param>
/// <param name="Limit">한 층에 둘 수 있는 수</param>
/// <param name="Turret">방어 건물이 싸울 때의 몸이 되는 유닛 id</param>
/// <param name="CoreRoomOnly">코어가 있는 방에만 짓는다</param>
/// <param name="NeedsCore">첫 코어를 완전히 활성화한 뒤에 열린다</param>
public sealed record StructureDefinition(
    string Id,
    string Name,
    string Description,
    StructureKind Kind,
    CellSize Size,
    double Health,
    string Look,
    int Cost = 0,
    double BuildSeconds = 0.0,
    int Limit = 0,
    string? Turret = null,
    ResourceWork? Resource = null,
    RefineryWork? Refinery = null,
    TrapWork? Trap = null,
    bool CoreRoomOnly = false,
    bool NeedsCore = false)
{
    public bool IsTrap => Kind == StructureKind.Trap;

    /// <summary>위로 걸을 수 있는지. 함정만 밟힌다.</summary>
    public bool IsWalkable => IsTrap;

    /// <summary>던전이 돌리는 시설인지. 인류가 조사하고, 부수어 조각을 가져가려 한다.</summary>
    public bool IsFacility => Kind is StructureKind.Production or StructureKind.Resource or StructureKind.Refinery or StructureKind.Research;

    /// <summary>앞을 가려 시야와 사격을 막는지.</summary>
    public bool BlocksSight => Kind == StructureKind.Wall;

    public bool IsBuildable => Cost > 0;

    /// <summary>유닛이 나오는 자리를 앞에 비워 두어야 하는지.</summary>
    public bool NeedsFront => Kind == StructureKind.Production;
}
