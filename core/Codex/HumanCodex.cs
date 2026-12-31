using Grim.Core.Units;

namespace Grim.Core.Codex;

/// <summary>
/// 플레이어가 직접 확인한 인류의 기록. 적기만 할 뿐 게임은 바꾸지 않는다.
/// 무엇이 언제 열리는지는 도감 설계명세서 v0.1의 2~3항을 따른다. 모든 글은 그 전투가 끝난 뒤에 열린다.
/// </summary>
public sealed class HumanCodex
{
    /// <summary>서로 때리지 않은 지 이만큼 지나면 전투가 끝난 것으로 본다(초).</summary>
    private const double BattleGap = 5.0;

    private readonly Game _game;
    private readonly HumanTally _all = new();
    private readonly HashSet<string> _met = [];
    private readonly Dictionary<Unit, (Unit Attacker, SkillDefinition Skill)> _lastBlow = [];
    private HumanTally _battle = new();
    private double _lastFight = double.NegativeInfinity;

    /// <param name="past">지난 판들에서 센 것. 새 게임을 시작해도 이어서 센다</param>
    internal HumanCodex(Game game, HumanTally past)
    {
        _game = game;
        _all.Add(past);
    }

    /// <summary>이번 판에서 센 것.</summary>
    public HumanTally Run { get; } = new();

    /// <summary>방금 새로 열린 것이 있는 병종들. 화면이 보여 주고 나면 지운다.</summary>
    public HashSet<string> Fresh { get; } = [];

    /// <summary>그 병종에 대해 지금까지 겪은 것. 도감에 아직 실리지 않았으면 null이다.</summary>
    public HumanRecord? Find(UnitDefinition unit) => _all.Find(unit);

    internal void Observe(IReadOnlyList<GameEvent> events)
    {
        foreach (var happened in events)
            Observe(happened);
        if (_met.Count > 0 && _game.Time - _lastFight >= BattleGap)
            Close();
    }

    private void Observe(GameEvent happened)
    {
        switch (happened)
        {
            case Struck struck when IsOurs(struck.Attacker) && struck.Target.IsHuman:
                Meet(struck.Target);
                break;
            case Struck struck when struck.Attacker.IsHuman && IsOurs(struck.Target):
                Meet(struck.Attacker);
                if (struck.Damage > 0.0)
                    _lastBlow[struck.Target] = (struck.Attacker, struck.Skill);
                break;
            case CastReleased { Strike: 0, Cast: var cast } when cast.Caster.IsHuman && _game.Territory.CanSee(cast.Caster):
                Count(_battle.Of(cast.Caster.Definition.Id).Uses, cast.Skill.Id);
                break;
            case Died died when died.Unit.IsHuman && died.Killer is { } killer && IsOurs(killer):
                Meet(died.Unit);
                _battle.Of(died.Unit.Definition.Id).Kills++;
                break;
            case Died died when IsOurs(died.Unit):
                if (_lastBlow.Remove(died.Unit, out var blow) && blow.Attacker == died.Killer)
                    Count(_battle.Of(blow.Attacker.Definition.Id).Victims, blow.Skill.Id);
                break;
        }
    }

    private static bool IsOurs(Unit unit) => unit.Side == Side.Dungeon;

    private void Meet(Unit human)
    {
        _met.Add(human.Definition.Id);
        _lastFight = _game.Time;
    }

    private static void Count(Dictionary<string, int> counts, string key) => counts[key] = counts.GetValueOrDefault(key) + 1;

    /// <summary>전투가 끝났다. 겪은 것을 기록으로 옮기고, 새로 열린 병종을 적어 둔다.</summary>
    private void Close()
    {
        var kinds = _met.Union(_battle.Units.Keys).Select(_game.Data.Unit).ToList();
        var before = kinds.ToDictionary(k => k, Opened);
        foreach (string unit in _met)
            _battle.Of(unit).Battles = 1;
        Run.Add(_battle);
        _all.Add(_battle);
        foreach (var kind in kinds)
        {
            if (Opened(kind) > before[kind])
                Fresh.Add(kind.Id);
        }
        _battle = new HumanTally();
        _met.Clear();
        _lastBlow.Clear();
    }

    /// <summary>열려 있는 글의 수.</summary>
    private int Opened(UnitDefinition unit) =>
        Find(unit) is { } record ? 1 + (record.ShowsStats() ? 1 : 0) + unit.Skills.Count(record.Shows) : 0;
}
