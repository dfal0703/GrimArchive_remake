using Grim.Core;
using Grim.Core.Commands;
using Grim.Core.Data;
using Grim.Core.Geometry;
using Grim.Core.Units;
using Grim.Core.World;

namespace Grim.Tests;

/// <summary>야생과 던전의 몬스터가 하는 일, 방을 얻는 일, 장난감 왕.</summary>
public class MonsterTests
{
    [Fact]
    public void 시작하자마자_근위병_한_기를_부릴_수_있고_도망자가_들어온다()
    {
        var game = new Game(Stage.Data, 1);
        var mine = Assert.Single(game.Units, u => u.Side == Side.Dungeon);
        Assert.Equal("tumbler", mine.Definition.Id);
        Assert.Null(game.Do(new MoveCommand([mine.Id], new Cell(11, 42))));
        var events = game.Run(1.0);
        Assert.Contains(events, e => e is InvasionArrived { Number: 1 });
    }

    [Fact]
    public void 생산의_방에_처음_들어가면_신호수가_곧바로_나온다()
    {
        var game = new Game(Stage.Data, 1);
        var mine = game.Units.Single(u => u.Side == Side.Dungeon);
        foreach (var human in game.Units.Where(u => u.IsHuman))
            human.Freeze();
        Assert.Null(game.Do(new BreakCommand([mine.Id], 0)));
        Assert.True(game.RunUntil(() => !game.Dungeon.Doors[0].IsStanding, 60.0));
        Assert.DoesNotContain(game.Units, u => u.Definition.Id == "signalman");
        Assert.Null(game.Do(new MoveCommand([mine.Id], new Cell(12, 37))));
        Assert.True(game.RunUntil(() => game.Units.Any(u => u.Definition.Id == "signalman" && u.Side == Side.Wild), 8.0));
    }

    [Fact]
    public void 여럿이_들어가_정원을_다_채워도_야생_신호수는_나온다()
    {
        var game = new Game(Stage.Data, 1);
        for (int x = 11; x < 15; x++)
            game.Put("tumbler", x, 37);
        game.Put("tumbler", 12, 38);
        Assert.False(game.Population.CanAdmit(game.Room("workyard"), 1));
        Assert.True(game.RunUntil(() => game.Units.Any(u => u.Definition.Id == "signalman" && u.Side == Side.Wild), 2.0));
        Assert.True(game.RunUntil(() => game.Room("workyard").IsCleared, 30.0));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void 방_밖에서_맞을_때만_몸을_숨긴다(bool isHurtFromOutside)
    {
        var game = Stage.Empty();
        game.Do(new DoorCommand(game.Dungeon.Doors[0].Id, true));
        var mine = game.Put("tumbler", 12, 37);
        var outside = game.Send(MissionKind.Explore, ("escort", 12, 42))[0].Freeze();
        var inside = game.Put("signalman", 13, 37, Side.Wild).Freeze();
        game.Wounds.Hurt(mine, 5.0, isHurtFromOutside ? outside : inside);
        game.Units.Vanish(inside);
        bool hid = game.RunUntil(() => mine.Intent == Intent.TakeCover, 2.0);
        Assert.Contains(outside, mine.Awareness.Enemies.Keys);
        Assert.Equal(isHurtFromOutside, hid);
    }

    [Fact]
    public void 적을_모두_쓰러뜨리면_방을_얻고_시설과_종류가_따라온다()
    {
        var game = new Game(Stage.Data, 1);
        var room = game.Room("mending");
        foreach (var wild in game.Units.Where(u => u.Room == room).ToList())
            game.Wounds.HurtBy(wild, 1e9);
        game.Run(0.5);
        // 아직 아무도 들어가지 않았다.
        Assert.False(room.IsCleared);
        Assert.Equal(Side.Wild, room.Owner);
        game.Put("tumbler", 18, 35).Freeze();
        var events = game.Run(0.5);
        Assert.Contains(events, e => e is RoomCleared c && c.Room == room);
        Assert.Equal(Side.Dungeon, room.Owner);
        Assert.All(game.Dungeon.Structures.Where(s => s.Room == room), s => Assert.Equal(Side.Dungeon, s.Owner));
        Assert.True(game.Industry.IsUnlocked(game.Data.Unit("nutcracker")));
        Assert.True(game.Industry.IsUnlocked(game.Data.Unit("ballerina")));
        Assert.True(game.Industry.IsUnlocked(game.Data.Structure("workshop")));
    }

    [Fact]
    public void 처음에는_시작의_방만_던전의_것이고_던전_입구는_인류의_것이다()
    {
        var dungeon = new Game(Stage.Data, 1).Dungeon;
        Assert.Equal(Side.Human, dungeon.Hall.Owner);
        Assert.Equal(Side.Dungeon, dungeon.Room("start").Owner);
        Assert.All(dungeon.Rooms.Skip(2), r => Assert.Equal(Side.Wild, r.Owner));
    }

    [Fact]
    public void 방의_적은_보이는_동안만_세고_망루는_세지_않는다()
    {
        var game = new Game(Stage.Data, 1);
        var room = game.Room("treasure");
        Assert.Contains(game.Units, u => u.Room == room && u.Definition.Structure);
        Assert.Equal(0, game.Territory.CountFoes(room));
        // 문으로 이어진 옆방에 아군이 들어서면 안이 보인다.
        var scout = game.Put("tumbler", 30, 28).Freeze();
        game.Run(0.5);
        Assert.Equal(5, game.Territory.CountFoes(room));
        game.Units.Vanish(scout);
        game.Run(0.5);
        Assert.True(game.Territory.IsKnown(room));
        Assert.Equal(0, game.Territory.CountFoes(room));
    }

    [Fact]
    public void 야생은_제_방을_떠나지_않는다()
    {
        var game = new Game(Stage.Data, 4);
        foreach (var door in game.Dungeon.Doors)
            door.IsOpen = true;
        game.Dungeon.NoteChange();
        var homes = game.Units.Where(u => u.Side == Side.Wild).ToDictionary(u => u, u => u.Room);
        var bait = game.Put("tumbler", 23, 33);
        bait.Freeze();
        for (int i = 0; i < 60 * 20; i++)
        {
            game.Step();
            Assert.All(homes, h => Assert.True(!h.Key.IsAlive || h.Key.Room == h.Value, $"{h.Key}가 {h.Key.Room.Name}에 있다"));
        }
    }

    [Fact]
    public void 정해_준_자리로_가서_그쪽을_보고_지킨다()
    {
        var game = Stage.Empty();
        var unit = game.Put("tumbler", 10, 41);
        var post = new Cell(13, 44);
        Assert.Null(game.Do(new SetPostCommand(unit.Id, post, Facing.West)));
        game.Run(1.0);
        // 정하기만 해서는 움직이지 않는다.
        Assert.NotEqual(post, unit.At);
        Assert.Null(game.Do(new ApplyPostsCommand([unit.Id])));
        Assert.True(game.RunUntil(() => unit.At == post && !unit.Walk.IsStepping && unit.Order is null, 15.0));
        Assert.Equal(Facing.West, unit.Facing);
        var other = game.Put("tumbler", 10, 44);
        Assert.Equal(Refusal.NoSpace, game.Do(new SetPostCommand(other.Id, post, Facing.South)));
    }

    [Fact]
    public void 왕은_인형을_한_번에_한_기씩_종류마다_두_기까지_불러낸다()
    {
        var game = new Game(Stage.Data, 6);
        var king = game.Units.Single(u => u.Definition.Boss);
        // 죽지 않는 상대를 두어 왕이 오래 싸우게 한다.
        for (int i = 0; i < 6; i++)
            game.Put("tumbler", 20 + i, 21);
        int before = 0;
        for (int i = 0; i < 60 * 90; i++)
        {
            foreach (var unit in game.Units)
            {
                if (unit.Side == Side.Dungeon || unit == king)
                    unit.Health = unit.Base.MaxHealth;
            }
            game.Step();
            var dolls = game.Units.Where(u => u.IsAlive && u.Summoner == king).ToList();
            Assert.True(dolls.Count <= before + 1, $"{game.Time:0.0}초에 {before}기에서 {dolls.Count}기가 되었다");
            Assert.All(dolls.GroupBy(d => d.Definition), g => Assert.True(g.Count() <= 2));
            before = dolls.Count;
        }
        Assert.True(game.TakeEvents().OfType<Spawned>().Count(e => e.Unit.Summoner == king) >= 4);

        game.Wounds.HurtBy(king, 1e9);
        Assert.DoesNotContain(game.Units, u => u.IsAlive && u.Summoner == king);
    }

    [Fact]
    public void 왕을_쓰러뜨리면_환각이_풀리고_왕을_만들_수_있게_된다()
    {
        var game = new Game(Stage.Data, 1);
        game.Wounds.HurtBy(game.Units.Single(u => u.Definition.Boss), 1e9);
        Assert.Contains(game.TakeEvents(), e => e is IllusionLifted);
        Assert.True(game.Industry.IsUnlocked(game.Data.Unit("toy_king")));
    }

    [Fact]
    public void 싸우는_데_들어간_짐은_내려놓고_싸운_뒤_다시_든다()
    {
        var game = Stage.Empty();
        var worker = game.Put("tumbler", 18, 36);
        var corpse = new Item(game.NextId(), ItemKind.Corpse, 3.0) { Of = game.Data.Unit("escort"), Side = Side.Human };
        game.Goods.Drop(corpse, new Cell(24, 36), game.Room("mending"));
        game.Do(new CollectCommand([worker.Id], corpse.Id));
        Assert.True(game.RunUntil(() => worker.Load.Count == 1, 20.0));
        var intruder = game.Send(MissionKind.Hide, hasLeader: false, ("fugitive", 21, 34))[0].Freeze();
        Assert.True(game.RunUntil(() => worker.Load.Count == 0, 5.0));
        Assert.True(game.RunUntil(() => !intruder.IsAlive, 30.0));
        Assert.True(game.RunUntil(() => game.Treasury.Earned.Shards > 0.0, 60.0));
    }
}
