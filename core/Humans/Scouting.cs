using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Core.Humans;

/// <summary>인류가 보고 겪은 것을 기억에 남기고, 동료에게 전하는 일.</summary>
internal sealed class Scouting(Game game)
{
    /// <summary>아는 것을 동료에게 전하는 간격(초).</summary>
    private const double TalkInterval = 1.0;

    /// <summary>한 파티가 적을 보았다고 다시 외칠 때까지의 시간(초).</summary>
    private const double ShoutInterval = 6.0;

    /// <summary>지금까지 일어난 일의 수. 같은 일을 겪은 사람들은 같은 번호로 기억한다.</summary>
    private long _incident;

    /// <summary>눈에 들어온 지형과 시설과 물건을 기억한다.</summary>
    internal void LookAround(Unit unit, HumanMind mind)
    {
        double range = Senses.SightOf(unit);
        double recognition = Senses.RecognitionRange(unit.Stats.Sense);
        foreach (var cell in unit.Eye.ToRect().Grow((int)range).Cells())
        {
            if (game.Dungeon.IsRock(cell) || !game.Senses.CanSee(unit, cell, range))
                continue;
            See(mind, cell);
            if (game.Dungeon.ItemAt(cell) is not null)
                mind.Items.UnionWith(game.Dungeon.ItemsAt(cell));
            if (game.Dungeon.StructureAt(cell) is { IsSolid: true, Definition.IsTrap: false } structure && mind.Structures.Add(structure))
                OnFound(unit, mind, structure);
            if (mind.Traps.Has(cell) && game.Dungeon.StructureAt(cell) is not { Definition.IsTrap: true }
                && game.Senses.CanSee(unit, cell, recognition))
                mind.Traps.Note(cell, null, game.Time);
            if (mind.Buildings.Has(cell) && game.Dungeon.StructureAt(cell)?.Area.Corner != cell)
                mind.Buildings.Note(cell, null, game.Time);
        }
    }

    private void See(HumanMind mind, Cell cell)
    {
        int index = game.Dungeon.Index(cell);
        if (!mind.See(index))
            return;
        var party = mind.Party;
        if (!party.Briefing.Seen[index] && party.Discovered.Add(index) && party.Mission is MissionKind.Explore or MissionKind.Hide)
            party.Done = party.Discovered.Count;
    }

    /// <summary>시설을 처음 보았다. 어느 한쪽만 보아도 어디까지가 그 시설인지는 안다.</summary>
    private void OnFound(Unit unit, HumanMind mind, Structure structure)
    {
        foreach (var cell in structure.Area.Cells())
            See(mind, cell);
        mind.Buildings.Note(structure.Area.Corner, structure.Definition.Id, game.Time);
        if (structure == game.Core.Heart && game.Core.IsVulnerable && mind.Squad.Leader is not null && !mind.Squad.KnowsCore)
            game.Say(unit, SpeechTopic.CoreFound);
        else if (structure.Definition.Kind == StructureKind.Relic && mind.Party.Mission == MissionKind.Salvage)
            game.Say(unit, SpeechTopic.FoundTarget, structure.Name);
    }

    /// <summary>적을 처음 알아보았다. 가까운 동료에게 곧바로 알린다.</summary>
    internal void OnSpotted(Unit unit, HumanMind mind, Unit enemy)
    {
        var room = game.Dungeon.RoomAt(enemy.At) ?? enemy.Room;
        mind.NoteMonster(room, enemy, game.Time);
        var party = mind.Party;
        // 기록으로 아는 종은 처음 만났을 때 꼭 말하고, 그 밖에는 여럿이 한꺼번에 외치지 않는다.
        bool isRemembered = mind.Briefing.Knows(enemy.Definition, Insight.Role) && party.Remembered.Add(enemy.Definition.Id);
        if (!mind.IsAlone && (isRemembered || game.Time >= party.NextShout))
        {
            party.NextShout = game.Time + ShoutInterval;
            game.Say(unit, isRemembered ? SpeechTopic.KindRemembered : SpeechTopic.EnemySpotted, enemy.Name);
        }
        foreach (var ally in game.Units)
        {
            if (ally == unit || ally is not { IsHuman: true, IsPresent: true, Mind: { } other } || !game.Senses.CanTell(unit, ally))
                continue;
            other.NoteMonster(room, enemy, game.Time);
            if (ally.Awareness.Note(enemy, enemy.At, game.Time, game.Senses.CanSee(ally, enemy)))
                ally.Think = 0.0;
        }
    }

    /// <summary>싸우지 않을 때 가까운 동료와 아는 것을 나눈다.</summary>
    internal void Talk(Unit unit, HumanMind mind)
    {
        if (game.Time < mind.NextTalk)
            return;
        mind.NextTalk = game.Time + TalkInterval;
        foreach (var ally in game.Units)
        {
            if (ally != unit && ally is { IsHuman: true, IsPresent: true, Target: null, Mind: { } other } && game.Senses.CanTell(unit, ally))
                other.Hear(mind);
        }
    }

    /// <summary>던전 안의 인류가 겪은 일을 저마다의 기억에 남긴다.</summary>
    /// <param name="direct">직접 겪은 사람</param>
    internal void Record(ExperienceKind kind, string subject, Unit? direct, Cell at)
    {
        _incident++;
        foreach (var unit in game.Units)
        {
            if (unit.Mind is not { } mind || !unit.IsPresent)
                continue;
            if (unit == direct)
                mind.Note(new Experience(_incident, kind, subject, Witness.Direct));
            else if (game.Senses.CanSee(unit, at, Senses.SightRange(unit.Stats.Sense)))
                mind.Note(new Experience(_incident, kind, subject, Witness.Seen));
        }
    }

    /// <summary>한 사람이 혼자 알아낸 것을 그 사람의 기억에 남긴다. 동료에게는 말로 전해진다.</summary>
    internal void Learn(Unit unit, ExperienceKind kind, string subject) =>
        unit.Mind!.Note(new Experience(++_incident, kind, subject, Witness.Direct));
}
