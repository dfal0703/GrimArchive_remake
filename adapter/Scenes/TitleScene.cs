using System.Numerics;
using Grim.Adapter.UI;
using Grim.Core.Commands;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.Scenes;

/// <summary>처음 뜨는 화면.</summary>
public sealed class TitleScene(GameContext context) : Scene
{
    private enum Page
    {
        Main,
        Restart,
        Codex,
        Settings,
        Keys,
    }

    private Ui _ui = null!;
    private TitleCodex _codex = null!;
    private Action[] _layers = null!;
    private GameRecord? _saved;
    private Page _page;
    private float _age;

    public override void Enter()
    {
        GameSounds.Register(Host.Sounds);
        _ui = new Ui(Host);
        _codex = new TitleCodex(_ui, context);
        _saved = context.Save.LoadGame();
        _layers = [Main, Over];
    }

    public override void Update(float dt)
    {
        _age += dt;
        if (Host.Input.Pressed(KeyboardKey.Escape) && _page != Page.Main)
        {
            _page = Page.Main;
            Host.Sounds.Play(GameSounds.Close);
        }
        _ui.Update(_layers);
    }

    public override void Draw()
    {
        DrawBackdrop(Host, 0f);
        float drop = (1f - Ease.OutBack(_age / 0.7f)) * -60f;
        float alpha = Ease.Clamp(_age / 0.4f);
        // 그림의 용머리를 가리지 않게 두 줄로 쌓는다.
        string[] title = ["GRIM", "ARCHIVE"];
        for (int i = 0; i < title.Length; i++)
            Canvas.OutlinedText(title[i], new Vector2(Canvas.Width / 2f - 30f, 92f + i * 118f + drop), 132f, Canvas.Rgb(0xf0d8a0).WithAlpha(alpha), Canvas.Rgb(0x2a1a14).WithAlpha(alpha), TextAlign.Center);
        _ui.Draw(_layers);
    }

    /// <summary>타이틀 그림을 화면에 꽉 채운다.</summary>
    internal static void DrawBackdrop(GameHost host, float darkness)
    {
        var art = host.Sprites.Image("ui/title_art").Crisp();
        float scale = Math.Max(Canvas.Width / art.Width, Canvas.Height / art.Height);
        art.Draw(new Rectangle((Canvas.Width - art.Width * scale) / 2f, (Canvas.Height - art.Height * scale) / 2f, art.Width * scale, art.Height * scale));
        if (darkness > 0f)
            Canvas.Rect(new Rectangle(0f, 0f, Canvas.Width, Canvas.Height), Color.Black.WithAlpha(darkness));
    }

    private void Main()
    {
        const float Width = 380f;
        const float Height = 60f;
        // 이어 할 판이 있을 때만 이어하기가 맨 위에 선다.
        var names = new List<string> { "새로 시작", "도감", "설정", "키 가이드", "종료" };
        if (_saved is not null)
            names.Insert(0, "이어하기");
        float height = names.Count * (Height + 12f) - 12f;
        var area = new Rectangle((Canvas.Width - Width) / 2f, 960f - height, Width, height);
        _ui.Panel("title", area);
        for (int i = 0; i < names.Count; i++)
        {
            var button = new Rectangle(area.X, area.Y + i * (Height + 12f), Width, Height);
            bool isResume = names[i] == "이어하기";
            bool isAble = !isResume || CanResume;
            Func<Note>? note = isAble ? null : () => new Note("이어하기").Add("게임이 바뀌어 이 판은 이을 수 없습니다.");
            if (_ui.Button(button, names[i], isAble, size: 30f, note: note))
                Choose(names[i]);
        }
    }

    private void Choose(string name)
    {
        switch (name)
        {
            case "이어하기":
                Host.SwitchTo(new LoadScene(context, _saved!));
                break;
            case "새로 시작" when CanResume:
                _page = Page.Restart;
                break;
            case "새로 시작":
                Host.SwitchTo(PlayScene.Begin(context));
                break;
            case "도감":
                _page = Page.Codex;
                break;
            case "설정":
                _page = Page.Settings;
                break;
            case "키 가이드":
                _page = Page.Keys;
                break;
            case "종료":
                Host.Quit();
                break;
        }
    }

    /// <summary>이어 할 수 있는 판이 남아 있는지.</summary>
    private bool CanResume => _saved?.Fits(context.Data) == true;

    private void Over()
    {
        bool isClosed = _page switch
        {
            Page.Restart => Restart(),
            Page.Codex => _codex.Run(),
            Page.Settings => Menus.Settings(_ui, Host),
            Page.Keys => Menus.Keys(_ui),
            _ => false,
        };
        if (isClosed)
            _page = Page.Main;
    }

    private bool Restart()
    {
        bool? answer = Menus.Confirm(_ui, "새로 시작", "하던 판은 지워집니다.", "새로 시작");
        if (answer == true)
            Host.SwitchTo(PlayScene.Begin(context));
        return answer is not null;
    }
}
