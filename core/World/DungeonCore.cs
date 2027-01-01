using Grim.Core.Humans;
using Grim.Core.Units;

namespace Grim.Core.World;

public enum CoreState
{
    /// <summary>불완전 활성화. 던전은 돌아가지만 인류는 코어를 알아보지 못한다</summary>
    Dormant,

    /// <summary>완전 활성화</summary>
    Active,

    /// <summary>파괴. 생산과 연구와 방어 시설이 멈춘다</summary>
    Broken,
}

/// <summary>던전의 심장. 완전히 깨우면 길이 열리지만, 그때부터 인류의 표적이 된다.</summary>
public sealed class DungeonCore
{
    private readonly Game _game;

    internal DungeonCore(Game game, Structure heart)
    {
        _game = game;
        Heart = heart;
    }

    public Structure Heart { get; }

    public CoreState State { get; private set; }

    /// <summary>한 번이라도 완전히 활성화했는지. 그때 열린 것은 코어가 부서져도 닫히지 않는다.</summary>
    public bool WasActivated { get; private set; }

    /// <summary>생산, 정제, 연구, 함정, 방어 건물이 돌아가는지.</summary>
    public bool LetsFacilitiesRun => State != CoreState.Broken;

    /// <summary>되살리는 일이 실제로 진행되고 있는지.</summary>
    public bool IsRestoring => Heart.Job is { Kind: JobKind.Restore, Started: true };

    /// <summary>인류가 부술 수 있는 상태인지.</summary>
    public bool IsVulnerable => WasActivated && (State == CoreState.Active || IsRestoring);

    /// <summary>코어의 자리를 아는 사람인지. 이번에 제 눈으로 보지 않았어도, 떠날 때 받은 지도에 있으면 안다.</summary>
    internal bool IsKnownTo(HumanMind mind) => mind.HasSeen(_game.Dungeon.Index(Heart.Area.Corner));

    /// <summary>지금 완전히 활성화할 수 없는 까닭.</summary>
    public Refusal? CheckActivate() =>
        State != CoreState.Dormant ? Refusal.NotAvailable : Heart.Room.IsCleared ? null : Refusal.NotOurRoom;

    internal Refusal? Activate()
    {
        if (CheckActivate() is { } refusal)
            return refusal;
        Awaken();
        return null;
    }

    /// <summary>코어방을 확보했는지는 따지지 않고 깨운다.</summary>
    internal void Awaken()
    {
        State = CoreState.Active;
        WasActivated = true;
        foreach (var structure in _game.Data.Structures.Values)
        {
            if (structure.NeedsCore)
                _game.Industry.Unlock(structure);
        }
        _game.Emit(new CoreChanged(CoreChange.Activated));
        _game.Emit(new GameFinished(Outcome.Awakened));
    }

    internal void Break()
    {
        bool wasRestoring = IsRestoring;
        State = CoreState.Broken;
        Heart.Health = 0.0;
        if (Heart.Job is { } job)
        {
            // 되살리던 중에 다시 부서지면 들인 자원도 잃는다.
            if (!job.Started)
                _game.Treasury.Free(job.Cost);
            Heart.Job = null;
        }
        _game.Dungeon.NoteChange();
        _game.Emit(new CoreChanged(CoreChange.Destroyed));
        if (!wasRestoring)
            _game.Goods.Drop(new Item(_game.NextId(), ItemKind.CoreShard, _game.Tuning.Humans.Capacity), Heart.Area.Corner, Heart.Room);
    }

    /// <summary>인류가 장치를 결합한 정도(0~1). 다 차면 던전을 빼앗긴다.</summary>
    public double Attached { get; private set; }

    /// <summary>장치를 결합한다. 손을 놓으면 그때까지 한 것은 남는다.</summary>
    internal void Attach(Unit bearer, double dt)
    {
        if (Attached <= 0.0)
            _game.Emit(new CoreChanged(CoreChange.Attaching));
        Attached += dt / _game.Tuning.Core.AttachSeconds;
        if (Attached < 1.0)
            return;
        bearer.Load.RemoveAll(i => i.Kind == ItemKind.Device);
        _game.Lose(Outcome.Captured);
    }

    /// <summary>던전 안에 남아 있는 잔해. 되살릴 때 쓰면 값이 준다.</summary>
    public Item? Shard => _game.Dungeon.Items.FirstOrDefault(i => i.Kind == ItemKind.CoreShard);

    internal (Refusal? Refusal, Job? Job) RestoreJob()
    {
        if (State != CoreState.Broken)
            return (Refusal.NotAvailable, null);
        if (!_game.Territory.IsEmptyOfEnemies(Heart.Room))
            return (Refusal.EnemiesNear, null);
        var tuning = _game.Tuning.Core;
        double cost = tuning.RestoreCost * (Shard is null ? 1.0 : 1.0 - tuning.ShardDiscount);
        return (null, new Job(JobKind.Restore, tuning.RestoreSeconds, new Cost(Math.Ceiling(cost))));
    }

    internal void BeginRestore()
    {
        if (Shard is { } shard && Heart.Job!.Cost.Energy < _game.Tuning.Core.RestoreCost)
            _game.Dungeon.Take(shard);
        Heart.Health = Heart.MaxHealth * _game.Tuning.Core.RestoreHealth;
    }

    internal void AbandonRestore() => Heart.Health = 0.0;

    internal void FinishRestore()
    {
        State = CoreState.Active;
        Attached = 0.0;
        Heart.Health = Heart.MaxHealth;
        _game.Emit(new CoreChanged(CoreChange.Restored));
    }
}
