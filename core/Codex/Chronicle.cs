namespace Grim.Core.Codex;

/// <summary>한 판에서 일어난 일의 셈. 판이 끝날 때 보여 준다.</summary>
public sealed class Chronicle
{
    /// <summary>쓰러진 인류.</summary>
    public int Slain { get; private set; }

    /// <summary>살아서 던전을 나간 인류.</summary>
    public int Escaped { get; private set; }

    /// <summary>만들어 낸 유닛.</summary>
    public int Produced { get; private set; }

    /// <summary>잃은 유닛. 불러낸 인형과 방어 건물은 세지 않는다.</summary>
    public int Lost { get; private set; }

    internal void Observe(IReadOnlyList<GameEvent> events)
    {
        foreach (var happened in events)
        {
            switch (happened)
            {
                case Died { Unit.IsHuman: true }:
                    Slain++;
                    break;
                case Died { Unit: { Side: Side.Dungeon, Summoner: null, Definition.Structure: false } }:
                    Lost++;
                    break;
                case Vanished { Unit.IsHuman: true }:
                    Escaped++;
                    break;
                case UnitProduced { Unit.Side: Side.Dungeon }:
                    Produced++;
                    break;
            }
        }
    }
}
