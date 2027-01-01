using Grim.Core.Combat;
using Grim.Core.Humans;
using Grim.Core.Units;

namespace Grim.Core.World;

/// <summary>수상한 것을 보고 무엇인지 알아챘는지.</summary>
public enum Notice
{
    /// <summary>무엇인지 정확히 알았다</summary>
    Exact,

    /// <summary>수상하지만 무엇인지는 모른다</summary>
    Suspicious,

    /// <summary>아무것도 알아채지 못했다</summary>
    Missed,
}

/// <summary>함정이 움직이는 일과, 누가 어디에 함정이 있는지 아는 일.</summary>
public sealed class Traps
{
    /// <summary>맞닿은 폭발이 이어지는 간격(초).</summary>
    private const double FuseSeconds = 0.14;

    /// <summary>수상한 것을 다시 살펴볼 수 있는 거리(칸).</summary>
    private const int SecondLook = 2;

    /// <summary>경계하며 살필 때 더해지는 감지.</summary>
    private const double AlertSense = 20.0;

    /// <summary>눈에 띄는 정도에 따라 정확히 알아채고, 수상하게 여길 확률(%). 기획 문서 '인지 판정'의 표다.</summary>
    private static readonly (double Below, double Exact, double Suspicious)[] Table =
    [
        (1.0, 0.0, 5.0), (20.0, 10.0, 20.0), (40.0, 25.0, 35.0), (60.0, 50.0, 35.0),
        (80.0, 75.0, 20.0), (100.0, 90.0, 8.0), (double.PositiveInfinity, 100.0, 0.0),
    ];

    private readonly Game _game;
    private readonly HashSet<Structure> _found = [];
    private readonly Dictionary<(Unit, Structure), Notice> _notices = [];
    private readonly List<Fuse> _fuses = [];

    /// <summary>곧 이어서 터질 함정.</summary>
    /// <param name="Caught">같은 무리의 폭발에 이미 맞은 유닛들. 폭발이 겹쳐도 한 번만 맞는다</param>
    private readonly record struct Fuse(Structure Trap, double At, HashSet<Unit> Caught);

    internal Traps(Game game) => _game = game;

    /// <summary>그 정도로 눈에 띄는 것을 알아챘는지 정한다.</summary>
    /// <param name="roll">0 이상 100 미만</param>
    public static Notice Judge(double visibility, double roll)
    {
        var (_, exact, suspicious) = Table.First(row => visibility < row.Below);
        return roll < exact ? Notice.Exact : roll < exact + suspicious ? Notice.Suspicious : Notice.Missed;
    }

    /// <summary>그 유닛이 거기 함정이 있다는 것을 아는지. 던전의 유닛들은 아는 것을 함께 나눈다.</summary>
    public bool Knows(Unit unit, Structure trap) => unit.Side switch
    {
        Side.Human => unit.Mind!.Traps.Has(trap.Area.Corner),
        Side.Dungeon => IsFound(trap),
        _ => true,
    };

    /// <summary>던전이 아는 함정인지. 플레이어의 화면에도 이때만 보인다.</summary>
    public bool IsFound(Structure trap) => trap.Owner == Side.Dungeon || _found.Contains(trap);

    /// <summary>그 칸에 놓인, 그 유닛이 밟으면 움직일 함정. 함정은 주인의 적에게만 움직인다.</summary>
    private Structure? ThreatAt(Unit unit, Cell cell) =>
        _game.Dungeon.StructureAt(cell) is { Definition.IsTrap: true } trap && trap.Owner != unit.Side ? trap : null;

    /// <summary>그 칸에 알고 피할 함정이 있는지.</summary>
    internal bool IsKnownAt(Unit unit, Cell cell) => ThreatAt(unit, cell) is { } trap && Knows(unit, trap);

    internal bool IsKnownAt(Unit unit, CellRect body)
    {
        foreach (var cell in body.Cells())
        {
            if (IsKnownAt(unit, cell))
                return true;
        }
        return false;
    }

    /// <summary>둘러보다가 함정을 알아챈다. 눈에 처음 들어올 때와, 수상하게 여긴 것에 다가섰을 때만 정한다.</summary>
    internal void Detect(Unit unit)
    {
        foreach (var trap in _game.Dungeon.Structures)
        {
            if (!trap.Definition.IsTrap || trap.IsPlan || Knows(unit, trap) || trap.Room != unit.Room)
                continue;
            var key = (unit, trap);
            double sense = unit.Stats.Sense + (unit.Alert > 0.0 ? AlertSense : 0.0);
            bool inSight = trap.Area.Cells().Any(c => _game.Senses.CanSee(unit, c, Senses.RecognitionRange(sense) * unit.Alertness));
            bool judged = _notices.TryGetValue(key, out var before);
            if (!inSight)
            {
                if (judged && before != Notice.Suspicious)
                    _notices.Remove(key);
                continue;
            }
            bool again = judged && before == Notice.Suspicious && unit.Body.GapTo(trap.Area) <= SecondLook;
            if (judged && !again)
                continue;

            double visibility = trap.Definition.Trap!.Visibility + sense + (again ? AlertSense : 0.0) + Attention(unit);
            var notice = Judge(visibility, _game.Dice.Next() * 100.0);
            _notices[key] = again && notice == Notice.Suspicious ? Notice.Missed : notice;
            if (notice == Notice.Exact)
                Discover(unit, trap);
        }
    }

    /// <summary>정신이 맑을수록 잘 알아챈다.</summary>
    private static double Attention(Unit unit) => !unit.IsHuman ? 0.0 : unit.Mood switch
    {
        MoraleStage.Thrilled => 10.0,
        MoraleStage.Calm => 5.0,
        MoraleStage.Tense => -5.0,
        MoraleStage.Fear => -15.0,
        MoraleStage.Panic => -30.0,
        _ => 0.0,
    };

    private void Discover(Unit unit, Structure trap)
    {
        if (unit.Side == Side.Dungeon)
        {
            _found.Add(trap);
            return;
        }
        if (unit.Mind is not { } mind)
            return;
        Note(mind, trap);
        _game.Say(unit, SpeechTopic.TrapSpotted, trap.Name);
        foreach (var ally in _game.Units)
        {
            if (ally != unit && ally is { IsHuman: true, IsPresent: true } && _game.Senses.CanTell(unit, ally))
                Note(ally.Mind!, trap);
        }
    }

    private void Note(HumanMind mind, Structure trap)
    {
        foreach (var cell in trap.Area.Cells())
            mind.Traps.Note(cell, trap.Definition.Id, _game.Time);
    }

    /// <summary>한 걸음 내디뎠다. 밟은 칸에 함정이 있으면 움직인다.</summary>
    internal void OnStep(Unit unit)
    {
        foreach (var cell in unit.Body.Cells())
        {
            if (ThreatAt(unit, cell) is { } trap && IsReady(trap))
            {
                Spring(trap, unit);
                return;
            }
        }
    }

    private bool IsReady(Structure trap) =>
        trap is { IsBuilt: true, IsHalted: false, Rearm: <= 0.0 } && (trap.Owner != Side.Dungeon || _game.Core.LetsFacilitiesRun)
        && !_fuses.Any(f => f.Trap == trap);

    internal void Step(double dt)
    {
        foreach (var structure in _game.Dungeon.Structures)
        {
            if (structure.Definition.IsTrap && structure.Rearm > 0.0 && !structure.IsHalted && (structure.Owner != Side.Dungeon || _game.Core.LetsFacilitiesRun))
                structure.Rearm = Math.Max(0.0, structure.Rearm - dt);
        }
        for (int i = 0; i < _fuses.Count; i++)
        {
            var (trap, at, caught) = _fuses[i];
            if (_game.Time < at)
                continue;
            _fuses.RemoveAt(i--);
            _game.Senses.Noise(trap.Area.Corner, NoiseKind.Trap, null);
            _game.Emit(new TrapSprung(trap));
            Explode(trap, caught);
        }
    }

    /// <summary>풀다가 건드렸다. 움직일 수 있는 함정이면 그 사람이 걸린다.</summary>
    internal void Fumble(Structure trap, Unit unit)
    {
        if (IsReady(trap))
            Spring(trap, unit);
    }

    private void Spring(Structure trap, Unit victim)
    {
        var work = trap.Definition.Trap!;
        _game.Disarming.OnSprung(trap);
        trap.Rearm = work.Rearm;
        _game.Emit(new TrapSprung(trap));
        _game.Senses.Noise(trap.Area.Corner, NoiseKind.Trap, null);
        Reveal(trap, victim);
        switch (work.Kind)
        {
            case TrapKind.Bind:
                foreach (var unit in EnemiesOn(trap, trap.Area.Cells()).Union([victim]))
                    Hit(trap, unit, () => _game.Wounds.Afflict(unit, new StatusEffect(StatusKind.Caught, work.Seconds), unit));
                break;
            case TrapKind.Punch:
                Hit(trap, victim, () => _game.Footwork.Shove(victim, trap.Facing, work.Push));
                break;
            case TrapKind.Blast:
                Explode(trap, [], victim);
                break;
        }
    }

    private List<Unit> EnemiesOn(Structure trap, IEnumerable<Cell> cells) =>
        [.. _game.Dungeon.UnitsIn(cells).Where(u => u.Side != trap.Owner)];

    private void Hit(Structure trap, Unit unit, Action? then)
    {
        var work = trap.Definition.Trap!;
        if (unit.IsHuman)
            _game.Scouting.Record(ExperienceKind.TrapHit, trap.Definition.Id, unit, unit.At);
        if (work.Damage > 0.0 && _game.Wounds.HurtBy(unit, work.Damage))
            return;
        then?.Invoke();
    }

    /// <summary>
    /// 놓인 칸과 위아래·양옆 칸을 친다. 위아래나 양옆으로 맞닿은 같은 함정은 조금 뒤에 이어서 터진다.
    /// </summary>
    /// <param name="victim">건드린 유닛. 비스듬히 맞닿아 풀던 사람도 맞는다</param>
    private void Explode(Structure trap, HashSet<Unit> caught, Unit? victim = null)
    {
        if (!trap.IsBuilt || trap.IsPlan || _game.Dungeon.StructureAt(trap.Area.Corner) != trap)
            return;
        var cells = Cross(trap.Area).ToList();
        foreach (var other in _game.Dungeon.Structures)
        {
            if (other != trap && other.Definition == trap.Definition && other.Owner == trap.Owner && cells.Any(other.Area.Contains) && IsReady(other))
                _fuses.Add(new Fuse(other, _game.Time + FuseSeconds, caught));
        }
        var struck = EnemiesOn(trap, cells).Union(victim is null ? [] : [victim]).Where(caught.Add).ToList();
        _game.Facilities.Spend(trap);
        foreach (var unit in struck)
        {
            Reveal(trap, unit);
            Hit(trap, unit, null);
        }
    }

    private static IEnumerable<Cell> Cross(CellRect area) =>
        area.Grow(1).Cells().Where(c => (c.X >= area.X && c.X < area.Right) || (c.Y >= area.Y && c.Y < area.Bottom));

    /// <summary>함정이 움직이는 것을 본 이들은 거기 함정이 있다는 것을 알게 된다.</summary>
    private void Reveal(Structure trap, Unit victim)
    {
        foreach (var unit in _game.Units)
        {
            if (!unit.IsPresent || (unit != victim && !_game.Senses.CanSee(unit, trap.Area.Corner, Senses.SightRange(unit.Stats.Sense))))
                continue;
            if (unit.Side == Side.Dungeon)
                _found.Add(trap);
            else if (unit.Mind is { } mind)
                Note(mind, trap);
        }
    }

    /// <summary>죽거나 떠난 유닛에 대한 기억을 치운다.</summary>
    internal void Forget(Unit unit)
    {
        foreach (var key in _notices.Keys.Where(k => k.Item1 == unit).ToList())
            _notices.Remove(key);
    }
}
