using Grim.Adapter.View;
using Grim.Core.Commands;
using Grim.Core.Data;
using Grim.Core.Economy;
using Grim.Core.World;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.Play;

/// <summary>지을 것이나 옮길 시설을 고르고, 비치는 모습으로 자리를 맞춘 뒤 확정한다.</summary>
internal sealed class BuildTool(Desk desk)
{
    private Facing _facing = Facing.South;
    private Structure? _moving;
    private CellRect _area;

    /// <summary>지으려고 고른 것. 아직 고르지 않았으면 null이다.</summary>
    public StructureDefinition? Choice { get; private set; }

    /// <summary>옮길 곳을 고르고 있는 시설.</summary>
    public Structure? Moving => desk.Tool == ToolKind.Move ? _moving : null;

    /// <summary>비치는 모습으로 자리를 고르는 중인지. 이때 누르는 것은 곧 자리를 정하는 것이다.</summary>
    public bool IsAiming => Moving is not null || desk.Tool == ToolKind.Build && Choice is not null;

    /// <summary>마우스가 가리키는 자리에 놓을 수 없는 까닭.</summary>
    public Refusal? Why { get; private set; }

    /// <summary>이 시설을 옮길 곳을 고르기 시작한다.</summary>
    public void Move(Structure structure)
    {
        _moving = structure;
        _facing = structure.Move?.Target?.Facing ?? structure.Facing;
        Why = null;
        desk.Take(ToolKind.Move);
    }

    public void Toggle()
    {
        Choose(null);
        desk.Take(desk.Tool == ToolKind.Build ? ToolKind.Hand : ToolKind.Build);
    }

    public void Choose(StructureDefinition? definition)
    {
        Choice = Choice == definition ? null : definition;
        _facing = Facing.South;
    }

    /// <summary>90도 돌린다. 정사각형이 아닌 시설은 가로세로가 바뀐다.</summary>
    public void Turn() => _facing = _facing.Turn(2);

    /// <summary>마우스가 시설의 한가운데에 오게 놓은 자리.</summary>
    private CellRect AreaAt(StructureDefinition definition, Cell pointer)
    {
        var size = Construction.AreaOf(definition, pointer, _facing);
        return Construction.AreaOf(definition, new Cell(pointer.X - (size.Width - 1) / 2, pointer.Y - (size.Height - 1) / 2), _facing);
    }

    public void Update(Cell pointer, bool onDungeon)
    {
        if (Moving is { IsGone: true })
            desk.Take(ToolKind.Hand);
        Why = null;
        if (!IsAiming || !onDungeon)
            return;
        _area = AreaAt(Moving?.Definition ?? Choice!, pointer);
        Why = Moving is { } moved ? desk.Game.Hauling.Check(moved, _area.Corner, _facing) : desk.Game.Construction.Check(Choice!, _area.Corner, _facing);
        var input = desk.Host.Input;
        if (input.Left.Pressed || input.Right.Pressed)
            Confirm();
    }

    private void Confirm()
    {
        // 골라 둔 유닛이 있으면 그 유닛들이 맡고, 없으면 쉬는 유닛이 간다.
        int[] workers = desk.Selection.Commandable;
        var input = desk.Host.Input;
        if (Moving is { } structure)
        {
            if (desk.Do(new MoveStructureCommand(structure.Id, _area.Corner, _facing, workers)))
                desk.Take(ToolKind.Hand);
            return;
        }
        if (!desk.Do(new PlanCommand(Choice!.Id, _area.Corner, _facing, workers), GameSounds.Built))
            return;
        // Shift를 누르고 있으면 같은 것을 이어서 짓는다.
        if (!input.Shift)
            Choice = null;
    }

    public void DrawFloor()
    {
        var definition = Moving?.Definition ?? Choice!;
        var color = Why is null ? Tints.Plan : Canvas.Rgb(0xff5a4a);
        desk.Stage.Structures.DrawPlan(definition, _area, color, 0.7f);
        if (definition.NeedsFront)
            DrawFront(_area, color);
    }

    /// <summary>만든 유닛이 나오는 쪽을 화살촉으로 보여 준다.</summary>
    private void DrawFront(CellRect area, Color color)
    {
        var step = _facing.Step().ToVector();
        var side = new System.Numerics.Vector2(-step.Y, step.X);
        float reach = (_facing is Facing.East or Facing.West ? area.Width : area.Height) / 2f;
        var tip = area.Center + step * (reach + 0.75f);
        Canvas.Polygon([tip, tip - step * 0.4f + side * 0.35f, tip - step * 0.4f - side * 0.35f], color.WithAlpha(0.9f));
    }
}
