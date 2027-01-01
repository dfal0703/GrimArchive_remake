using Raylib_cs;

namespace Grim.Engine;

/// <summary>네모를 줄이고 나누는 셈.</summary>
public static class Layout
{
    /// <summary>네 변에서 똑같이 안으로 들인 네모. 음수를 주면 넓어진다.</summary>
    public static Rectangle Inset(this Rectangle area, float by) =>
        new(area.X + by, area.Y + by, area.Width - by * 2f, area.Height - by * 2f);

    /// <summary>가로로 똑같이 나눈 칸 하나.</summary>
    /// <param name="index">왼쪽에서부터 센 번호. 0부터다</param>
    /// <param name="gap">칸 사이를 띄우는 거리</param>
    public static Rectangle Column(this Rectangle area, int index, int count, float gap)
    {
        float width = (area.Width - gap * (count - 1)) / count;
        return area with { X = area.X + (width + gap) * index, Width = width };
    }
}
