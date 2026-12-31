using System.Runtime.CompilerServices;
using Grim.Core.Data;

namespace Grim.Tests;

/// <summary>시험에 쓰는 파일들의 자리.</summary>
internal static class Files
{
    /// <summary>저장소의 맨 위 폴더.</summary>
    public static string Repository { get; } = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Here())!, ".."));

    public static string Read(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "data", $"{name}.json"));

    public static GameData Load() => GameDataParser.Parse(DataSources.Read(Read));

    private static string Here([CallerFilePath] string path = "") => path;
}
