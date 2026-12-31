namespace Grim.Core.Units;

/// <summary>유닛이 지금 하고 있는 일의 종류.</summary>
public enum IntentKind
{
    Idle,
    Guard,
    Move,
    Fight,
    Chase,
    KeepDistance,
    TakeCover,
    Support,
    Alert,

    /// <summary>놓친 적을 마지막으로 본 자리에서 찾는다</summary>
    Search,

    /// <summary>들은 소리를 확인한다</summary>
    Listen,

    /// <summary>처음 보는 것을 살펴본다</summary>
    Investigate,
    Return,
    Build,
    Work,
    Collect,
    Carry,
    Demolish,
    Explore,
    Rally,
    Breach,
    Enter,
    Rest,
    Retreat,
    Flee,
    Leave,
}

/// <summary>무엇을, 누구에게, 어디서 하려는지. 판단을 확인하거나 화면에 보여 줄 때 쓴다.</summary>
public readonly record struct Intent(IntentKind Kind, Unit? Target = null, Cell? Goal = null)
{
    public static readonly Intent Idle = new(IntentKind.Idle);
}
