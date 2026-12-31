using System.Numerics;
using Grim.Core;
using Grim.Core.Combat;
using Grim.Core.Data;
using Grim.Core.Units;
using Grim.Core.World;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.View;

/// <summary>던전 안의 모든 것을 앞뒤 순서에 맞춰 그리고, 일어난 일에 연출과 소리를 붙인다.</summary>
internal sealed class StageView : IDisposable
{
    /// <summary>날아가는 것이 바닥에서 떠 있는 높이(칸).</summary>
    private static readonly Vector2 ShotHeight = new(0f, 0.42f);

    private readonly Game _game;
    private readonly CameraRig _rig;
    private readonly SpriteBank _sprites;
    private readonly SoundBank _sounds;
    private readonly DungeonView _dungeon;
    private readonly LightView _light;
    private readonly StructureView _structures;
    private readonly Effects _effects;
    private readonly SpeechView _speech = new();
    private readonly ScreenShake _shake = new();
    private readonly Dictionary<Unit, Figure> _figures = [];
    private readonly List<(float Depth, Action Draw)> _standing = [];
    private float _time;
    private float _dust;

    public StageView(Game game, CameraRig rig, SpriteBank sprites, SoundBank sounds)
    {
        _game = game;
        _rig = rig;
        _sprites = sprites;
        _sounds = sounds;
        _dungeon = new DungeonView(game, sprites);
        _light = new LightView(game);
        _structures = new StructureView(game, sprites);
        _effects = new Effects(sprites);
        foreach (var unit in game.Units)
            _figures[unit] = new Figure(unit, sprites, appears: false);
        IsFaded = !game.Units.Any(u => u is { Side: Side.Wild, Definition.Boss: true });
    }

    /// <summary>왕이 쓰러져 환각이 걷혔는지. 장난감들의 빛이 바랜다.</summary>
    public bool IsFaded { get; private set; }

    public Figure? FigureOf(Unit unit) => _figures.GetValueOrDefault(unit);

    /// <summary>지금 비추는 층에 있고, 플레이어에게 보이는지.</summary>
    public bool IsVisible(Unit unit) => unit.IsPresent && unit.Room.Floor == _rig.Floor && _game.Territory.CanSee(unit);

    public StructureView Structures => _structures;

    private WorldView Camera => _rig.Camera;

    // 시간

    /// <summary>게임이 한 스텝 나아갈 때마다, 그동안 일어난 일과 함께 부른다.</summary>
    public void Track(IReadOnlyList<GameEvent> events)
    {
        foreach (var happened in events)
        {
            if (happened is Spawned spawned)
                _figures[spawned.Unit] = new Figure(spawned.Unit, _sprites, appears: true);
        }
        foreach (var figure in _figures.Values)
            figure.Track();
        foreach (var happened in events)
            Handle(happened);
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
            if (!_structures.IsVisible(structure) || !structure.IsBuilt || structure.Definition.IsTrap)
                continue;
            var box = _structures.BoxOf(structure.Definition, structure.Area);
            var top = new Vector2(box.X + box.Width * 0.5f, box.Y + box.Height * 0.25f);
            if (structure.Health < structure.MaxHealth * 0.5)
                _effects.Smoke(top, 1, Canvas.Rgb(0x3c363e), 0.34f);
            else if (_structures.IsRunning(structure) && structure.Definition.Kind != StructureKind.Core)
                _effects.Smoke(top, 1, Canvas.Rgb(0xe8e0d8).WithAlpha(0.5f), 0.2f);
        }
    }

    // 일어난 일

    private void Handle(GameEvent happened)
    {
        switch (happened)
        {
            case CastStarted started:
                OnCast(started.Cast);
                break;
            case CastReleased released:
                OnRelease(released.Cast, released.Strike);
                break;
            case Struck struck:
                OnStruck(struck);
                break;
            case ShotSpent { Shot: var shot } when _game.Territory.IsLit(shot.Cast.Caster.Room) || _game.Territory.IsLit(shot.Target.Room):
                var end = shot.Position - ShotHeight;
                _effects.Spark(end, -shot.Direction, SkillLook.Of(shot.Skill).Color, 0.3f);
                _effects.Dust(end, 3);
                Hear(GameSounds.Chop, shot.Position, 0.3f);
                break;
            case Harmed harmed when Sees(harmed.Target) is { } hurt:
                hurt.Flinch(null);
                _effects.Text(hurt.Head, $"{harmed.Damage:0}", harmed.Status == StatusKind.Poison ? Canvas.Rgb(0xa6e05a) : Canvas.Rgb(0xffc0a0), 24f);
                break;
            case Healed healed when Sees(healed.Target) is { } mended && healed.Amount >= 1.0:
                _effects.Heal(mended.Chest, Canvas.Rgb(0x9be08a));
                _effects.Text(mended.Head, $"+{healed.Amount:0}", Canvas.Rgb(0x9be08a));
                break;
            case StatusApplied applied when Sees(applied.Target) is { } touched:
                OnStatus(touched, applied.Kind);
                break;
            case ShellBroken broken when Sees(broken.Target) is { } cracked:
                _effects.Debris(cracked.Chest, Canvas.Rgb(0xc04848), 12);
                _effects.Ring(cracked.Chest, 0.9f, Canvas.Rgb(0xffd0c0));
                Hear(GameSounds.Crack, cracked.Position);
                break;
            case Shifted shifted when Sees(shifted.Unit) is { } moved:
                OnShifted(moved, shifted);
                break;
            case Spawned spawned when Sees(spawned.Unit) is { } born && spawned.Unit.Summoner is not null:
                _effects.Circle(born.Foot, spawned.Unit.Definition.Size.Width * 0.8f, Canvas.Rgb(0xe8b0ff));
                break;
            case UnitProduced produced when Sees(produced.Unit) is { } fresh:
                _effects.Smoke(fresh.Foot, 6, Canvas.Rgb(0xe8e0d8), 0.3f);
                Hear(GameSounds.Produced, fresh.Position);
                break;
            case Died died when _figures.TryGetValue(died.Unit, out var fallen) && _game.Territory.IsLit(died.Unit.Room):
                OnDied(fallen);
                break;
            case Climbed climbed when _figures.TryGetValue(climbed.Unit, out var climber):
                var stairway = _game.Dungeon.Entrance;
                var arrived = climbed.Unit.Room.Floor;
                climber.Climb(_effects, stairway.Beyond(arrived).Area.Center, stairway.On(arrived).Area.Center);
                break;
            case Vanished vanished when _game.Dungeon.RoomAt(Cell.At(vanished.At)) is { } place && _game.Territory.IsLit(place):
                _effects.Smoke(vanished.At, 7, Canvas.Rgb(0xd8c8e8), 0.32f);
                break;
            case Said said when Sees(said.Speaker) is { } speaker:
                _speech.Say(speaker, said.Topic, said.Subject);
                break;
            case DoorMoved door:
                Hear(door.Door.IsOpen ? GameSounds.DoorOpen : GameSounds.DoorShut, door.Door.Area.Center);
                break;
            case DoorBroken broken when IsKnown(broken.Door):
                foreach (var cell in broken.Door.Area.Cells())
                    _effects.Debris(cell.Center, Canvas.Rgb(0x7a5434), 10);
                Shake(broken.Door.Area.Center, 0.45f);
                Hear(GameSounds.DoorBreak, broken.Door.Area.Center);
                break;
            case DoorBuilt built:
                _effects.Ring(built.Door.Area.Center, 1.2f, Canvas.Rgb(0x7fd4ff));
                Hear(GameSounds.Built, built.Door.Area.Center);
                break;
            case SiteStruck struck:
                OnSiteStruck(struck);
                break;
            case StructureBuilt built:
                _effects.Ring(built.Structure.Area.Center, built.Structure.Area.Width * 0.9f, Canvas.Rgb(0x7fd4ff), 0.5f);
                _effects.Smoke(built.Structure.Area.Center, 8, Canvas.Rgb(0xe8e0d8));
                Hear(GameSounds.Built, built.Structure.Area.Center);
                break;
            case StructureLost lost:
                foreach (var cell in lost.Structure.Area.Cells())
                    _effects.Debris(cell.Center, Canvas.Rgb(0xa88a78), 7);
                _effects.Smoke(lost.Structure.Area.Center, 10, Canvas.Rgb(0x6a6068), 0.4f);
                if (!lost.Dismantled)
                    Hear(GameSounds.Collapse, lost.Structure.Area.Center);
                break;
            case TrapSprung sprung:
                OnTrap(sprung);
                break;
            case ResourceGained gained:
                OnGained(gained);
                break;
            case ItemRuined ruined:
                _effects.Smoke(ruined.At.Center, 5, Canvas.Rgb(0x8a7a78));
                break;
            case CoreChanged changed:
                OnCore(changed.Change);
                break;
            case RoomCleared cleared:
                _effects.Ring(cleared.Room.Area.Center, Math.Max(cleared.Room.Area.Width, cleared.Room.Area.Height) * 0.7f, Canvas.Rgb(0xffe2a0), 1.1f, 0.4f);
                break;
            case IllusionLifted:
                IsFaded = true;
                Shake(_game.Core.Heart.Area.Center, 1f);
                break;
        }
    }

    /// <summary>플레이어에게 보이는 유닛이면 그 모습.</summary>
    private Figure? Sees(Unit unit) => _figures.TryGetValue(unit, out var figure) && _game.Territory.CanSee(unit) ? figure : null;

    private void OnCast(Cast cast)
    {
        if (Sees(cast.Caster) is not { } caster)
            return;
        var look = SkillLook.Of(cast.Skill);
        if (look.Swing == Swing.Smash || cast.Windup > 0.9)
            Hear(GameSounds.Gather, caster.Position, 0.6f);
        if (look.Swing == Swing.Call)
            Hear(GameSounds.Call, caster.Position);
    }

    private void OnRelease(Cast cast, int strike)
    {
        if (Sees(cast.Caster) is not { } caster)
            return;
        var look = SkillLook.Of(cast.Skill);
        var from = caster.Chest;
        var aim = cast.Target is { } target && _figures.TryGetValue(target, out var other) ? other.Chest : from + cast.Facing.Step().ToVector();
        // 앞쪽 한 칸이나 한 줄을 치는 기술은 대상이 아니라 정해 둔 칸을 향한다.
        if (cast.Skill.Area is SkillArea.Front or SkillArea.Line or SkillArea.FrontRow && cast.Cells.Count > 0)
            aim = Average(cast.Cells) - new Vector2(0f, 0.2f);
        else if (cast.Skill.Area == SkillArea.Ring && cast.Cells.Count > 0)
            aim = cast.Cells[Math.Min(strike, cast.Cells.Count - 1)].Center;
        var toward = aim - from;
        float angle = MathF.Atan2(toward.Y, toward.X);
        caster.Strike(aim, look.Weight);

        float body = cast.Caster.Definition.Size.Width;
        switch (look.Swing)
        {
            case Swing.Slash:
                float reach = Math.Clamp(toward.Length(), 0.7f, 1.4f) * (body > 1f ? 1.5f : 1f);
                float turn = strike % 2 == 0 ? 2.6f : -2.6f;
                _effects.Slash(from + Vector2.Normalize(toward) * reach * 0.35f, angle, 0.55f * body + 0.25f * look.Weight, turn, look.Color, 0.3f + 0.08f * look.Weight);
                Hear(look.Weight > 2f ? GameSounds.HeavySwing : GameSounds.Slash, caster.Position, 0.7f);
                break;
            case Swing.Spin:
                _effects.Slash(from, angle, 1.05f, 1.5f, look.Color, 0.4f, 0.2f);
                Hear(GameSounds.Slash, caster.Position, 0.6f);
                break;
            case Swing.Thrust:
                _effects.Thrust(from + Vector2.Normalize(toward) * 0.2f, aim + Vector2.Normalize(toward) * 0.35f, look.Color, 0.14f + 0.05f * look.Weight);
                Hear(GameSounds.Thrust, caster.Position, 0.7f);
                break;
            case Swing.Bash:
                _effects.Trail(from, from + toward * 0.7f, look.Color.WithAlpha(0.7f), 0.5f);
                Hear(GameSounds.Swing, caster.Position, 0.6f);
                break;
            case Swing.Smash:
                foreach (var cell in cast.Cells)
                {
                    _effects.Ring(cell.Center, 0.95f, look.Color, 0.4f, 0.2f);
                    _effects.Dust(cell.Center, 8);
                    _effects.Debris(cell.Center, Canvas.Rgb(0x9a8878), 5);
                }
                if (IsOnScreen(caster.Position))
                    Shake(caster.Position, 0.3f);
                Hear(GameSounds.Smash, caster.Position);
                break;
            case Swing.Shot:
                _effects.Spark(from + Vector2.Normalize(toward) * 0.45f, toward, look.Color, 0.6f * look.Weight);
                Hear(look.Missile switch
                {
                    Missile.Bullet => GameSounds.Gun,
                    Missile.Marble => GameSounds.Cannon,
                    Missile.Light => GameSounds.Magic,
                    Missile.Bottle => GameSounds.Swing,
                    _ => GameSounds.Bow,
                }, caster.Position, 0.8f);
                break;
            case Swing.String:
                _effects.String(from + new Vector2(caster.IsMirrored ? 0.3f : -0.3f, -0.1f), aim, look.Color);
                Hear(GameSounds.Pluck, caster.Position, 0.8f);
                break;
            case Swing.Bless:
                _effects.Ring(aim, 0.7f, look.Color, 0.5f, 0.1f);
                if (cast.Target is not null && toward.Length() > 0.6f)
                    _effects.Trail(from, aim, look.Color.WithAlpha(0.6f), 0.2f);
                Hear(GameSounds.Bless, caster.Position, 0.7f);
                break;
            case Swing.Shout:
                _effects.Ring(from, 1.5f, look.Color, 0.45f, 0.14f);
                _effects.Ring(from, 1.5f, look.Color, 0.45f, 0.1f, 0.12f);
                Hear(GameSounds.Shout, caster.Position, 0.8f);
                break;
            case Swing.Point:
                if (cast.Target is { } marked && _figures.TryGetValue(marked, out var figure))
                    _effects.Mark(() => figure.Head, look.Color);
                Hear(GameSounds.Whistle, caster.Position, 0.8f);
                break;
            case Swing.Call:
                _effects.Circle(caster.Foot, 0.9f, look.Color);
                if (look.Weight > 2f)
                    Shake(caster.Position, 0.7f);
                break;
        }
    }

    private void OnStruck(Struck struck)
    {
        if (Sees(struck.Target) is not { } target)
            return;
        var attacker = _figures.GetValueOrDefault(struck.Attacker);
        var look = SkillLook.Of(struck.Skill);
        var push = attacker is null ? Vector2.UnitX : target.Position - attacker.Position;
        switch (struck.Result)
        {
            case StrikeResult.Hit:
                target.Flinch(attacker?.Position);
                float weight = struck.Critical || struck.Ambush ? look.Weight * 1.4f : look.Weight;
                _effects.Spark(target.Chest, push, struck.Skill.Nature == DamageNature.Magic ? look.Color : Canvas.Rgb(0xffe0b0), weight);
                bool isBig = struck.Critical || struck.Ambush;
                string note = struck.Ambush && target.Surprise() ? " 기습" : struck.Critical ? "!" : "";
                _effects.Text(
                    target.Head, $"{struck.Damage:0}{note}",
                    isBig ? Canvas.Rgb(0xffcf4a) : struck.Target.Side == Side.Dungeon ? Canvas.Rgb(0xff9a8a) : Color.White, isBig ? 34f : 26f);
                if (isBig && IsOnScreen(target.Position))
                    Shake(target.Position, 0.22f);
                Hear(weight > 1.5f ? GameSounds.HeavyHit : GameSounds.Hit, target.Position);
                break;
            case StrikeResult.Guarded:
                target.Flinch(attacker?.Position);
                _effects.Ring(target.Chest, 0.55f, Canvas.Rgb(0xbfd0e8), 0.25f, 0.14f);
                _effects.Text(target.Head, $"{struck.Damage:0} 막음", Canvas.Rgb(0xb8c4d8), 23f);
                Hear(GameSounds.Guard, target.Position);
                break;
            case StrikeResult.Evaded:
                target.Evade();
                _effects.Text(target.Head, "회피", Canvas.Rgb(0xa8e4d8), 23f);
                Hear(GameSounds.Evade, target.Position, 0.7f);
                break;
            case StrikeResult.Blinked:
                target.Evade();
                _effects.Text(target.Head, "점멸", Canvas.Rgb(0xc8b0ff), 23f);
                Hear(GameSounds.Magic, target.Position, 0.7f);
                break;
            case StrikeResult.Parried:
                target.Strike(attacker?.Position ?? target.Position, 1f);
                _effects.Spark(target.Chest, push, Color.White, 1.6f);
                _effects.Text(target.Head, "패링", Canvas.Rgb(0xffe08a), 28f);
                Hear(GameSounds.Parry, target.Position);
                break;
        }
    }

    private void OnStatus(Figure touched, StatusKind kind)
    {
        switch (kind)
        {
            case StatusKind.Stun:
                _effects.Text(touched.Head, "기절", Canvas.Rgb(0xffe08a), 23f);
                break;
            case StatusKind.Root:
                _effects.Ring(touched.Foot, 0.6f, Canvas.Rgb(0xff5a48), 0.5f);
                _effects.Text(touched.Head, "정지", Canvas.Rgb(0xff8a7a), 23f);
                break;
            case StatusKind.Taunt:
                _effects.Text(touched.Head, "도발", Canvas.Rgb(0xff9a7a), 23f);
                break;
            case StatusKind.AttackUp:
                _effects.Text(touched.Head, "공격력 증가", Canvas.Rgb(0xffb04a), 23f);
                break;
            case StatusKind.Slow:
                _effects.Text(touched.Head, "느려짐", Canvas.Rgb(0xa0c8e8), 23f);
                break;
        }
    }

    private void OnShifted(Figure moved, Shifted shifted)
    {
        var color = shifted.Cause switch
        {
            StrikeResult.Blinked => Canvas.Rgb(0xb48aff),
            StrikeResult.Evaded => Canvas.Rgb(0xd8f0e8),
            _ => Canvas.Rgb(0xe8dcc8),
        };
        var lift = new Vector2(0f, -0.1f);
        _effects.Trail(shifted.From + lift, moved.Unit.Body.Center + lift, color, 0.6f);
        _effects.Dust(shifted.From + new Vector2(0f, 0.3f));
    }

    private void OnDied(Figure fallen)
    {
        bool isHuman = fallen.Unit.IsHuman;
        _effects.Smoke(fallen.Foot, 5, Canvas.Rgb(isHuman ? 0x5a3a40u : 0xd8ccc0u), 0.34f);
        if (!isHuman)
            _effects.Debris(fallen.Chest, Canvas.Rgb(0xd0a860), 9);
        _effects.Icon("vfx/skull", fallen.Head, Canvas.Rgb(isHuman ? 0xf0dcdcu : 0xe0d0f0u), 0.42f, 1.0f);
        if (fallen.Unit.Definition.Boss || fallen.Unit.Definition.Size.Width > 1)
            Shake(fallen.Position, 0.9f);
        Hear(isHuman ? GameSounds.HumanDown : GameSounds.ToyDown, fallen.Position);
    }

    private void OnSiteStruck(SiteStruck struck)
    {
        var area = struck.Site.Area;
        var hitter = _figures.GetValueOrDefault(struck.Attacker);
        var at = hitter is null ? area.Center : Nearest(area, hitter.Position);
        if (_game.Dungeon.RoomAt(area.Corner) is { } room && !_game.Territory.IsKnown(room))
            return;
        hitter?.Strike(at, 1f);
        _effects.Spark(at, at - (hitter?.Position ?? at), Canvas.Rgb(0xffd8a0), 0.7f);
        _effects.Debris(at, struck.Site is Door ? Canvas.Rgb(0x8a6238) : Canvas.Rgb(0xb09a8a), 3);
        Hear(struck.Site is Door ? GameSounds.DoorKnock : GameSounds.Chop, at, 0.8f);
    }

    private void OnTrap(TrapSprung sprung)
    {
        var at = sprung.Trap.Area.Center;
        switch (sprung.Trap.Definition.Trap!.Kind)
        {
            case TrapKind.Blast:
                _effects.Blast(at, 1.3f);
                if (IsOnScreen(at))
                    Shake(at, 0.6f);
                Hear(GameSounds.Blast, at);
                break;
            case TrapKind.Bind:
                _effects.Ring(at, 1.1f, Canvas.Rgb(0xf0d0a0));
                _effects.Text(at - new Vector2(0f, 0.8f), "붙잡힘", Canvas.Rgb(0xf0d0a0));
                Hear(GameSounds.Snap, at);
                break;
            default:
                _effects.Spark(at, new Vector2(0f, -1f), Canvas.Rgb(0xff8ab0), 1.6f);
                Hear(GameSounds.Spring, at);
                break;
        }
    }

    private void OnGained(ResourceGained gained)
    {
        var at = gained.At - new Vector2(0f, 1.1f);
        if (gained.Amount.Energy >= 1.0)
            _effects.Text(at, $"+{gained.Amount.Energy:0}", Canvas.Rgb(0x8fe07a), 28f);
        if (gained.Amount.Shards >= 1.0)
            _effects.Text(at - new Vector2(0f, 0.4f), $"+{gained.Amount.Shards:0}", Canvas.Rgb(0xb79cff), 28f);
        Hear(GameSounds.Gain, gained.At, 0.6f);
    }

    private void OnCore(CoreChange change)
    {
        var at = _game.Core.Heart.Area.Center;
        switch (change)
        {
            case CoreChange.Activated or CoreChange.Restored:
                for (int i = 0; i < 4; i++)
                    _effects.Ring(at, 7f, Canvas.Rgb(0xffd27a), 1.2f, 0.5f, i * 0.18f);
                Shake(at, 0.7f);
                break;
            case CoreChange.Destroyed:
                _effects.Blast(at, 2.6f);
                Shake(at, 1f);
                break;
        }
    }

    // 소리와 흔들림

    /// <summary>화면 가운데에서 멀수록 작게 들린다. 보이지 않는 방이나 다른 층에서 난 소리는 들리지 않는다.</summary>
    private void Hear(string sound, Vector2 at, float volume = 1f)
    {
        if (!IsHere(at))
            return;
        float distance = Vector2.Distance(at, Camera.Center) * Camera.Scale / (Canvas.Width / 2f);
        _sounds.Play(sound, volume * Math.Clamp(1.25f - distance * 0.7f, 0f, 1f));
    }

    private void Shake(Vector2 at, float strength)
    {
        if (IsHere(at))
            _shake.Kick(strength);
    }

    /// <summary>비추고 있는 층의 일인지.</summary>
    private bool IsHere(Vector2 at) => _game.Dungeon.FloorAt(Cell.At(at)) == _rig.Floor;

    private bool IsOnScreen(Vector2 at) => Raylib.CheckCollisionPointRec(at, Camera.Visible);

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
            if (!door.IsStanding || !IsKnown(door))
                continue;
            foreach (var lamp in DungeonView.LampsOf(door))
                map.Glow(lamp, 0.8f, Tints.Of(door.Owner).WithAlpha(0.6f));
        }
        foreach (var figure in _figures.Values)
        {
            if (IsVisible(figure.Unit) && figure.Unit.Side == Side.Dungeon)
                map.Glow(figure.Position, 2.4f, Canvas.Rgb(0xb0b8d0).WithAlpha(0.22f));
        }
        foreach (var projectile in _game.Fighting.Projectiles)
            map.Glow(projectile.Position, 1.6f, SkillLook.Of(projectile.Skill).Color.WithAlpha(0.5f));
        if ((_game.Core.State != CoreState.Broken || _structures.Restored > 0f) && _game.Territory.IsKnown(_game.Core.Heart.Room))
        {
            float beat = 0.5f + 0.5f * MathF.Sin(_time * 1.7f);
            bool isActive = _game.Core.State == CoreState.Active;
            map.Glow(_game.Core.Heart.Area.Center, isActive ? 7f + beat : 3.2f, Canvas.Rgb(0xffb04a).WithAlpha(isActive ? 0.85f : _game.Core.State == CoreState.Broken ? 0.6f * _structures.Restored : 0.4f));
        }
        LightMap.End();
    }

    /// <param name="floor">유닛의 발밑, 바닥 바로 위에 더 그릴 것</param>
    public void Draw(Selection selection, object? pointed, Action floor)
    {
        Camera.Begin();
        var visible = Camera.Visible;
        _dungeon.DrawGround(visible);
        foreach (var structure in _game.Dungeon.Structures)
        {
            if (StructureView.IsFlat(structure) && _structures.IsVisible(structure))
                _structures.Draw(structure, _time, IsFaded);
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
        DrawProjectiles();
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
        DrawOval(figure.Foot, width + pulse, isSelected ? 0.055f : 0.032f, isSelected ? Canvas.Rgb(0xfff0b0) : color.WithAlpha(isPointed ? 1f : 0.55f));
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
            _standing.Add((structure.Area.Bottom - 0.05f, () => _structures.Draw(structure, _time, IsFaded, alpha)));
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
            var outline = selection.Contains(figure.Unit) ? Canvas.Rgb(0xfff0b0)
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
        figure.Draw(_time, IsFaded, outline);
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

    private void DrawProjectiles()
    {
        foreach (var projectile in _game.Fighting.Projectiles)
        {
            var at = projectile.Position - ShotHeight;
            float degrees = MathF.Atan2(projectile.Direction.Y, projectile.Direction.X) * 180f / MathF.PI;
            var look = SkillLook.Of(projectile.Skill);
            var tail = projectile.Direction * 0.7f;
            Canvas.Polygon([at - tail, at + new Vector2(-projectile.Direction.Y, projectile.Direction.X) * 0.07f, at - new Vector2(-projectile.Direction.Y, projectile.Direction.X) * 0.07f], look.Color.WithAlpha(0.5f));
            switch (look.Missile)
            {
                case Missile.Bullet:
                    _sprites.Image("vfx/bullet").DrawTurned(at, new Vector2(0.42f, 0.42f), degrees);
                    break;
                case Missile.Marble:
                    Canvas.Circle(at, 0.16f, Canvas.Rgb(0x1c2a40));
                    Canvas.Circle(at, 0.13f, Canvas.Rgb(0x5a9ae0));
                    Canvas.Circle(at - new Vector2(0.04f, 0.05f), 0.045f, Color.White);
                    break;
                case Missile.Bottle:
                    var spin = Canvas.Direction(_time * 14f) * 0.12f;
                    Canvas.Line(at - spin, at + spin, 0.14f, Canvas.Rgb(0x2a4a18));
                    Canvas.Line(at - spin * 0.8f, at + spin * 0.8f, 0.09f, look.Color);
                    break;
                case Missile.Light:
                    Canvas.Line(at - projectile.Direction * 0.3f, at + projectile.Direction * 0.15f, 0.1f, look.Color);
                    Canvas.Circle(at + projectile.Direction * 0.15f, 0.09f, Color.White);
                    break;
                default:
                    _sprites.Image("vfx/arrow").Crisp().DrawTurned(at, new Vector2(0.7f, 0.7f), degrees);
                    break;
            }
        }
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
            float beat = 0.5f + 0.5f * MathF.Sin(_time * 1.7f);
            var box = _structures.BoxOf(_game.Core.Heart.Definition, _game.Core.Heart.Area);
            _light.Map.Bloom(new Vector2(box.X + box.Width / 2f, box.Y + box.Height * 0.42f), 1.5f + 0.2f * beat, Canvas.Rgb(0xffb04a).WithAlpha(0.5f + 0.15f * beat));
        }
        foreach (var projectile in _game.Fighting.Projectiles)
        {
            if (SkillLook.Of(projectile.Skill) is { Missile: Missile.Light or Missile.Marble } look)
                _light.Map.Bloom(projectile.Position - ShotHeight, 0.6f, look.Color.WithAlpha(0.6f));
        }
    }

    // 도우미

    private bool IsKnown(Door door) => _game.Territory.IsKnown(door.A) || _game.Territory.IsKnown(door.B);

    private static Vector2 Average(IReadOnlyList<Cell> cells) => cells.Aggregate(Vector2.Zero, (sum, c) => sum + c.Center) / cells.Count;

    private static Vector2 Nearest(CellRect area, Vector2 to) => new(
        Math.Clamp(to.X, area.X + 0.2f, area.Right - 0.2f), Math.Clamp(to.Y, area.Y + 0.2f, area.Bottom - 0.2f));

    public void Dispose() => _light.Dispose();
}
