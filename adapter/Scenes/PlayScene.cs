using System.Numerics;
using Grim.Adapter.Play;
using Grim.Adapter.UI;
using Grim.Adapter.View;
using Grim.Core;
using Grim.Core.Commands;
using Grim.Core.Data;
using Grim.Core.Dev;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.Scenes;

/// <summary>던전을 운영하는 장면.</summary>
public sealed class PlayScene : Scene
{
    private enum MenuPage
    {
        None,
        Main,
        Settings,
        Keys,
    }

    /// <summary>한 프레임에 나아갈 수 있는 스텝. 컴퓨터가 따라가지 못하면 화면이 멈추는 대신 게임이 느려진다.</summary>
    private const int MostSteps = 12;

    /// <summary>갑자기 꺼져도 많이 잃지 않게 저장하는 간격(초).</summary>
    private const float SaveInterval = 45f;

    /// <summary>던전을 잃은 뒤 결과가 뜨기까지(초). 무슨 일이 있었는지 볼 틈을 준다.</summary>
    private const float FallSeconds = 2f;

    private readonly GameContext _context;
    private readonly Session _session;
    private readonly AutoPilot? _pilot;
    private readonly bool _isResumed;
    private StageView _stage = null!;
    private CameraRig _rig = null!;
    private Desk _desk = null!;
    private Ui _ui = null!;
    private MapInput _map = null!;
    private BuildTool _build = null!;
    private PlacementTool _placement = null!;
    private Marks _marks = null!;
    private Herald _herald = null!;
    private Hud _hud = null!;
    private Lesson? _lesson;
    private Action[] _layers = null!;
    private double _pending;
    private float _untilSave = SaveInterval;
    private bool _onDungeon;
    private MenuPage _menu;
    private Outcome? _outcome;
    private float _outcomeAge;
    private bool _isRestarting;

    private PlayScene(GameContext context, Session session, bool isResumed)
    {
        _context = context;
        _session = session;
        _isResumed = isResumed;
        if (context.Options.Autoplay)
            _pilot = new AutoPilot(session.Game, session.Do);
    }

    private Game Game => _session.Game;

    /// <summary>새 판을 연다.</summary>
    public static PlayScene Begin(GameContext context)
    {
        ulong seed = context.NewSeed();
        var session = new Session(context.Data, seed, context.Save.Codex.Open(seed));
        if (context.Options.Skip > 0.0)
        {
            var pilot = new AutoPilot(session.Game, session.Do);
            while (session.Game.Time < context.Options.Skip && session.Game.Defeat is null)
            {
                pilot.Step();
                session.Step();
            }
        }
        return new PlayScene(context, session, isResumed: false);
    }

    /// <summary>저장한 판을 이어 한다. 다시 익힐 틈이 있게 멈춘 채로 연다.</summary>
    public static PlayScene Resume(GameContext context, Session session) => new(context, session, isResumed: true);

    public override void Enter()
    {
        GameSounds.Register(Host.Sounds);
        Host.Sprites.LoadAll();
        var focus = Game.Units.Where(u => u is { Side: Side.Dungeon, Definition.Structure: false }).Select(u => u.Position)
            .DefaultIfEmpty(Game.Dungeon.Room("start").Area.Center).First();
        _rig = new CameraRig(Game.Dungeon, focus);
        _stage = new StageView(Game, _rig, Host.Sprites, Host.Sounds);
        _desk = new Desk(_context, _session, Host, _stage, _rig) { IsPaused = _isResumed };
        _ui = new Ui(Host);
        _map = new MapInput(_desk);
        _build = new BuildTool(_desk);
        _placement = new PlacementTool(_desk);
        _marks = new Marks(_desk, _ui.Theme);
        _herald = new Herald(_desk);
        _hud = new Hud(_desk, _ui, _placement);
        // 처음 여는 판에서만 조작을 알려 준다.
        if (!_isResumed && _pilot is null)
            _lesson = new Lesson(_desk, _ui);
        var miniMap = new MiniMap(_desk, _ui);
        var selection = new SelectionPanel(_desk, _ui, _placement);
        var trays = new Trays(_desk, _ui, _build, _placement);
        var research = new ResearchWindow(_desk, _ui);
        var codex = new CodexWindow(_desk, _ui);
        var humans = new HumansWindow(_desk, _ui);
        var works = new WorksWindow(_desk, _ui);
        var debug = new DebugWindow(_desk, _ui);
        _layers =
        [
            RoomLabels, () => _lesson?.Run(), _hud.Resources, _hud.Raid, _hud.Floors, miniMap.Run, _hud.Notices, selection.Run, trays.Build, trays.Placement,
            () => _hud.Menu(_build, research.HasNews, codex.HasNews), Pace, research.Run, codex.Run, humans.Run, works.Run, debug.Run, Result, Menu,
        ];
        Save();
    }

    // 시간

    public override void Update(float dt)
    {
        HandleKeys();
        _ui.Update(_layers);
        _onDungeon = _ui.IsOnDungeon;
        _map.Look(_onDungeon);
        UseTool(dt);
        _rig.Update(dt, _menu == MenuPage.None ? Host.Input : Idle, _onDungeon);

        float gameDt = Advance(dt);
        _desk.Update(dt);
        _hud.Update(dt);
        _lesson?.Update(dt);
        _marks.Update(dt);
        _stage.Update(dt, gameDt, (float)(_pending / Game.StepSeconds));

        if (Game.Defeat is { } defeat && _outcome is null)
            (_outcome, _outcomeAge) = (defeat, -FallSeconds);
        if (_outcome is not null)
            _outcomeAge += dt;
        _untilSave -= dt;
        if (_untilSave <= 0f)
            Save();
    }

    /// <summary>메뉴가 떠 있는 동안 화면을 움직이지 않게 넘기는 빈 입력.</summary>
    private static InputState Idle { get; } = new(new InputScript([]));

    private void UseTool(float dt)
    {
        if (_desk.Tool == ToolKind.Placement)
            _placement.Update(_map, _onDungeon);
        bool isChoosing = _desk.Tool == ToolKind.Build && _build.Choice is not null;
        if (isChoosing)
            _build.Update(_map.Cell, _onDungeon);
        // 지을 것을 고르는 중에는 누른 것이 곧 자리를 정하는 것이라, 유닛을 고르지 않는다.
        _map.Update(dt, _onDungeon && !isChoosing, commands: _desk.Tool != ToolKind.Placement);
    }

    /// <summary>흐른 만큼 게임을 나아가게 한다. 나아간 시간을 돌려준다.</summary>
    private float Advance(float dt)
    {
        if (_desk.IsPaused || _menu != MenuPage.None || _outcome == Outcome.Awakened && _outcomeAge > 0f)
            return 0f;
        float gameDt = dt * _desk.Speed;
        _pending += gameDt;
        for (int i = 0; _pending >= Game.StepSeconds; i++)
        {
            if (i == MostSteps)
            {
                _pending = 0.0;
                break;
            }
            _pending -= Game.StepSeconds;
            _pilot?.Step();
            var events = _session.Step();
            _stage.Track(events);
            _herald.Tell(events);
            if (events.Any(e => e is GameFinished { Outcome: Outcome.Awakened }))
            {
                (_outcome, _outcomeAge) = (Outcome.Awakened, -FallSeconds);
                Host.Sounds.Play(GameSounds.Win);
                Save();
                break;
            }
            if (events.Any(e => e is GameFinished))
                Host.Sounds.Play(GameSounds.Lose);
        }
        return gameDt;
    }

    // 키

    private void HandleKeys()
    {
        var input = Host.Input;
        if (input.Pressed(KeyboardKey.Escape))
            GoBack();
        if (_menu != MenuPage.None || _outcome is not null && _outcomeAge > 0f)
            return;
        if (input.Pressed(KeyboardKey.Space))
            _desk.SetPaused(!_desk.IsPaused);
        for (int speed = 1; speed <= 3; speed++)
        {
            if (input.Pressed(KeyboardKey.One + speed - 1))
                _hud.SetPace(speed);
        }
        if (input.Pressed(KeyboardKey.Q))
            _hud.TogglePlacement();
        if (input.Pressed(KeyboardKey.E))
            _hud.ToggleBuild(_build);
        if (input.Pressed(KeyboardKey.T))
            _desk.Show(WindowKind.Research);
        if (input.Pressed(KeyboardKey.G))
            _desk.Show(WindowKind.Codex);
        if (input.Pressed(KeyboardKey.H))
            _desk.Show(WindowKind.Humans);
        if (input.Pressed(KeyboardKey.F))
            _desk.Show(WindowKind.Works);
        if (input.Pressed(KeyboardKey.F1))
            _desk.Show(WindowKind.Debug);
        if (input.Pressed(KeyboardKey.R))
            Turn();
        if (input.Pressed(KeyboardKey.X) && _desk.Selection.Commandable is { Length: > 0 } units)
            _desk.Do(new StopCommand(units));
    }

    private void Turn()
    {
        if (_desk.Tool == ToolKind.Build)
            _build.Turn();
        else if (_desk.Tool == ToolKind.Placement)
            _placement.Turn();
    }

    /// <summary>맨 위에 열린 것부터 하나씩 닫고, 닫을 것이 없으면 메뉴를 연다.</summary>
    private void GoBack()
    {
        if (_menu != MenuPage.None)
            _menu = _menu == MenuPage.Main ? MenuPage.None : MenuPage.Main;
        else if (_outcome is not null && _outcomeAge > 0f)
            return;
        else if (_desk.Window != WindowKind.None)
            _desk.Show(WindowKind.None);
        else if (_desk.Tool == ToolKind.Build && _build.Choice is not null)
            _build.Choose(null);
        else if (_desk.Tool == ToolKind.Build)
            _desk.Take(ToolKind.Hand);
        else if (_desk.Tool == ToolKind.Placement)
            LeavePlacement();
        else if (!_desk.Selection.IsEmpty)
            _desk.Selection.Clear();
        else
            _menu = MenuPage.Main;
        _map.Cancel();
    }

    private void LeavePlacement()
    {
        if (!_placement.Release())
            _placement.Leave();
    }

    // 층

    private void RoomLabels()
    {
        if (_desk.Tool == ToolKind.Placement)
            _placement.RoomLabels(_ui);
    }

    private void Pace()
    {
        if (_hud.Pace())
            _menu = MenuPage.Main;
    }

    private void Result()
    {
        if (_outcome is not { } outcome || _outcomeAge <= 0f)
            return;
        // 봇이 할 때는 잠깐 보여 주고 이어 간다.
        bool isOver = _pilot is not null && outcome == Outcome.Awakened && _outcomeAge > 4f;
        switch (ResultPanel.Run(_ui, _session, outcome, _outcomeAge))
        {
            case ResultPanel.Choice.Restart:
                // 새 판이 도감을 넘겨받기 전에 이번 판의 것을 옮겨 적는다.
                Save();
                _isRestarting = true;
                Host.SwitchTo(Begin(_context));
                break;
            case ResultPanel.Choice.Title:
                Host.SwitchTo(new TitleScene(_context));
                break;
            case ResultPanel.Choice.Continue:
                _outcome = null;
                break;
            default:
                if (isOver && !_ui.IsDrawing)
                    _outcome = null;
                break;
        }
    }

    private void Menu()
    {
        switch (_menu)
        {
            case MenuPage.Main:
                _ui.Cover("menu_cover");
                string[] names = ["게임으로 돌아가기", "설정", "키 가이드", "타이틀 화면으로 나가기"];
                var area = Menus.Centered(460f, Menus.HeightOf(names.Length) + 112f);
                var inner = _ui.Window(area, "메뉴");
                switch (Menus.Column(_ui, new Rectangle(inner.X + 10f, inner.Y + 6f, inner.Width - 20f, inner.Height), names))
                {
                    case 0:
                        _menu = MenuPage.None;
                        break;
                    case 1:
                        _menu = MenuPage.Settings;
                        break;
                    case 2:
                        _menu = MenuPage.Keys;
                        break;
                    case 3:
                        Host.SwitchTo(new TitleScene(_context));
                        break;
                }
                break;
            case MenuPage.Settings when Menus.Settings(_ui, Host):
            case MenuPage.Keys when Menus.Keys(_ui):
                _menu = MenuPage.Main;
                break;
        }
    }

    // 그리기

    public override void Prepare() => _stage.Prepare();

    public override void Draw()
    {
        _stage.Draw(_desk.Selection, _map.Pointed, DrawFloor);
        _marks.DrawAbove(_map.Pointed);
        _stage.DrawSpeech();
        _marks.DrawBox(_map.Box);
        _marks.DrawBoss(_hud.TopEnd);
        if (_desk.IsPaused && _menu == MenuPage.None && _desk is { Window: WindowKind.None, Tool: not ToolKind.Placement })
            Canvas.OutlinedText("일시정지", new Vector2(Canvas.Width / 2f, _hud.TopEnd + 80f), 38f, Palette.BronzeLight.WithAlpha(0.75f + 0.25f * MathF.Sin(Host.Elapsed * 3f)), Color.Black, TextAlign.Center);
        _ui.Draw(_layers);
        _desk.DrawComplaint(_ui.Theme);
    }

    /// <summary>유닛의 발밑에 겹쳐 그리는 것.</summary>
    private void DrawFloor()
    {
        bool isBuilding = _desk.Tool == ToolKind.Build && _build.Choice is not null;
        if (_onDungeon && !isBuilding && _desk.Tool != ToolKind.Placement)
            Marks.DrawPointer(_map.Pointed, _map.Cell, Game.Dungeon.RoomAt(_map.Cell) is { } room && Game.Territory.IsKnown(room));
        _marks.DrawFloor();
        _map.DrawPings();
        if (isBuilding)
            _build.DrawFloor(_map.Cell, _onDungeon);
        if (_desk.Tool == ToolKind.Placement)
            _placement.DrawFloor(_map.Cell, _onDungeon);
    }

    // 저장

    private void Save()
    {
        _untilSave = SaveInterval;
        if (Game.Defeat is null)
            _context.Save.Keep(_session.Record());
        else
            _context.Save.DropGame();
        _context.Save.Codex.Run = _session.Codex.Run;
        _context.Save.KeepCodex();
    }

    public override void Exit()
    {
        // 다시 시작할 때는 이미 저장했고, 도감은 새 판의 것이 되었다.
        if (!_isRestarting)
            Save();
        _stage.Dispose();
    }
}
