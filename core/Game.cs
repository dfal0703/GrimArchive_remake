using System.Numerics;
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

    private readonly List<Unit> _units = [];
    private readonly List<GameEvent> _events = [];
    private readonly Orders _orders;
    private readonly MonsterBrain _monsters;
    private readonly HumanBrain _people;
    private int _nextId = 1;
    private long _incident;
    private bool _hasLosses;

    public Game(GameData data, ulong seed)
    {
        Data = data;
        Seed = seed;
        Dice = new Dice(seed);
        Dungeon = new Dungeon(data.Floor, data.Tuning.Building.DoorHealth);
        Movement = new Movement(this);
        Senses = new Senses(this);
        Fighting = new Fighting(this);
        Tactics = new Tactics(this);
        Treasury = new Treasury(new Cost(data.Tuning.Economy.Energy, data.Tuning.Economy.Shards));
        Industry = new Industry(this);
        Construction = new Construction(this);
        Laboratory = new Laboratory(this);
        Population = new Population(this);
        Territory = new Territory(this);
        Traps = new Traps(this);
        Demolition = new Demolition(this);
        Archive = new HumanArchive(Dungeon, Tuning.Humans.LearningScale);
        Nerve = new Nerve(this);
        Expeditions = new Expeditions(this);
        Invasions = new Invasions(this);
        Debug = new DebugTools(this);
        _orders = new Orders(this);
        _monsters = new MonsterBrain(this);
        _people = new HumanBrain(this);

        var named = new Dictionary<string, Structure>();
        foreach (var placement in data.Floor.Structures)
        {
            var definition = data.Structure(placement.Structure);
            var room = Dungeon.RoomAt(placement.At)!;
            var structure = CreateStructure(definition, Construction.AreaOf(definition, placement.At, placement.Facing), placement.Facing, room, Side.Wild);
            RaiseTurret(structure);
            if (placement.Id is { } id)
                named[id] = structure;
        }
        Core = new DungeonCore(this, Dungeon.Structures.Single(s => s.Definition.Kind == StructureKind.Core));
        foreach (var placement in data.Floor.Units)
        {
            var unit = Spawn(data.Unit(placement.Unit), placement.Side, placement.At, placement.Facing);
            if (placement.Side == Side.Wild)
                unit.Home = new Post(placement.At, placement.Facing);
            else
                Industry.Unlock(unit.Definition);
        }
        foreach (var production in data.Floor.WildProductions)
        {
            var line = named[production.Structure].Line!;
            line.Current = data.Unit(production.Unit);
            line.Seconds = production.Seconds;
        }
        // 처음부터 아군만 있는 방은 확보한 채 시작한다.
        foreach (var unit in _units.Where(u => u.Side == Side.Dungeon).ToList())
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
    public IReadOnlyList<Unit> Units => _units;

    public Movement Movement { get; }
    public Senses Senses { get; }
    public Fighting Fighting { get; }
    public Tactics Tactics { get; }
    public Demolition Demolition { get; }
    public Treasury Treasury { get; }
    public Industry Industry { get; }
    public Construction Construction { get; }
    public Laboratory Laboratory { get; }
    public Population Population { get; }
    public Territory Territory { get; }
    public Traps Traps { get; }
    public DungeonCore Core { get; }
    public HumanArchive Archive { get; }
    public Expeditions Expeditions { get; }
    public Invasions Invasions { get; }
    public DebugTools Debug { get; }
    internal Nerve Nerve { get; }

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
        for (int i = 0; i < _units.Count; i++)
            StepBody(_units[i], dt);
        Expeditions.Step(dt);
        for (int i = 0; i < _units.Count; i++)
            StepMind(_units[i], dt);
        Construction.Step(dt);
        Industry.Step(dt);
        Laboratory.Step(dt);
        Traps.Step(dt);
        Invasions.Step(dt);
        Territory.Step(dt);
        if (_hasLosses)
        {
            _hasLosses = false;
            Bury();
            Judge();
        }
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
        foreach (var unit in _units)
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
            Vanish(unit);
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
                    _people.LookAround(unit, mind);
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

    // 유닛

    internal int NextId() => _nextId++;

    internal Unit Spawn(
        UnitDefinition definition, Side side, Cell at, Facing facing, Unit? summoner = null, double? lifetime = null, Structure? tower = null)
    {
        int id = NextId();
        var room = Dungeon.RoomAt(at) ?? throw new InvalidOperationException($"{at}은(는) 방 안이 아니다.");
        var unit = new Unit(id, definition, side, at, facing, room)
        {
            Summoner = summoner,
            Lifetime = lifetime,
            Tower = tower,
            // 한꺼번에 생각하지 않도록 조금씩 엇갈리게 한다.
            Think = id % 6 * StepSeconds,
            Look = id % 12 * StepSeconds,
        };
        _units.Add(unit);
        Refresh(unit);
        unit.Health = unit.Base.MaxHealth;
        unit.Mana = unit.Base.MaxMana;
        Dungeon.Occupy(unit.Body, unit);
        Emit(new Spawned(unit));
        Territory.OnEntered(unit, room);
        return unit;
    }

    public Unit? FindUnit(int id) => _units.FirstOrDefault(u => u.Id == id);

    /// <summary>능력치를 다시 계산한다. 연구를 마치거나 상태가 걸리고 풀릴 때 부른다.</summary>
    internal void Refresh(Unit unit)
    {
        var stats = UnitStats.Of(unit.Definition.Stats);
        if (unit.Side == Side.Dungeon)
            stats = Laboratory.Improve(unit.Definition, stats);
        if (unit.Tower is { IsUpgraded: true })
            stats = stats with { MaxHealth = stats.MaxHealth * Tuning.Building.UpgradeHealth, Attack = stats.Attack * Tuning.Economy.UpgradeOutput };
        stats = stats with { MaxHealth = stats.MaxHealth * unit.HealthScale };
        unit.Base = stats;
        unit.Health = Math.Min(unit.Health, stats.MaxHealth);

        if (unit.Status(StatusKind.Shock) is { } shock)
            stats = stats.Scaled(1.0 - shock.Value);
        double power = (1.0 + (unit.Status(StatusKind.AttackUp)?.Value ?? 0.0)) * (unit.IsHuman ? Morale.AttackScale(Morale.StageOf(unit.Morale)) : 1.0);
        if (unit.Load.Count > 0)
        {
            double speed = stats.MoveSpeed;
            stats = stats.Scaled(Tuning.Monsters.BurdenScale) with { MoveSpeed = speed };
        }
        unit.Stats = stats with
        {
            Attack = stats.Attack * power,
            Magic = stats.Magic * power,
            MoveSpeed = stats.MoveSpeed * (unit.Status(StatusKind.Slow)?.Value ?? 1.0),
        };
    }

    /// <summary>방을 확보해, 야생의 방어 건물이 던전의 것이 된다.</summary>
    internal void TakeOver(Unit unit)
    {
        unit.Side = Side.Dungeon;
        unit.Target = null;
        unit.Cast = null;
        unit.Awareness.Clear();
        foreach (var other in _units)
            other.Awareness.Forget(unit);
        Refresh(unit);
    }

    /// <summary>할 일 없이 서 있어 길을 비켜 줄 수 있는지.</summary>
    internal bool IsIdle(Unit unit) => unit is { Target: null, Cast: null } && !unit.Walk.IsMoving
        && unit.Intent.Kind is IntentKind.Idle or IntentKind.Guard or IntentKind.Alert or IntentKind.Listen or IntentKind.Rest or IntentKind.Rally;

    /// <summary>한 걸음을 마쳤거나, 밀리거나 뛰어 새 칸에 섰다.</summary>
    internal void OnArrived(Unit unit)
    {
        Senses.Noise(unit.Eye, NoiseKind.Step, unit);
        if (Dungeon.RoomAt(unit.At) is { } room && room != unit.Room)
        {
            unit.Room = room;
            Territory.OnEntered(unit, room);
        }
        Traps.OnStep(unit);
    }

    /// <summary>적을 처음 알아보았다.</summary>
    internal void OnSpotted(Unit unit, Unit other)
    {
        unit.Think = 0.0;
        if (unit.Mind is { } mind)
            _people.OnSpotted(unit, mind, other);
    }

    internal void OnHurt(Unit target, Unit? attacker)
    {
        if (attacker is null || !attacker.IsAlive || !attacker.IsEnemyOf(target))
            return;
        // 맞으면 어디서 왔는지는 안다. 보이지 않는 곳이면 마지막으로 본 자리로만 기억한다.
        bool seen = Senses.CanSee(target, attacker);
        if (target.Awareness.Note(attacker, attacker.At, Time, seen))
            OnSpotted(target, attacker);
        if (!seen && target is { Cast: null, Target: null } && !target.Walk.IsMoving)
            target.Facing = Facings.Of(attacker.Position - target.Position) ?? target.Facing;
    }

    internal void OnHumanHurt(Unit target, double damage, bool critical, Unit? attacker) => Nerve.OnHurt(target, damage, critical, attacker);

    internal void ShakeMorale(Unit unit, double loss) => Nerve.Shake(unit, loss);

    /// <summary>던전 안의 인류가 겪은 일을 저마다의 기억에 남긴다.</summary>
    /// <param name="direct">직접 겪은 사람</param>
    internal void Witness(ExperienceKind kind, string subject, Unit? direct, Cell at)
    {
        _incident++;
        foreach (var unit in _units)
        {
            if (unit.Mind is not { } mind || !unit.IsPresent)
                continue;
            if (unit == direct)
                mind.Note(new Experience(_incident, kind, subject, Humans.Witness.Direct));
            else if (Senses.CanSee(unit, at, Senses.SightRange(unit.Stats.Sense)))
                mind.Note(new Experience(_incident, kind, subject, Humans.Witness.Seen));
        }
    }

    /// <summary>한 사람이 혼자 알아낸 것을 그 사람의 기억에 남긴다. 동료에게는 말로 전해진다.</summary>
    internal void Learn(Unit unit, ExperienceKind kind, string subject) =>
        unit.Mind!.Note(new Experience(++_incident, kind, subject, Humans.Witness.Direct));

    /// <summary>한 번에 한 기를 불러낸다. 이미 정해진 수만큼 있거나 설 자리가 없으면 아무도 나오지 않는다.</summary>
    internal void Summon(Unit master, SummonEffect effect)
    {
        var definition = Data.Unit(effect.Unit);
        if (_units.Count(u => u.IsAlive && u.Summoner == master && u.Definition == definition) >= effect.Limit
            || NearestFree(master.At + master.Facing.Step(), definition.Size, master.Room) is not { } cell)
            return;
        var unit = Spawn(definition, master.Side, cell, master.Facing, master, effect.Seconds > 0.0 ? effect.Seconds : null);
        foreach (var (enemy, sighting) in master.Awareness.Enemies)
            unit.Awareness.Note(enemy, sighting.Cell, sighting.Time, sighting.InSight);
        Witness(ExperienceKind.SummonSeen, master.Definition.Id, null, master.At);
    }

    internal void Die(Unit unit, Unit? killer)
    {
        unit.Health = 0.0;
        unit.Cast = null;
        unit.ClearStatuses();
        Movement.Leave(unit);
        _hasLosses = true;
        Senses.Noise(unit.Eye, NoiseKind.Death, unit);
        PutDownLoad(unit);
        Emit(new Died(unit, killer));

        if (unit.Tower is { } tower)
        {
            Witness(ExperienceKind.TowerBroken, unit.Definition.Id, killer is { IsHuman: true } ? killer : null, unit.At);
            Collapse(tower);
        }
        else if (unit.Lifetime is null)
        {
            LeaveCorpse(unit);
        }
        if (unit.Side == Side.Wild && killer is null or { Side: Side.Dungeon })
            Industry.Unlock(unit.Definition);
        if (killer is { IsHuman: true })
            Expeditions.OnKill(killer, unit);
        if (unit.IsHuman)
            Expeditions.OnDeath(unit, killer);

        // 불러낸 이가 쓰러지면 인형들도 함께 사라진다.
        foreach (var doll in _units.Where(u => u.IsAlive && u.Summoner == unit).ToList())
            Vanish(doll);
        if (unit.Definition.Boss && unit.Side == Side.Wild)
            Emit(new IllusionLifted());
    }

    /// <summary>죽지 않고 던전에서 사라진다. 소환이 끝났거나 인류가 던전 밖으로 나갔다.</summary>
    internal void Vanish(Unit unit)
    {
        var at = unit.Position;
        Movement.Leave(unit);
        unit.Cast = null;
        unit.IsGone = true;
        _hasLosses = true;
        Emit(new Vanished(unit, at));
    }

    /// <summary>죽거나 떠난 유닛을 명단에서 지운다.</summary>
    private void Bury()
    {
        foreach (var unit in _units)
        {
            if (unit.IsAlive)
                continue;
            Traps.Forget(unit);
            foreach (var other in _units)
            {
                other.Awareness.Forget(unit);
                if (other.Target == unit)
                    other.Target = null;
            }
            unit.Inside?.Workplace?.Crew.Remove(unit);
        }
        _units.RemoveAll(u => !u.IsAlive);
    }

    /// <summary>유닛이 모두 사라졌고 새로 만들 길도 없으면 진다.</summary>
    private void Judge()
    {
        if (_units.Any(u => u.Side == Side.Dungeon && !u.Definition.Structure) || CanStillProduce())
            return;
        Lose(Outcome.Annihilated);
    }

    private bool CanStillProduce() => Core.LetsFacilitiesRun && Dungeon.Structures.Any(s =>
        s is { Owner: Side.Dungeon, IsBuilt: true, Line: { } line }
        && (line.Current is not null || line.Orders.Count > 0 || Industry.UnlockedUnits.Any(u => Treasury.CanAfford(Industry.CostOf(u)))));

    internal void Lose(Outcome outcome)
    {
        if (Defeat is not null)
            return;
        Defeat = outcome;
        Emit(new GameFinished(outcome));
    }

    // 자리

    /// <summary>방 안에서 그 칸에 가장 가까운, 몸이 들어갈 빈자리.</summary>
    /// <param name="avoid">비워 두어야 하는 자리</param>
    internal Cell? NearestFree(Cell near, CellSize size, Room room, CellRect? avoid = null) =>
        Nearest(near, size, room, body => avoid?.Overlaps(body) != true && Dungeon.IsFree(body));

    private static Cell? Nearest(Cell near, CellSize size, Room room, Func<CellRect, bool> fits)
    {
        Cell? best = null;
        float bestDistance = float.MaxValue;
        var center = new CellRect(near, size).Center;
        for (int y = room.Area.Y; y + size.Height <= room.Area.Bottom; y++)
        {
            for (int x = room.Area.X; x + size.Width <= room.Area.Right; x++)
            {
                var body = new CellRect(new Cell(x, y), size);
                float distance = Vector2.DistanceSquared(body.Center, center);
                if (distance < bestDistance && fits(body))
                    (best, bestDistance) = (body.Corner, distance);
            }
        }
        return best;
    }

    /// <summary>물건은 한 칸을 막으므로, 문이나 계단 앞이 아니고 방 안의 길이 끊기지 않는 칸에만 놓는다.</summary>
    private bool CanPutItem(Cell cell, Room room) =>
        !Dungeon.IsBlocked(cell) && Dungeon.StructureAt(cell) is null && (Dungeon.UnitAt(cell) is null)
        && !room.Gates.Any(g => g.Contains(cell)) && Dungeon.KeepsWay(room, new CellRect(cell.X, cell.Y, 1, 1));

    /// <summary>
    /// 그 유닛이 떨어뜨린 것이 놓일 곳. 몬스터는 던전 입구에 갈 수 없으므로, 거기서 떨어뜨린 것은 계단 아래에 놓아 거둘 수 있게 한다.
    /// </summary>
    private (Cell Near, Room Room) FootOf(Unit unit, Cell at)
    {
        if (!unit.Room.IsHall)
            return (at, unit.Room);
        var (room, stairs) = Dungeon.Entrance.Lower;
        return (new Cell(stairs.X + stairs.Width / 2, stairs.Y + stairs.Height / 2), room);
    }

    /// <summary>
    /// 물건을 그 칸 가까이에 놓는다. 물건이 방의 일정 몫을 차지했으면 가장 가까운 더미 위에 겹쳐 쌓아, 방이 메워지지 않게 한다.
    /// </summary>
    /// <returns>놓을 자리가 없었으면 거짓</returns>
    internal bool Drop(Item item, Cell near, Room room)
    {
        var size = new CellSize(1, 1);
        bool isCrowded = Dungeon.HeapsIn(room) >= room.Area.Size.Area * Tuning.Economy.HeapShare;
        var cell = isCrowded ? Nearest(near, size, room, body => Dungeon.ItemAt(body.Corner) is not null) : null;
        if ((cell ?? Nearest(near, size, room, body => CanPutItem(body.Corner, room))) is not { } spot)
            return false;
        Dungeon.Put(item, spot);
        return true;
    }

    /// <summary>들고 있던 것을 가까운 칸에 모두 내려놓는다. 놓을 자리가 없으면 계속 들고 있는다.</summary>
    internal bool PutDownLoad(Unit unit)
    {
        if (unit.Load.Count == 0)
            return true;
        var (near, room) = FootOf(unit, unit.At);
        for (int i = unit.Load.Count - 1; i >= 0; i--)
        {
            var item = unit.Load[i];
            if (!Drop(item, near, room))
                break;
            unit.Load.RemoveAt(i);
            Emit(new ItemMoved(item, unit, PickedUp: false));
        }
        Refresh(unit);
        return unit.Load.Count == 0;
    }

    internal void PickUp(Unit unit, Item item)
    {
        Dungeon.Take(item);
        item.ClaimedBy = null;
        unit.Load.Add(item);
        Refresh(unit);
        Emit(new ItemMoved(item, unit, PickedUp: true));
    }

    /// <summary>인류가 유물을 뜯어내 든다.</summary>
    internal void TakeRelic(Unit unit, Structure relic)
    {
        RemoveStructure(relic);
        Emit(new StructureLost(relic, Dismantled: false));
        var item = new Item(NextId(), ItemKind.Relic, 1.0);
        unit.Load.Add(item);
        Refresh(unit);
        Emit(new ItemMoved(item, unit, PickedUp: true));
    }

    /// <summary>유물을 제자리에 돌려놓는다. 그 자리가 막혔으면 바닥에 둔다.</summary>
    internal void ReturnRelic(Item relic, Unit unit)
    {
        var placement = Data.Floor.Structures.First(s => Data.Structure(s.Structure).Kind == StructureKind.Relic);
        var definition = Data.Structure(placement.Structure);
        var area = Construction.AreaOf(definition, placement.At, placement.Facing);
        if (Dungeon.IsFree(area) && Dungeon.StructureAt(placement.At) is null)
        {
            CreateStructure(definition, area, placement.Facing, Dungeon.RoomAt(placement.At)!, Side.Dungeon);
            Emit(new ItemMoved(relic, unit, PickedUp: false));
        }
        else
        {
            Drop(relic, unit.At, unit.Room);
        }
    }

    private void LeaveCorpse(Unit unit)
    {
        int portions = unit.IsHuman ? 1 : unit.Definition.Portions;
        var cells = unit.Body.Cells().ToList();
        for (int i = 0; i < portions; i++)
        {
            var (near, room) = FootOf(unit, cells[i % cells.Count]);
            Drop(new Item(NextId(), ItemKind.Corpse, Tuning.Humans.Capacity)
            {
                Of = unit.Definition,
                Side = unit.Side,
                Share = 1.0 / portions,
                Body = unit,
            }, near, room);
        }
    }

    // 시설

    internal Structure CreateStructure(StructureDefinition definition, CellRect area, Facing facing, Room room, Side owner)
    {
        var structure = new Structure(NextId(), definition, area, facing, room, owner)
        {
            Line = definition.Kind == StructureKind.Production ? new ProductionLine() : null,
            Workplace = definition switch
            {
                { Resource: { } resource } => new Workplace(resource.Workers),
                { Kind: StructureKind.Research } => new Workplace(1),
                _ => null,
            },
            Refinery = definition.Refinery is { } refinery ? new Refinery(refinery.Storage) : null,
        };
        Dungeon.Add(structure);
        return structure;
    }

    public Structure? FindStructure(int id) => Dungeon.Structures.FirstOrDefault(s => s.Id == id);

    internal void OnBuilt(Structure structure)
    {
        RaiseTurret(structure);
        Emit(new StructureBuilt(structure));
    }

    /// <summary>시설 안에서 일하던 유닛을 밖으로 내보낸다. 나올 자리가 없으면 거짓이다.</summary>
    internal bool ComeOut(Unit unit) => _monsters.ComeOut(unit);

    /// <summary>던전이 지금 거둘 수 있는 물건인지.</summary>
    internal bool CanCollect(Item item) => _monsters.CanCollect(item);

    private void RaiseTurret(Structure structure)
    {
        if (structure.Definition.Turret is { } id)
            structure.Turret = Spawn(Data.Unit(id), structure.Owner, structure.Area.Corner, structure.Facing, tower: structure);
    }

    /// <summary>아무 일도 없었던 듯 시설을 지운다. 짓지 않은 계획을 거두거나, 터진 함정을 치울 때다.</summary>
    internal void RemoveStructure(Structure structure)
    {
        Dungeon.Remove(structure);
    }

    /// <summary>한 번 쓰고 사라지는 함정을 치운다.</summary>
    internal void Forget(Structure trap)
    {
        RemoveStructure(trap);
        Emit(new StructureLost(trap, Dismantled: false));
    }

    /// <summary>플레이어가 허물었다. 만들던 유닛의 값은 돌려받는다.</summary>
    internal void Dismantle(Structure structure)
    {
        Close(structure, refund: true);
        if (structure.Turret is { } turret)
        {
            structure.Turret = null;
            Vanish(turret);
        }
        RemoveStructure(structure);
        Emit(new StructureLost(structure, Dismantled: true));
    }

    /// <summary>적의 손에 부서졌다. 비전투 시설이면 인류가 노리는 조각이 남는다.</summary>
    internal void Collapse(Structure structure)
    {
        Close(structure, refund: false);
        if (structure.Job is { Started: false } job)
            Treasury.Free(job.Cost);
        structure.Job = null;
        structure.Turret = null;
        RemoveStructure(structure);
        Emit(new StructureLost(structure, Dismantled: false));
        if (!structure.IsBuilt || structure.Definition.Kind is StructureKind.Trap or StructureKind.Wall or StructureKind.Relic)
            return;
        double load = structure.Definition.Size is { Width: >= 2, Height: >= 2 } ? 2.0 : 1.0;
        Drop(new Item(NextId(), ItemKind.Salvage, load) { From = structure.Definition }, structure.Area.Corner, structure.Room);
    }

    /// <summary>시설을 닫는다. 안에서 일하던 유닛은 나오고, 만들던 것과 보관하던 것은 치운다.</summary>
    private void Close(Structure structure, bool refund)
    {
        foreach (var worker in structure.Workplace?.Workers.ToList() ?? [])
            _monsters.ComeOut(worker);
        Industry.Abandon(structure, refund);
        Laboratory.Abandon(structure);
        structure.Refinery?.Bodies.Clear();
    }
}
