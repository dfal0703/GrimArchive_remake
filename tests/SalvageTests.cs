using Grim.Core;
using Grim.Core.Commands;
using Grim.Core.Data;
using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Tests;

/// <summary>인류가 던전에서 들고 나가는 것들과, 던전이 그것을 되찾는 일. 기획 문서 '파티 임무'의 회수를 따른다.</summary>
public class SalvageTests
{
    [Fact]
    public void 회수_파티는_유물을_뜯어내_던전_밖으로_가져간다()
    {
        var game = Unguarded();
        var relic = Relic(game)!;
        var thief = Steal(game);
        Assert.Null(Relic(game));
        // 뜯어낸 것은 부서진 것이 아니다. 들고 나가기 전에는 되찾을 수 있으므로 따로 알린다.
        var events = game.TakeEvents();
        Assert.Contains(new RelicSeized(relic), events);
        Assert.DoesNotContain(new StructureLost(relic, Dismantled: false), events);
        game.Expeditions.Leave(thief);
        Assert.Contains(game.TakeEvents(), e => e is RelicTaken);
        Assert.DoesNotContain(game.Dungeon.Items, i => i.Kind == ItemKind.Relic);
    }

    [Fact]
    public void 떨어뜨린_유물을_거두면_제자리에_돌려놓는다()
    {
        var game = Unguarded();
        var place = Relic(game)!.Area;
        game.Wounds.HurtBy(Steal(game), 1e9);
        var dropped = Assert.Single(game.Dungeon.Items, i => i.Kind == ItemKind.Relic);
        var worker = game.Put("tumbler", 33, 28);
        Assert.Null(game.Do(new CollectCommand([worker.Id], dropped.Id)));
        Assert.True(game.RunUntil(() => Relic(game) is not null, 20.0));
        Assert.Equal((place, Side.Dungeon), (Relic(game)!.Area, Relic(game)!.Owner));
        Assert.Empty(worker.Load);
        Assert.DoesNotContain(dropped, game.Dungeon.Items);
    }

    [Fact]
    public void 유물의_자리가_막혀_있으면_그_곁에_내려놓는다()
    {
        var game = Unguarded();
        var place = Relic(game)!.Area.Corner;
        game.Wounds.HurtBy(Steal(game), 1e9);
        var dropped = Assert.Single(game.Dungeon.Items, i => i.Kind == ItemKind.Relic);
        game.Dungeon.Take(dropped);
        game.Barricade((place.X, place.Y));
        var worker = game.Put("tumbler", 35, 26);
        game.Goods.ReturnRelic(dropped, worker);
        Assert.Null(Relic(game));
        Assert.True(place.ToRect().GapTo(dropped.At!.Value) <= 2);
    }

    [Fact]
    public void 시설의_조각을_가져가면_그_시설을_더_알게_된다()
    {
        var game = Stage.Empty();
        var thief = game.Send(MissionKind.Salvage, hasLeader: false, ("fugitive", 11, 43))[0].Freeze();
        var workshop = game.Dungeon.Structures.Single(s => s.Definition.Id == "workshop").Definition;
        thief.Load.Add(new Item(game.NextId(), ItemKind.Salvage, 1.0) { From = workshop });
        game.Expeditions.Leave(thief);
        Assert.Equal(10.0, game.Archive.UnderstandingOf("workshop"), 6);
        Assert.Equal(1.0, thief.Mind!.Party.Done);
    }

    [Fact]
    public void 코어의_잔해를_가져가면_인류가_점령을_준비한다()
    {
        var game = Stage.Empty();
        var bearer = game.Send(MissionKind.Explore, hasLeader: false, ("fugitive", 11, 43))[0].Freeze();
        bearer.Load.Add(new Item(game.NextId(), ItemKind.CoreShard, 1.0));
        game.TakeEvents();
        game.Expeditions.Leave(bearer);
        Assert.Contains(game.TakeEvents(), e => e is CoreChanged { Change: CoreChange.ShardTaken });
        Assert.False(bearer.IsAlive);
    }

    /// <summary>유물의 방을 지키는 대포와 함정을 치운 던전.</summary>
    private static Game Unguarded()
    {
        var game = Stage.Empty();
        foreach (var guard in game.Dungeon.Structures.Where(s => s.Room == game.Room("treasure") && s.Definition.Kind != StructureKind.Relic).ToList())
            game.Facilities.Dismantle(guard);
        return game;
    }

    /// <summary>한 사람을 보내 유물을 뜯어내게 한다.</summary>
    private static Unit Steal(Game game)
    {
        var thief = game.Send(MissionKind.Salvage, hasLeader: false, ("fugitive", 34, 27))[0];
        Assert.True(game.RunUntil(() => thief.Load.Any(i => i.Kind == ItemKind.Relic), 20.0));
        return thief;
    }

    private static Structure? Relic(Game game) => game.Dungeon.Structures.SingleOrDefault(s => s.Definition.Kind == StructureKind.Relic);
}
