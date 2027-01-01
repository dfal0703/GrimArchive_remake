using System.Numerics;
using Grim.Core;
using Grim.Core.Data;
using Grim.Core.Units;
using Grim.Core.World;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.View;

/// <summary>던전 안의 모든 것을 앞뒤 순서에 맞춰 그린다.</summary>
internal sealed class StageView : IDisposable
{
    private readonly Game _game;
    private readonly CameraRig _rig;
    private readonly SpriteBank _sprites;
    private readonly DungeonView _dungeon;
    private readonly RoomBorders _borders;
    private readonly LightView _light;
    private readonly StructureView _structures;
    private readonly Effects _effects;
    private readonly SpeechView _speech = new();
    private readonly ScreenShake _shake = new();
    private readonly Reactions _reactions;
    private readonly Dictionary<Unit, Figure> _figures = [];
    private readonly List<(float Depth, Action Draw)> _standing = [];
    private float _time;
    private float _dust;

    /// <summary>왕이 쓰러져 환각이 걷혔는지. 장난감들의 빛이 바랜다.</summary>
    private bool _isFaded;

    public StageView(Game game, CameraRig rig, SpriteBank sprites, SoundBank sounds)
    {
        _game = game;
        _rig = rig;
        _sprites = sprites;
        _dungeon = new DungeonView(game, sprites);
        _borders = new RoomBorders(game);
        _light = new LightView(game);
        _structures = new StructureView(game, sprites);
        _effects = new Effects(sprites);
        _reactions = new Reactions(game, rig, sounds, _effects, _speech, _shake, _figures);
        foreach (var unit in game.Units)
            _figures[unit] = new Figure(unit, sprites, appears: false);
        _isFaded = !game.Units.Any(u => u is { Side: Side.Wild, Definition.Boss: true });
    }

    public Figure? FigureOf(Unit unit) => _figures.GetValueOrDefault(unit);

    /// <summary>지금 비추는 층에 있고, 플레이어에게 보이는지.</summary>
    public bool IsVisible(Unit unit) => unit.IsPresent && unit.Room.Floor == _rig.Floor && _game.Territory.CanSee(unit);

    public StructureView Structures => _structures;

    private WorldView Camera => _rig.Camera;

    /// <summary>깨어난 코어의 고동(0~1).</summary>
    private float CoreBeat => 0.5f + 0.5f * MathF.Sin(_time * 1.7f);

    // 시간

    /// <summary>게임이 한 스텝 나아갈 때마다, 그동안 일어난 일과 함께 부른다.</summary>
    public void Track(IReadOnlyList<GameEvent> events)
    {
        foreach (var happened in events)
        {
            if (happened is Spawned spawned)
                _figures[spawned.Unit] = new Figure(spawned.Unit, _sprites, appears: true);
            if (happened is RoomCleared cleared)
                _borders.Take(cleared.Room);
            _isFaded |= happened is IllusionLifted;
        }
        foreach (var figure in _figures.Values)
            figure.Track();
        foreach (var happened in events)
            _reactions.Show(happened);
        foreach (var unit in _figures.Keys.Where(u => !u.IsAlive).ToList())
            _figures.Remove(unit);
    }

    /// <param name="dt">화면의 시간(초)</param>
    /// <param name="gameDt">게임이 나아간 시간(초). 멈춰 두면 0이다</param>
    /// <param name="blend">다음 스텝까지 온 비율(0~1)</param>
    public void Update(float dt, float gameDt, float blend)
    {
        _time += gameDt;
        _dungeon.Update(dt);
        _borders.Update(dt);
        _light.Update(dt);
        _effects.Update(gameDt);
        _speech.Update(gameDt);
        _shake.Update(dt);
        Camera.Shake = _shake.Offset;
        foreach (var figure in _figures.Values)
            figure.Update(blend, gameDt);
        Smolder(gameDt);
    }

    /// <summary>많이 부서진 시설과 가동하는 시설이 가끔 뿜는 연기.</summary>
    private void Smolder(float dt)
    {
        _dust -= dt;
        if (_dust > 0f)
            return;
        _dust = 0.4f;
        foreach (var structure in _game.Dungeon.Structures)
        {
            if (!_structures.IsVisible(structure) || !structure.IsBuilt || structure.Definition.IsTrap || structure.Move is { Stage: not MoveStage.TakingApart })
                continue;
            var box = _structures.BoxOf(structure.Definition, structure.Area);
            var top = new Vector2(box.X + box.Width * 0.5f, box.Y + box.Height * 0.25f);
            if (structure.Health < structure.MaxHealth * 0.5)
                _effects.Smoke(top, 1, Canvas.Rgb(0x3c363e), 0.34f);
            else if (_structures.IsRunning(structure) && structure.Definition.Kind != StructureKind.Core)
                _effects.Smoke(top, 1, Canvas.Rgb(0xe8e0d8).WithAlpha(0.5f), 0.2f);
        }
    }

    // 그리기

    /// <summary>세계의 밝기를 따로 그려 둔다. Scene.Prepare에서 부른다.</summary>
    public void Prepare()
    {
        var map = _light.Begin(Camera);
        foreach (var torch in _dungeon.Torches)
        {
            float lit = _light.LitOf(torch.Room);
            if (lit > 0.01f)
                map.Glow(torch.At + new Vector2(0f, 0.9f), 4.6f * torch.Flicker(_time), Canvas.Rgb(0xff9a48).WithAlpha(0.6f * lit));
        }
        foreach (var door in _game.Dungeon.Doors)
        {
            if (!door.IsStanding || !_game.Territory.IsKnown(door))
                continue;
            foreach (var lamp in DungeonView.LampsOf(door))
                map.Glow(lamp, 0.8f, Tints.Of(door.Owner).WithAlpha(0.6f));
        }
        foreach (var figure in _figures.Values)
        {
            if (IsVisible(figure.Unit) && figure.Unit.Side == Side.Dungeon)
                map.Glow(figure.Position, 2.4f, Canvas.Rgb(0xb0b8d0).WithAlpha(0.22f));
        }
        foreach (var shot in _game.Fighting.Projectiles)
            map.Glow(shot.Position, 1.6f, SkillLook.Of(shot.Skill).Color.WithAlpha(0.5f));
        if ((_game.Core.State != CoreState.Broken || _structures.Restored > 0f) && _game.Territory.IsKnown(_game.Core.Heart.Room))
        {
            bool isActive = _game.Core.State == CoreState.Active;
            map.Glow(_game.Core.Heart.Area.Center, isActive ? 7f + CoreBeat : 3.2f, Canvas.Rgb(0xffb04a).WithAlpha(isActive ? 0.85f : _game.Core.State == CoreState.Broken ? 0.6f * _structures.Restored : 0.4f));
        }
        LightMap.End();
    }

    /// <param name="signs">벽에 걸린 이름표들이 차지한 자리(칸)</param>
    /// <param name="floor">유닛의 발밑, 바닥 바로 위에 더 그릴 것</param>
    public void Draw(Selection selection, object? pointed, IReadOnlyList<Rectangle> signs, Action floor)
    {
        Camera.Begin();
        var visible = Camera.Visible;
        _dungeon.DrawGround(visible, signs);
        _borders.Draw(visible);
        foreach (var structure in _game.Dungeon.Structures)
        {
            if (StructureView.IsFlat(structure) && _structures.IsVisible(structure))
                _structures.Draw(structure, _time, _isFaded);
        }
        _dungeon.DrawDoors();
        DrawThreats();
        floor();
        foreach (var figure in _figures.Values)
        {
            if (IsVisible(figure.Unit))
                DrawFooting(figure, selection.Contains(figure.Unit), pointed == figure.Unit);
        }
        DrawStanding(selection, pointed);
        foreach (var shot in _game.Fighting.Projectiles)
            MissileLook.Draw(shot, _sprites, _time);
        _effects.Draw();
        WorldView.End();

        _light.Map.Multiply();

        Camera.Begin();
        DrawBlooms();
        WorldView.End();
        _effects.DrawLabels(Camera);
    }

    /// <summary>말풍선은 체력 막대 같은 표시보다도 위에 뜬다.</summary>
    public void DrawSpeech() => _speech.Draw(Camera, figure => IsVisible(figure.Unit));

    /// <summary>발밑의 둥근 테. 어느 진영인지와 골랐는지를 보여 준다.</summary>
    private void DrawFooting(Figure figure, bool isSelected, bool isPointed)
    {
        figure.DrawShadow();
        if (figure.Unit.Definition.Structure)
            return;
        float width = 0.36f * figure.Unit.Definition.Size.Width;
        var color = Tints.Of(figure.Unit.Side);
        float pulse = isSelected ? 0.03f * MathF.Sin(_time * 5f) : 0f;
        DrawOval(figure.Foot, width + pulse, isSelected ? 0.055f : 0.032f, isSelected ? Tints.Picked : color.WithAlpha(isPointed ? 1f : 0.55f));
    }

    private static void DrawOval(Vector2 center, float radius, float thickness, Color color)
    {
        const int Steps = 28;
        var previous = center + new Vector2(radius, 0f);
        for (int i = 1; i <= Steps; i++)
        {
            var (sin, cos) = MathF.SinCos(MathF.Tau * i / Steps);
            var next = center + new Vector2(cos * radius, sin * radius * 0.46f);
            Raylib.DrawLineEx(previous, next, thickness, color);
            previous = next;
        }
    }

    /// <summary>곧 맞을 칸. 준비가 끝나 갈수록 진해진다.</summary>
    private void DrawThreats()
    {
        foreach (var unit in _game.Units)
        {
            if (unit.Cast is not { IsWindingUp: true, Skill.Damage: not null } cast || !IsVisible(unit) || cast.Skill.Kind == SkillKind.Basic && cast.Skill.Area == SkillArea.Target)
                continue;
            float gather = Math.Clamp((float)(cast.Elapsed / Math.Max(0.05, cast.Windup)), 0f, 1f);
            var color = Tints.Of(unit.Side);
            foreach (var cell in cast.Cells)
            {
                var box = new Rectangle(cell.X + 0.04f, cell.Y + 0.04f, 0.92f, 0.92f);
                Canvas.Rect(box, color.WithAlpha(0.16f + 0.1f * gather));
                float inner = 0.92f * gather;
                Canvas.Rect(cell.X + 0.5f - inner / 2f, cell.Y + 0.5f - inner / 2f, inner, inner, color.WithAlpha(0.26f));
                Canvas.Frame(box, 0.045f, color.WithAlpha(0.55f + 0.4f * gather));
            }
        }
    }

    /// <summary>서 있는 것들을 발끝의 높이 순서로 그린다. 아래에 있는 것이 앞이다.</summary>
    private void DrawStanding(Selection selection, object? pointed)
    {
        _standing.Clear();
        foreach (var structure in _game.Dungeon.Structures)
        {
            if (StructureView.IsFlat(structure) || !_structures.IsVisible(structure))
                continue;
            float alpha = HidesSomeone(structure) ? 0.5f : 1f;
            _standing.Add((structure.Area.Bottom - 0.05f, () => _structures.Draw(structure, _time, _isFaded, alpha)));
        }
        foreach (var item in _game.Dungeon.Items)
        {
            if (item.At is { } cell && _game.Dungeon.RoomAt(cell) is { } room && _game.Territory.IsKnown(room))
                _standing.Add((cell.Y + 0.62f, () => DrawPile(item, cell)));
        }
        foreach (var figure in _figures.Values)
        {
            if (!IsVisible(figure.Unit))
                continue;
            var outline = selection.Contains(figure.Unit) ? Tints.Picked
                : pointed == figure.Unit ? Canvas.Mix(Tints.Of(figure.Unit.Side), Color.White, 0.3f)
                : (Color?)null;
            _standing.Add((figure.Foot.Y, () => DrawFigure(figure, outline)));
        }
        _standing.Sort((a, b) => a.Depth.CompareTo(b.Depth));
        foreach (var (_, draw) in _standing)
            draw();
    }

    private void DrawFigure(Figure figure, Color? outline)
    {
        figure.Draw(_time, _isFaded, outline);
        for (int i = 0; i < figure.Unit.Load.Count; i++)
            ItemLook.Draw(figure.Unit.Load[i], figure.Head + new Vector2(0f, 0.12f - i * 0.24f), _sprites, _time, 0.62f);
        if (figure.Unit.Shield > 0.0)
        {
            var bubble = _sprites.Image("vfx/shield");
            Canvas.Ellipse(figure.Chest, figure.Size * 0.42f, figure.Size * 0.5f, Canvas.Rgb(0x8fcaff).WithAlpha(0.16f + 0.05f * MathF.Sin(_time * 4f)));
            float size = figure.Size * 1.05f;
            bubble.DrawTurned(figure.Chest, new Vector2(size, size), _time * 40f, Canvas.Rgb(0xaedcff).WithAlpha(0.7f));
        }
    }

    /// <summary>한 칸에 여럿이 쌓이면 조금씩 어긋나게 겹쳐 그린다.</summary>
    private void DrawPile(Item item, Cell cell)
    {
        int index = 0;
        foreach (var other in _game.Dungeon.ItemsAt(cell))
        {
            if (other == item)
                break;
            index++;
        }
        var shift = new Vector2(((index * 7 % 5) - 2) * 0.07f, -Math.Min(index, 5) * 0.12f);
        ItemLook.Draw(item, cell.Center + shift, _sprites, _time);
    }

    /// <summary>높은 시설이 바로 뒤에 선 유닛을 가리는지. 그러면 비쳐 보이게 그린다.</summary>
    private bool HidesSomeone(Structure structure)
    {
        var box = _structures.BoxOf(structure.Definition, structure.Area);
        if (box.Height < structure.Area.Height + 0.6f)
            return false;
        var behind = new Rectangle(box.X, box.Y, box.Width, box.Height - structure.Area.Height);
        foreach (var figure in _figures.Values)
        {
            if (IsVisible(figure.Unit) && Raylib.CheckCollisionPointRec(figure.Chest, behind))
                return true;
        }
        return false;
    }

    /// <summary>어둠 위에서도 스스로 빛나는 것들.</summary>
    private void DrawBlooms()
    {
        foreach (var torch in _dungeon.Torches)
        {
            float lit = _light.LitOf(torch.Room);
            if (lit > 0.01f)
                _light.Map.Bloom(torch.At, 0.62f * torch.Flicker(_time), Canvas.Rgb(0xff8a30).WithAlpha(0.42f * lit));
        }
        if (_game.Core.State == CoreState.Active)
        {
            var box = _structures.BoxOf(_game.Core.Heart.Definition, _game.Core.Heart.Area);
            _light.Map.Bloom(new Vector2(box.X + box.Width / 2f, box.Y + box.Height * 0.42f), 1.5f + 0.2f * CoreBeat, Canvas.Rgb(0xffb04a).WithAlpha(0.5f + 0.15f * CoreBeat));
        }
        foreach (var shot in _game.Fighting.Projectiles)
        {
            if (SkillLook.Of(shot.Skill) is { Missile: Missile.Light or Missile.Marble } look)
                _light.Map.Bloom(MissileLook.PlaceOf(shot), 0.6f, look.Color.WithAlpha(0.6f));
        }
    }

    public void Dispose() => _light.Dispose();
}
