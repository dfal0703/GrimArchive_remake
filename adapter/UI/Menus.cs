using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.UI;

/// <summary>화면을 덮고 가운데에 뜨는 메뉴 창. 타이틀과 플레이 화면이 같이 쓴다.</summary>
internal static class Menus
{
    private const float ButtonHeight = 58f;

    private static readonly (string Head, (string Keys, string Use)[] Lines)[] Guide =
    [
        ("마우스", [
            ("왼쪽 누르기", "고르기, 정보 보기"),
            ("왼쪽 끌기", "여러 유닛 고르기"),
            ("왼쪽 두 번", "화면 안의 같은 유닛 모두 고르기"),
            ("Shift + 왼쪽", "고른 것에 더하거나 빼기"),
            ("오른쪽 누르기", "이동, 공격, 야생의 문 부수기, 우리 문 여닫기, 나르기, 시설에서 일하기"),
            ("Shift + 생산", "다섯 기 예약하기"),
            ("Shift + 건설", "같은 것을 이어서 짓기"),
            ("가운데 끌기", "화면 옮기기"),
            ("휠", "확대, 축소"),
        ]),
        ("키보드", [
            ("W A S D, 방향키", "화면 옮기기"),
            ("Space", "일시정지"),
            ("1  2  3", "배속"),
            ("Q", "방어 배치"),
            ("E", "건설"),
            ("T", "연구"),
            ("G", "도감"),
            ("H", "인류"),
            ("F", "작업 현황"),
            ("R", "지을 시설이나 바라볼 쪽 돌리기"),
            ("X", "고른 유닛 정지"),
            ("Esc", "닫기, 메뉴"),
            ("F1", "디버그"),
            ("F11", "전체 화면"),
        ]),
    ];

    /// <summary>세로로 늘어놓은 단추들. 누른 것의 번호를, 누르지 않았으면 −1을 돌려준다.</summary>
    public static int Column(Ui ui, Rectangle area, params string[] names)
    {
        int clicked = -1;
        for (int i = 0; i < names.Length; i++)
        {
            if (ui.Button(new Rectangle(area.X, area.Y + i * (ButtonHeight + 12f), area.Width, ButtonHeight), names[i], size: 28f))
                clicked = i;
        }
        return clicked;
    }

    public static float HeightOf(int buttons) => buttons * (ButtonHeight + 12f) - 12f;

    /// <summary>소리와 화면. 닫으면 참이다.</summary>
    public static bool Settings(Ui ui, GameHost host)
    {
        ui.Cover("settings");
        var area = Centered(680f, 384f);
        var inner = ui.Window(area, "설정");
        var settings = host.Settings;

        ui.Label(new Rectangle(inner.X + 20f, inner.Y + 30f, 180f, 40f), "소리 크기", 26f);
        float volume = ui.Slider("volume", new Rectangle(inner.X + 210f, inner.Y + 41f, 300f, 18f), settings.Volume);
        ui.Label(new Rectangle(inner.X + 526f, inner.Y + 30f, 94f, 40f), Words.Percent(volume), 24f, Palette.Dim, TextAlign.Right);

        ui.Label(new Rectangle(inner.X + 20f, inner.Y + 104f, 180f, 44f), "전체 화면", 26f);
        bool isFull = settings.Fullscreen;
        if (ui.Button(new Rectangle(inner.X + 210f, inner.Y + 102f, 160f, 46f), isFull ? "켜짐" : "꺼짐", active: isFull))
            isFull = !isFull;

        if (!ui.IsDrawing)
            host.Change(settings with { Volume = volume, Fullscreen = isFull });
        return ui.Button(new Rectangle(area.X + area.Width / 2f - 130f, area.Y + area.Height - 92f, 260f, 58f), "돌아가기", size: 26f);
    }

    /// <summary>되돌릴 수 없는 일을 하기 전에 묻는다. 고르기 전에는 null이다.</summary>
    /// <param name="action">하겠다는 단추의 글</param>
    public static bool? Confirm(Ui ui, string title, string text, string action)
    {
        ui.Cover("confirm");
        var area = Centered(620f, 272f);
        var inner = ui.Window(area, title);
        ui.Label(new Rectangle(inner.X, inner.Y + 34f, inner.Width, 40f), text, 26f, align: TextAlign.Center);
        float y = area.Y + area.Height - 92f;
        if (ui.Button(new Rectangle(area.X + 44f, y, 256f, 58f), action, size: 26f))
            return true;
        return ui.Button(new Rectangle(area.X + area.Width - 300f, y, 256f, 58f), "돌아가기", size: 26f) ? false : null;
    }

    /// <summary>키 가이드. 닫으면 참이다.</summary>
    public static bool Keys(Ui ui)
    {
        ui.Cover("keys");
        var area = Centered(1240f, 738f);
        var inner = ui.Window(area, "키 가이드");
        float width = (inner.Width - 40f) / 2f;
        for (int i = 0; i < Guide.Length; i++)
        {
            var (head, lines) = Guide[i];
            float x = inner.X + i * (width + 40f);
            ui.Label(new Rectangle(x, inner.Y + 4f, width, 34f), head, 25f, Palette.BronzeLight, bold: true);
            float y = inner.Y + 48f;
            foreach (var (keys, use) in lines)
            {
                ui.Label(new Rectangle(x, y, 186f, 34f), keys, 22f);
                ui.Label(new Rectangle(x + 196f, y, width - 196f, 34f), use, 21f, Palette.Dim);
                y += 37f;
            }
        }
        return ui.Button(new Rectangle(area.X + area.Width / 2f - 130f, area.Y + area.Height - 82f, 260f, 56f), "돌아가기", size: 26f);
    }

    public static Rectangle Centered(float width, float height) =>
        new((Canvas.Width - width) / 2f, (Canvas.Height - height) / 2f, width, height);
}
