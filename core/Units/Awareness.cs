using Grim.Core.World;

namespace Grim.Core.Units;

/// <summary>적 하나에 대해 아는 것.</summary>
public sealed class Sighting
{
    /// <summary>마지막으로 확인한 자리.</summary>
    public Cell Cell { get; internal set; }

    /// <summary>마지막으로 확인한 때.</summary>
    public double Time { get; internal set; }

    /// <summary>지금 보고 있는지.</summary>
    public bool InSight { get; internal set; }
}

/// <summary>귀로 들은 싸움 소리. 어디쯤인지만 안다.</summary>
public readonly record struct HeardNoise(Cell Cell, double Time, NoiseKind Kind);

/// <summary>유닛 하나가 스스로 보고 들어 아는 것.</summary>
public sealed class Awareness
{
    private readonly Dictionary<Unit, Sighting> _enemies = [];

    public IReadOnlyDictionary<Unit, Sighting> Enemies => _enemies;

    /// <summary>아직 확인하지 않은 소리.</summary>
    public HeardNoise? Heard { get; internal set; }

    public bool Sees(Unit enemy) => _enemies.TryGetValue(enemy, out var sighting) && sighting.InSight;

    /// <summary>그 방에 노릴 수 있는 적이 있다고 아는지. 방을 주지 않으면 어디에 있든 센다.</summary>
    internal bool HasEnemy(Room? within = null) => _enemies.Keys.Any(e => e.IsTargetable && (within is null || e.Room == within));

    /// <summary>적을 보거나 전해 들었다. 처음 안 것이면 참을 돌려준다.</summary>
    internal bool Note(Unit enemy, Cell cell, double time, bool inSight)
    {
        bool isNew = !_enemies.TryGetValue(enemy, out var sighting);
        if (isNew)
            _enemies[enemy] = sighting = new Sighting();
        if (time >= sighting!.Time)
        {
            sighting.Cell = cell;
            sighting.Time = time;
        }
        sighting.InSight = inSight;
        return isNew;
    }

    internal void Forget(Unit enemy) => _enemies.Remove(enemy);

    internal void Clear()
    {
        _enemies.Clear();
        Heard = null;
    }
}
