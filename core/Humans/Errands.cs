using System.Numerics;
using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Core.Humans;

/// <summary>
/// 인류가 무리가 있는 방에서 저마다 찾아 하는 일. 물건을 챙기고, 시설을 살피거나 부수고, 못 본 곳을 둘러보고, 코어를 다룬다.
/// </summary>
internal sealed class Errands(Game game)
{
    /// <summary>눈앞에 두고도 보이지 않으면 그만두는 시간(초).</summary>
    private const double PeerSeconds = 0.8;

    /// <summary>하던 일을 잇거나 새 일을 고른다. 할 일이 없으면 거짓이다.</summary>
    internal bool Work(Unit unit, HumanMind mind, double dt)
    {
        if (DealWithCore(unit, mind, dt))
            return true;
        // 함정이 눈에 띄면 그것부터 처리한다. 이미 손댄 일은 마치고 한다.
        if (mind.Chore is null or LookChore or BreakChore or InvestigateChore { Done: 0.0 } && game.Disarming.Notice(unit, mind) is { } response)
            mind.Chore = response;
        if (mind.Chore is not null && DoChore(unit, mind, dt))
            return true;
        mind.Chore = ChooseChore(unit, mind);
        return mind.Chore is not null;
    }

    private Chore? ChooseChore(Unit unit, HumanMind mind)
    {
        if (FindItem(unit, mind) is { } item)
            return Claim(unit, item);
        bool isSalvager = mind.Party.Mission == MissionKind.Salvage;
        if (isSalvager && Nearest(unit, mind, s => s.Definition.Kind == StructureKind.Relic && RoomLeft(unit) >= 1.0) is { } relic)
            return new TakeRelicChore(relic);
        if (Nearest(unit, mind, s => IsNovel(mind, s)) is { } novelty)
        {
            game.Say(unit, SpeechTopic.Investigate, novelty.Name);
            return new InvestigateChore(novelty);
        }
        if (isSalvager && FindPrey(unit, mind) is { } prey)
            return new BreakChore(prey);
        if (FindUnseen(unit, mind) is { } cell)
        {
            mind.Peering = 0.0;
            return new LookChore(cell);
        }
        return mind.Party.Mission is MissionKind.Explore or MissionKind.Hunt or MissionKind.HuntKind && FindPrey(unit, mind) is { } spare
            ? new BreakChore(spare)
            : null;
    }

    /// <summary>하던 일을 잇는다. 끝났거나 할 수 없게 되었으면 거짓이다.</summary>
    internal bool DoChore(Unit unit, HumanMind mind, double dt) => mind.Chore switch
    {
        LookChore look => DoLook(unit, mind, look, dt),
        InvestigateChore investigate => DoInvestigate(unit, mind, investigate, dt),
        TakeRelicChore take => DoTakeRelic(unit, mind, take, dt),
        BreakChore smash => DoBreak(unit, mind, smash, dt),
        DisarmChore disarm => game.Disarming.Disarm(unit, mind, disarm, dt),
        AwaitChore wait => game.Disarming.Await(unit, mind, wait),
        _ => false,
    };

    private bool DoLook(Unit unit, HumanMind mind, LookChore look, double dt)
    {
        if (mind.HasSeen(game.Dungeon.Index(look.From)))
            return false;
        unit.Intent = Intent.Explore;
        int range = (int)Senses.SightOf(unit) - 1;
        var goal = new PathGoal(look.From.ToRect(), 0, range, Opening.Sight);
        if (!game.Movement.IsAt(unit, goal))
        {
            if (game.Movement.Go(unit, goal, new WalkRules(mind.Squad.Room), mind.WalkHaste))
                return true;
            mind.GivenUp.Add(look.From);
            return false;
        }
        game.Movement.Stop(unit);
        unit.Face(look.From.Center);
        mind.Peering += dt;
        if (mind.Peering < PeerSeconds)
            return true;
        mind.GivenUp.Add(look.From);
        return false;
    }

    /// <summary>맞닿을 때까지 다가간다. 다 왔으면 참, 갈 수 없으면 null이다.</summary>
    internal bool? Reach(Unit unit, HumanMind mind, CellRect area, object what)
    {
        if (!unit.Walk.IsStepping && game.Dungeon.Reaches(unit.Body, area, 1))
        {
            game.Movement.Stop(unit);
            unit.Face(area.Center);
            return true;
        }
        var room = mind.Squad.Stage == SquadStage.Leave ? null : unit.Room;
        if (game.Movement.Go(unit, PathGoal.Within(area, 1), new WalkRules(room), mind.WalkHaste))
            return false;
        mind.GivenUp.Add(what);
        return null;
    }

    /// <summary>
    /// 집으러 가던 물건이나 싸우느라 내려놓은 짐을 챙긴다. 무엇을 하는 중이었든 짐부터 다시 들고 나서 잇는다. 챙길 것이 없으면 거짓이다.
    /// </summary>
    internal bool Collect(Unit unit, HumanMind mind, double dt)
    {
        if (mind.Chore is not PickUpChore && FindDropped(unit, mind) is { } dropped)
            mind.Chore = Claim(unit, dropped);
        return mind.Chore is PickUpChore pick && DoPickUp(unit, mind, pick, dt);
    }

    /// <summary>다른 사람이 집지 않게 맡아 둔다.</summary>
    private static PickUpChore Claim(Unit unit, Item item)
    {
        item.ClaimedBy = unit;
        return new PickUpChore(item);
    }

    private bool DoPickUp(Unit unit, HumanMind mind, PickUpChore pick, double dt)
    {
        var item = pick.Item;
        if (item.At is not { } at || (item.ClaimedBy is { } other && other != unit) || item.Load > RoomLeft(unit) + 1e-6)
        {
            mind.Dropped.Remove(item);
            mind.Items.Remove(item);
            mind.Chore = null;
            return false;
        }
        unit.Intent = Intent.Collect;
        if (Reach(unit, mind, at.ToRect(), item) is not { } arrived)
        {
            mind.Chore = null;
            return false;
        }
        if (!arrived)
            return true;
        pick.Done += dt;
        if (pick.Done < game.Tuning.Humans.PickUpSeconds)
            return true;
        if (!mind.Dropped.Remove(item))
            game.Say(unit, SpeechTopic.PickUp, NameOf(item));
        mind.Items.Remove(item);
        mind.Chore = null;
        game.Goods.PickUp(unit, item);
        return false;
    }

    /// <summary>물건을 부르는 이름.</summary>
    private static string NameOf(Item item) => item.Kind switch
    {
        ItemKind.Corpse => item.Of!.Name,
        ItemKind.Salvage => item.From!.Name,
        _ => "",
    };

    private bool DoInvestigate(Unit unit, HumanMind mind, InvestigateChore investigate, double dt)
    {
        var target = investigate.Structure;
        if (target.IsGone || !IsNovel(mind, target))
            return false;
        unit.Intent = Intent.Investigate;
        if (Reach(unit, mind, target.Area, target) is not { } arrived)
            return false;
        if (!arrived)
            return true;
        investigate.Done += dt;
        if (investigate.Done < game.Tuning.Humans.InvestigateSeconds)
            return true;
        mind.Party.Investigated.Add(target.Definition.Id);
        game.Scouting.Learn(unit, ExperienceKind.Investigated, target.Definition.Id);
        return false;
    }

    private bool DoTakeRelic(Unit unit, HumanMind mind, TakeRelicChore take, double dt)
    {
        var relic = take.Relic;
        if (relic.IsGone || RoomLeft(unit) < 1.0)
            return false;
        unit.Intent = Intent.Collect;
        if (Reach(unit, mind, relic.Area, relic) is not { } arrived)
            return false;
        if (!arrived)
            return true;
        take.Done += dt;
        if (take.Done < game.Tuning.Humans.PickUpSeconds * 2.0)
            return true;
        game.Say(unit, SpeechTopic.PickUp, relic.Name);
        game.Goods.TakeRelic(unit, relic);
        return false;
    }

    private bool DoBreak(Unit unit, HumanMind mind, BreakChore smash, double dt)
    {
        var target = smash.Structure;
        if (target.IsGone || !target.IsSolid || RoomLeft(unit) < 1.0)
            return false;
        unit.Intent = Intent.Demolish;
        game.Demolition.Assault(unit, target, mind.Squad.Room, 1.0, dt);
        return true;
    }

    // 할 일 찾기

    /// <summary>싸우느라 내려놓고 아직 다시 들지 않은 짐이 있는지.</summary>
    internal bool HasDropped(Unit unit) => FindDropped(unit, unit.Mind!) is not null;

    /// <summary>같은 방에 챙길 물건이 남아 있는지.</summary>
    internal bool HasLoot(Unit unit) => HasDropped(unit) || FindItem(unit, unit.Mind!) is not null;

    /// <summary>더 들 수 있는 몫.</summary>
    private double RoomLeft(Unit unit) => game.Tuning.Humans.Capacity - unit.Load.Sum(i => i.Load);

    /// <summary>싸우느라 내려놓은 물건 가운데 같은 방에 아직 있는 것.</summary>
    private Item? FindDropped(Unit unit, HumanMind mind) => Nearest(unit, mind, mind.Dropped);

    private Item? FindItem(Unit unit, HumanMind mind) => Nearest(unit, mind, mind.Items.Where(i => IsWanted(mind.Party.Mission, i)));

    /// <summary>그 가운데 같은 방에서 집을 수 있는 가장 가까운 것.</summary>
    private Item? Nearest(Unit unit, HumanMind mind, IEnumerable<Item> items) => items
        .Where(i => i.At is { } at && game.Dungeon.RoomAt(at) == unit.Room && (i.ClaimedBy is null || i.ClaimedBy == unit)
            && i.Load <= RoomLeft(unit) + 1e-6 && !mind.GivenUp.Contains(i))
        .MinBy(i => (unit.Body.GapTo(i.At!.Value), i.Id));

    /// <summary>맡은 임무에서 챙길 물건인지. 코어의 잔해는 누구나 챙긴다.</summary>
    private static bool IsWanted(MissionKind mission, Item item) => item.Kind switch
    {
        ItemKind.CoreShard => mission != MissionKind.Occupy,
        ItemKind.Device => mission == MissionKind.Occupy,
        // 분해해 둔 시설을 챙기면 무엇을 얻는지는 문서가 아직 정하지 않았다.
        ItemKind.Pack => false,
        _ => mission == MissionKind.Salvage,
    };

    private static bool IsNovel(HumanMind mind, Structure structure) =>
        (structure.Definition.IsFacility || structure.Definition.Kind == StructureKind.Relic)
        && structure.IsSolid && !mind.Party.Investigated.Contains(structure.Definition.Id);

    /// <summary>부수면 조각이 나오는, 이미 조사해 본 종류의 시설.</summary>
    private Structure? FindPrey(Unit unit, HumanMind mind) => RoomLeft(unit) < 1.0 ? null : Nearest(unit, mind, s =>
        s is { IsSolid: true, Definition.IsFacility: true } && mind.Party.Investigated.Contains(s.Definition.Id));

    /// <summary>같은 방에서 본 시설 가운데 가장 가까운 것. 같은 종류를 이미 조사하는 동료가 있으면 고르지 않는다.</summary>
    private Structure? Nearest(Unit unit, HumanMind mind, Func<Structure, bool> wanted)
    {
        Structure? best = null;
        int bestGap = int.MaxValue;
        foreach (var structure in mind.Structures)
        {
            if (structure.Room != unit.Room || mind.GivenUp.Contains(structure) || structure.IsGone || !wanted(structure))
                continue;
            if (mind.Squad.Members.Any(m => m != unit && m.Mind!.Chore is InvestigateChore i && i.Structure.Definition == structure.Definition
                || m != unit && m.Mind!.Chore is TakeRelicChore t && t.Relic == structure))
                continue;
            int gap = unit.Body.GapTo(structure.Area);
            if (gap < bestGap || (gap == bestGap && structure.Id < best!.Id))
                (best, bestGap) = (structure, gap);
        }
        return best;
    }

    /// <summary>무리의 누구도 못 본 칸 가운데 가까운 곳. 동료가 보러 가는 곳과는 떨어진 쪽을 고른다.</summary>
    private Cell? FindUnseen(Unit unit, HumanMind mind)
    {
        var squad = mind.Squad;
        Cell? best = null;
        double bestScore = double.MaxValue;
        foreach (var cell in squad.Room.Area.Cells())
        {
            if (mind.GivenUp.Contains(cell) || squad.HasSeen(game.Dungeon.Index(cell)))
                continue;
            double score = Vector2.Distance(cell.Center, unit.Position);
            foreach (var mate in squad.Members)
            {
                if (mate != unit && mate.Mind!.Chore is LookChore look && look.From.ToRect().GapTo(cell) <= 3)
                    score += 6.0;
            }
            if (score < bestScore)
                (best, bestScore) = (cell, score);
        }
        return best;
    }

    // 코어

    /// <summary>
    /// 깨어난 코어를 찾으면 리더가 살펴본 뒤 모두가 부순다. 부서진 코어에는 장치를 가져온 사람이 결합한다.
    /// </summary>
    private bool DealWithCore(Unit unit, HumanMind mind, double dt)
    {
        var squad = mind.Squad;
        var core = game.Core;
        var heart = core.Heart;
        if (squad.Leader is not { } leader || heart.Room != squad.Room || !core.IsKnownTo(mind))
            return false;

        if (core.State == CoreState.Broken && !core.IsRestoring)
        {
            if (mind.Party.Mission != MissionKind.Occupy || !unit.Load.Any(i => i.Kind == ItemKind.Device))
                return false;
            unit.Intent = Intent.Work;
            if (Reach(unit, mind, heart.Area, heart) == true)
                core.Attach(unit, dt);
            return true;
        }
        if (!core.IsVulnerable)
            return false;

        if (!squad.KnowsCore)
        {
            if (unit != leader)
                return false;
            unit.Intent = Intent.Investigate;
            if (Reach(unit, mind, heart.Area, heart) != true)
                return true;
            unit.Effort += dt;
            if (unit.Effort < game.Tuning.Humans.InvestigateSeconds)
                return true;
            unit.Effort = 0.0;
            squad.KnowsCore = true;
            mind.Party.Investigated.Add(heart.Definition.Id);
            game.Scouting.Learn(unit, ExperienceKind.Investigated, heart.Definition.Id);
            game.Say(unit, SpeechTopic.StrikeCore);
            return true;
        }
        unit.Intent = Intent.Demolish;
        game.Demolition.Assault(unit, heart, squad.Room, 1.0, dt);
        return true;
    }
}
