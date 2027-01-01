using Grim.Core.Units;

namespace Grim.Core.Humans;

/// <summary>한 사람이 받은 강공격, 제압, 보호 명령. 쓸 기술을 고르는 차례만 바꾼다.</summary>
/// <param name="By">명령한 리더의 무리. 리더를 잃으면 무리가 흩어져 명령도 끝난다</param>
/// <param name="Target">제압할 적</param>
/// <param name="Until">이때까지 따른다</param>
public sealed record Directive(DirectiveKind Kind, Squad By, Unit? Target, double Until);

/// <summary>한 사람이 받은 집중 공격 명령. 정해진 시간은 없고, 칠 수 없게 되면 저마다 그만둔다.</summary>
internal sealed class FocusOrder(Squad by, Unit target)
{
    public Squad By { get; } = by;
    public Unit Target { get; } = target;

    /// <summary>그 적을 놓쳤거나 아직 보지 못했으면 그때부터다. 보고 있으면 null이다.</summary>
    public double? LostAt { get; set; }
}

/// <summary>무리가 치르는 싸움 하나. 싸움이 끝나면 잊는다.</summary>
internal sealed class Battle
{
    /// <summary>싸움이 막 시작되어, 아직 강공격을 명령하지 않았는지.</summary>
    public bool IsFresh { get; set; } = true;

    /// <summary>집중 공격할 적을 정한 뒤로 아직 강공격을 명령하지 않았는지.</summary>
    public bool HasNewFocus { get; set; }

    /// <summary>함께 치기로 한 적.</summary>
    public Unit? Focus { get; set; }

    /// <summary>함께 치기로 했지만 모두 그만둔 적들. 이 싸움에서는 다시 가리키지 않는다.</summary>
    public HashSet<Unit> Dropped { get; } = [];

    /// <summary>마지막으로 제압하라고 한 적.</summary>
    public Unit? Suppressed { get; set; }

    /// <summary>체력이 얼마 남지 않은 것을 보고 강공격을 명령한 적들. 한 적에게 한 번만 그런다.</summary>
    public HashSet<Unit> Weakened { get; } = [];
}
