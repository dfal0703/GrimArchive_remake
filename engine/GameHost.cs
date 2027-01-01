using System.Numerics;
using Raylib_cs;

namespace Grim.Engine;

/// <summary>사람이 바꾸고, 껐다 켜도 남는 것.</summary>
/// <param name="Volume">모든 소리의 크기(0~1)</param>
/// <param name="Fullscreen">창을 화면 가득 채울지</param>
public sealed record HostSettings(float Volume = 0.8f, bool Fullscreen = false);

/// <param name="Title">창 제목</param>
/// <param name="FontDirectory">글꼴(plain.ttf, bold.ttf)이 있는 폴더</param>
/// <param name="SpriteDirectory">스프라이트의 PNG와 JSON이 있는 폴더</param>
/// <param name="IconPath">창과 작업 표시줄의 아이콘 PNG</param>
/// <param name="Settings">시작할 때의 설정</param>
/// <param name="SettingsChanged">설정이 바뀔 때마다 부른다</param>
/// <param name="CaptureDirectory">null이 아니면 창을 숨기고 일정 간격으로 화면을 PNG로 저장한다</param>
/// <param name="CaptureInterval">화면을 저장하는 간격(초)</param>
/// <param name="MeasuresFrames">창을 숨기고 소리를 죽인 채 쉬지 않고 그려, 프레임마다 걸린 시간을 재고 끝날 때 알린다</param>
/// <param name="MaxSeconds">이만큼 지나면 끝낸다. null이면 창을 닫을 때까지 돈다</param>
/// <param name="Script">사람 대신 넣을 입력. 화면 캡처로 조작을 확인할 때 쓴다</param>
public sealed record HostOptions(
    string Title,
    string FontDirectory,
    string SpriteDirectory,
    string IconPath,
    HostSettings Settings,
    Action<HostSettings>? SettingsChanged = null,
    string? CaptureDirectory = null,
    float CaptureInterval = 1f,
    bool MeasuresFrames = false,
    float? MaxSeconds = null,
    InputScript? Script = null);

/// <summary>창을 열고 게임 루프를 돌린다. 장면 전환, 입력, 소리, 캡처를 맡는다.</summary>
public sealed class GameHost
{
    // 처음 여는 창의 크기
    private const int WindowWidth = 1600;
    private const int WindowHeight = 900;

    private const int CaptureFps = 30;
    private const int MeasureFps = 60;

    /// <summary>창이 멈췄다 돌아왔을 때 게임이 건너뛰지 않게 하는 한 프레임의 상한(초).</summary>
    private const float MaxFrameSeconds = 0.1f;

    private readonly HostOptions _options;
    private Scene _scene;
    private Scene? _nextScene;
    private bool _quit;

    private GameHost(HostOptions options, Scene firstScene)
    {
        _options = options;
        Settings = options.Settings;
        _scene = firstScene;
        Input = new InputState(options.Script);
    }

    public InputState Input { get; }
    public SoundBank Sounds { get; private set; } = null!;
    public SpriteBank Sprites { get; private set; } = null!;
    public HostSettings Settings { get; private set; }

    /// <summary>창을 연 뒤 흐른 시간(초). 게임의 시간과는 상관없이 화면 연출에 쓴다.</summary>
    public float Elapsed { get; private set; }

    /// <summary>창을 열고, 닫힐 때까지 돌린다.</summary>
    public static void Run(HostOptions options, Scene firstScene) => new GameHost(options, firstScene).Loop();

    /// <summary>이번 프레임이 끝난 뒤 장면을 바꾼다.</summary>
    public void SwitchTo(Scene scene) => _nextScene = scene;

    public void Quit() => _quit = true;

    /// <summary>설정을 바꿔 바로 적용한다.</summary>
    public void Change(HostSettings settings)
    {
        if (settings == Settings)
            return;
        Settings = settings;
        Apply();
        _options.SettingsChanged?.Invoke(settings);
    }

    private void Apply()
    {
        Sounds.SetVolume(IsHidden ? 0f : Settings.Volume);
        // 화면을 저장할 때는 창이 숨어 있고 크기가 늘 같아야 한다.
        if (!IsHidden && Raylib.IsWindowState(ConfigFlags.BorderlessWindowMode) != Settings.Fullscreen)
            Raylib.ToggleBorderlessWindowed();
    }

    private bool IsHidden => _options.CaptureDirectory is not null || _options.MeasuresFrames;

    private void Loop()
    {
        Raylib.SetTraceLogLevel(TraceLogLevel.Warning);
        var flags = ConfigFlags.Msaa4xHint | ConfigFlags.ResizableWindow;
        Raylib.SetConfigFlags(flags | (IsHidden ? ConfigFlags.HiddenWindow : ConfigFlags.VSyncHint));
        Raylib.InitWindow(WindowWidth, WindowHeight, _options.Title);
        try
        {
            if (File.Exists(_options.IconPath))
            {
                var icon = Raylib.LoadImage(_options.IconPath);
                Raylib.SetWindowIcon(icon);
                Raylib.UnloadImage(icon);
            }
            Raylib.SetWindowMinSize(Canvas.Width / 2, Canvas.Height / 2);
            Raylib.SetExitKey(KeyboardKey.Null);
            Canvas.LoadFonts(_options.FontDirectory);
            Sounds = new SoundBank(enabled: _options.CaptureDirectory is null);
            Sprites = new SpriteBank(_options.SpriteDirectory);
            Apply();

            _scene.Host = this;
            _scene.Enter();
            RunFrames();
            _scene.Exit();
        }
        finally
        {
            Sounds?.Dispose();
            Sprites?.Dispose();
            Canvas.UnloadFonts();
            Raylib.CloseWindow();
        }
    }

    private void RunFrames()
    {
        bool capturing = _options.CaptureDirectory is not null;
        var log = _options.MeasuresFrames ? new FrameLog() : null;
        float nextCapture = 0f;
        int captureIndex = 0;

        while (!_quit && !Raylib.WindowShouldClose() && !(Elapsed >= _options.MaxSeconds))
        {
            // 캡처하거나 잴 때는 실제 시간과 상관없이 일정한 간격으로 돌려 매번 같은 화면을 얻는다.
            float dt = capturing ? 1f / CaptureFps : log is not null ? 1f / MeasureFps : Math.Min(Raylib.GetFrameTime(), MaxFrameSeconds);
            Elapsed += dt;
            log?.Start();

            Canvas.View = FitView();
            Input.Poll(Canvas.View, Elapsed, dt);
            if (Input.Pressed(KeyboardKey.F11))
                Change(Settings with { Fullscreen = !Settings.Fullscreen });

            _scene.Update(dt);
            log?.NoteUpdate();

            // 캡처할 때는 저장할 프레임만 그린다. 그리지 않는 프레임은 게임만 앞으로 간다.
            bool shoot = capturing && Elapsed >= nextCapture;
            if (!capturing || shoot)
                DrawFrame(shoot ? captureIndex++ : null);
            else
                Raylib.PollInputEvents();
            log?.NoteDraw();
            if (shoot)
                nextCapture += _options.CaptureInterval;

            if (_nextScene is { } next)
            {
                _nextScene = null;
                _scene.Exit();
                _scene = next;
                _scene.Host = this;
                _scene.Enter();
            }
        }
        if (log is not null)
            Console.WriteLine(log.Summary);
    }

    /// <summary>창 크기에 맞춰 1920×1080 화면을 비율대로 확대해 가운데 놓는다.</summary>
    private static Camera2D FitView()
    {
        float width = Raylib.GetScreenWidth();
        float height = Raylib.GetScreenHeight();
        float zoom = Math.Min(width / Canvas.Width, height / Canvas.Height);
        var offset = new Vector2((width - Canvas.Width * zoom) / 2f, (height - Canvas.Height * zoom) / 2f);
        return new Camera2D(offset, Vector2.Zero, 0f, zoom);
    }

    /// <param name="capture">그린 것을 저장할 번호. null이면 저장하지 않는다</param>
    private void DrawFrame(int? capture)
    {
        _scene.Prepare();
        Raylib.BeginDrawing();
        Raylib.ClearBackground(Color.Black);
        Raylib.BeginMode2D(Canvas.View);
        _scene.Draw();
        Raylib.EndMode2D();
        DrawLetterbox(Canvas.View.Offset);
        // 화면을 넘기고 나면 그린 것이 버퍼에 남아 있다는 보장이 없으므로 그 전에 저장한다.
        if (capture is { } index)
            Capture(index);
        Raylib.EndDrawing();
    }

    /// <summary>화면 비율이 다를 때 남는 곳을 가린다. 장면이 화면 밖까지 그린 것이 보이지 않게 한다.</summary>
    private static void DrawLetterbox(Vector2 margin)
    {
        int width = Raylib.GetScreenWidth();
        int height = Raylib.GetScreenHeight();
        int x = (int)MathF.Ceiling(margin.X);
        int y = (int)MathF.Ceiling(margin.Y);
        Raylib.DrawRectangle(0, 0, x, height, Color.Black);
        Raylib.DrawRectangle(width - x, 0, x, height, Color.Black);
        Raylib.DrawRectangle(0, 0, width, y, Color.Black);
        Raylib.DrawRectangle(0, height - y, width, y, Color.Black);
    }

    private void Capture(int index)
    {
        Rlgl.DrawRenderBatchActive();
        Directory.CreateDirectory(_options.CaptureDirectory!);
        var image = Raylib.LoadImageFromScreen();
        Raylib.ExportImage(image, Path.Combine(_options.CaptureDirectory!, $"{index:D4}_{Elapsed:000.00}s.png"));
        Raylib.UnloadImage(image);
    }
}
