using Grim.Core.Combat;
using Grim.Core.Commands;
using Grim.Core.Data;
using Grim.Core.Humans;
using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Adapter.UI;

/// <summary>화면에 쓰는 말. 게임의 규칙은 문장을 모르므로 여기서 붙인다.</summary>
internal static class Words
{
    // 숫자

    /// <summary>자원은 화면에서만 정수로 보인다. 드는 값은 올리고, 가진 것은 버려야 있는 척하지 않는다.</summary>
    public static string Whole(double amount, bool up = true) =>
        ((long)(up ? Math.Ceiling(amount - 1e-6) : Math.Floor(amount + 1e-6))).ToString("#,0");

    public static string Percent(double ratio) => $"{ratio * 100.0:0}%";

    /// <summary>분:초</summary>
    public static string Clock(double seconds)
    {
        int whole = (int)Math.Ceiling(Math.Max(0.0, seconds));
        return $"{whole / 60}:{whole % 60:00}";
    }

    /// <summary>다음 침공이 언제 오는지. 와 있는 침공이 끝나기 전에는 시간이 흐르지 않는다.</summary>
    public static string WhenNext(Invasions invasions) =>
        invasions.IsUnderWay ? $"지금 침공이 끝나고 {Clock(invasions.Countdown)} 뒤" : $"도착까지 {Clock(invasions.Countdown)}";

    // 거절

    public static string Of(Refusal refusal) => refusal switch
    {
        Refusal.NeedsCore => "코어를 완전히 활성화한 뒤에 할 수 있습니다.",
        Refusal.CoreBroken => "코어를 수복한 뒤에 할 수 있습니다.",
        Refusal.NeedsResearch => "먼저 마쳐야 하는 연구가 있습니다.",
        Refusal.ChoseOther => "반대쪽 특화를 이미 골랐습니다.",
        Refusal.NotEnoughEnergy => "생명 에너지가 부족합니다.",
        Refusal.NotEnoughShards => "영혼 파편이 부족합니다.",
        Refusal.AlreadyExists => "최대 인원수에 도달했습니다.",
        Refusal.AlreadyWorking => "이미 걸려 있는 작업이 있습니다.",
        Refusal.BeingMoved => "옮기는 중에는 할 수 없습니다.",
        Refusal.NotDamaged => "고칠 곳이 없습니다.",
        Refusal.LimitReached => "건설 수량을 모두 채웠습니다.",
        Refusal.NotOurRoom => "확보한 방이 아닙니다.",
        Refusal.NotOurDoor => "야생의 문은 여닫을 수 없습니다. 유닛을 골라 부숴야 합니다.",
        Refusal.CoreRoomOnly => "코어가 있는 방에만 지을 수 있습니다.",
        Refusal.NoSpace => "공간이 부족합니다.",
        Refusal.BlocksDoor => "문이나 계단 앞을 막을 수 없습니다.",
        Refusal.BlocksWay => "지나다닐 길을 막을 수 없습니다.",
        Refusal.RoomFull => "인원수 초과로 해당 명령이 불가능합니다.",
        Refusal.FacilityFull => "시설에 들어갈 자리가 없습니다.",
        Refusal.NoRefinery => "맡길 수 있는 정제 시설이 없습니다.",
        Refusal.DoorShut => "가는 길의 문이 닫혀 있습니다.",
        Refusal.NoWay => "갈 수 있는 길이 없습니다.",
        Refusal.UnitsNearDoor => "문 근처에 유닛이 있어 현재 문을 닫을 수 없습니다.",
        Refusal.EnemiesNear => "코어가 있는 방에 적이 남아 있습니다.",
        Refusal.NoWorker => "일할 수 있는 유닛이 없습니다.",
        _ => "지금은 할 수 없습니다.",
    };

    // 유닛

    public static string Of(Side side) => side switch
    {
        Side.Dungeon => "아군",
        Side.Wild => "야생",
        _ => "인류",
    };

    /// <summary>있는 방. 다른 방의 인원으로 세고 있으면 그 방도 적는다.</summary>
    public static string Whereabouts(Unit unit) =>
        unit.IsCommandable && unit.Station != unit.Room ? $"{unit.Room.Name} ({unit.Station.Name} 소속)" : unit.Room.Name;

    public static string Of(UnitRole role) => role switch
    {
        UnitRole.MeleeTank => "근접 방어",
        UnitRole.MeleeFighter => "근접 공격",
        UnitRole.RangedAttacker => "원거리 공격",
        UnitRole.MeleeSupport => "근접 지원",
        _ => "원거리 지원",
    };

    public static string Of(MoraleStage stage) => stage switch
    {
        MoraleStage.Panic => "공황",
        MoraleStage.Fear => "공포",
        MoraleStage.Tense => "긴장",
        MoraleStage.Plain => "평범",
        MoraleStage.Steady => "안정",
        MoraleStage.Calm => "평온",
        _ => "고양",
    };

    public static string Of(StatusKind kind) => kind switch
    {
        StatusKind.Stagger => "경직",
        StatusKind.Stun => "기절",
        StatusKind.Root => "속박",
        StatusKind.Caught => "붙잡힘",
        StatusKind.Taunt => "도발",
        StatusKind.Slow => "느려짐",
        StatusKind.HealCut => "회복 감소",
        StatusKind.Poison => "중독",
        StatusKind.Mend => "회복",
        StatusKind.Guard => "피해 감소",
        StatusKind.Lock => "잠금",
        StatusKind.AttackUp => "공격력 증가",
        StatusKind.PlayDead => "죽은 척",
        _ => "리더를 잃은 충격",
    };

    /// <summary>인류의 리더가 싸움에서 내리는 명령.</summary>
    public static string Of(DirectiveKind kind) => kind switch
    {
        DirectiveKind.Focus => "집중 공격",
        DirectiveKind.Strike => "강공격",
        DirectiveKind.Suppress => "제압",
        _ => "보호",
    };

    /// <summary>유닛이 지금 무엇을 하고 있는지.</summary>
    public static string Of(Intent intent) => intent switch
    {
        Intent.Idle => "대기",
        Intent.Guard => "방어 위치",
        Intent.Move => "이동",
        Intent.Fight => "교전",
        Intent.Chase => "추격",
        Intent.KeepDistance => "거리 벌리기",
        Intent.TakeCover => "몸을 숨김",
        Intent.Support => "지원",
        Intent.Alert => "경계",
        Intent.Search => "적 찾기",
        Intent.Listen => "소리 확인",
        Intent.Investigate => "조사",
        Intent.Disarm => "함정 해제",
        Intent.Return => "복귀",
        Intent.Build => "현장 작업",
        Intent.Work => "시설 작업",
        Intent.Collect => "회수",
        Intent.Carry => "운반",
        Intent.Demolish => "부수기",
        Intent.Explore => "탐색",
        Intent.Rally => "집결",
        Intent.Breach => "문 돌파",
        Intent.Enter => "입장",
        Intent.Rest => "휴식",
        Intent.Retreat => "후퇴",
        Intent.Flee => "도주",
        _ => "퇴장",
    };

    // 시설

    public static string Of(StructureKind kind) => kind switch
    {
        StructureKind.Production => "생산시설",
        StructureKind.Resource => "자원 생산시설",
        StructureKind.Refinery => "정제 시설",
        StructureKind.Research => "연구시설",
        StructureKind.Tower => "방어 건물",
        StructureKind.Wall => "내부 벽",
        StructureKind.Trap => "함정",
        StructureKind.Core => "코어",
        StructureKind.Stairs => "계단",
        _ => "유물",
    };

    public static string Of(JobKind kind) => kind switch
    {
        JobKind.Build => "건설",
        JobKind.Repair => "수리",
        JobKind.Upgrade => "강화",
        JobKind.Dismantle => "철거",
        JobKind.RebuildDoor => "문 재설치",
        JobKind.WidenDoor => "문 확장",
        JobKind.TakeApart => "분해",
        JobKind.Reinstall => "재설치",
        _ => "수복",
    };

    /// <summary>분해한 시설이 지금 어디 있는지. 분해해 둔 것이 아니면 null이다.</summary>
    public static string? StateOf(Relocation move) => move.Pack switch
    {
        null => null,
        { At: null } => "운반 중",
        _ => "바닥에 놓임",
    };

    public static string Of(CoreState state) => state switch
    {
        CoreState.Dormant => "불완전 활성화",
        CoreState.Active => "완전 활성화",
        _ => "파괴됨",
    };

    public static string Of(IWorkSite site) => site is Structure structure ? structure.Name : "문";

    // 인류

    public static string Of(MissionKind mission, UnitDefinition? quarry) => mission switch
    {
        MissionKind.Hide => "은신처 찾기",
        MissionKind.Explore => "탐색",
        MissionKind.Salvage => "회수",
        MissionKind.Hunt => "소탕",
        MissionKind.HuntKind => quarry is null ? "사냥" : $"{quarry.Name} 사냥",
        _ => "점령",
    };

    public static string Of(HumanInsight way) => way switch
    {
        HumanInsight.DelayRaid => "도착 지연",
        HumanInsight.WeakenRaid => "체력 약화",
        HumanInsight.UnsettleRaid => "정신력 교란",
        HumanInsight.Fieldbook => "야전도감",
        HumanInsight.Map => "지도",
        _ => "출정 정보",
    };

    public static string Of(ResearchCategory category) => category switch
    {
        ResearchCategory.Unit => "유닛",
        ResearchCategory.Building => "건물·함정",
        ResearchCategory.Operation => "운영·경제",
        _ => "인류 진영",
    };

    // 물건

    public static string Of(Item item) => item.Kind switch
    {
        ItemKind.Corpse => $"{item.Of?.Name}의 시체",
        ItemKind.Salvage => $"{item.From?.Name}의 조각",
        ItemKind.Relic => item.From?.Name ?? "유물",
        ItemKind.CoreShard => "코어 잔해",
        ItemKind.Pack => $"분해한 {item.From?.Name}",
        _ => "부산물 장치",
    };
}
