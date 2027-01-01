using System.Numerics;
using Grim.Core;
using Grim.Core.Combat;
using Grim.Core.Data;
using Grim.Core.Units;
using Grim.Core.World;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.View;

/// <summary>던전에서 일어난 일마다 연출과 소리를 붙인다.</summary>
/// <param name="figures">지금 화면에 있는 유닛들의 모습. StageView가 채운다</param>
internal sealed class Reactions(
    Game game, CameraRig rig, SoundBank sounds, Effects effects, SpeechView speech, ScreenShake shake, IReadOnlyDictionary<Unit, Figure> figures)
{
    /// <summary>모습들을 새로 고친 뒤에, 일어난 차례대로 부른다.</summary>
    public void Show(GameEvent happened)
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
            case ShotSpent { Shot: var shot } when game.Territory.IsLit(shot.Cast.Caster.Room) || game.Territory.IsLit(shot.Target.Room):
                var end = MissileLook.PlaceOf(shot);
                effects.Spark(end, -shot.Direction, SkillLook.Of(shot.Skill).Color, 0.3f);
                effects.Dust(end, 3);
                Hear(GameSounds.Chop, shot.Position, 0.3f);
                break;
            case Harmed harmed when Sees(harmed.Target) is { } hurt:
                hurt.Flinch(null);
                effects.Text(hurt.Head, $"{harmed.Damage:0}", harmed.Status == StatusKind.Poison ? Canvas.Rgb(0xa6e05a) : Canvas.Rgb(0xffc0a0), 24f);
                break;
            case Healed healed when Sees(healed.Target) is { } mended && healed.Amount >= 1.0:
                effects.Heal(mended.Chest, Canvas.Rgb(0x9be08a));
                effects.Text(mended.Head, $"+{healed.Amount:0}", Canvas.Rgb(0x9be08a));
                break;
            case StatusApplied applied when Sees(applied.Target) is { } touched:
                OnStatus(touched, applied.Kind);
                break;
            case ShellBroken broken when Sees(broken.Target) is { } cracked:
                effects.Debris(cracked.Chest, Canvas.Rgb(0xc04848), 12);
                effects.Ring(cracked.Chest, 0.9f, Canvas.Rgb(0xffd0c0));
                Hear(GameSounds.Crack, cracked.Position);
                break;
            case Shifted shifted when Sees(shifted.Unit) is { } moved:
                OnShifted(moved, shifted);
                break;
            case Spawned spawned when Sees(spawned.Unit) is { } born && spawned.Unit.Summoner is not null:
                effects.Circle(born.Foot, spawned.Unit.Definition.Size.Width * 0.8f, Canvas.Rgb(0xe8b0ff));
                break;
            case UnitProduced produced when Sees(produced.Unit) is { } fresh:
                effects.Smoke(fresh.Foot, 6, Canvas.Rgb(0xe8e0d8), 0.3f);
                Hear(GameSounds.Produced, fresh.Position);
                break;
            case Died died when figures.TryGetValue(died.Unit, out var fallen) && game.Territory.IsLit(died.Unit.Room):
                OnDied(fallen);
                break;
            case Climbed climbed when figures.TryGetValue(climbed.Unit, out var climber):
                var stairway = game.Dungeon.Entrance;
                var arrived = climbed.Unit.Room.Floor;
                climber.Climb(effects, stairway.Beyond(arrived).Area.Center, stairway.On(arrived).Area.Center);
                break;
            case Vanished vanished when game.Dungeon.RoomAt(Cell.At(vanished.At)) is { } place && game.Territory.IsLit(place):
                effects.Smoke(vanished.At, 7, Canvas.Rgb(0xd8c8e8), 0.32f);
                break;
            case Said said when Sees(said.Speaker) is { } speaker:
                speech.Say(speaker, said.Topic, said.Subject);
                break;
            case DoorMoved door:
                Hear(door.Door.IsOpen ? GameSounds.DoorOpen : GameSounds.DoorShut, door.Door.Area.Center);
                break;
            case DoorBroken broken when game.Territory.IsKnown(broken.Door):
                foreach (var cell in broken.Door.Area.Cells())
                    effects.Debris(cell.Center, Canvas.Rgb(0x7a5434), 10);
                Shake(broken.Door.Area.Center, 0.45f);
                Hear(GameSounds.DoorBreak, broken.Door.Area.Center);
                break;
            case DoorBuilt built:
                effects.Ring(built.Door.Area.Center, 1.2f, Tints.Plan);
                Hear(GameSounds.Built, built.Door.Area.Center);
                break;
            case SiteStruck struck:
                OnSiteStruck(struck);
                break;
            case StructureBuilt built:
                OnRaised(built.Structure);
                break;
            case StructureMoved moved:
                OnRaised(moved.Structure);
                break;
            case StructureLost lost:
                foreach (var cell in lost.Structure.Area.Cells())
                    effects.Debris(cell.Center, Canvas.Rgb(0xa88a78), 7);
                effects.Smoke(lost.Structure.Area.Center, 10, Canvas.Rgb(0x6a6068), 0.4f);
                if (!lost.Dismantled)
                    Hear(GameSounds.Collapse, lost.Structure.Area.Center);
                break;
            case RelicSeized seized:
                effects.Smoke(seized.Relic.Area.Center, 6, Canvas.Rgb(0xd8c8a8), 0.3f);
                Hear(GameSounds.Crack, seized.Relic.Area.Center);
                break;
            case TrapSprung sprung:
                OnTrap(sprung);
                break;
            case TrapDisarmed disarmed when game.Territory.IsLit(disarmed.Trap.Room):
                effects.Text(disarmed.Trap.Area.Center - new Vector2(0f, 0.8f), "해제 성공", Canvas.Rgb(0x8fe07a));
                break;
            case TrapFumbled fumbled when game.Territory.IsLit(fumbled.Trap.Room):
                // 바로 이어 함정이 움직이며 띄우는 글과 겹치지 않게 조금 위에 둔다.
                effects.Text(fumbled.Trap.Area.Center - new Vector2(0f, 1.3f), "해제 실패", Canvas.Rgb(0xff8a7a));
                break;
            case ResourceGained gained:
                OnGained(gained);
                break;
            case ItemRuined ruined:
                effects.Smoke(ruined.At.Center, 5, Canvas.Rgb(0x8a7a78));
                break;
            case CoreChanged changed:
                OnCore(changed.Change);
                break;
            case RoomCleared cleared:
                effects.Ring(cleared.Room.Area.Center, Math.Max(cleared.Room.Area.Width, cleared.Room.Area.Height) * 0.7f, Canvas.Rgb(0xffe2a0), 1.1f, 0.4f);
                break;
            case IllusionLifted:
                Shake(game.Core.Heart.Area.Center, 1f);
                break;
        }
    }

    /// <summary>플레이어에게 보이는 유닛이면 그 모습.</summary>
    private Figure? Sees(Unit unit) => figures.TryGetValue(unit, out var figure) && game.Territory.CanSee(unit) ? figure : null;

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
        var aim = cast.Target is { } target && figures.TryGetValue(target, out var other) ? other.Chest : from + cast.Facing.Step().ToVector();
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
                effects.Slash(from + Vector2.Normalize(toward) * reach * 0.35f, angle, 0.55f * body + 0.25f * look.Weight, turn, look.Color, 0.3f + 0.08f * look.Weight);
                Hear(look.Weight > 2f ? GameSounds.HeavySwing : GameSounds.Slash, caster.Position, 0.7f);
                break;
            case Swing.Spin:
                effects.Slash(from, angle, 1.05f, 1.5f, look.Color, 0.4f, 0.2f);
                Hear(GameSounds.Slash, caster.Position, 0.6f);
                break;
            case Swing.Thrust:
                effects.Thrust(from + Vector2.Normalize(toward) * 0.2f, aim + Vector2.Normalize(toward) * 0.35f, look.Color, 0.14f + 0.05f * look.Weight);
                Hear(GameSounds.Thrust, caster.Position, 0.7f);
                break;
            case Swing.Bash:
                effects.Trail(from, from + toward * 0.7f, look.Color.WithAlpha(0.7f), 0.5f);
                Hear(GameSounds.Swing, caster.Position, 0.6f);
                break;
            case Swing.Smash:
                foreach (var cell in cast.Cells)
                {
                    effects.Ring(cell.Center, 0.95f, look.Color, 0.4f, 0.2f);
                    effects.Dust(cell.Center, 8);
                    effects.Debris(cell.Center, Canvas.Rgb(0x9a8878), 5);
                }
                if (IsOnScreen(caster.Position))
                    Shake(caster.Position, 0.3f);
                Hear(GameSounds.Smash, caster.Position);
                break;
            case Swing.Shot:
                effects.Spark(from + Vector2.Normalize(toward) * 0.45f, toward, look.Color, 0.6f * look.Weight);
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
                effects.String(from + new Vector2(caster.IsMirrored ? 0.3f : -0.3f, -0.1f), aim, look.Color);
                Hear(GameSounds.Pluck, caster.Position, 0.8f);
                break;
            case Swing.Bless:
                effects.Ring(aim, 0.7f, look.Color, 0.5f, 0.1f);
                if (cast.Target is not null && toward.Length() > 0.6f)
                    effects.Trail(from, aim, look.Color.WithAlpha(0.6f), 0.2f);
                Hear(GameSounds.Bless, caster.Position, 0.7f);
                break;
            case Swing.Shout:
                effects.Ring(from, 1.5f, look.Color, 0.45f, 0.14f);
                effects.Ring(from, 1.5f, look.Color, 0.45f, 0.1f, 0.12f);
                Hear(GameSounds.Shout, caster.Position, 0.8f);
                break;
            case Swing.Point:
                if (cast.Target is { } marked && figures.TryGetValue(marked, out var figure))
                    effects.Mark(() => figure.Head, look.Color);
                Hear(GameSounds.Whistle, caster.Position, 0.8f);
                break;
            case Swing.Call:
                effects.Circle(caster.Foot, 0.9f, look.Color);
                if (look.Weight > 2f)
                    Shake(caster.Position, 0.7f);
                break;
        }
    }

    private void OnStruck(Struck struck)
    {
        if (Sees(struck.Target) is not { } target)
            return;
        var attacker = figures.GetValueOrDefault(struck.Attacker);
        var look = SkillLook.Of(struck.Skill);
        var push = attacker is null ? Vector2.UnitX : target.Position - attacker.Position;
        switch (struck.Result)
        {
            case StrikeResult.Hit:
                target.Flinch(attacker?.Position);
                bool isBig = struck.Critical || struck.Ambush;
                float weight = isBig ? look.Weight * 1.4f : look.Weight;
                effects.Spark(target.Chest, push, struck.Skill.Nature == DamageNature.Magic ? look.Color : Canvas.Rgb(0xffe0b0), weight);
                string note = struck.Ambush && target.Surprise() ? " 기습" : struck.Critical ? "!" : "";
                effects.Text(
                    target.Head, $"{struck.Damage:0}{note}",
                    isBig ? Canvas.Rgb(0xffcf4a) : struck.Target.Side == Side.Dungeon ? Canvas.Rgb(0xff9a8a) : Color.White, isBig ? 34f : 26f);
                if (isBig && IsOnScreen(target.Position))
                    Shake(target.Position, 0.22f);
                Hear(weight > 1.5f ? GameSounds.HeavyHit : GameSounds.Hit, target.Position);
                break;
            case StrikeResult.Guarded:
                target.Flinch(attacker?.Position);
                effects.Ring(target.Chest, 0.55f, Canvas.Rgb(0xbfd0e8), 0.25f, 0.14f);
                effects.Text(target.Head, $"{struck.Damage:0} 막음", Canvas.Rgb(0xb8c4d8), 23f);
                Hear(GameSounds.Guard, target.Position);
                break;
            case StrikeResult.Evaded:
                target.Evade();
                effects.Text(target.Head, "회피", Canvas.Rgb(0xa8e4d8), 23f);
                Hear(GameSounds.Evade, target.Position, 0.7f);
                break;
            case StrikeResult.Blinked:
                target.Evade();
                effects.Text(target.Head, "점멸", Canvas.Rgb(0xc8b0ff), 23f);
                Hear(GameSounds.Magic, target.Position, 0.7f);
                break;
            case StrikeResult.Parried:
                target.Strike(attacker?.Position ?? target.Position, 1f);
                effects.Spark(target.Chest, push, Color.White, 1.6f);
                effects.Text(target.Head, "패링", Canvas.Rgb(0xffe08a), 28f);
                Hear(GameSounds.Parry, target.Position);
                break;
        }
    }

    private void OnStatus(Figure touched, StatusKind kind)
    {
        switch (kind)
        {
            case StatusKind.Stun:
                effects.Text(touched.Head, "기절", Canvas.Rgb(0xffe08a), 23f);
                break;
            case StatusKind.Root:
                effects.Ring(touched.Foot, 0.6f, Canvas.Rgb(0xff5a48), 0.5f);
                effects.Text(touched.Head, "정지", Canvas.Rgb(0xff8a7a), 23f);
                break;
            case StatusKind.Taunt:
                effects.Text(touched.Head, "도발", Canvas.Rgb(0xff9a7a), 23f);
                break;
            case StatusKind.AttackUp:
                effects.Text(touched.Head, "공격력 증가", Canvas.Rgb(0xffb04a), 23f);
                break;
            case StatusKind.Slow:
                effects.Text(touched.Head, "느려짐", Canvas.Rgb(0xa0c8e8), 23f);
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
        effects.Trail(shifted.From + lift, moved.Unit.Body.Center + lift, color, 0.6f);
        effects.Dust(shifted.From + new Vector2(0f, 0.3f));
    }

    private void OnDied(Figure fallen)
    {
        bool isHuman = fallen.Unit.IsHuman;
        effects.Smoke(fallen.Foot, 5, Canvas.Rgb(isHuman ? 0x5a3a40u : 0xd8ccc0u), 0.34f);
        if (!isHuman)
            effects.Debris(fallen.Chest, Canvas.Rgb(0xd0a860), 9);
        effects.Icon("vfx/skull", fallen.Head, Canvas.Rgb(isHuman ? 0xf0dcdcu : 0xe0d0f0u), 0.42f, 1.0f);
        if (fallen.Unit.Definition.Boss || fallen.Unit.Definition.Size.Width > 1)
            Shake(fallen.Position, 0.9f);
        Hear(isHuman ? GameSounds.HumanDown : GameSounds.ToyDown, fallen.Position);
    }

    private void OnSiteStruck(SiteStruck struck)
    {
        var area = struck.Site.Area;
        var hitter = figures.GetValueOrDefault(struck.Attacker);
        var at = hitter is null ? area.Center : Nearest(area, hitter.Position);
        if (game.Dungeon.RoomAt(area.Corner) is { } room && !game.Territory.IsKnown(room))
            return;
        hitter?.Strike(at, 1f);
        effects.Spark(at, at - (hitter?.Position ?? at), Canvas.Rgb(0xffd8a0), 0.7f);
        effects.Debris(at, struck.Site is Door ? Canvas.Rgb(0x8a6238) : Canvas.Rgb(0xb09a8a), 3);
        Hear(struck.Site is Door ? GameSounds.DoorKnock : GameSounds.Chop, at, 0.8f);
    }

    /// <summary>시설을 다 세웠다. 새로 지었든 옮겨 왔든 같다.</summary>
    private void OnRaised(Structure structure)
    {
        effects.Ring(structure.Area.Center, structure.Area.Width * 0.9f, Tints.Plan, 0.5f);
        effects.Smoke(structure.Area.Center, 8, Canvas.Rgb(0xe8e0d8));
        Hear(GameSounds.Built, structure.Area.Center);
    }

    private void OnTrap(TrapSprung sprung)
    {
        var at = sprung.Trap.Area.Center;
        switch (sprung.Trap.Definition.Trap!.Kind)
        {
            case TrapKind.Blast:
                effects.Blast(at, 1.3f);
                if (IsOnScreen(at))
                    Shake(at, 0.6f);
                Hear(GameSounds.Blast, at);
                break;
            case TrapKind.Bind:
                effects.Ring(at, 1.1f, Canvas.Rgb(0xf0d0a0));
                effects.Text(at - new Vector2(0f, 0.8f), "붙잡힘", Canvas.Rgb(0xf0d0a0));
                Hear(GameSounds.Snap, at);
                break;
            default:
                effects.Spark(at, new Vector2(0f, -1f), Canvas.Rgb(0xff8ab0), 1.6f);
                Hear(GameSounds.Spring, at);
                break;
        }
    }

    private void OnGained(ResourceGained gained)
    {
        var at = gained.At - new Vector2(0f, 1.1f);
        if (gained.Amount.Energy >= 1.0)
            effects.Text(at, $"+{gained.Amount.Energy:0}", Canvas.Rgb(0x8fe07a), 28f);
        if (gained.Amount.Shards >= 1.0)
            effects.Text(at - new Vector2(0f, 0.4f), $"+{gained.Amount.Shards:0}", Canvas.Rgb(0xb79cff), 28f);
        Hear(GameSounds.Gain, gained.At, 0.6f);
    }

    private void OnCore(CoreChange change)
    {
        var at = game.Core.Heart.Area.Center;
        switch (change)
        {
            case CoreChange.Activated or CoreChange.Restored:
                for (int i = 0; i < 4; i++)
                    effects.Ring(at, 7f, Canvas.Rgb(0xffd27a), 1.2f, 0.5f, i * 0.18f);
                Shake(at, 0.7f);
                break;
            case CoreChange.Destroyed:
                effects.Blast(at, 2.6f);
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
        float distance = Vector2.Distance(at, rig.Camera.Center) * rig.Camera.Scale / (Canvas.Width / 2f);
        sounds.Play(sound, volume * Math.Clamp(1.25f - distance * 0.7f, 0f, 1f));
    }

    private void Shake(Vector2 at, float strength)
    {
        if (IsHere(at))
            shake.Kick(strength);
    }

    /// <summary>비추고 있는 층의 일인지.</summary>
    private bool IsHere(Vector2 at) => game.Dungeon.FloorAt(Cell.At(at)) == rig.Floor;

    private bool IsOnScreen(Vector2 at) => Raylib.CheckCollisionPointRec(at, rig.Camera.Visible);

    private static Vector2 Average(IReadOnlyList<Cell> cells) => cells.Aggregate(Vector2.Zero, (sum, c) => sum + c.Center) / cells.Count;

    private static Vector2 Nearest(CellRect area, Vector2 to) => new(
        Math.Clamp(to.X, area.X + 0.2f, area.Right - 0.2f), Math.Clamp(to.Y, area.Y + 0.2f, area.Bottom - 0.2f));
}
