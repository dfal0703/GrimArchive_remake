namespace Grim.Core.Units;

/// <summary>유닛이 지금 하고 있는 일. 화면에 보여 주고, 하던 일을 이어서 할지 가를 때도 본다.</summary>
public enum Intent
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

    /// <summary>알아본 함정을 푼다</summary>
    Disarm,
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
