namespace Grim.Engine;

/// <summary>화면 하나. GameHost가 매 프레임 Update, Prepare, Draw를 차례로 부른다.</summary>
public abstract class Scene
{
    /// <summary>이 화면을 돌리는 호스트. Enter가 불리기 전에 채워진다.</summary>
    protected internal GameHost Host { get; internal set; } = null!;

    public virtual void Enter()
    {
    }

    public abstract void Update(float dt);

    /// <summary>빛 지도처럼 따로 그려 둘 것이 있으면 여기서 그린다. 매 프레임 Draw 바로 앞에 불린다.</summary>
    public virtual void Prepare()
    {
    }

    /// <summary>Canvas 좌표(1920×1080)로 그린다. 창 크기에 맞춘 확대는 호스트가 한다.</summary>
    public abstract void Draw();

    public virtual void Exit()
    {
    }
}
