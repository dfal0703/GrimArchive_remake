using Grim.Adapter.Scenes;
using Grim.Core.Data;
using Grim.Engine;

namespace Grim.Adapter;

public static class Program
{
    public static int Main(string[] args)
    {
        try
        {
            var options = LaunchOptions.Parse(args);
            if (options.Measure)
                Console.OutputEncoding = System.Text.Encoding.UTF8;
            var context = GameContext.Load(options);
            var script = options.ScriptPath is { } path ? InputScript.Parse(File.ReadAllText(path)) : null;
            Scene first = options.StartsAtOnce ? PlayScene.Begin(context) : new TitleScene(context);
            GameHost.Run(
                new HostOptions(
                    "Grim Archive", Path.Combine(GameContext.Resources, "fonts"), GameContext.Sprites,
                    Path.Combine(GameContext.Sprites, "icon.png"), context.Save.Settings, context.Save.Keep,
                    CaptureDirectory: options.ShotsDirectory, CaptureInterval: options.ShotInterval,
                    MeasuresFrames: options.Measure, MaxSeconds: options.Seconds, Script: script),
                first);
            return 0;
        }
        catch (FormatException e)
        {
            Console.Error.WriteLine($"{e.Message}\n{LaunchOptions.Usage}");
            return 2;
        }
        catch (GameDataException e)
        {
            Console.Error.WriteLine($"데이터 오류: {e.Message}");
            return 1;
        }
    }
}
