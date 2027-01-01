using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.UI;

/// <summary>판을 하다가 여는 메뉴. 떠 있는 동안 게임이 멈춘다.</summary>
/// <param name="leave">타이틀로 나간다</param>
internal sealed class PauseMenu(Ui ui, GameHost host, Action leave)
{
    private enum Page
    {
        None,
        Main,
        Settings,
        Keys,
    }

    private Page _page;

    public bool IsOpen => _page != Page.None;

    public void Open() => _page = Page.Main;

    /// <summary>한 쪽 앞으로 돌아간다. 첫 쪽이었으면 닫힌다.</summary>
    public void GoBack() => _page = _page == Page.Main ? Page.None : Page.Main;

    public void Run()
    {
        switch (_page)
        {
            case Page.Main:
                Choose();
                break;
            case Page.Settings when Menus.Settings(ui, host):
            case Page.Keys when Menus.Keys(ui):
                _page = Page.Main;
                break;
        }
    }

    private void Choose()
    {
        ui.Cover("menu_cover");
        string[] names = ["게임으로 돌아가기", "설정", "키 가이드", "타이틀 화면으로 나가기"];
        var inner = ui.Window(Menus.Centered(460f, Menus.HeightOf(names.Length) + 112f), "메뉴");
        switch (Menus.Column(ui, new Rectangle(inner.X + 10f, inner.Y + 6f, inner.Width - 20f, inner.Height), names))
        {
            case 0:
                _page = Page.None;
                break;
            case 1:
                _page = Page.Settings;
                break;
            case 2:
                _page = Page.Keys;
                break;
            case 3:
                leave();
                break;
        }
    }
}
