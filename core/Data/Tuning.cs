namespace Grim.Core.Data;

/// <summary>
/// 게임 전체에 걸리는 수치. 기획 문서가 정한 값과 아직 정하지 않아 원본 게임의 값을 빌린 자리표시자가 섞여 있다.
/// 어느 쪽인지는 tuning.json의 주석에 적는다.
/// </summary>
public sealed record Tuning(
    Tuning.MovementTuning Movement,
    Tuning.CombatTuning Combat,
    Tuning.SightTuning Sight,
    Tuning.MonsterTuning Monsters,
    Tuning.EconomyTuning Economy,
    Tuning.BuildingTuning Building,
    Tuning.CoreTuning Core,
    Tuning.HumanTuning Humans)
{
    /// <param name="AccelerationSeconds">멈춰 있다가 제 속도가 될 때까지의 시간(초)</param>
    /// <param name="DetourAfter">앞이 막히고 이만큼 지나면 돌아갈 길을 찾는다(초)</param>
    /// <param name="DetourCells">돌아가느라 더 걸어도 되는 거리(칸)</param>
    /// <param name="GiveUpAfter">이만큼 막혀 있으면 걷기를 그만둔다(초)</param>
    public sealed record MovementTuning(double AccelerationSeconds, double DetourAfter, double DetourCells, double GiveUpAfter);

    /// <param name="ProjectileSpeed">날아가는 빠르기(칸/초)</param>
    /// <param name="RecoverySeconds">기술을 마치고 몸을 추스르는 시간(초)</param>
    /// <param name="DefenseTrigger">알아차린 공격에 방어를 시도할 확률(0~1)</param>
    /// <param name="HumanSwitchScale">인류가 상대를 바꾸려면 새 상대의 점수가 이 배는 되어야 한다</param>
    /// <param name="ShooterBerth">쏘는 유닛이 상대를 치러 갈 때 그 밖의 근접 적과 두는 거리(칸)</param>
    /// <param name="CalmAfter">이만큼 때리거나 맞지 않으면 한 싸움이 끝난 것으로 친다(초)</param>
    public sealed record CombatTuning(
        double ProjectileSpeed, double RecoverySeconds, double DefenseTrigger, double HumanSwitchScale, double ShooterBerth, double CalmAfter);

    /// <param name="MemorySeconds">놓친 적의 마지막 자리를 기억하는 시간(초)</param>
    /// <param name="NoiseSeconds">들은 소리를 확인하러 갈 수 있는 시간(초)</param>
    /// <param name="MonsterHearing">몬스터가 소리를 더 멀리서 듣는 거리(칸)</param>
    public sealed record SightTuning(double MemorySeconds, double NoiseSeconds, int MonsterHearing);

    /// <param name="AlertSeconds">싸움이 끝난 뒤 둘러보며 경계하는 시간(초)</param>
    /// <param name="PickUpSeconds">시체나 분해한 시설을 집는 데 걸리는 시간(초)</param>
    /// <param name="BurdenScale">짐을 진 채 싸울 때 능력치 배율</param>
    public sealed record MonsterTuning(double AlertSeconds, double PickUpSeconds, double BurdenScale);

    /// <param name="Energy">처음에 가진 생명 에너지</param>
    /// <param name="Shards">처음에 가진 영혼 파편</param>
    /// <param name="RefineRatio">시체의 값이 따로 없는 유닛을 정제하면 돌아오는 생산비의 비율</param>
    /// <param name="SalvageRatio">부서진 시설의 조각을 거두면 돌아오는 건설비의 비율</param>
    /// <param name="UpgradeOutput">강화한 시설이 일하는 배율</param>
    /// <param name="HeapShare">물건이 방 넓이의 이만큼을 차지하면 새 물건은 있던 더미 위에 쌓는다(0~1)</param>
    public sealed record EconomyTuning(
        double Energy, double Shards, double RefineRatio, double SalvageRatio, double UpgradeOutput, double HeapShare);

    /// <param name="RepairCost">다 부서진 시설을 고칠 때의 값. 덜 부서졌으면 그만큼 싸다</param>
    /// <param name="DismantleRefund">허물면 돌려받는 건설비의 비율</param>
    /// <param name="WidenHealth">넓힌 문의 체력 배율</param>
    /// <param name="UpgradeHealth">강화한 시설의 체력 배율</param>
    /// <param name="TakeApartSeconds">옮기려는 시설을 한 명이 분해하는 시간(초)</param>
    /// <param name="ReinstallSeconds">옮겨 온 시설을 한 명이 다시 세우는 시간(초)</param>
    /// <param name="UnfinishedHealth">짓는 중이거나 다시 세우는 중인 시설의 체력 비율</param>
    /// <param name="StrikePower">한 명이 문이나 시설을 부수는 빠르기(체력/초)</param>
    /// <param name="DoorHealthReturn">부수던 손이 멈춘 문이 스스로 낫는 빠르기(체력/초)</param>
    /// <param name="DoorHealthDelay">그때까지 기다리는 시간(초)</param>
    /// <param name="CorpseSeconds">한 명이 길을 막은 시체를 짓밟아 없애는 시간(초)</param>
    public sealed record BuildingTuning(
        double RepairSeconds, int RepairCost,
        double UpgradeSeconds, int UpgradeCost, int UpgradeShards, double UpgradeHealth,
        double DismantleSeconds, double DismantleRefund,
        double DoorHealth, double DoorSeconds, int DoorCost,
        double WidenSeconds, int WidenCost, double WidenHealth,
        double TakeApartSeconds, double ReinstallSeconds,
        double UnfinishedHealth, double StrikePower, double DoorHealthReturn, double DoorHealthDelay, double CorpseSeconds);

    /// <param name="RestoreSeconds">부서진 코어를 되살리는 시간(초)</param>
    /// <param name="RestoreCost">되살리는 데 드는 생명 에너지</param>
    /// <param name="ShardDiscount">잔해를 쓰면 줄어드는 값의 비율</param>
    /// <param name="RestoreHealth">되살리는 동안의 체력 비율</param>
    /// <param name="AttachSeconds">인류가 부서진 코어에 장치를 결합하는 시간(초)</param>
    public sealed record CoreTuning(
        double RestoreSeconds, int RestoreCost, double ShardDiscount, double RestoreHealth, double AttachSeconds);

    /// <param name="Morale">던전에 들어올 때의 정신력(−100~+100)</param>
    /// <param name="GearAttack">대응 장비를 갖춘 인류가 그 종에게 주는 피해 배율</param>
    /// <param name="GearDefense">대응 장비를 갖춘 인류가 그 종에게 받는 피해 배율</param>
    /// <param name="AlertSeconds">싸움이 끝난 뒤 둘러보며 경계하는 시간(초)</param>
    /// <param name="GatherSeconds">모이라는 말을 하고 기다리는 시간(초)</param>
    /// <param name="GatherGrace">늦는 사람이 오겠다고 한 때보다 더 기다려 주는 시간(초)</param>
    /// <param name="EntryInterval">문을 한 명씩 지나는 간격(초)</param>
    /// <param name="SuccessionSeconds">리더를 잃고 다음 리더가 나설 때까지의 시간(초)</param>
    /// <param name="RetreatHealth">파티의 평균 체력 비율이 이 아래면 물러난다</param>
    /// <param name="RetreatMorale">파티의 평균 정신력 비율이 이 아래면 물러난다</param>
    /// <param name="OccupierHealth">점령 파티가 물러나는 평균 체력 비율</param>
    /// <param name="OccupierMorale">점령 파티가 물러나는 평균 정신력 비율</param>
    /// <param name="WithdrawHealth">리더가 없는 사람은 체력 비율이 이 아래면 혼자 나간다</param>
    /// <param name="RestHealth">이만큼 회복하면 쉬기를 마친다(체력 비율)</param>
    /// <param name="RestMorale">이만큼 회복하면 쉬기를 마친다(정신력 비율)</param>
    /// <param name="RestSeconds">방에서 쉬는 가장 긴 시간(초)</param>
    /// <param name="FleeHaste">달아날 때의 이동 속도 배율</param>
    /// <param name="Capacity">한 명이 드는 짐의 몫</param>
    /// <param name="InvestigateSeconds">처음 보는 시설을 살피는 시간(초)</param>
    /// <param name="PickUpSeconds">물건을 집는 시간(초)</param>
    /// <param name="LearningScale">싸우고 시체를 살펴 얻는 이해도의 배율. 1이면 문서의 표 그대로다</param>
    /// <param name="WipeDanger">한 명도 돌아오지 못한 파티마다 오르는 던전의 위험도</param>
    /// <param name="MusterSeconds">침공 이만큼 전에 누가 떠날지 정해진다(초)</param>
    /// <param name="HallSeconds">침공 이만큼 전에 파티들이 던전 입구에 나타나 줄을 선다(초)</param>
    /// <param name="PartyGap">한 침공의 파티들이 1층으로 내려가는 간격(초)</param>
    /// <param name="DelaySeconds">연구로 침공을 늦추는 시간(초)</param>
    /// <param name="WeakenRatio">연구로 침공의 체력이나 정신력을 깎는 비율</param>
    /// <param name="Disarm">함정을 푸는 일</param>
    public sealed record HumanTuning(
        double Morale, double GearAttack, double GearDefense, double AlertSeconds,
        double GatherSeconds, double GatherGrace, double EntryInterval, double SuccessionSeconds,
        double RetreatHealth, double RetreatMorale, double OccupierHealth, double OccupierMorale, double WithdrawHealth,
        double RestHealth, double RestMorale, double RestSeconds, double FleeHaste,
        double Capacity, double InvestigateSeconds, double PickUpSeconds, double LearningScale, double WipeDanger,
        double MusterSeconds, double HallSeconds, double PartyGap, double DelaySeconds, double WeakenRatio, DisarmTuning Disarm,
        DirectiveTuning Directives);

    /// <param name="Seconds">함정 하나를 푸는 시간(초)</param>
    /// <param name="Warrior">전사가 처음 보는 함정을 푸는 데 성공할 확률(%)</param>
    /// <param name="PerUnderstanding">그 함정의 이해도 1마다 더해지는 확률(%p)</param>
    /// <param name="FumbleDread">풀다가 건드리면 잃는 정신력. 함정에 맞아 잃는 것과는 따로다</param>
    public sealed record DisarmTuning(
        double Seconds, double Warrior, double Archer, double Mage, double Healer, double PerUnderstanding, double FumbleDread)
    {
        public double BaseOf(HumanClass kind) => kind switch
        {
            HumanClass.Warrior => Warrior,
            HumanClass.Archer => Archer,
            HumanClass.Mage => Mage,
            _ => Healer,
        };
    }

    /// <summary>싸움에서 리더가 내리는 명령.</summary>
    /// <param name="FocusLeadership">집중 공격을 명령하는 데 드는 현재 통솔력</param>
    /// <param name="ActionLeadership">강공격, 제압, 보호를 명령하는 데 드는 현재 통솔력</param>
    /// <param name="Cooldown">명령 하나를 내린 뒤 다음 명령까지의 시간(초)</param>
    /// <param name="Seconds">강공격, 제압, 보호를 따르는 시간(초)</param>
    /// <param name="NewFocus">함께 칠 적을 정하려면 가장 위험한 적이 그다음보다 이 배는 위험해야 한다</param>
    /// <param name="SwitchFocus">함께 치던 적을 바꾸려면 다른 적이 이 배는 위험해야 한다</param>
    /// <param name="ChaseSeconds">함께 치라는 적을 놓치고도 쫓는 시간(초)</param>
    /// <param name="FearScale">무리가 꺼리는 역할의 적을 더 위험하게 보는 배율</param>
    /// <param name="LowHealth">쓰러질 듯하다고 보는 체력 비율</param>
    public sealed record DirectiveTuning(
        double FocusLeadership, double ActionLeadership, double Cooldown, double Seconds, double NewFocus, double SwitchFocus,
        double ChaseSeconds, double FearScale, double LowHealth);
}
