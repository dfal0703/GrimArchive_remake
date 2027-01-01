using Grim.Adapter.Play;
using Grim.Adapter.View;
using Grim.Core;
using Grim.Core.Commands;
using Grim.Core.Data;
using Grim.Core.World;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.UI;

/// <summary>고른 것의 사정과, 거기에 시킬 수 있는 일. 무엇을 골랐는지에 따라 알맞은 패널을 쌓는다.</summary>
internal sealed class SelectionPanel
{
    private const float Width = 392f;
    private const float Top = 84f + MiniMap.Size + 34f;

    public const float Left = Canvas.Width - Hud.Margin - Width;

    private readonly Desk _desk;
    private readonly Ui _ui;
    private readonly PanelStack _stack;
    private readonly UnitPanel _units;
    private readonly StructurePanel _structures;
    private readonly SitePanel _sites;

    public SelectionPanel(Desk desk, Ui ui, BuildTool build, PlacementTool placement)
    {
        _desk = desk;
        _ui = ui;
        _stack = new PanelStack(ui);
        _units = new UnitPanel(desk, ui, _stack, placement);
        _sites = new SitePanel(desk, ui, _stack, build);
        _structures = new StructurePanel(desk, ui, _stack, _sites);
    }

    private Game Game => _desk.Game;

    public bool IsShown => !_desk.Selection.IsEmpty && _desk.Tool != ToolKind.Placement;

    public void Run()
    {
        if (!IsShown)
            return;
        // 틀은 내용보다 먼저 그리므로, 내용이 얼마나 긴지 미리 놓아 본다.
        var area = new Rectangle(Left, Top, Width, 0f);
        _ui.Measure(() => Fill(area));
        // 내용이 길면 화면 아래로 넘치지 않게 그만큼 위로 올린다.
        area = area with { Y = Math.Min(Top, Canvas.Height - Hud.Margin - _stack.Height), Height = _stack.Height };
        _ui.Panel("selection", area, Slice.Panel);
        Fill(area);
    }

    /// <summary>고른 것에 맞는 내용을 위에서부터 쌓는다.</summary>
    private void Fill(Rectangle area)
    {
        _stack.Begin(area);
        switch (_desk.Selection)
        {
            case { Units: [var unit] }:
                _units.One(unit);
                break;
            case { Units.Count: > 1 } selection:
                _units.Many(selection.Units);
                break;
            case { Structure: { } structure }:
                _structures.Show(structure);
                break;
            case { Door: { } door }:
                Show(door);
                break;
            case { Item: { } item }:
                Show(item);
                break;
        }
    }

    private void Show(Door door)
    {
        bool isOurs = door is { IsStanding: true, Owner: Side.Dungeon };
        _stack.Title(door.IsWidened ? "넓은 문" : "문", isOurs);
        _ui.Label(_stack.Take(26f), $"{door.A.Name} – {door.B.Name}", 21f, Palette.Dim);
        _ui.Label(_stack.Take(28f), !door.IsStanding ? "부서짐" : door.IsOpen ? "열림" : "닫힘", 24f, door.IsStanding ? Palette.Text : Palette.Danger);
        if (door.IsStanding)
        {
            _stack.Line("소유", Words.Of(door.Owner), Tints.Of(door.Owner));
            _stack.Gauge(door.Health, door.MaxHealth, Slice.BarRed);
        }
        if (isOurs && door.Job is null)
        {
            Refusal? refusal = !Game.Core.LetsFacilitiesRun ? Refusal.CoreBroken
                : door.IsOpen && Game.Territory.HasBodiesNear(door) ? Refusal.UnitsNearDoor
                : null;
            if (_ui.Button(_stack.Take(46f), door.IsOpen ? "닫기" : "열기", refusal is null, size: 24f, note: () => new Note(door.IsOpen ? "문 닫기" : "문 열기").Add(refusal is { } why ? Words.Of(why) : "", Palette.Danger)))
                _desk.Do(new DoorCommand(door.Id, !door.IsOpen));
        }
        _sites.Show(door);
    }

    private void Show(Item item)
    {
        _stack.Title(Words.Of(item), item.Side == Side.Dungeon);
        if (item is { Kind: ItemKind.Corpse, Of: { } unit })
        {
            var top = _stack.Take(80f);
            Icons.Portrait(_ui, unit, new Rectangle(top.X, top.Y, 80f, 80f), Canvas.Rgb(0xa8a0a8));
            var value = Game.Industry.ValueOf(item);
            var line = new Rectangle(top.X + 94f, top.Y + 8f, top.Width - 94f, 26f);
            _ui.Label(line, $"생명 에너지 {Words.Whole(value.Energy, false)}", 21f, Palette.Energy);
            _ui.Label(line with { Y = top.Y + 40f }, value.Shards >= 0.5 ? $"영혼 파편 {Words.Whole(value.Shards, false)}" : "", 21f, Palette.Shard);
        }
        else if (item.Kind == ItemKind.CoreShard)
        {
            _stack.Text("코어를 수복할 때 쓰면 비용이 절반으로 줄어듭니다.");
        }
        if (item.Kind is not (ItemKind.Corpse or ItemKind.Salvage))
            return;
        string use = item.Kind == ItemKind.Corpse ? "정제 시설로 나르기" : "거두기";
        if (_stack.Buttons((use, true, () => new Note("나르기").Add("쉬고 있는 가장 가까운 유닛이 갑니다."))) == 0 && item.At is { } cell)
            _desk.SendNearest(cell.Center, units => new CollectCommand(units, item.Id));
    }
}
