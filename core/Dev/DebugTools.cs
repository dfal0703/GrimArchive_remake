using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Core.Dev;

/// <summary>디버그 메뉴에서 할 수 있는 일.</summary>
public enum DebugAction
{
    /// <summary>점령 파티를 1층으로 바로 들여보낸다</summary>
    SendOccupiers,

    /// <summary>다음 침공을 곧바로 부른다</summary>
    HurryInvasion,

    /// <summary>1층의 방을 모두 확보한다</summary>
    SecureFloor,

    /// <summary>코어를 조건 없이 완전히 활성화한다</summary>
    ActivateCore,

    /// <summary>활성화한 코어를 부순다</summary>
    BreakCore,

    /// <summary>부서진 코어를 값과 시간을 들이지 않고 되살린다</summary>
    RestoreCore,

    /// <summary>인류 창을 여는 연구를 모두 마친 것으로 한다</summary>
    RevealHumans,
}

/// <summary>
/// 보고 싶은 장면까지 기다리지 않게, 규칙을 건너뛰어 판을 바꾸는 일. 다른 명령처럼 적히므로 저장한 판도 그대로 이어진다.
/// </summary>
public sealed class DebugTools
{
    private readonly Game _game;

    internal DebugTools(Game game) => _game = game;

    private Floor Floor => _game.Dungeon.Floors[1];

    /// <summary>지금 할 일이 없거나 할 수 없는 까닭.</summary>
    public Refusal? Check(DebugAction action) => action switch
    {
        DebugAction.SecureFloor => Floor.Rooms.All(r => r.IsCleared) ? Refusal.NotAvailable : null,
        DebugAction.ActivateCore => _game.Core.State == CoreState.Dormant ? null : Refusal.NotAvailable,
        DebugAction.BreakCore => _game.Core.IsVulnerable ? null : _game.Core.WasActivated ? Refusal.NotAvailable : Refusal.NeedsCore,
        DebugAction.RestoreCore => _game.Core.State == CoreState.Broken ? null : Refusal.NotAvailable,
        DebugAction.RevealHumans => HumanResearch().Any() ? null : Refusal.NotAvailable,
        _ => null,
    };

    internal Refusal? Do(DebugAction action)
    {
        if (Check(action) is { } refusal)
            return refusal;
        switch (action)
        {
            case DebugAction.SendOccupiers:
                _game.Invasions.SendOccupiers();
                break;
            case DebugAction.HurryInvasion:
                _game.Invasions.Hurry();
                break;
            case DebugAction.SecureFloor:
                SecureFloor();
                break;
            case DebugAction.ActivateCore:
                _game.Core.Awaken();
                break;
            case DebugAction.BreakCore:
                _game.Core.Break();
                break;
            case DebugAction.RestoreCore:
                RestoreCore();
                break;
            case DebugAction.RevealHumans:
                RevealHumans();
                break;
        }
        return null;
    }

    internal Refusal? SetStock(Cost available)
    {
        _game.Treasury.SetAvailable(available);
        return null;
    }

    /// <summary>야생을 모두 치우고 문을 부순다. 문의 주인이 바뀌지 않아, 부수며 나아갔을 때와 같은 모습이 된다.</summary>
    private void SecureFloor()
    {
        foreach (var unit in _game.Units.Where(u => u is { Side: Side.Wild, IsAlive: true, Definition.Structure: false }).ToList())
        {
            _game.Vanish(unit);
            if (unit.Definition.Boss)
                _game.Emit(new IllusionLifted());
        }
        foreach (var door in _game.Dungeon.Doors)
        {
            if (door is { IsStanding: true, Owner: Side.Wild })
                _game.Demolition.BreakDoor(door);
        }
        foreach (var room in Floor.Rooms.Where(r => !r.IsCleared))
        {
            // 만들던 야생 유닛은 나온 적이 없어도, 쓰러뜨린 것과 같이 만들 수 있게 된다.
            foreach (var structure in _game.Dungeon.Structures)
            {
                if (structure.Room == room && structure.Line?.Current is { } unit)
                    _game.Industry.Unlock(unit);
            }
            room.Entered = true;
            _game.Territory.Clear(room);
        }
    }

    private void RestoreCore()
    {
        var core = _game.Core;
        if (core.Heart.Job is not null)
            _game.Construction.Cancel(core.Heart);
        if (core.Shard is { } shard)
            _game.Dungeon.Take(shard);
        core.FinishRestore();
        _game.Dungeon.NoteChange();
    }

    private void RevealHumans()
    {
        foreach (var research in HumanResearch().ToList())
        {
            _game.Laboratory.Cancel(research);
            _game.Laboratory.Finish(research);
        }
    }

    private IEnumerable<ResearchDefinition> HumanResearch() =>
        _game.Data.Research.Values.Where(r => r.Category == ResearchCategory.Human && !_game.Laboratory.IsFinished(r));
}
