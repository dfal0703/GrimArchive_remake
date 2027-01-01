using Grim.Adapter.Play;
using Raylib_cs;

namespace Grim.Adapter.UI;

/// <summary>던전을 덮는 큰 창들의 틀.</summary>
internal static class Windows
{
    /// <summary>연구, 도감, 인류 창이 함께 쓰는 자리.</summary>
    public static readonly Rectangle Wide = new(310f, 152f, 1300f, 832f);

    /// <summary>열려 있는 창이면 틀을 그리고 제목 아래의 빈자리를 돌려준다. 닫혀 있으면 null이다.</summary>
    public static Rectangle? Open(Desk desk, Ui ui, WindowKind kind, Rectangle area, string title, Slice header)
    {
        if (desk.Window != kind)
            return null;
        ui.Panel($"{kind}", area);
        var inner = ui.Window(area, title, header);
        if (ui.CloseButton(area))
            desk.Show(WindowKind.None);
        return inner;
    }
}
