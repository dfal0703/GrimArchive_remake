using Grim.Core.Combat;
using Grim.Core.Dev;
using Grim.Core.Economy;
using Grim.Core.Humans;
using Grim.Core.Monsters;
using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Core;

/// <summary>한 판이 어떻게 되었는지.</summary>
public enum Outcome
{
    /// <summary>1층 코어를 완전히 활성화했다. 이번 판의 목표이고, 원하면 이어서 지킬 수 있다</summary>
    Awakened,

    /// <summary>유닛이 하나도 남지 않았고 새로 만들 수도 없다</summary>
    Annihilated,

    /// <summary>인류가 부서진 코어에 장치를 결합해 던전을 빼앗겼다</summary>
    Captured,
}

/// <summary>
/// 던전 한 판. 플레이어의 명령을 받고 시간을 한 스텝씩 흘려보내며, 일어난 일을 이벤트로 알린다.
/// 같은 씨앗에 같은 명령을 같은 때 넣으면 늘 똑같이 흘러간다.
/// </summary>
public sealed class Game
{
    /// <summary>한 스텝의 길이(초).</summary>
    public const double StepSeconds = 1.0 / 60.0;

    /// <summary>유닛이 다시 생각하는 간격(초).</summary>
    internal const double ThinkInterval = 0.1;

    /// <summary>둘러보는 간격(초).</summary>
    private const double LookInterval = 0.2;

    private readonly List<GameEvent> _events = [];
    private readonly Orders _orders;
    private readonly MonsterBrain _monsters;
    private readonly HumanBrain _people;
    private int _nextId = 1;

    public Game(GameData data, ulong seed)
    {
        Data = data;
        Seed = seed;
        Dice = new Dice(seed);
        Dungeon = new Dungeon(data.Floor, data.Tuning.Building.DoorHealth);
        Passage = new Passage(Dungeon);
        Units = new Roster(this);
        Goods = new Goods(this);
        Facilities = new Facilities(this);
        Routes = new Routes(this);
        Movement = new Movement(this);
        Senses = new Senses(this);
        Fighting = new Fighting(this);
        Wounds = new Wounds(this);
        Footwork = new Footwork(this);
        Tactics = new Tactics(this);
        Treasury = new Treasury(new Cost(data.Tuning.Economy.Energy, data.Tuning.Economy.Shards));
        Industry = new Industry(this);
        Construction = new Construction(this);
        Hauling = new Hauling(this);
        Laboratory = new Laboratory(this);
        Population = new Population(this);
        Territory = new Territory(this);
        Traps = new Traps(this);
        Demolition = new Demolition(this);
        Archive = new HumanArchive(Dungeon, Tuning.Humans.LearningScale);
        Nerve = new Nerve(this);
        Scouting = new Scouting(this);
        Errands = new Errands(this);
        Disarming = new Disarming(this);
        Succession = new Succession(this);
        Expeditions = new Expeditions(this);
        Invasions = new Invasions(this);
        Debug = new DebugTools(this);
        _orders = new Orders(this);
        _monsters = new MonsterBrain(this);
        _people = new HumanBrain(this);

        Furnish();
        Core = new DungeonCore(this, Dungeon.Structures.Single(s => s.Definition.Kind == StructureKind.Core));
        Populate();
        // 처음부터 아군만 있는 방은 확보한 채 시작한다.
        foreach (var unit in Units.Where(u => u.Side == Side.Dungeon).ToList())
        {
            unit.Room.Entered = true;
            if (!unit.Room.IsCleared && Territory.IsEmptyOfEnemies(unit.Room))
                Territory.Clear(unit.Room);
        }
        Territory.Light();
        _events.Clear();
    }

    public GameData Data { get; }
    public Tuning Tuning => Data.Tuning;
    public ulong Seed { get; }
    internal Dice Dice { get; }

    /// <summary>시작하고 흐른 시간(초).</summary>
    public double Time => Steps * StepSeconds;

    /// <summary>시작하고 돌린 스텝 수.</summary>
    public int Steps { get; private set; }

    public Dungeon Dungeon { get; }
    public Roster Units { get; }

    public Movement Movement { get; }
    public Senses Senses { get; }
    public Fighting Fighting { get; }
    public Demolition Demolition { get; }
    public Treasury Treasury { get; }
    public Industry Industry { get; }
    public Construction Construction { get; }
    public Hauling Hauling { get; }
    public Laboratory Laboratory { get; }
    public Population Population { get; }
    public Territory Territory { get; }
    public Traps Traps { get; }
    public Disarming Disarming { get; }
    public DungeonCore Core { get; }
    public HumanArchive Archive { get; }
    public Expeditions Expeditions { get; }
    public Invasions Invasions { get; }
    public DebugTools Debug { get; }
    internal Passage Passage { get; }
    internal Routes Routes { get; }
    internal Tactics Tactics { get; }
    internal Wounds Wounds { get; }
    internal Footwork Footwork { get; }
    internal Nerve Nerve { get; }
    internal Scouting Scouting { get; }
    internal Errands Errands { get; }
    internal Succession Succession { get; }
    internal Goods Goods { get; }
    internal Facilities Facilities { get; }

    /// <summary>져서 끝났으면 그 까닭. 코어를 깨운 뒤에도 게임은 이어지므로 이겼을 때는 채우지 않는다.</summary>
    public Outcome? Defeat { get; private set; }

    /// <summary>명령을 내린다. 받아들였으면 null, 아니면 그 까닭을 돌려준다.</summary>
    public Refusal? Do(Command command) => Defeat is null ? _orders.Do(command) : Refusal.NotAvailable;

    /// <summary>지난번에 가져간 뒤로 일어난 일들. 가져가면 비워진다.</summary>
    public IReadOnlyList<GameEvent> TakeEvents()
    {
        if (_events.Count == 0)
            return [];
        var taken = _events.ToArray();
        _events.Clear();
        return taken;
    }

    internal void Emit(GameEvent happened) => _events.Add(happened);

    internal void Say(Unit speaker, SpeechTopic topic, string? subject = null) => Emit(new Said(speaker, topic, subject));

    /// <summary>시간을 한 스텝 흘려보낸다.</summary>
    public void Step()
    {
        if (Defeat is not null)
            return;
        const double dt = StepSeconds;
        Steps++;
        Fighting.Step(dt);
        // 스텝 도중에 유닛이 늘 수 있어서 번호로 돈다.
        for (int i = 0; i < Units.Count; i++)
            StepBody(Units[i], dt);
        Expeditions.Step(dt);
        for (int i = 0; i < Units.Count; i++)
            StepMind(Units[i], dt);
        Construction.Step(dt);
        Industry.Step(dt);
        Laboratory.Step(dt);
        Traps.Step(dt);
        Invasions.Step(dt);
        Territory.Step(dt);
        if (Units.Bury())
            Judge();
    }

    /// <summary>지금 모습을 줄인 값. 같은 씨앗과 같은 명령으로 돌린 두 판이라면 같다.</summary>
    public ulong Digest()
    {
        ulong hash = 14695981039346656037UL;
        void Add(ulong value) => hash = (hash ^ value) * 1099511628211UL;
        void AddNumber(double value) => Add((ulong)BitConverter.DoubleToInt64Bits(value));

        Add((ulong)Steps);
        Add(Dice.State);
        AddNumber(Treasury.Stock.Energy);
        AddNumber(Treasury.Stock.Shards);
        foreach (var unit in Units)
        {
            Add((ulong)unit.Id);
            Add((ulong)Dungeon.Index(unit.At));
            AddNumber(unit.Health);
            AddNumber(unit.Mana);
            AddNumber(unit.Morale);
        }
        foreach (var structure in Dungeon.Structures)
        {
            Add((ulong)structure.Id);
            AddNumber(structure.Health);
        }
        Add((ulong)Dungeon.Items.Count);
        return hash;
    }

    private void StepBody(Unit unit, double dt)
    {
        if (!unit.IsAlive)
            return;
        if (unit.Lifetime is { } left && (unit.Lifetime = left - dt) <= 0.0)
        {
            Units.Vanish(unit);
            return;
        }
        Movement.Step(unit, dt);
        // 걷다가 함정을 밟고 죽었을 수 있다. 죽은 몸이 다시 낫지 않게 여기서 멈춘다.
        if (!unit.IsAlive)
            return;
        unit.Alert = Math.Max(0.0, unit.Alert - dt);
        double pace = unit.Mind?.Squad.Stage == SquadStage.Rest ? 2.0 : 1.0;
        unit.Health = Math.Min(unit.Base.MaxHealth, unit.Health + unit.Base.Regeneration * pace * dt);
        unit.Mana = Math.Min(unit.Base.MaxMana, unit.Mana + dt);
        // 한 싸움이 끝나면, 싸움마다 한 번 쓰는 기술을 다시 쓸 수 있다.
        if (unit.Spent.Count > 0 && Time - unit.LastFought > Tuning.Combat.CalmAfter)
            unit.Spent.Clear();
        if (unit.IsHuman)
            Nerve.Step(unit, dt);
    }

    private void StepMind(Unit unit, double dt)
    {
        if (!unit.IsAlive)
            return;
        unit.Look -= dt;
        if (unit.Look <= 0.0)
        {
            unit.Look += LookInterval;
            if (unit.IsPresent && !unit.IsHelpless)
            {
                Senses.Look(unit);
                if (unit.Mind is { } mind)
                    Scouting.LookAround(unit, mind);
                Traps.Detect(unit);
            }
        }
        unit.Think -= dt;
        if (unit.Think > 0.0)
            return;
        unit.Think += ThinkInterval;
        if (unit.IsHuman)
            _people.Think(unit, ThinkInterval);
        else
            _monsters.Think(unit, ThinkInterval);
    }

    internal int NextId() => _nextId++;

    /// <summary>층에 처음부터 있는 시설들을 놓는다. 방을 확보하기 전에는 모두 야생의 것이다.</summary>
    private void Furnish()
    {
        foreach (var placement in Data.Floor.Structures)
        {
            var definition = Data.Structure(placement.Structure);
            var area = Construction.AreaOf(definition, placement.At, placement.Facing);
            Facilities.RaiseTurret(Facilities.Create(definition, area, placement.Facing, Dungeon.RoomAt(placement.At)!, Side.Wild));
        }
    }

    /// <summary>층에 처음부터 있는 유닛들을 세운다. 야생의 시설은 다음 유닛을 만들고 있다.</summary>
    private void Populate()
    {
        foreach (var placement in Data.Floor.Units)
        {
            var unit = Units.Spawn(Data.Unit(placement.Unit), placement.Side, placement.At, placement.Facing);
            if (placement.Side == Side.Wild)
                unit.Home = new Post(placement.At, placement.Facing);
            else
                Industry.Unlock(unit.Definition);
        }
        foreach (var production in Data.Floor.WildProductions)
        {
            var place = Data.Floor.Structures.First(s => s.Id == production.Structure).At;
            var line = Dungeon.StructureAt(place)!.Line!;
            line.Current = Data.Unit(production.Unit);
            line.Seconds = production.Seconds;
        }
    }

    /// <summary>유닛이 모두 사라졌고 새로 만들 길도 없으면 진다. 분해해 둔 생산 시설은 다시 세울 유닛이 없으면 돌지 못한다.</summary>
    private void Judge()
    {
        if (Units.Any(u => u.Side == Side.Dungeon && !u.Definition.Structure) || CanStillProduce())
            return;
        Lose(Outcome.Annihilated);
    }

    private bool CanStillProduce() => Core.LetsFacilitiesRun && Dungeon.Structures.Any(s =>
        s is { Owner: Side.Dungeon, IsBuilt: true, Line: { } line, Move: null or { Stage: MoveStage.TakingApart } }
        && (line.Current is not null || line.Orders.Count > 0 || Industry.UnlockedUnits.Any(u => Treasury.CanAfford(Industry.CostOf(u)))));

    internal void Lose(Outcome outcome)
    {
        if (Defeat is not null)
            return;
        Defeat = outcome;
        Emit(new GameFinished(outcome));
    }
}
