using System.Text.Json;
using Grim.Core.Codex;
using Grim.Core.Commands;
using Grim.Engine;

namespace Grim.Adapter;

/// <summary>
/// 게임을 껐다 켜도 남는 것. 설정과 하던 판의 기록, 여러 판에 걸쳐 쌓는 인류 도감을 파일로 둔다.
/// 읽거나 쓰지 못해도 게임은 계속한다. 그때는 설정이 처음으로 돌아가고 하던 판을 잇지 못할 뿐이다.
/// </summary>
public sealed class SaveFolder
{
    private const string SettingsFile = "settings.json";
    private const string GameFile = "game.json";
    private const string CodexFile = "codex.json";

    private readonly string? _directory;

    private SaveFolder(string? directory)
    {
        _directory = directory;
        Settings = Read(SettingsFile, text => JsonSerializer.Deserialize<HostSettings>(text, JsonSerializerOptions.Web)) ?? new HostSettings();
        Codex = Read(CodexFile, CodexBook.Parse) ?? new CodexBook();
    }

    public HostSettings Settings { get; private set; }

    /// <summary>여러 판에 걸쳐 쌓은 도감. 고친 뒤에는 KeepCodex를 부른다.</summary>
    public CodexBook Codex { get; }

    public void KeepCodex() => Write(CodexFile, Codex.ToJson());

    /// <summary>봇이 하거나, 화면을 저장하거나, 속도를 재는 실행은 따로 시키지 않는 한 사람의 저장 폴더를 건드리지 않는다.</summary>
    public static SaveFolder Open(LaunchOptions options)
    {
        if (options.SaveDirectory is null && (options.Autoplay || options.Measure || options.ShotsDirectory is not null))
            return new SaveFolder(null);
        return new SaveFolder(options.SaveDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GrimArchive"));
    }

    public void Keep(HostSettings settings)
    {
        Settings = settings;
        Write(SettingsFile, JsonSerializer.Serialize(settings, JsonSerializerOptions.Web));
    }

    /// <summary>하던 판. 없거나 깨졌으면 null이다.</summary>
    public GameRecord? LoadGame() => Read(GameFile, GameRecord.Parse);

    public void Keep(GameRecord record) => Write(GameFile, record.ToJson());

    /// <summary>끝난 판은 이을 수 없으니 지운다.</summary>
    public void DropGame()
    {
        if (_directory is null)
            return;
        try
        {
            File.Delete(Path.Combine(_directory, GameFile));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"{GameFile}을 지우지 못했다: {e.Message}");
        }
    }

    private T? Read<T>(string name, Func<string, T?> parse) where T : class
    {
        if (_directory is null)
            return null;
        string path = Path.Combine(_directory, name);
        try
        {
            return File.Exists(path) ? parse(File.ReadAllText(path)) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            Console.Error.WriteLine($"{name}을 읽지 못했다: {e.Message}");
            return null;
        }
    }

    /// <summary>쓰다가 꺼져도 옛 파일이 남도록, 다 쓴 다음에 바꿔 놓는다.</summary>
    private void Write(string name, string text)
    {
        if (_directory is null)
            return;
        try
        {
            Directory.CreateDirectory(_directory);
            string path = Path.Combine(_directory, name);
            File.WriteAllText(path + ".new", text);
            File.Move(path + ".new", path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"{name}을 저장하지 못했다: {e.Message}");
        }
    }
}
