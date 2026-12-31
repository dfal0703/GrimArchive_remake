using System.Numerics;
using Grim.Adapter.Play;
using Grim.Core;
using Grim.Core.Commands;
using Grim.Core.Data;
using Grim.Core.Units;
using Grim.Core.World;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.UI;

/// <summary>연구 창. 네 갈래의 연구를 한눈에 펼치고, 아래에 연구시설의 사정을 보여 준다.</summary>
internal sealed class ResearchWindow(Desk desk, Ui ui)
{
    /// <summary>던전을 덮는 창들이 함께 쓰는 자리.</summary>
    public static readonly Rectangle Area = new(310f, 152f, 1300f, 832f);

    private const float CardHeight = 80f;
    private const float CardGap = 8f;

    /// <summary>먼저 해야 하는 연구가 있는 카드를 들여 놓는 너비.</summary>
    private const float Indent = 22f;

    // 창을 열기 전부터 드러나 있던 연구는 새 소식이 아니다.
    private readonly HashSet<string> _noticed = [.. desk.Data.Research.Values.Where(desk.Game.Laboratory.IsRevealed).Select(r => r.Id)];
    private readonly HashSet<string> _shown = [];

    private Game Game => desk.Game;

    /// <summary>새로 드러났는데 아직 보지 않은 연구가 있는지. 코어를 깨우기 전에는 연구할 수 없으니 알리지 않는다.</summary>
    public bool HasNews => Game.Core.WasActivated && desk.Data.Research.Values.Any(r => !_noticed.Contains(r.Id) && Game.Laboratory.IsRevealed(r));

    public void Run()
    {
        if (desk.Window != WindowKind.Research)
        {
            // 화면에 보인 것은 창을 닫을 때부터 새 소식이 아니다.
            _noticed.UnionWith(_shown);
            _shown.Clear();
            return;
        }
        ui.Panel("research", Area);
        var inner = ui.Window(Area, "연구", Slice.HeaderBlue);
        if (ui.CloseButton(Area))
            desk.Show(WindowKind.None);

        var categories = Enum.GetValues<ResearchCategory>();
        float width = (inner.Width - 14f * (categories.Length - 1)) / categories.Length;
        for (int i = 0; i < categories.Length; i++)
            Column(categories[i], new Rectangle(inner.X + (width + 14f) * i, inner.Y, width, inner.Height - 150f));
        Studios(new Rectangle(inner.X, inner.Y + inner.Height - 136f, inner.Width, 136f));
    }

    private void Column(ResearchCategory category, Rectangle area)
    {
        ui.Frame(Slice.Inset, area);
        ui.Label(new Rectangle(area.X, area.Y + 8f, area.Width, 30f), Words.Of(category), 24f, Palette.BronzeLight, TextAlign.Center, bold: true);
        var all = Game.Data.Research.Values.Where(r => r.Category == category).ToList();
        float y = area.Y + 48f;
        foreach (var root in all.Where(r => ParentOf(r, all) is null))
            Branch(root, 0);

        // 앞선 연구 바로 아래에 뒤따르는 연구를 들여 놓고 선으로 잇는다.
        float Branch(ResearchDefinition research, int depth)
        {
            float x = area.X + 10f + Indent * depth;
            float top = y;
            Card(research, new Rectangle(x, top, area.X + area.Width - 10f - x, CardHeight));
            y += CardHeight + CardGap;
            foreach (var next in all.Where(r => ParentOf(r, all) == research))
            {
                float middle = Branch(next, depth + 1);
                if (ui.IsDrawing && Game.Laboratory.IsRevealed(next))
                    Link(new Vector2(x + 10f, top + CardHeight), new Vector2(x + Indent, middle), Game.Laboratory.IsFinished(research));
            }
            return top + CardHeight / 2f;
        }
    }

    private static ResearchDefinition? ParentOf(ResearchDefinition research, List<ResearchDefinition> all) =>
        research.Requires is [var first, ..] ? all.Find(r => r.Id == first) : null;

    private static void Link(Vector2 from, Vector2 to, bool isOpen)
    {
        var color = isOpen ? Palette.Bronze : Palette.StoneLight;
        Canvas.Line(from, new Vector2(from.X, to.Y + 1f), 2f, color);
        Canvas.Line(new Vector2(from.X, to.Y), to, 2f, color);
    }

    private void Card(ResearchDefinition research, Rectangle card)
    {
        var lab = Game.Laboratory;
        if (!lab.IsRevealed(research))
        {
            // 아직 드러나지 않은 연구는 내용을 감춘다.
            ui.Frame(Slice.Row, card, Canvas.Rgb(0x908890));
            ui.Label(card, "???", 24f, Palette.Off, TextAlign.Center);
            return;
        }
        bool isDone = lab.IsFinished(research);
        var place = lab.PlaceOf(research);
        var refusal = lab.Check(research);
        bool isOpen = isDone || place is not null || refusal is null or Refusal.NotEnoughEnergy or Refusal.NotEnoughShards;
        if (ui.Row(card, selected: place is not null, enabled: !isDone, note: () => Describe(research, refusal, isDone, place)))
            Choose(research, place, refusal);
        _shown.Add(research.Id);

        ui.Label(new Rectangle(card.X + 14f, card.Y + 10f, card.Width - (isDone ? 74f : 40f), 26f), research.Name, 21f, isDone ? Palette.Good : isOpen ? Palette.Text : Palette.Off);
        if (ui.IsDrawing && !_noticed.Contains(research.Id))
            Canvas.Circle(new Vector2(card.X + card.Width - 14f, card.Y + 14f), 5f, Palette.Warning);
        var line = new Rectangle(card.X + 14f, card.Y + 44f, card.Width - 28f, 24f);
        if (isDone)
        {
            ui.Label(new Rectangle(line.X, card.Y + 12f, line.Width, 24f), "완료", 18f, Palette.Dim, TextAlign.Right);
            ui.Label(line, research.Description, 18f, Palette.Dim);
        }
        else if (place is not null && place.Queue[0] == research)
        {
            ui.Bar(new Rectangle(line.X, line.Y - 1f, line.Width, 26f), (float)lab.Progress(research), Slice.BarBlue);
            ui.Label(new Rectangle(line.X + 10f, line.Y, line.Width - 20f, line.Height), Holdup(place) ?? "연구 진행중", 18f);
            ui.Label(new Rectangle(line.X + 10f, line.Y, line.Width - 20f, line.Height), Words.Percent(lab.Progress(research)), 18f, align: TextAlign.Right);
        }
        else if (place is not null)
        {
            ui.Label(line, $"연구시설 {Owned().IndexOf(place) + 1} · 대기 {place.Queue.IndexOf(research)}", 19f, Palette.Dim);
        }
        else if (refusal is Refusal.NeedsResearch)
        {
            ui.Label(line, $"선행: {MissingFor(research)}", 18f, Palette.Off);
        }
        else if (refusal is Refusal.ChoseOther)
        {
            ui.Label(line, "다른 특화를 골랐습니다", 18f, Palette.Off);
        }
        else
        {
            Price(line, lab.CostOf(research));
        }
    }

    /// <summary>아직 마치지 않은 앞선 연구의 이름.</summary>
    private string MissingFor(ResearchDefinition research) =>
        string.Join(", ", research.Requires!.Select(id => Game.Data.Research[id]).Where(r => !Game.Laboratory.IsFinished(r)).Select(r => r.Name));

    /// <summary>연구가 나아가지 못하는 까닭. 잘 되고 있으면 null이다.</summary>
    private string? Holdup(Structure studio) =>
        !Game.Core.LetsFacilitiesRun ? "코어 수복 대기"
        : studio.Workplace!.Workers.Count == 0 ? "작업자 대기"
        : studio.Job is not null ? "작업 중"
        : null;

    private void Price(Rectangle line, Cost cost)
    {
        if (!ui.IsDrawing)
            return;
        var have = Game.Treasury.Available;
        float y = line.Y + line.Height / 2f;
        Icons.Energy(new Vector2(line.X + 9f, y), 9f);
        ui.Label(new Rectangle(line.X + 24f, line.Y, 60f, line.Height), Words.Whole(cost.Energy), 20f, have.Energy >= cost.Energy ? Palette.Energy : Palette.Danger);
        Icons.Shard(new Vector2(line.X + 100f, y), 9f);
        ui.Label(new Rectangle(line.X + 114f, line.Y, 60f, line.Height), Words.Whole(cost.Shards), 20f, have.Shards >= cost.Shards ? Palette.Shard : Palette.Danger);
    }

    private Note Describe(ResearchDefinition research, Refusal? refusal, bool isDone, Structure? place)
    {
        var note = new Note(research.Name).Add(research.Description).Add($"연구 시간 {research.Seconds:0}초", Palette.Dim);
        if (isDone)
            return note;
        if (place is not null)
            return note.Add("누르면 그만두고 낸 자원을 돌려받습니다. 나아간 만큼은 남습니다.", Palette.Dim);
        note.Add(Game.Laboratory.CostOf(research), Game.Treasury);
        return refusal is { } why ? note.Add(Words.Of(why), Palette.Danger) : note;
    }

    private void Choose(ResearchDefinition research, Structure? place, Refusal? refusal)
    {
        if (place is not null)
        {
            desk.Do(new CancelResearchCommand(research.Id), GameSounds.Close);
            return;
        }
        var studios = Owned();
        if (studios.Count == 0)
        {
            desk.Complain("연구시설이 없습니다.");
            return;
        }
        if (refusal is { } why)
        {
            desk.Complain(why == Refusal.NeedsResearch ? $"{MissingFor(research)} 연구를 먼저 완료해야 합니다." : Words.Of(why));
            return;
        }
        // 가장 한가한 시설에 건다.
        desk.Do(new ResearchCommand(studios.MinBy(s => s.Queue.Count)!.Id, research.Id));
    }

    private List<Structure> Owned() =>
        [.. Game.Dungeon.Structures.Where(s => s is { Definition.Kind: StructureKind.Research, IsBuilt: true, Owner: Side.Dungeon })];

    // 연구시설

    private void Studios(Rectangle area)
    {
        ui.Frame(Slice.Inset, area);
        var studios = Owned();
        if (studios.Count == 0)
        {
            ui.Label(area, Game.Core.WasActivated ? "코어가 있는 방에 팝업 설계실을 지으면 연구할 수 있습니다." : "코어를 완전히 활성화하면 연구시설을 지을 수 있습니다.", 23f, Palette.Dim, TextAlign.Center);
            return;
        }
        float width = (area.Width - 30f) / 2f;
        for (int i = 0; i < Math.Min(2, studios.Count); i++)
            Studio(studios[i], i + 1, new Rectangle(area.X + 10f + (width + 10f) * i, area.Y + 10f, width, area.Height - 20f));
    }

    private void Studio(Structure studio, int number, Rectangle area)
    {
        ui.Frame(Slice.Row, area);
        Icons.Picture(ui, studio.Definition, new Rectangle(area.X + 10f, area.Y + 12f, 92f, 92f));
        float x = area.X + 116f;
        float width = area.Width - 130f;
        var research = studio.Queue.FirstOrDefault();
        var workplace = studio.Workplace!;
        string? holdup = research is null ? "걸린 연구가 없습니다" : Holdup(studio);
        ui.Label(new Rectangle(x, area.Y + 12f, 116f, 26f), $"연구시설 {number}", 21f, Palette.BronzeLight, bold: true);
        ui.Label(new Rectangle(x + 120f, area.Y + 12f, width - 120f, 26f), holdup ?? research!.Name, 21f, holdup is null ? Palette.Text : Palette.Warning);
        ui.Bar(new Rectangle(x, area.Y + 44f, width, 18f), research is null ? 0f : (float)Game.Laboratory.Progress(research), Slice.BarBlue);
        int coming = Game.Units.Count(u => u.Order is WorkOrder order && order.Structure == studio);
        ui.Label(new Rectangle(x, area.Y + 72f, 160f, 30f), $"작업자 {workplace.Workers.Count}/{workplace.Capacity}", 20f, Palette.Dim);
        if (ui.Button(new Rectangle(area.X + area.Width - 190f, area.Y + 70f, 176f, 34f), "작업자 보내기", research is not null && coming < workplace.Capacity, size: 20f,
            note: () => new Note("작업자 보내기").Add("쉬고 있는 가장 가까운 유닛이 들어갑니다.")))
            SendWorker(studio);
    }

    private void SendWorker(Structure studio)
    {
        var hand = Game.Units
            .Where(u => u.IsCommandable && u.IsPresent && u.Order is null && u.Target is null)
            .MinBy(u => Vector2.Distance(u.Position, studio.Area.Center));
        if (hand is null)
            desk.Complain(Words.Of(Refusal.NoWorker));
        else
            desk.Do(new WorkCommand([hand.Id], studio.Id));
    }
}
