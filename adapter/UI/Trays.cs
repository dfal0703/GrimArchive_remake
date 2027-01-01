using System.Numerics;
using Grim.Adapter.Play;
using Grim.Adapter.View;
using Grim.Core;
using Grim.Core.Data;
using Grim.Core.World;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.UI;

/// <summary>아래쪽 메뉴 위에 펼쳐지는 카드 줄. 건설할 것과 자리를 정할 유닛을 고른다.</summary>
internal sealed class Trays(Desk desk, Ui ui, BuildTool build, PlacementTool placement)
{
    private const float CardWidth = 118f;
    private const float CardHeight = 142f;
    private const float Gap = 8f;
    private const float TrayHeight = CardHeight + 32f;

    /// <summary>카드 줄의 위 끝.</summary>
    public const float Top = Hud.MenuTop - TrayHeight - 16f;

    private Game Game => desk.Game;

    // 건설

    public void Build()
    {
        if (desk.Tool != ToolKind.Build)
            return;
        var choices = Game.Industry.UnlockedStructures.ToList();
        float width = Math.Max(420f, choices.Count * (CardWidth + Gap) + 24f);
        var area = new Rectangle((Canvas.Width - width) / 2f, Top, width, TrayHeight);
        ui.Panel("build", area, Slice.Panel);
        if (choices.Count == 0)
        {
            ui.Label(area, "방을 확보하면 그 방에 있던 시설을 지을 수 있습니다.", 22f, Palette.Dim, TextAlign.Center);
            return;
        }
        for (int i = 0; i < choices.Count; i++)
        {
            var definition = choices[i];
            var card = new Rectangle(area.X + 16f + i * (CardWidth + Gap), area.Y + 16f, CardWidth, CardHeight);
            int count = Game.Construction.CountOf(definition);
            int? limit = Game.Construction.LimitOf(definition);
            bool isFull = limit is { } most && count >= most;
            bool isAble = !isFull && Game.Treasury.CanAfford(new Cost(definition.Cost)) && (!definition.NeedsCore || Game.Core.WasActivated);
            if (ui.Press(card, active: build.Choice == definition, note: () => Describe(definition, count, limit)))
                build.Choose(definition);
            var ink = isAble ? Color.White : Palette.Unable;
            Icons.Picture(ui, definition, new Rectangle(card.X + 21f, card.Y + 8f, 76f, 76f), ink);
            ui.Label(new Rectangle(card.X + 6f, card.Y + 88f, CardWidth - 12f, 22f), definition.Name, 18f, isAble ? Palette.Text : Palette.Off, TextAlign.Center);
            ui.Label(new Rectangle(card.X + 10f, card.Y + 112f, 60f, 22f), Words.Whole(definition.Cost), 19f, Game.Treasury.CanAfford(new Cost(definition.Cost)) ? Palette.Energy : Palette.Danger);
            if (limit is not null)
                ui.Label(new Rectangle(card.X + CardWidth - 60f, card.Y + 112f, 50f, 22f), $"{count}/{limit}", 18f, isFull ? Palette.Danger : Palette.Dim, TextAlign.Right);
        }
    }

    private Note Describe(StructureDefinition definition, int count, int? limit)
    {
        var note = new Note(definition.Name).Add(definition.Description).Add(new Cost(definition.Cost), Game.Treasury)
            .Add($"크기 {definition.Size.Width}×{definition.Size.Height} · 작업 {definition.BuildSeconds:0}초", Palette.Dim);
        if (limit is not null)
            note.Add($"건설 수량 {count}/{limit}", count >= limit ? Palette.Danger : Palette.Dim);
        if (definition.CoreRoomOnly)
            note.Add("코어가 있는 방에만 지을 수 있습니다.", Palette.Warning);
        return note.Add("R로 돌리고, Shift를 누른 채 이어서 지을 수 있습니다.", Palette.Off, 18f);
    }

    // 이동

    /// <summary>옮길 곳을 고르는 동안의 안내. 놓을 수 없는 자리면 까닭을 적는다.</summary>
    public void Move()
    {
        if (build.Moving is not { } structure)
            return;
        const float Width = 760f, Height = 56f;
        var area = new Rectangle((Canvas.Width - Width) / 2f, Hud.MenuTop - Height - 16f, Width, Height);
        ui.Panel("move", area, Slice.Panel);
        ui.Label(area, build.Why is { } why ? Words.Of(why) : $"{Korean.With(structure.Name, "을", "를")} 옮길 자리를 누르세요. R로 돌리고 Esc로 그만둡니다.",
            22f, build.Why is null ? Palette.Text : Palette.Danger, TextAlign.Center);
    }

    // 방어 배치

    public void Placement()
    {
        if (desk.Tool != ToolKind.Placement)
            return;
        if (placement.IsRefused())
        {
            placement.Leave();
            return;
        }
        Cards();
        Order();
    }

    private void Cards()
    {
        var waiting = placement.Unposted.ToList();
        const int Most = 9;
        float width = Math.Max(1060f, Math.Min(Most, waiting.Count) * 98f + 32f);
        var area = new Rectangle((Canvas.Width - width) / 2f, Top, width, TrayHeight);
        ui.Panel("placement", area, Slice.Panel);
        ui.Label(new Rectangle(area.X + 18f, area.Y + 12f, 300f, 26f), $"미배치 {waiting.Count}", 22f, Palette.BronzeLight, bold: true);

        float x = area.X + area.Width - 16f;
        if (Tool("닫기", 96f, true, null))
        {
            placement.Leave();
            return;
        }
        if (Tool("전체 이동 적용", 170f, placement.Posted().Any(), "자리를 정한 모든 유닛을 보냅니다."))
            placement.Send(placement.Posted());
        if (Tool("선택 이동 적용", 170f, placement.Hand.Any(u => u.Post is not null), "고른 유닛만 보냅니다."))
            placement.Send(placement.Hand);
        if (Tool("미배치", 106f, placement.Hand.Any(u => u.Post is not null), "고른 유닛의 자리를 지웁니다."))
            placement.Unplace();
        if (Tool("회전", 96f, true, "바라볼 쪽을 45도 돌립니다. (R)"))
            placement.Turn();

        for (int i = 0; i < Math.Min(Most, waiting.Count); i++)
        {
            var unit = waiting[i];
            var card = new Rectangle(area.X + 16f + i * 98f, area.Y + 58f, 90f, 100f);
            bool isHeld = placement.Hand.Contains(unit);
            if (ui.Press(card, active: isHeld, note: () => new Note(unit.Name).Add(unit.Room.Name, Palette.Dim)))
                placement.Pick(unit, desk.Host.Input.Shift);
            if (ui.IsDrawing)
                ui.Sprites.SheetOf(unit.Definition).Draw("idle", new Vector2(card.X + 45f, card.Y + 74f), 66f, mirrored: true);
            ui.Label(new Rectangle(card.X + 4f, card.Y + 75f, 82f, 20f), unit.Name, 16f, isHeld ? Palette.BronzeLight : Palette.Text, TextAlign.Center);
        }
        if (waiting.Count > Most)
            ui.Label(new Rectangle(area.X + 16f + Most * 98f, area.Y + 58f, 80f, 100f), $"+{waiting.Count - Most}", 26f, Palette.Dim, TextAlign.Center);

        bool Tool(string text, float wide, bool enabled, string? use)
        {
            x -= wide;
            var button = new Rectangle(x, area.Y + 10f, wide, 38f);
            x -= 6f;
            return ui.Button(button, text, enabled, size: 21f, note: use is null ? null : () => new Note(text).Add(use));
        }
    }

    /// <summary>미니맵 아래의 범위 표시와 배치 순서.</summary>
    private void Order()
    {
        var hand = placement.Hand;
        var map = MiniMap.Area;
        var area = new Rectangle(map.X, map.Y + map.Height + 8f, map.Width, 104f + (hand.Count > 0 ? 38f + Math.Min(8, hand.Count) * 44f : 0f));
        ui.Panel("order", area, Slice.Panel);
        if (ui.Button(new Rectangle(area.X + 12f, area.Y + 12f, area.Width - 24f, 38f), $"예상 시야 {(placement.ShowsSight ? "ON" : "OFF")}", active: placement.ShowsSight, size: 20f))
            placement.ShowsSight = !placement.ShowsSight;
        if (ui.Button(new Rectangle(area.X + 12f, area.Y + 54f, area.Width - 24f, 38f), $"기본 공격 {(placement.ShowsReach ? "ON" : "OFF")}", active: placement.ShowsReach, size: 20f))
            placement.ShowsReach = !placement.ShowsReach;
        if (hand.Count == 0)
            return;
        ui.Label(new Rectangle(area.X + 18f, area.Y + 102f, area.Width - 36f, 26f), "배치 순서", 20f, Palette.BronzeLight, bold: true);
        for (int i = 0; i < Math.Min(8, hand.Count); i++)
        {
            var unit = hand[i];
            var row = new Rectangle(area.X + 12f, area.Y + 134f + i * 44f, area.Width - 24f, 40f);
            if (ui.Row(row, selected: i == 0, note: () => new Note(unit.Name).Add("누르면 먼저 놓습니다.", Palette.Dim)))
            {
                placement.Advance(unit);
                return;
            }
            ui.Label(new Rectangle(row.X + 12f, row.Y, 26f, row.Height), $"{i + 1}", 20f, Palette.Dim);
            ui.Label(new Rectangle(row.X + 40f, row.Y, row.Width - 50f, row.Height), unit.Name, 20f, i == 0 ? Palette.BronzeLight : Palette.Text);
        }
    }
}
