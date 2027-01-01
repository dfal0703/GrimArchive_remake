using Grim.Adapter.UI;
using Grim.Core;
using Grim.Core.Data;
using Raylib_cs;

namespace Grim.Adapter.Play;

/// <summary>플레이어가 놓치면 안 되는 일을 알림과 소리로 전한다.</summary>
/// <remarks>인류의 후퇴와 퇴장은 알리지 않는다. 원본에서 사용자가 알림에 넣지 않기로 한 것이다.</remarks>
internal sealed class Herald(Desk desk)
{
    private Game Game => desk.Game;

    public void Tell(IReadOnlyList<GameEvent> events)
    {
        foreach (var happened in events)
            Tell(happened);
    }

    private void Tell(GameEvent happened)
    {
        switch (happened)
        {
            case RoomCleared cleared:
                Say($"{Korean.With(cleared.Room.Name, "을", "를")} 확보했습니다", Palette.Good, cleared.Room.Area.Center, GameSounds.RoomCleared);
                break;
            case UnitUnlocked unlocked:
                Say($"생산 가능: {unlocked.Unit.Name}", Palette.BronzeLight, null, GameSounds.Unlock);
                break;
            case StructureUnlocked { Structure.IsBuildable: true } unlocked:
                Say($"건설 가능: {unlocked.Structure.Name}", Palette.BronzeLight, null, GameSounds.Unlock);
                break;
            case ResearchFinished finished:
                Say($"연구 완료: {finished.Research.Name}", Palette.Shard, null, GameSounds.Research);
                break;
            case InvasionGathered:
                Say("인류가 던전 입구로 이동 중입니다", Palette.Warning, Game.Dungeon.Hall.Floor.Area.Center);
                break;
            case InvasionArrived arrived:
                Say($"{arrived.Number}차 침공이 시작되었습니다", Palette.Danger, Game.Dungeon.Entrance.Lower.Area.Center, GameSounds.Raid);
                break;
            case StructureBuilt built:
                Say($"완공: {built.Structure.Name}", Palette.Good, built.Structure.Area.Center);
                break;
            case StructureMoved moved:
                Say($"이동 완료: {moved.Structure.Name}", Palette.Good, moved.Structure.Area.Center);
                break;
            case MoveAbandoned { Structure: { } structure } abandoned:
                Say($"{Korean.With(structure.Name, "을", "를")} 나르다 내려놓았습니다. {Words.Of(abandoned.Why)}", Palette.Warning, structure.Move?.Pack?.At?.Center);
                break;
            case DoorBuilt built:
                Say("문을 다시 세웠습니다", Palette.Good, built.Door.Area.Center);
                break;
            case StructureLost { Dismantled: false, Structure: { Owner: Side.Dungeon, Definition.IsTrap: false } structure }:
                Say($"{Korean.With(structure.Name, "이", "가")} 부서졌습니다", Palette.Danger, structure.Area.Center);
                break;
            case TrapDisarmed { Trap: { Owner: Side.Dungeon } trap }:
                Say($"인류가 {Korean.With(trap.Name, "을", "를")} 해제했습니다", Palette.Warning, trap.Area.Center);
                break;
            case DoorBroken { Door.Owner: Side.Dungeon } broken:
                Say("문이 부서졌습니다", Palette.Danger, broken.Door.Area.Center);
                break;
            case Died { Unit: { Side: Side.Dungeon, Summoner: null, Definition.Structure: false } } died:
                Say($"{Korean.With(died.Unit.Name, "이", "가")} 쓰러졌습니다", Palette.Warning, died.Unit.Position);
                break;
            case RelicSeized seized:
                Say($"인류가 {Korean.With(seized.Relic.Name, "을", "를")} 뜯어냈습니다", Palette.Danger, seized.Relic.Area.Center);
                break;
            case RelicTaken:
                Say("유물을 빼앗겼습니다", Palette.Danger, null);
                break;
            case IllusionLifted:
                Say("왕이 쓰러져 환각이 걷혔습니다", Palette.BronzeLight, null);
                break;
            case CoreChanged changed:
                Tell(changed.Change);
                break;
        }
    }

    private void Tell(CoreChange change)
    {
        var at = Game.Core.Heart.Area.Center;
        switch (change)
        {
            case CoreChange.Activated:
                Say("코어가 완전히 깨어났습니다", Palette.BronzeLight, at, GameSounds.CoreOn);
                break;
            case CoreChange.Destroyed:
                Say("코어가 파괴되었습니다. 시설이 멈춥니다", Palette.Danger, at, GameSounds.CoreDown);
                break;
            case CoreChange.Restored:
                Say("코어를 수복했습니다", Palette.Good, at, GameSounds.CoreOn);
                break;
            case CoreChange.ShardTaken:
                Say("인류가 코어 잔해를 가져갔습니다", Palette.Danger, null, GameSounds.Raid);
                break;
            case CoreChange.Attaching:
                Say("인류가 코어에 장치를 결합하고 있습니다", Palette.Danger, at, GameSounds.Raid);
                break;
        }
    }

    private void Say(string text, Color color, System.Numerics.Vector2? at, string? sound = null)
    {
        desk.Notices.Add(text, color, at);
        if (sound is not null)
            desk.Host.Sounds.Play(sound, 0.9f);
    }
}
