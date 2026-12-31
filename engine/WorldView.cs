using System.Numerics;
using Raylib_cs;

namespace Grim.Engine;

/// <summary>칸 좌표로 된 세계를 Canvas에 비추는 카메라. 칸 하나가 Scale만큼 보인다.</summary>
public sealed class WorldView
{
    /// <summary>확대하지도 줄이지도 않았을 때 칸 하나의 크기(Canvas 픽셀).</summary>
    private const float UsualScale = 72f;

    /// <summary>화면 가운데에 놓이는 세계의 자리(칸).</summary>
    public Vector2 Center { get; set; }

    /// <summary>칸 하나의 크기(Canvas 픽셀).</summary>
    public float Scale { get; set; } = UsualScale;

    /// <summary>평소보다 얼마나 확대했는지. 1이면 평소의 크기다.</summary>
    public float Zoom => Scale / UsualScale;

    /// <summary>화면 흔들림(Canvas 픽셀).</summary>
    public Vector2 Shake { get; set; }

    public Vector2 ToCanvas(Vector2 world) => (world - Center) * Scale + Canvas.Center + Shake;

    public Vector2 ToWorld(Vector2 canvas) => (canvas - Canvas.Center - Shake) / Scale + Center;

    /// <summary>화면에 보이는 세계의 범위(칸).</summary>
    public Rectangle Visible
    {
        get
        {
            var min = ToWorld(Vector2.Zero);
            var max = ToWorld(Canvas.Size);
            return new Rectangle(min.X, min.Y, max.X - min.X, max.Y - min.Y);
        }
    }

    /// <summary>한 점을 붙잡은 채로 확대하거나 축소한다.</summary>
    public void ZoomAt(Vector2 canvas, float scale)
    {
        var before = ToWorld(canvas);
        Scale = scale;
        Center += before - ToWorld(canvas);
    }

    /// <param name="shrink">창보다 작은 판에 그릴 때 줄이는 비율</param>
    internal Camera2D CameraFor(float shrink = 1f)
    {
        var view = Canvas.View;
        return new Camera2D((view.Offset + (Canvas.Center + Shake) * view.Zoom) * shrink, Center, 0f, Scale * view.Zoom * shrink);
    }

    /// <summary>이 뒤로는 칸 좌표로 그린다. End로 닫는다.</summary>
    public void Begin()
    {
        Raylib.EndMode2D();
        Raylib.BeginMode2D(CameraFor());
    }

    /// <summary>다시 Canvas 좌표로 돌아온다.</summary>
    public static void End()
    {
        Raylib.EndMode2D();
        Raylib.BeginMode2D(Canvas.View);
    }
}
