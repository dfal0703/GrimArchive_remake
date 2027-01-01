using Grim.Core.Data;

namespace Grim.Tests;

/// <summary>실제로 배포하는 데이터 파일이 읽히고, 기획 문서가 정한 것과 맞는지.</summary>
public class DataTests
{
    [Fact]
    public void 유닛과_시설의_정의를_글자로_찍을_수_있다()
    {
        Assert.Contains("Width = 1", $"{Stage.Data.Unit("ambulance")}");
        Assert.Contains("Width = 1", $"{Stage.Data.Structure("block_wall")}");
    }

    private static readonly GameData Data = Files.Load();

    [Fact]
    public void 배포하는_데이터를_모두_읽는다()
    {
        Assert.NotEmpty(Data.Units);
        Assert.NotEmpty(Data.Structures);
        Assert.NotEmpty(Data.Research);
    }

    [Fact]
    public void 방의_크기와_정원은_1층_상세본을_따른다()
    {
        (int Width, int Height, int Capacity)[] expected = [(6, 6, 5), (6, 6, 5), (10, 6, 7), (12, 6, 7), (6, 6, 5), (14, 14, 11)];
        Assert.Equal(expected, Data.Floor.Rooms.Select(r => (r.Area.Width, r.Area.Height, r.Capacity)));
    }

    [Fact]
    public void 삼번_방과_사번_방_사이의_문만_네_칸이다()
    {
        Assert.Equal([2, 2, 4, 2, 2], Data.Floor.Doors.Select(d => d.Area.Size.Area));
    }

    [Fact]
    public void 방마다_사는_야생의_종류와_수가_상세본과_같다()
    {
        string[] Wild(string room) => [.. Data.Floor.Units
            .Where(u => u.Side == Side.Wild && Data.Floor.Rooms.First(r => r.Id == room).Area.Contains(u.At))
            .Select(u => u.Unit).Order()];

        Assert.Empty(Wild("start"));
        Assert.Empty(Wild("workyard"));
        Assert.Equal(["ballerina", "nutcracker", "tumbler"], Wild("mending"));
        Assert.Equal(["ballerina", "matryoshka", "nutcracker", "tumbler"], Wild("gate"));
        Assert.Equal(["ambulance", "ballerina", "nutcracker", "nutcracker", "tumbler"], Wild("treasure"));
        Assert.Equal(["toy_king"], Wild("palace"));
    }

    [Fact]
    public void 처음_다섯_번의_침공은_한_명_두_명_네_명_다섯_명_다섯_명이다()
    {
        Assert.Equal([1, 2, 4, 5, 5], Data.Invasions.Opening.Select(p => p.Members.Count));
        Assert.True(Data.Invasions.Opening[0] is { HasLeader: false, SkipsHall: true });
        Assert.All(Data.Invasions.Opening.Skip(1), p => Assert.True(p is { HasLeader: true, SkipsHall: false }));
    }

    [Fact]
    public void 리더로_오는_유닛은_기본_통솔력이_10_이상이다()
    {
        var leaders = Data.Invasions.Opening.Where(p => p.HasLeader).Append(Data.Invasions.Occupiers).Select(p => p.Members[0])
            .Concat(Data.Invasions.Concepts.SelectMany(c => c.Leaders.Keys));
        Assert.All(leaders, id => Assert.True(Data.Unit(id).Stats.Leadership >= 10.0, id));
    }

    [Fact]
    public void 근위병의_능력치는_컨셉_문서의_값이다()
    {
        var tumbler = Data.Unit("tumbler");
        Assert.Equal((160.0, 20.0, 10.0), (tumbler.Stats.Health, tumbler.Stats.Attack, tumbler.Stats.Defense));
        Assert.Equal(550.0, tumbler.Basic.Windup);
        Assert.Equal(1.5, tumbler.Skills.First(s => s.Id == "tumbler_smash").Damage!.Power);
        Assert.Equal(0.6, tumbler.Skills.First(s => s.Id == "tumbler_spin").Damage!.Power);
    }

    [Fact]
    public void 층마다_둘_수_있는_시설의_수를_따른다()
    {
        Assert.Equal(6, Data.Structure("clock_tower").Limit);
        Assert.Equal(8, Data.Structure("carousel").Limit);
        Assert.Equal(4, Data.Structure("workshop").Limit);
        Assert.Equal(2, Data.Structure("popup_studio").Limit);
    }

    [Fact]
    public void 적은_수의_몬스터마다_평타와_특성과_기술_둘이_있다()
    {
        foreach (string id in new[] { "tumbler", "signalman", "nutcracker", "ballerina", "matryoshka", "ambulance" })
        {
            var unit = Data.Unit(id);
            Assert.Equal(3, unit.Skills.Count);
            Assert.Single(unit.Traits);
            Assert.NotNull(unit.Production);
        }
    }

    [Fact]
    public void 그림_이름은_모두_리소스에_있다()
    {
        // 그림 파일은 시험 폴더로 복사하지 않으므로 저장소의 것을 본다.
        string sprites = Path.Combine(Files.Repository, "resources", "sprites");
        Assert.All(Data.Units.Values, u => Assert.True(File.Exists(Path.Combine(sprites, "units", $"{u.Look.Sheet}.png")), u.Look.Sheet));
        Assert.All(Data.Structures.Values, s => Assert.True(
            File.Exists(Path.Combine(sprites, "objects", $"{s.Look}.png")) || File.Exists(Path.Combine(sprites, "tiles", $"{s.Look}.png"))
            || File.Exists(Path.Combine(sprites, "units", $"{s.Look}.png")), s.Look));
    }

    [Fact]
    public void 없는_id를_가리키면_파일과_이유를_알린다()
    {
        var sources = DataSources.Read(Files.Read);
        var broken = sources with { Invasions = new("invasions.json", sources.Invasions.Json.Replace("\"fugitive\"", "\"nobody\"")) };
        var error = Assert.Throws<GameDataException>(() => GameDataParser.Parse(broken));
        Assert.Contains("invasions.json", error.Message);
        Assert.Contains("nobody", error.Message);
    }

    [Theory]
    [InlineData("\"concept\": \"bandits\", ", "")]
    [InlineData("\"concept\": \"bandits\", ", "\"concept\": \"nobody\", ")]
    [InlineData("[ \"protect\", \"suppress\", \"strike\" ]", "[ \"protect\", \"suppress\" ]")]
    public void 리더가_내릴_명령의_차례가_없으면_알린다(string text, string broken)
    {
        var sources = DataSources.Read(Files.Read);
        Assert.Contains(text, sources.Invasions.Json);
        var invasions = sources with { Invasions = new("invasions.json", sources.Invasions.Json.Replace(text, broken)) };
        Assert.Contains("invasions.json", Assert.Throws<GameDataException>(() => GameDataParser.Parse(invasions)).Message);
    }

    [Fact]
    public void 이름을_잘못_적으면_알린다()
    {
        var sources = DataSources.Read(Files.Read);
        var broken = sources with { Tuning = new("tuning.json", sources.Tuning.Json.Replace("\"detourCells\"", "\"detourCell\"")) };
        Assert.Contains("tuning.json", Assert.Throws<GameDataException>(() => GameDataParser.Parse(broken)).Message);
    }

    [Fact]
    public void 내용이_같으면_줄_끝이_달라도_같은_표시를_갖는다()
    {
        var windows = GameDataParser.Parse(DataSources.Read(name => Files.Read(name).ReplaceLineEndings("\r\n")));
        Assert.Equal(Data.Stamp, windows.Stamp);
    }
}
