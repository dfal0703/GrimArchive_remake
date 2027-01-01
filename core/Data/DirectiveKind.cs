namespace Grim.Core.Data;

/// <summary>리더가 싸움에서 무리에게 내리는 명령.</summary>
public enum DirectiveKind
{
    /// <summary>집중 공격. 적 하나를 함께 친다</summary>
    Focus,

    /// <summary>강공격. 치던 적에게 센 공격부터 쓴다</summary>
    Strike,

    /// <summary>제압. 적 하나를 묶고, 그 적을 치는 아군을 북돋운다</summary>
    Suppress,

    /// <summary>보호. 위험한 아군을 돕고, 그를 노리는 적을 묶는다</summary>
    Protect,
}
