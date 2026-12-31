namespace Grim.Core.Humans;

/// <summary>
/// 되풀이해 오는 침공. 한 번이 끝나고 정해진 시간이 지나야 다음이 온다. 처음 몇 번은 정해진 사람들이, 그 뒤로는 기록을 보고 짠 파티들이 온다.
/// </summary>
public sealed class Invasions
{
    private readonly Game _game;
    private readonly Muster _muster;
    private List<PartyPlan>? _next;
    private List<Party>? _waiting;
    private List<Party> _raiding = [];
    private double _raidedAt;
    private int? _occupyWave;

    internal Invasions(Game game)
    {
        _game = game;
        _muster = new Muster(game);
        Countdown = Plan.FirstDelay;
        Span = Plan.Interval;
    }

    private InvasionPlan Plan => _game.Data.Invasions;

    /// <summary>지금까지 온 침공의 수.</summary>
    public int Arrived { get; private set; }

    /// <summary>와 있는 침공이 아직 끝나지 않았는지. 그동안은 다음 침공까지의 시간이 흐르지 않는다.</summary>
    public bool IsUnderWay { get; private set; }

    /// <summary>와 있는 침공의 파티들. 끝난 뒤에는 마지막 침공의 파티들이 남아 있다.</summary>
    public IReadOnlyList<Party> Raiding => _raiding;

    /// <summary>다음 침공의 파티들이 던전 입구에 와서 때를 기다리는지.</summary>
    public bool IsAtTheGate => _waiting is not null && _waiting.Any(p => !p.Plan.SkipsHall);

    /// <summary>다음 침공이 1층으로 내려오기 시작할 때까지 남은 시간(초).</summary>
    public double Countdown { get; private set; }

    /// <summary>이번에 기다리는 시간 전체(초). 화면의 게이지에 쓴다.</summary>
    public double Span { get; private set; }

    /// <summary>다음 침공에 올 파티들. 떠날 때가 가까워지기 전에는 비어 있다.</summary>
    public IReadOnlyList<PartyPlan> Next => _next ?? [];

    /// <summary>다음 침공에 걸어 둔 방해.</summary>
    public HumanInsight? Disruption { get; private set; }

    internal void Step(double dt)
    {
        if (IsUnderWay)
        {
            if (_game.Time - _raidedAt < Plan.Longest && _raiding.Any(p => p.IsRaiding))
                return;
            IsUnderWay = false;
            _game.Emit(new InvasionEnded(Arrived));
        }
        Countdown -= dt;
        if (_next is null && Countdown <= _game.Tuning.Humans.MusterSeconds)
            _next = Prepare(Arrived + 1);
        if (_waiting is null && Countdown <= _game.Tuning.Humans.HallSeconds)
            Assemble();
        if (Countdown <= 0.0)
            Launch();
    }

    private List<PartyPlan> Prepare(int wave)
    {
        if (wave <= Plan.Opening.Count)
            return [_muster.Fixed(Plan.Opening[wave - 1])];
        double danger = _game.Archive.DungeonDanger;
        var plans = new List<PartyPlan>();
        if (_occupyWave is { } occupying && wave >= occupying)
        {
            _occupyWave = null;
            plans.Add(_muster.Fixed(Plan.Occupiers));
        }
        for (int count = _muster.CountParties(danger); plans.Count < count;)
            plans.Add(_muster.Compose(danger));
        return plans;
    }

    /// <summary>파티들이 던전 입구에 모여 침공할 때를 기다린다.</summary>
    private void Assemble()
    {
        _waiting = [.. _next!.Select((plan, i) => _game.Expeditions.Send(plan, Arrived + 1, i))];
        if (_waiting.Any(p => !p.Plan.SkipsHall))
            _game.Emit(new InvasionGathered(Arrived + 1, _waiting));
    }

    /// <summary>기다리던 파티들을 차례로 내려보낸다. 걸어 둔 방해는 이때 듣는다.</summary>
    private void Launch()
    {
        var tuning = _game.Tuning.Humans;
        Arrived++;
        double health = Disruption == HumanInsight.WeakenRaid ? 1.0 - tuning.WeakenRatio : 1.0;
        double morale = Disruption == HumanInsight.UnsettleRaid ? tuning.Morale - 200.0 * tuning.WeakenRatio : tuning.Morale;
        var parties = _waiting!;
        for (int i = 0; i < parties.Count; i++)
            _game.Expeditions.Launch(parties[i], _game.Time + i * tuning.PartyGap, health, Math.Max(-60.0, morale));
        _raiding = parties;
        _raidedAt = _game.Time;
        IsUnderWay = true;
        _waiting = null;
        _next = null;
        Disruption = null;
        Countdown += Plan.Interval;
        Span = Plan.Interval;
        _game.Emit(new InvasionArrived(Arrived, parties));
    }

    /// <summary>코어의 잔해가 던전 밖으로 나갔다. 인류는 장치를 만들어 몇 번 뒤의 침공에 가져온다.</summary>
    internal void NoteShardTaken() => _occupyWave = Arrived + Plan.OccupyAfter;

    /// <summary>와 있는 침공이 끝나기를 기다리지 않고 다음 침공을 곧바로 부른다.</summary>
    internal void Hurry()
    {
        _raidedAt = double.NegativeInfinity;
        Countdown = 0.0;
    }

    /// <summary>침공의 차례와 상관없이 점령 파티 하나를 계단 앞에 세워 바로 내려보낸다.</summary>
    internal void SendOccupiers()
    {
        var party = _game.Expeditions.Send(_muster.Fixed(Plan.Occupiers) with { SkipsHall = true }, Arrived, line: 0);
        _game.Expeditions.Launch(party, _game.Time, 1.0, _game.Tuning.Humans.Morale);
    }

    /// <summary>그 방법으로 지금 방해할 수 없는 까닭.</summary>
    public Refusal? CheckDisrupt(HumanInsight way)
    {
        if (way is not (HumanInsight.DelayRaid or HumanInsight.WeakenRaid or HumanInsight.UnsettleRaid))
            return Refusal.NotAvailable;
        if (!_game.Laboratory.Has(way))
            return Refusal.NeedsResearch;
        return Disruption is null ? null : Refusal.AlreadyWorking;
    }

    internal Refusal? Disrupt(HumanInsight way)
    {
        if (CheckDisrupt(way) is { } refusal)
            return refusal;
        Disruption = way;
        if (way == HumanInsight.DelayRaid)
        {
            Countdown += _game.Tuning.Humans.DelaySeconds;
            Span += _game.Tuning.Humans.DelaySeconds;
        }
        return null;
    }
}
