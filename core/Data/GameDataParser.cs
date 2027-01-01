using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Grim.Core.Data;

/// <summary>데이터 파일의 내용이 잘못됐을 때. 메시지에 파일과 이유를 담는다.</summary>
public sealed class GameDataException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>이름이 붙은 JSON 글. 파일을 읽는 일은 adapter가 한다.</summary>
public readonly record struct DataSource(string Name, string Json);

/// <summary>데이터 파일 한 벌.</summary>
public sealed record DataSources(
    DataSource Skills, DataSource Units, DataSource Structures, DataSource Floor, DataSource Invasions, DataSource Research, DataSource Tuning)
{
    /// <summary>파일 이름들. 확장자는 .json이다.</summary>
    public static readonly IReadOnlyList<string> Names = ["skills", "units", "structures", "floor", "invasions", "research", "tuning"];

    /// <param name="read">이름을 받아 그 파일의 글을 돌려준다</param>
    public static DataSources Read(Func<string, string> read)
    {
        DataSource Source(int i) => new($"{Names[i]}.json", read(Names[i]));
        return new(Source(0), Source(1), Source(2), Source(3), Source(4), Source(5), Source(6));
    }

    internal IEnumerable<DataSource> All => [Skills, Units, Structures, Floor, Invasions, Research, Tuning];
}

/// <summary>
/// JSON 데이터를 게임이 쓰는 정의로 바꾼다. 없는 id를 가리키거나, 이름을 잘못 쓰거나, 값이 이상하면
/// 게임을 시작할 때 바로 알린다.
/// </summary>
public static class GameDataParser
{
    private sealed record UnitData(
        string Id, string Name, Side Side, UnitRole Role, StatBlock Stats, UnitLook Look, IReadOnlyList<string> Skills,
        double Danger, CellSize? Size = null, IReadOnlyList<TraitDefinition>? Traits = null, ProductionCost? Production = null,
        HumanClass? Class = null, bool Boss = false, bool Structure = false, bool Strong = false, int Population = 1,
        CorpseValue? Corpse = null);

    private static readonly JsonSerializerOptions Options = CreateOptions();

    /// <summary>데이터 파일과 저장 파일이 함께 쓰는 읽기 규칙.</summary>
    internal static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            AllowOutOfOrderMetadataProperties = true,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            RespectNullableAnnotations = true,
            RespectRequiredConstructorParameters = true,
            Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
        };
        foreach (var converter in CellConverters.All)
            options.Converters.Add(converter);
        return options;
    }

    public static GameData Parse(DataSources sources)
    {
        var skills = Index(sources.Skills.Name, Read<List<SkillDefinition>>(sources.Skills), s => s.Id);
        foreach (var skill in skills.Values)
            Check(sources.Skills.Name, skill);

        var units = Index(
            sources.Units.Name, Read<List<UnitData>>(sources.Units).Select(u => ToUnit(sources.Units.Name, u, skills)), u => u.Id);
        foreach (var skill in skills.Values)
        {
            foreach (var summon in skill.Effects.OfType<SummonEffect>())
                Require(units.ContainsKey(summon.Unit), sources.Skills.Name, $"기술 '{skill.Id}'이(가) 부르는 유닛 '{summon.Unit}'이(가) 없다.");
        }

        var structures = Index(sources.Structures.Name, Read<List<StructureDefinition>>(sources.Structures), s => s.Id);
        foreach (var structure in structures.Values)
            Check(sources.Structures.Name, structure, units);

        var floor = Read<FloorDefinition>(sources.Floor);
        Check(sources.Floor.Name, floor, units, structures);

        var invasions = Read<InvasionPlan>(sources.Invasions);
        Check(sources.Invasions.Name, invasions, units);

        var research = Index(sources.Research.Name, Read<List<ResearchDefinition>>(sources.Research), r => r.Id);
        foreach (var entry in research.Values)
            Check(sources.Research.Name, entry, research, units, structures);

        var tuning = Read<Tuning>(sources.Tuning);
        Check(sources.Tuning.Name, tuning);
        return new GameData(units, structures, research, floor, invasions, tuning, Stamp(sources));
    }

    private static UnitDefinition ToUnit(string file, UnitData data, IReadOnlyDictionary<string, SkillDefinition> skills)
    {
        string where = $"유닛 '{data.Id}'";
        Require(data.Stats.Health > 0.0, file, $"{where}: health는 0보다 커야 한다.");
        Require(data.Stats.MoveSpeed > 0.0 || data.Structure, file, $"{where}: 방어 건물이 아니면 moveSpeed는 0보다 커야 한다.");
        Require(data.Stats.AttackSpeed > 0.0 && data.Stats.Reaction > 0.0, file, $"{where}: attackSpeed와 reaction은 0보다 커야 한다.");
        Require(data.Population >= 0, file, $"{where}: population은 0 이상이어야 한다.");
        Require(data.Look.Scale > 0.0, file, $"{where}: look의 scale은 0보다 커야 한다.");
        var size = data.Size ?? new CellSize(1, 1);
        Require(size is { Width: > 0, Height: > 0 }, file, $"{where}: size는 1칸 이상이어야 한다.");
        var owned = Resolve(file, $"{where}의 skills", data.Skills, skills);
        Require(owned.Count(s => s.Kind == SkillKind.Basic) == 1 && owned[0].Kind == SkillKind.Basic, file,
            $"{where}: 평타(basic)를 하나만, 맨 앞에 적어야 한다.");
        Require(data.Side == Side.Human == data.Class is not null, file, $"{where}: 인류만 class를 적고, 인류면 꼭 적어야 한다.");
        Require(data.Production is null || data.Side != Side.Human, file, $"{where}: 인류는 production을 적을 수 없다.");
        return new UnitDefinition(
            data.Id, data.Name, data.Side, data.Role, size, data.Stats, data.Look, owned, data.Traits ?? [], data.Production,
            data.Class, data.Boss, data.Structure, data.Strong, data.Danger, data.Population, data.Corpse);
    }

    private static void Check(string file, SkillDefinition skill)
    {
        string where = $"기술 '{skill.Id}'";
        Require(skill.Windup >= 0.0 && skill.Cooldown >= 0.0 && skill.Mana >= 0.0, file, $"{where}: windup, cooldown, mana는 0 이상이어야 한다.");
        Require(skill.Range >= 1, file, $"{where}: range는 1 이상이어야 한다.");
        Require(skill.Reach >= 1, file, $"{where}: reach는 1 이상이어야 한다.");
        Require(skill.Kind != SkillKind.Basic || skill.Damage is not null, file, $"{where}: 평타에는 damage 효과가 있어야 한다.");
        Require(!skill.Projectile || (skill.Aim != SkillAim.Self && skill.Area == SkillArea.Target), file, $"{where}: 날아가는 기술은 한 명만 노린다.");
        Require((skill.Motion == SkillMotion.None) == (skill.MotionCells == 0) || skill.Motion is SkillMotion.Behind or SkillMotion.Swap, file,
            $"{where}: motion과 motionCells는 함께 적어야 한다.");
        foreach (var (kind, rank) in skill.Directives ?? new Dictionary<DirectiveKind, int>())
        {
            Require(kind != DirectiveKind.Focus && rank >= 1, file, $"{where}: directives에는 strike, suppress, protect의 차례를 1부터 적는다.");
            Require(kind != DirectiveKind.Strike || (skill.Aim == SkillAim.Enemy && skill.Damage is not null), file, $"{where}: 적을 다치게 하는 기술만 strike에 이을 수 있다.");
        }
        foreach (var effect in skill.Effects)
        {
            bool sound = effect switch
            {
                DamageEffect d => d is { Power: > 0.0, Hits: > 0 },
                HealEffect h => h.Amount > 0.0,
                ShieldEffect s => s is { Amount: > 0.0, Seconds: > 0.0 },
                StatusEffect s => s.Seconds > 0.0,
                PushEffect p => p.Cells > 0,
                SummonEffect s => s.Limit > 0,
                _ => true,
            };
            Require(sound, file, $"{where}: 효과의 값이 0보다 커야 한다.");
        }
    }

    private static void Check(string file, StructureDefinition structure, IReadOnlyDictionary<string, UnitDefinition> units)
    {
        string where = $"시설 '{structure.Id}'";
        Require(structure.Size is { Width: > 0, Height: > 0 }, file, $"{where}: size는 1칸 이상이어야 한다.");
        Require(structure.Health > 0.0, file, $"{where}: health는 0보다 커야 한다.");
        Require(!structure.IsBuildable || structure.BuildSeconds > 0.0, file, $"{where}: 지을 수 있으면 buildSeconds가 0보다 커야 한다.");
        Require((structure.Kind == StructureKind.Tower) == structure.Turret is not null, file, $"{where}: 방어 건물(tower)만 turret을 적는다.");
        Require((structure.Kind == StructureKind.Resource) == structure.Resource is not null, file, $"{where}: 자원 시설(resource)만 resource를 적는다.");
        Require((structure.Kind == StructureKind.Refinery) == structure.Refinery is not null, file, $"{where}: 정제 시설(refinery)만 refinery를 적는다.");
        Require((structure.Kind == StructureKind.Trap) == structure.Trap is not null, file, $"{where}: 함정(trap)만 trap을 적는다.");
        if (structure.Turret is { } turret)
        {
            Require(units.TryGetValue(turret, out var body) && body.Structure, file, $"{where}: turret '{turret}'은(는) structure가 참인 유닛이어야 한다.");
            Require(units[turret].Size == structure.Size, file, $"{where}: turret의 size가 시설과 같아야 한다.");
        }
    }

    private static void Check(
        string file, FloorDefinition floor, IReadOnlyDictionary<string, UnitDefinition> units,
        IReadOnlyDictionary<string, StructureDefinition> structures)
    {
        var bounds = new CellRect(0, 0, floor.Width, floor.Height);
        var rooms = Index(file, floor.Rooms, r => r.Id);
        Require(rooms.Count > 0, file, "방이 없다.");
        Require(rooms.Values.Count(r => r.Core) == 1, file, "core인 방은 꼭 하나여야 한다.");
        var areas = floor.Rooms.Select(r => (Name: $"방 '{r.Id}'", r.Area)).Append((Name: "hall", floor.Hall.Area)).ToList();
        for (int i = 0; i < areas.Count; i++)
        {
            Require(bounds.Grow(-1).Contains(areas[i].Area), file, $"{areas[i].Name}: 던전 안쪽에 있어야 한다. 가장자리 한 줄은 벽이다.");
            for (int j = i + 1; j < areas.Count; j++)
                Require(!areas[i].Area.Grow(1).Overlaps(areas[j].Area), file, $"{areas[i].Name}와(과) {areas[j].Name} 사이에 벽이 한 줄은 있어야 한다.");
        }

        foreach (var door in floor.Doors)
        {
            string where = $"문 {door.From}-{door.To}";
            Require(door.Area.Width == 1 || door.Area.Height == 1, file, $"{where}: 두께는 한 칸이어야 한다.");
            Require(IsBeside(door.Area, Find(rooms, door.From, file, where).Area) && IsBeside(door.Area, Find(rooms, door.To, file, where).Area), file,
                $"{where}: 두 방의 벽에 맞닿아야 한다.");
        }

        var (hall, outside, stairs) = floor.Hall;
        Require(outside.Corner == hall.Corner && outside.Height == hall.Height && outside.Width < hall.Width, file,
            "hall의 outside는 왼쪽 끝을 위에서 아래까지 차지해야 한다.");
        Require(floor.Hall.Inside.Grow(-1).Contains(stairs), file, "hall의 stairs는 벽에 붙지 않고 안쪽에 있어야 한다.");
        var landing = floor.Entrance.Area;
        Require(landing.Width == 1 || landing.Height == 1, file, "entrance: 두께는 한 칸이어야 한다.");
        Require(IsBeside(landing, Find(rooms, floor.Entrance.Room, file, "entrance").Area), file, "entrance: 방의 벽에 맞닿아야 한다.");
        Require(!floor.Doors.Any(d => d.Area.Overlaps(landing)) && !areas.Any(a => a.Area.Overlaps(landing)), file, "entrance: 문이나 방과 겹친다.");

        var taken = new HashSet<Cell>();
        foreach (var placement in floor.Structures)
        {
            var definition = Find(structures, placement.Structure, file, "structures");
            var area = new CellRect(placement.At, placement.Facing is Facing.East or Facing.West ? definition.Size.Turn() : definition.Size);
            Require(rooms.Values.Any(r => r.Area.Contains(area)), file, $"시설 '{placement.Structure}' {placement.At}: 방 안에 들어가야 한다.");
            Require(area.Cells().All(taken.Add), file, $"시설 '{placement.Structure}' {placement.At}: 다른 것과 겹친다.");
        }
        foreach (var placement in floor.Units)
        {
            var body = new CellRect(placement.At, Find(units, placement.Unit, file, "units").Size);
            Require(rooms.Values.Any(r => r.Area.Contains(body)), file, $"유닛 '{placement.Unit}' {placement.At}: 방 안에 들어가야 한다.");
            Require(body.Cells().All(taken.Add), file, $"유닛 '{placement.Unit}' {placement.At}: 다른 것과 겹친다.");
        }
        foreach (var room in floor.Rooms)
        {
            foreach (string id in room.Unlocks ?? [])
                Find(structures, id, file, $"방 '{room.Id}'의 unlocks");
        }
        foreach (var production in floor.WildProductions)
        {
            Require(floor.Structures.Any(s => s.Id == production.Structure && structures[s.Structure].Kind == StructureKind.Production), file,
                $"wildProductions가 가리키는 생산 시설 '{production.Structure}'이(가) 없다.");
            Find(units, production.Unit, file, "wildProductions");
            Require(production.Seconds > 0.0, file, "wildProductions의 seconds는 0보다 커야 한다.");
        }
        Require(floor.Units.Any(u => u.Side == Side.Dungeon), file, "던전의 유닛이 하나는 있어야 한다.");
    }

    /// <summary>문이 방의 벽 쪽에 맞닿고, 문의 모든 칸 앞이 방 안인지.</summary>
    private static bool IsBeside(CellRect door, CellRect room)
    {
        bool above = door.Bottom == room.Y || door.Y == room.Bottom;
        bool beside = door.Right == room.X || door.X == room.Right;
        return (above && door.X >= room.X && door.Right <= room.Right) || (beside && door.Y >= room.Y && door.Bottom <= room.Bottom);
    }

    private static void Check(string file, InvasionPlan plan, IReadOnlyDictionary<string, UnitDefinition> units)
    {
        Require(plan is { FirstDelay: >= 0.0, Interval: > 0.0, Longest: > 0.0 }, file, "firstDelay는 0 이상, interval과 longest는 0보다 커야 한다.");
        void CheckHuman(string id, string where) =>
            Require(Find(units, id, file, where).Side == Side.Human, file, $"{where}: '{id}'은(는) 인류가 아니다.");
        foreach (var party in plan.Opening.Append(plan.Occupiers))
        {
            Require(party.Members.Count > 0, file, $"'{party.Name}'에 아무도 없다.");
            Require(party.Concept is null ? !party.HasLeader : plan.Concepts.Any(c => c.Id == party.Concept), file,
                $"'{party.Name}': 리더가 있으면 concept에 concepts의 id를 적어야 한다.");
            foreach (string id in party.Members)
                CheckHuman(id, $"'{party.Name}'");
        }
        Index(file, plan.Concepts, c => c.Id);
        Require(plan.Concepts.Count > 0, file, "concepts가 비어 있다.");
        foreach (var concept in plan.Concepts)
        {
            string where = $"무리 '{concept.Id}'";
            foreach (string id in concept.Leaders.Keys.Concat(concept.Members.Keys))
                CheckHuman(id, where);
            Require(concept.Directives.Order().SequenceEqual([DirectiveKind.Strike, DirectiveKind.Suppress, DirectiveKind.Protect]), file,
                $"{where}: directives에는 strike, suppress, protect를 먼저 내리는 차례로 한 번씩 적어야 한다.");
            Require(concept.Sizes.Count > 0 && concept.Sizes.Keys.All(n => n is >= 1 and <= 6), file, $"{where}: 인원은 1~6명이다.");
            Require(concept.Sizes.Values.Sum() > 0.0 && concept.Leaders.Values.Sum() > 0.0 && concept.Members.Values.Sum() > 0.0
                && concept.Missions.Values.Sum() > 0.0, file, $"{where}: 비중의 합은 0보다 커야 한다.");
        }
        Require(plan.PartyCounts.Count > 0 && plan.PartyCounts.All(r => r.Weights.Sum() > 0.0), file, "partyCounts가 비었거나 비중의 합이 0이다.");
        foreach (var (lower, upper) in plan.PartyCounts.Zip(plan.PartyCounts.Skip(1)))
            Require(lower.Danger < upper.Danger, file, "partyCounts는 danger가 작은 줄부터 적어야 한다.");
        Require(plan.OccupyAfter >= 1, file, "occupyAfter는 1 이상이어야 한다.");
    }

    private static void Check(
        string file, ResearchDefinition research, IReadOnlyDictionary<string, ResearchDefinition> all,
        IReadOnlyDictionary<string, UnitDefinition> units, IReadOnlyDictionary<string, StructureDefinition> structures)
    {
        string where = $"연구 '{research.Id}'";
        Require(research is { Energy: >= 0, Shards: >= 0, Seconds: > 0.0 }, file, $"{where}: 값은 0 이상, seconds는 0보다 커야 한다.");
        Require(research.Effects.Count > 0, file, $"{where}: 효과가 없다.");
        foreach (string id in research.Requires ?? [])
            Require(all.ContainsKey(id) && id != research.Id, file, $"{where}: 먼저 할 연구 '{id}'이(가) 없다.");
        if (research.Excludes is { } other)
            Require(all.TryGetValue(other, out var pair) && pair.Excludes == research.Id, file, $"{where}: excludes는 서로를 가리켜야 한다.");
        if (research.Reveal is { } reveal)
            Require(units.ContainsKey(reveal) || structures.ContainsKey(reveal), file, $"{where}: reveal '{reveal}'이(가) 없다.");
        foreach (var effect in research.Effects)
        {
            foreach (string id in effect is UnitStatResearch stat ? stat.Units : [])
                Find(units, id, file, where);
            foreach (string id in effect switch { LimitResearch l => l.Structures, UpgradeResearch u => u.Structures, _ => [] })
                Find(structures, id, file, where);
        }
    }

    private static void Check(string file, Tuning tuning)
    {
        Require(tuning.Movement is { AccelerationSeconds: > 0.0, DetourAfter: > 0.0, DetourCells: >= 0.0 }
            && tuning.Movement.GiveUpAfter > tuning.Movement.DetourAfter, file, "movement: giveUpAfter는 detourAfter보다 길어야 한다.");
        Require(tuning.Combat is { ProjectileSpeed: > 0.0, DefenseTrigger: >= 0.0 and <= 1.0, HumanSwitchScale: >= 1.0, ShooterBerth: >= 0.0 }, file,
            "combat: projectileSpeed는 0보다 크고, defenseTrigger는 0~1, humanSwitchScale은 1 이상, shooterBerth는 0 이상이어야 한다.");
        Require(tuning.Building is { DoorHealth: > 0.0, StrikePower: > 0.0, UnfinishedHealth: > 0.0 and <= 1.0 }, file,
            "building: doorHealth와 strikePower는 0보다 크고, unfinishedHealth는 0~1이어야 한다.");
        Require(tuning.Core is { RestoreSeconds: > 0.0, AttachSeconds: > 0.0, RestoreHealth: > 0.0 and <= 1.0 }, file,
            "core: 시간은 0보다 크고, restoreHealth는 0~1이어야 한다.");
        Require(tuning.Humans is { Morale: >= -100.0 and <= 100.0, Capacity: > 0.0, EntryInterval: >= 0.0 }, file,
            "humans: morale은 -100~100, capacity는 0보다 커야 한다.");
        Require(tuning.Humans.Disarm.Seconds > 0.0, file, "humans.disarm.seconds는 0보다 커야 한다.");
        Require(tuning.Humans.Directives is { Cooldown: > 0.0, Seconds: > 0.0, NewFocus: >= 1.0, SwitchFocus: >= 1.0, ChaseSeconds: >= 0.0 }, file,
            "humans.directives: cooldown과 seconds는 0보다 크고, newFocus와 switchFocus는 1 이상, chaseSeconds는 0 이상이어야 한다.");
        Require(tuning.Humans.HallSeconds >= 0.0 && tuning.Humans.HallSeconds <= tuning.Humans.MusterSeconds, file,
            "humans: hallSeconds는 0 이상이고 musterSeconds보다 길 수 없다.");
    }

    private static T Read<T>(DataSource source)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(source.Json, Options)
                ?? throw new GameDataException($"{source.Name}: 내용이 비어 있다.");
        }
        catch (JsonException e)
        {
            throw new GameDataException($"{source.Name}: {e.Message}", e);
        }
    }

    private static List<T> Resolve<T>(string file, string where, IReadOnlyList<string> ids, IReadOnlyDictionary<string, T> table)
    {
        Require(ids.Count > 0, file, $"{where}가 비어 있다.");
        return [.. ids.Select(id => Find(table, id, file, where))];
    }

    private static T Find<T>(IReadOnlyDictionary<string, T> table, string id, string file, string where) =>
        table.TryGetValue(id, out var found) ? found : throw new GameDataException($"{file}: {where}: '{id}'이(가) 없다.");

    private static Dictionary<string, T> Index<T>(string file, IEnumerable<T> items, Func<T, string> idOf)
    {
        var table = new Dictionary<string, T>();
        foreach (var item in items)
        {
            if (!table.TryAdd(idOf(item), item))
                throw new GameDataException($"{file}: id '{idOf(item)}'가 겹친다.");
        }
        return table;
    }

    private static void Require(bool condition, string file, string reason)
    {
        if (!condition)
            throw new GameDataException($"{file}: {reason}");
    }

    private static string Stamp(DataSources sources)
    {
        // 줄 끝이 다른 것은 같은 내용으로 친다. 저장소를 받는 환경마다 줄 끝이 다를 수 있다.
        var all = string.Join('\n', sources.All.Select(s => s.Json.ReplaceLineEndings("\n")));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(all)))[..16];
    }
}
