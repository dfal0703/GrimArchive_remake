namespace Grim.Core.Commands;

/// <summary>명령을 받아들이지 않은 까닭. 화면에 보일 문장은 adapter가 정한다.</summary>
public enum Refusal
{
    /// <summary>지금은 할 수 없는 일이다</summary>
    NotAvailable,

    /// <summary>코어를 완전히 활성화한 뒤에 할 수 있다</summary>
    NeedsCore,

    /// <summary>코어가 부서져 있다</summary>
    CoreBroken,

    /// <summary>먼저 마쳐야 하는 연구가 있다</summary>
    NeedsResearch,

    /// <summary>반대쪽 특화를 이미 골랐다</summary>
    ChoseOther,

    NotEnoughEnergy,
    NotEnoughShards,

    /// <summary>하나만 둘 수 있는 유닛이 이미 있다</summary>
    AlreadyExists,

    /// <summary>이미 다른 일이 걸려 있다</summary>
    AlreadyWorking,

    /// <summary>시설을 옮기는 중이다</summary>
    BeingMoved,

    NotDamaged,

    /// <summary>지을 수 있는 수를 다 채웠다</summary>
    LimitReached,

    /// <summary>확보한 방이 아니다</summary>
    NotOurRoom,

    /// <summary>던전이 세운 문이 아니다</summary>
    NotOurDoor,

    /// <summary>코어가 있는 방에만 지을 수 있다</summary>
    CoreRoomOnly,

    /// <summary>자리가 비어 있지 않다</summary>
    NoSpace,

    /// <summary>문이나 계단 앞을 막는다</summary>
    BlocksDoor,

    /// <summary>지나다닐 길을 막는다</summary>
    BlocksWay,

    /// <summary>방 정원을 넘는다</summary>
    RoomFull,

    /// <summary>시설에 들어갈 자리가 없다</summary>
    FacilityFull,

    /// <summary>정제 시설이 없다</summary>
    NoRefinery,

    /// <summary>가는 길의 문이 닫혀 있다</summary>
    DoorShut,

    /// <summary>갈 길이 없다</summary>
    NoWay,

    /// <summary>문 가까이에 유닛이 있어 닫을 수 없다</summary>
    UnitsNearDoor,

    /// <summary>코어방에 적이 있다</summary>
    EnemiesNear,

    /// <summary>쓸 수 있는 일꾼이 없다</summary>
    NoWorker,
}
