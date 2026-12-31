using System.Text.Json;
using Grim.Core.Codex;
using Grim.Core.Data;

namespace Grim.Core.Commands;

/// <summary>몇 스텝을 돌린 뒤에 내린 명령인지.</summary>
public readonly record struct GivenCommand(int Step, Command Command);

/// <summary>
/// 저장한 게임. 던전의 모습을 통째로 적지 않고 씨앗과 내린 명령만 적어 두었다가, 이어 할 때 처음부터 다시 돌려 같은 판으로 되돌린다.
/// </summary>
/// <param name="Rules">이 기록을 만든 규칙의 표시. 규칙이 바뀌면 같은 명령이라도 다르게 흐르므로 이어 할 수 없다</param>
/// <param name="Stamp">데이터 파일의 표시</param>
/// <param name="Digest">저장할 때의 모습을 줄인 값. 다시 돌린 판이 정말 같은지 견준다</param>
public sealed record GameRecord(string Rules, string Stamp, ulong Seed, int Steps, ulong Digest, IReadOnlyList<GivenCommand> Commands)
{
    private static readonly JsonSerializerOptions Options = new(GameDataParser.CreateOptions()) { IgnoreReadOnlyProperties = true };

    /// <summary>지금 돌고 있는 규칙의 표시. 소스가 한 글자라도 다르면 달라진다.</summary>
    public static string CurrentRules { get; } = typeof(Game).Module.ModuleVersionId.ToString("N");

    /// <summary>지금의 규칙과 데이터로 이어 할 수 있는지.</summary>
    public bool Fits(GameData data) => Rules == CurrentRules && Stamp == data.Stamp;

    public string ToJson() => JsonSerializer.Serialize(this, Options);

    /// <exception cref="JsonException">기록이 아니거나 깨졌다</exception>
    public static GameRecord Parse(string json) =>
        JsonSerializer.Deserialize<GameRecord>(json, Options) ?? throw new JsonException("비어 있는 기록이다.");
}

/// <summary>한 판. 화면도 봇도 이것을 거쳐 명령을 내리고, 내린 명령은 모두 적힌다.</summary>
/// <remarks>
/// 거절당한 명령도 적는다. 길을 찾아본 것이 유닛의 기억에 남아, 빼놓으면 다시 돌린 판이 조금씩 달라진다.
/// </remarks>
public sealed class Session
{
    private readonly List<GivenCommand> _given = [];

    /// <param name="past">지난 판들에서 겪은 인류. 도감이 이어서 센다</param>
    public Session(GameData data, ulong seed, HumanTally? past = null)
    {
        Game = new Game(data, seed);
        Codex = new HumanCodex(Game, past ?? new HumanTally());
    }

    public Game Game { get; }

    /// <summary>플레이어가 직접 확인한 인류의 도감.</summary>
    public HumanCodex Codex { get; }

    /// <summary>이번 판에서 일어난 일의 셈.</summary>
    public Chronicle Chronicle { get; } = new();

    /// <summary>한 스텝 나아가고, 그동안 일어난 일을 돌려준다.</summary>
    public IReadOnlyList<GameEvent> Step()
    {
        Game.Step();
        var events = Game.TakeEvents();
        Codex.Observe(events);
        Chronicle.Observe(events);
        return events;
    }

    public Refusal? Do(Command command)
    {
        _given.Add(new GivenCommand(Game.Steps, command));
        return Game.Do(command);
    }

    public GameRecord Record() => new(GameRecord.CurrentRules, Game.Data.Stamp, Game.Seed, Game.Steps, Game.Digest(), [.. _given]);
}

/// <summary>저장한 게임을 처음부터 다시 돌린다. 오래 걸릴 수 있어 화면이 멈추지 않게 나눠 부른다.</summary>
public sealed class Replay(GameData data, GameRecord record, HumanTally? past = null)
{
    private int _next;

    public Session Session { get; } = new(data, record.Seed, past);

    /// <summary>다시 돌린 정도(0~1).</summary>
    public double Progress => record.Steps == 0 ? 1.0 : (double)Session.Game.Steps / record.Steps;

    /// <summary>다 돌린 판이 저장할 때와 똑같은지.</summary>
    public bool IsFaithful => Session.Game.Steps == record.Steps && Session.Game.Digest() == record.Digest;

    /// <summary>그만큼 더 돌린다. 저장한 때까지 다 돌렸으면 참이다.</summary>
    public bool Advance(int steps)
    {
        var game = Session.Game;
        while (true)
        {
            while (_next < record.Commands.Count && record.Commands[_next].Step == game.Steps)
                Session.Do(record.Commands[_next++].Command);
            if (game.Steps >= record.Steps)
                return true;
            if (steps-- <= 0)
                return false;
            int before = game.Steps;
            Session.Step();
            // 진 뒤에는 시간이 흐르지 않는다.
            if (game.Steps == before)
                return true;
        }
    }
}
