using Grim.Core.World;

namespace Grim.Core.Units;

/// <summary>들리는 소리의 종류.</summary>
public enum NoiseKind
{
    /// <summary>죽으며 내는 소리</summary>
    Death,

    /// <summary>크게 다쳐 지르는 비명</summary>
    Cry,

    /// <summary>때리는 소리가 난 곳</summary>
    Blow,

    /// <summary>함정이 움직인 소리</summary>
    Trap,

    /// <summary>공격하는 소리</summary>
    Attack,

    /// <summary>발소리</summary>
    Step,
}

/// <summary>
/// 유닛이 보고 듣는 일. 거리와 각도는 기획 문서 '시야·인지범위 연산공식'과 '전파·소리 연산공식'을 따른다.
/// </summary>
public sealed class Senses
{
    private readonly Game _game;
    private readonly int[] _distance;
    private readonly int[] _stamp;
    private readonly Queue<Cell> _open = new();
    private int _flood;

    internal Senses(Game game)
    {
        _game = game;
        int cells = game.Dungeon.Width * game.Dungeon.Height;
        _distance = new int[cells];
        _stamp = new int[cells];
    }

    /// <summary>보이는 거리(칸).</summary>
    public static double SightRange(double sense) => 6.0 + Math.Floor(Math.Clamp(sense, 0.0, 100.0) / 20.0);

    /// <summary>지금 그 유닛에게 보이는 거리(칸). 탐색에 익숙한 인류는 싸우지 않을 때 더 멀리 본다.</summary>
    public static double SightOf(Unit unit) =>
        (SightRange(unit.Stats.Sense) + (unit is { Mind: { } mind, Target: null } ? mind.Briefing.Perks.Sight : 0.0)) * unit.Alertness;

    /// <summary>무엇인지 알아볼 수 있는 거리(칸).</summary>
    public static double RecognitionRange(double sense) => 4.0 + Math.Floor(Math.Clamp(sense, 0.0, 100.0) / 20.0);

    /// <summary>말이 전해지는 거리(칸).</summary>
    private static double TalkRange(double leadership) => Math.Min(7.0, 3.0 + Math.Floor(leadership / 25.0));

    /// <summary>눈에 들어오는 부채꼴의 절반 각도.</summary>
    private const float HalfView = MathF.PI / 3f;

    /// <summary>소리가 난 쪽을 이만큼 바라본다(초). 기획 문서의 값이다.</summary>
    private const double ListenSeconds = 2.0;

    /// <summary>눈에서 벗어난 적도 이만큼은 어디로 가는지 안다(초). 돌아가는 길에 등을 돌릴 때마다 놓친 듯이 굴지 않게 한다.</summary>
    private const double KeepTrackSeconds = 1.0;

    private static int Range(NoiseKind kind) => kind switch
    {
        NoiseKind.Death => 7,
        NoiseKind.Cry => 6,
        NoiseKind.Blow or NoiseKind.Trap => 5,
        NoiseKind.Attack => 3,
        _ => 2,
    };

    private static int Rank(NoiseKind kind) => kind switch
    {
        NoiseKind.Death or NoiseKind.Cry => 1,
        NoiseKind.Blow => 2,
        NoiseKind.Trap => 3,
        NoiseKind.Attack => 4,
        _ => 5,
    };

    /// <summary>지금 그 유닛이 보이는지. 거리와 각도 안이고 사이가 트여 있어야 한다.</summary>
    public bool CanSee(Unit viewer, Unit target)
    {
        if (!viewer.IsPresent || !target.IsPresent || viewer.IsHelpless)
            return false;
        double range = SightOf(viewer);
        if (viewer.Body.GapTo(target.Body) > range)
            return false;
        foreach (var cell in target.Body.Cells())
        {
            if (CanSee(viewer, cell, range))
                return true;
        }
        return false;
    }

    /// <summary>그 칸이 보이는지.</summary>
    public bool CanSee(Unit viewer, Cell cell, double range)
    {
        var to = cell.Center - viewer.Eye.Center;
        float distance = to.Length();
        if (distance > range)
            return false;
        // 방어 건물은 사방을 본다. 제가 선 칸은 각도를 따질 것이 없다.
        if (distance > 0.5f && !viewer.Definition.Structure
            && Facings.AngleBetween(MathF.Atan2(to.Y, to.X), viewer.Facing.Angle()) > HalfView)
            return false;
        return _game.Dungeon.HasSight(viewer.Eye, cell);
    }

    /// <summary>그 자리에서 벌어진 일을 볼 수 있는지.</summary>
    internal bool CanWitness(Unit viewer, Cell at) => CanSee(viewer, at, SightRange(viewer.Stats.Sense));

    /// <summary>적들을 둘러보고 아는 것을 새로 고친다.</summary>
    internal void Look(Unit unit)
    {
        var known = unit.Awareness;
        foreach (var other in _game.Units)
        {
            if (!other.IsEnemyOf(unit))
                continue;
            if (other.IsTargetable && CanSee(unit, other))
            {
                if (known.Note(other, other.At, _game.Time, inSight: true))
                    Spot(unit, other);
            }
            else if (known.Enemies.TryGetValue(other, out var sighting))
            {
                sighting.InSight = false;
                if (!other.IsPresent || _game.Time - sighting.Time > _game.Tuning.Sight.MemorySeconds)
                    known.Forget(other);
                else if (IsTracked(sighting))
                    sighting.Cell = other.At;
            }
        }
        if (known.Heard is { } heard && _game.Time - heard.Time > _game.Tuning.Sight.NoiseSeconds)
            known.Heard = null;
    }

    /// <summary>적을 처음 알아보았다. 바로 다시 생각하고, 인류는 가까운 동료에게 알린다.</summary>
    private void Spot(Unit unit, Unit enemy)
    {
        unit.Think = 0.0;
        if (unit.Mind is { } mind)
            _game.Scouting.OnSpotted(unit, mind, enemy);
    }

    /// <summary>적에게 맞았다. 어디서 왔는지는 안다. 보이지 않는 곳이면 마지막으로 본 자리로만 기억한다.</summary>
    internal void FeelBlow(Unit target, Unit? attacker)
    {
        if (attacker is null || !attacker.IsAlive || !attacker.IsEnemyOf(target))
            return;
        bool seen = CanSee(target, attacker);
        if (target.Awareness.Note(attacker, attacker.At, _game.Time, seen))
            Spot(target, attacker);
        if (!seen && target is { Cast: null, Target: null } && !target.Walk.IsMoving)
            target.Face(attacker.Position);
    }

    /// <summary>어디 있는지 아는 적인지. 보고 있거나 방금까지 보던 적이다.</summary>
    internal bool IsTracked(Sighting sighting) => sighting.InSight || _game.Time - sighting.Time < KeepTrackSeconds;

    /// <summary>계단을 건너 다른 층으로 갔다. 남은 적들은 그를 더 찾지 않고, 그도 두고 온 적들을 잊는다.</summary>
    internal void LoseTrack(Unit gone)
    {
        gone.Awareness.Clear();
        foreach (var unit in _game.Units)
            unit.Awareness.Forget(gone);
    }

    /// <summary>소리를 낸다. 벽과 닫힌 문을 돌아 닿는 곳까지 들린다.</summary>
    /// <param name="source">소리의 주인. 아군의 발소리와, 함께 온 동료가 무언가를 부수는 소리에는 신경 쓰지 않는다</param>
    internal void Noise(Cell at, NoiseKind kind, Unit? source)
    {
        int farthest = Range(kind) + 4 + _game.Tuning.Sight.MonsterHearing;
        Flood(at, farthest);
        foreach (var unit in _game.Units)
        {
            if (unit == source || !unit.IsPresent || (kind == NoiseKind.Step && source?.IsEnemyOf(unit) != true)
                || (source is { Mind: { } mind, Target: null } && unit.Mind?.Squad == mind.Squad && kind == NoiseKind.Blow))
                continue;
            int index = _game.Dungeon.Index(unit.Eye);
            if (_stamp[index] != _flood)
                continue;
            int range = Range(kind) + (int)(Math.Min(100.0, unit.Stats.Sense) / 25.0)
                + (unit.IsHuman ? 0 : _game.Tuning.Sight.MonsterHearing);
            if (_distance[index] > range)
                continue;
            // 더 급한 소리에만 마음을 바꾼다. 한쪽을 바라보는 동안에도 그렇다.
            if ((unit.Awareness.Heard is { } heard && Rank(heard.Kind) <= Rank(kind) && _game.Time - heard.Time <= _game.Tuning.Sight.NoiseSeconds)
                || (_game.Time < unit.ListensUntil && Rank(unit.ListensTo) <= Rank(kind)))
                continue;
            unit.Awareness.Heard = new HeardNoise(at, _game.Time, kind);
        }
    }

    /// <summary>
    /// 들은 소리를 확인한다. 같은 방에서 난 싸움 소리인데 그 자리가 눈에 들어오지 않으면 알아볼 만큼 다가가고, 아니면 선 자리에서 그쪽을 잠시 바라본다.
    /// </summary>
    /// <param name="stays">숨어 있는 동안에는 다가가지 않고 바라보기만 한다</param>
    /// <returns>확인하는 동안 참</returns>
    internal bool Listen(Unit unit, bool stays = false)
    {
        if (unit.Awareness.Heard is not { } heard)
            return _game.Time < unit.ListensUntil;
        unit.Intent = Intent.Listen;
        // 발소리는 어느 쪽인지만 알려 준다.
        if (!stays && heard.Kind != NoiseKind.Step && _game.Dungeon.RoomAt(heard.Cell) == unit.Room)
        {
            var goal = new PathGoal(heard.Cell.ToRect(), 0, (int)RecognitionRange(unit.Stats.Sense), Opening.Sight);
            if (!_game.Movement.IsAt(unit, goal) && _game.Movement.Go(unit, goal, new WalkRules(unit.Room)))
                return true;
        }
        _game.Movement.Stop(unit);
        if (unit.Walk.IsStepping)
            return true;
        unit.Awareness.Heard = null;
        unit.Face(heard.Cell.Center);
        unit.ListensUntil = unit.NextStroll = _game.Time + ListenSeconds;
        unit.ListensTo = heard.Kind;
        return true;
    }

    /// <summary>말이 닿는 곳에 있는지. 열린 문을 지나는 길이 거리 안이면 된다.</summary>
    internal bool CanTell(Unit speaker, Unit listener)
    {
        double range = TalkRange(speaker.Stats.Leadership) + (speaker is { Mind: { } mind, Target: null } ? mind.Briefing.Perks.Talk : 0.0);
        if (speaker.Body.GapTo(listener.Body) > range)
            return false;
        if (_game.Dungeon.HasSight(speaker.Eye, listener.Eye))
            return true;
        Flood(speaker.Eye, (int)range);
        return _stamp[_game.Dungeon.Index(listener.Eye)] == _flood;
    }

    private void Flood(Cell start, int range)
    {
        _flood++;
        _open.Clear();
        Reach(start, 0);
        while (_open.TryDequeue(out var cell))
        {
            int next = _distance[_game.Dungeon.Index(cell)] + 1;
            if (next > range)
                continue;
            foreach (var side in Facings.All)
            {
                var beside = cell + side.Step();
                if (_game.Dungeon.Contains(beside) && _stamp[_game.Dungeon.Index(beside)] != _flood && !_game.Dungeon.BlocksSight(beside))
                    Reach(beside, next);
            }
        }
    }

    private void Reach(Cell cell, int distance)
    {
        int index = _game.Dungeon.Index(cell);
        _stamp[index] = _flood;
        _distance[index] = distance;
        _open.Enqueue(cell);
    }
}
