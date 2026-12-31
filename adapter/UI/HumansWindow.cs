using System.Numerics;
using Grim.Adapter.Play;
using Grim.Core;
using Grim.Core.Commands;
using Grim.Core.Data;
using Grim.Core.Humans;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.UI;

/// <summary>인류 진영 창. 인류가 무엇을 알고 무엇을 꾸미는지, 연구한 만큼만 엿본다.</summary>
internal sealed class HumansWindow(Desk desk, Ui ui)
{
    private enum Page
    {
        Fieldbook,
        Map,
        Dispatch,
        Disruption,
    }

    private static readonly (Page Page, string Name, HumanInsight Insight)[] Pages =
    [
        (Page.Fieldbook, "야전도감", HumanInsight.Fieldbook),
        (Page.Map, "인류 지도", HumanInsight.Map),
        (Page.Dispatch, "출정 정보", HumanInsight.Dispatch),
        (Page.Disruption, "인류 방해", HumanInsight.DelayRaid),
    ];

    private readonly Fieldbook _fieldbook = new(desk, ui);
    private readonly HumanMap _map = new(desk, ui);
    private Page _page;

    private Game Game => desk.Game;

    public void Run()
    {
        if (Windows.Open(desk, ui, WindowKind.Humans, Windows.Wide, "인류", Slice.Header) is not { } inner)
            return;
        const float TabWidth = 206f;
        for (int i = 0; i < Pages.Length; i++)
        {
            if (ui.Tab(new Rectangle(inner.X + i * (TabWidth + 6f), inner.Y - 4f, TabWidth, 44f), Pages[i].Name, Pages[i].Page == _page))
                _page = Pages[i].Page;
        }
        var body = new Rectangle(inner.X, inner.Y + 48f, inner.Width, inner.Height - 48f);
        var current = Pages[(int)_page];
        if (!Game.Laboratory.Has(current.Insight))
        {
            ui.Frame(Slice.Inset, body);
            ui.Label(body, $"‘{ResearchFor(current.Insight).Name}’ 연구가 필요합니다.", 25f, Palette.Dim, TextAlign.Center);
            return;
        }
        switch (_page)
        {
            case Page.Fieldbook:
                _fieldbook.Run(body);
                break;
            case Page.Map:
                _map.Run(body);
                break;
            case Page.Dispatch:
                Dispatch(body);
                break;
            default:
                Disrupt(body);
                break;
        }
    }

    private ResearchDefinition ResearchFor(HumanInsight insight) =>
        Game.Data.Research.Values.First(r => r.Effects.Any(e => e is InsightResearch found && found.Insight == insight));

    /// <summary>다음 침공이 몇 번째이고 언제 오는지를 맨 위에 적은 틀.</summary>
    private void Frame(Rectangle area)
    {
        ui.Frame(Slice.Inset, area);
        ui.Label(new Rectangle(area.X + 24f, area.Y + 16f, area.Width - 48f, 36f), $"{Game.Invasions.Arrived + 1}차 침공 · {Words.WhenNext(Game.Invasions)}", 27f, Palette.BronzeLight, bold: true);
    }

    private void Dispatch(Rectangle area)
    {
        Frame(area);
        var invasions = Game.Invasions;
        if (invasions.Next.Count == 0)
        {
            ui.Label(area, "아직 출정할 파티가 정해지지 않았습니다.", 25f, Palette.Dim, TextAlign.Center);
            return;
        }
        const float Height = 176f;
        float y = area.Y + 66f;
        foreach (var plan in invasions.Next)
        {
            var row = new Rectangle(area.X + 16f, y, area.Width - 32f, Height);
            y += Height + 12f;
            ui.Frame(Slice.Row, row);
            ui.Label(new Rectangle(row.X + 20f, row.Y + 12f, 400f, 32f), plan.Name, 26f, bold: true);
            ui.Label(new Rectangle(row.X + row.Width - 420f, row.Y + 12f, 400f, 32f), Words.Of(plan.Mission, plan.Quarry), 24f, Palette.Warning, TextAlign.Right);
            for (int i = 0; i < plan.Members.Count; i++)
            {
                var member = plan.Members[i];
                var slot = new Rectangle(row.X + 20f + i * 138f, row.Y + 52f, 84f, 84f);
                Icons.Portrait(ui, member, slot);
                ui.Label(new Rectangle(slot.X - 20f, slot.Y + 88f, 124f, 24f), member.Name, 19f, Palette.Text, TextAlign.Center);
            }
        }
    }

    private void Disrupt(Rectangle area)
    {
        Frame(area);
        var invasions = Game.Invasions;
        var tuning = Game.Tuning.Humans;
        ui.Label(new Rectangle(area.X + 24f, area.Y + 54f, area.Width - 48f, 28f), "침공마다 한 가지만 걸 수 있습니다.", 22f, Palette.Dim);
        (HumanInsight Way, string Effect)[] ways =
        [
            (HumanInsight.DelayRaid, $"도착이 {tuning.DelaySeconds:0}초 늦어집니다."),
            (HumanInsight.WeakenRaid, $"최대 체력이 {tuning.WeakenRatio * 100.0:0}% 줄어든 채로 옵니다."),
            (HumanInsight.UnsettleRaid, "정신력이 크게 떨어진 채로 옵니다."),
        ];
        var cards = new Rectangle(area.X + 16f, area.Y + 104f, area.Width - 32f, 240f);
        for (int i = 0; i < ways.Length; i++)
        {
            var (way, effect) = ways[i];
            var card = cards.Column(i, ways.Length, 16f);
            bool isChosen = invasions.Disruption == way;
            ui.Frame(isChosen ? Slice.RowSelected : Slice.Row, card);
            ui.Label(new Rectangle(card.X, card.Y + 26f, card.Width, 34f), Words.Of(way), 28f, isChosen ? Palette.BronzeLight : Palette.Text, TextAlign.Center, bold: true);
            ui.Paragraph(new Vector2(card.X + 28f, card.Y + 84f), card.Width - 56f, effect, 22f, Palette.Dim);
            if (isChosen)
                ui.Label(new Rectangle(card.X, card.Y + 176f, card.Width, 40f), "걸어 두었습니다", 23f, Palette.Good, TextAlign.Center);
            else if (ui.Button(new Rectangle(card.X + 50f, card.Y + 176f, card.Width - 100f, 46f), "방해하기", invasions.CheckDisrupt(way) is null))
                desk.Do(new DisruptCommand(way));
        }
    }
}
