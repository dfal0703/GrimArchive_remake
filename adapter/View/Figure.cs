using System.Numerics;
using Grim.Core.Data;
using Grim.Core.Units;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.View;

/// <summary>유닛 하나의 화면 속 모습. 걸음과 자세, 맞은 티처럼 게임의 판정과 상관없는 것만 갖고 있다.</summary>
internal sealed class Figure
{
    /// <summary>한 칸짜리 몸의 그림 한 칸이 차지하는 크기(칸).</summary>
    public const float SheetSize = 1.46f;

    /// <summary>발을 한 번 바꿀 때까지 걷는 거리(칸).</summary>
    private const float StepLength = 0.46f;

    private const float StrikeSeconds = 0.26f;
    private const float HurtSeconds = 0.22f;
    private const float EvadeSeconds = 0.3f;
    private const float AppearSeconds = 0.45f;

    /// <summary>난전에서는 뒤에서 맞는 일이 이어지므로, 기습이라는 말은 이만큼 쉬었다가 다시 띄운다.</summary>
    private const float SurpriseSeconds = 4f;

    private readonly SpriteSheet _sheet;
    private readonly Gait _gait;
    private readonly float _phase;
    private Vector2 _before;
    private Vector2 _now;
    private float _stride;
    private float _strike;
    private float _hurt;
    private float _evade;
    private float _appear;
    private float _surprise;
    private Vector2 _lunge;
    private Vector2 _recoil;

    /// <summary>나타날 때 걸어 나오기 시작하는 곳. 지금 자리에서 잰 거리다.</summary>
    private Vector2 _origin;

    /// <summary>몸을 움직이는 버릇. 다리가 없는 장난감은 걷는 그림 대신 흔들리거나 통통 뛴다.</summary>
    private enum Gait
    {
        Walk,
        Tumble,
        Hop,
        Roll,
        Still,
    }

    /// <param name="appears">막 나타났는지. 화면을 열 때 이미 있던 유닛은 처음부터 온전히 보인다</param>
    public Figure(Unit unit, SpriteBank sprites, bool appears)
    {
        Unit = unit;
        _sheet = sprites.Sheet($"units/{unit.Definition.Look.Sheet}");
        _gait = unit.Definition.Look.Sheet switch
        {
            "tumbler" => Gait.Tumble,
            "matryoshka" => Gait.Hop,
            "ambulance" => Gait.Roll,
            "marble_tower" => Gait.Still,
            "little_lord" => Gait.Hop,
            _ => Gait.Walk,
        };
        _phase = unit.Id * 1.7f % MathF.Tau;
        _before = _now = Position = unit.Position;
        IsMirrored = unit.Facing is Facing.NorthEast or Facing.East or Facing.SouthEast;
        _appear = appears ? 0f : AppearSeconds;
    }

    public Unit Unit { get; }

    /// <summary>화면 프레임에 맞춰 이은 몸 한가운데의 자리(칸).</summary>
    public Vector2 Position { get; private set; }

    /// <summary>오른쪽을 보는지. 원본 그림은 모두 왼쪽을 본다.</summary>
    public bool IsMirrored { get; private set; }

    /// <summary>그림 한 칸의 크기(칸).</summary>
    public float Size => SheetSize * (float)Unit.Definition.Look.Scale * Unit.Definition.Size.Width;

    /// <summary>발이 닿는 자리. 앞뒤 순서도 이것으로 정한다.</summary>
    public Vector2 Foot => Position + new Vector2(0f, Unit.Definition.Size.Height / 2f - 0.16f);

    /// <summary>머리 꼭대기의 자리.</summary>
    public Vector2 Head => Foot - new Vector2(0f, Size * 0.82f);

    /// <summary>몸통 한가운데. 맞는 자리와 쏘는 자리로 쓴다.</summary>
    public Vector2 Chest => Foot - new Vector2(0f, Size * 0.38f);

    /// <summary>게임이 한 스텝 나아갈 때마다 부른다.</summary>
    public void Track()
    {
        _before = _now;
        _now = Unit.Position;
        _stride += Vector2.Distance(_before, _now);
    }

    /// <summary>다른 층으로 건너왔다. 있던 자리에는 계단으로 걸어 들어가며 흐려지는 모습을 남기고, 건너편 계단에서 걸어 나온다.</summary>
    /// <param name="into">들어간 계단의 한가운데(칸)</param>
    /// <param name="outOf">나온 계단의 한가운데(칸)</param>
    public void Climb(Effects effects, Vector2 into, Vector2 outOf)
    {
        var (foot, way, isMirrored) = (Foot, into - Position, into.X > Position.X);
        effects.Add(AppearSeconds, t => _sheet.Draw(
            Pick(t < 0.5f ? "walk1" : "walk2"), foot + way * t, Size, isMirrored, Color.White.WithAlpha(1f - t)));
        _before = _now = Unit.Position;
        _origin = outOf - _now;
        _appear = 0f;
    }

    /// <param name="blend">다음 스텝까지 온 비율(0~1)</param>
    /// <param name="dt">화면의 시간이 아니라 게임이 나아간 시간(초). 멈추면 자세도 멈춘다</param>
    public void Update(float blend, float dt)
    {
        _strike = Math.Max(0f, _strike - dt);
        _hurt = Math.Max(0f, _hurt - dt);
        _evade = Math.Max(0f, _evade - dt);
        _appear = Math.Min(AppearSeconds, _appear + dt);
        _surprise = Math.Max(0f, _surprise - dt);
        Position = Vector2.Lerp(_before, _now, blend) + _origin * (1f - Ease.OutCubic(_appear / AppearSeconds));
        Turn();
    }

    private void Turn()
    {
        float look = Unit.Walk.IsMoving || Unit.Target is null ? Unit.Facing.Step().X : Unit.Target.Position.X - Position.X;
        if (MathF.Abs(look) > 0.3f)
            IsMirrored = look > 0f;
    }

    /// <summary>기술이 나갔다. 겨눈 쪽으로 몸을 내지른다.</summary>
    public void Strike(Vector2 toward, float weight)
    {
        _strike = StrikeSeconds;
        var direction = toward - Position;
        _lunge = direction.LengthSquared() < 0.01f ? Vector2.Zero : Vector2.Normalize(direction) * Math.Min(0.34f, 0.2f * weight);
        if (MathF.Abs(direction.X) > 0.3f)
            IsMirrored = direction.X > 0f;
    }

    /// <summary>맞았다. 때린 쪽의 반대로 움찔한다.</summary>
    public void Flinch(Vector2? from)
    {
        _hurt = HurtSeconds;
        var away = Position - (from ?? Position);
        _recoil = away.LengthSquared() < 0.01f ? Vector2.Zero : Vector2.Normalize(away) * 0.14f;
    }

    public void Evade() => _evade = EvadeSeconds;

    /// <summary>기습을 당했다. 그 말을 띄울 차례면 참이다.</summary>
    public bool Surprise()
    {
        if (_surprise > 0f)
            return false;
        _surprise = SurpriseSeconds;
        return true;
    }

    // 그리기

    public void DrawShadow()
    {
        if (Unit.Definition.Structure)
            return;
        float width = 0.27f * Unit.Definition.Size.Width;
        Canvas.Ellipse(Foot + new Vector2(0f, 0.01f), width, width * 0.4f, Color.Black.WithAlpha(0.34f));
    }

    /// <param name="faded">환각이 걷혀 빛이 바랜 장난감인지</param>
    /// <param name="outline">둘레에 두를 색. null이면 두르지 않는다</param>
    public void Draw(float time, bool faded, Color? outline)
    {
        var (pose, stretch, degrees, lift) = Pose(time);
        float strike = _strike / StrikeSeconds;
        var foot = Foot + new Vector2(0f, -lift) + _lunge * Ease.Pulse(strike) + _recoil * Ease.InCubic(_hurt / HurtSeconds);
        if (Unit.Has(StatusKind.Stun) || Unit.Has(StatusKind.Stagger))
            foot.X += MathF.Sin(time * 38f) * 0.02f;

        float appear = _appear / AppearSeconds;
        var color = Color.White.WithAlpha(Math.Clamp(appear * 2f, 0f, 1f));
        if (faded && !Unit.IsHuman)
            color = Canvas.Rgb(0xb9b0ad).WithAlpha(color.A / 255f);
        if (appear < 1f && _origin == Vector2.Zero)
            stretch *= new Vector2(Ease.OutBack(appear), Ease.OutBack(appear));

        if (outline is { } line)
            _sheet.DrawOutline(pose, foot, Size, IsMirrored, line, 0.035f, stretch, degrees);
        if (_hurt > HurtSeconds * 0.45f)
        {
            // 건물은 여럿에게 쉬지 않고 맞는 일이 많아, 똑같이 번쩍이면 내내 하얗게 보인다.
            float flash = Unit.Definition.Structure ? 0.25f : 0.75f;
            _sheet.DrawBlended(pose, foot, Size, IsMirrored, Color.White.WithAlpha(flash), color, stretch, degrees);
        }
        else if (Unit.Has(StatusKind.Poison))
            _sheet.DrawBlended(pose, foot, Size, IsMirrored, Canvas.Rgb(0x6fbf3a).WithAlpha(0.22f + 0.1f * MathF.Sin(time * 5f)), color, stretch, degrees);
        else if (Unit.Has(StatusKind.Lock))
            _sheet.DrawBlended(pose, foot, Size, IsMirrored, Canvas.Rgb(0xc8b890).WithAlpha(0.45f), color, stretch, degrees);
        else
            _sheet.Draw(pose, foot, Size, IsMirrored, color, stretch, degrees);
    }

    private (string Pose, Vector2 Stretch, float Degrees, float Lift) Pose(float time)
    {
        float breath = MathF.Sin(time * 2.1f + _phase);
        var stretch = new Vector2(1f - breath * 0.008f, 1f + breath * 0.014f);
        if (_gait == Gait.Still)
            return ("idle", Vector2.One, 0f, 0f);
        if (Unit.Has(StatusKind.PlayDead))
            return (Pick("death"), stretch, 0f, 0f);
        if (_hurt > 0f || Unit.IsHelpless)
            return (Pick("hit"), stretch, 0f, 0f);
        if (_evade > 0f)
            return (Pick("evade"), stretch, 0f, 0.08f * Ease.Pulse(_evade / EvadeSeconds));
        if (_strike > 0f)
            return (Pick("fight"), new Vector2(1.04f, 0.98f), 0f, 0f);
        if (Unit.Cast is { IsWindingUp: true } cast)
        {
            // 뒤로 젖히며 힘을 모은다. 오래 준비하는 기술일수록 크게 젖힌다.
            float gather = Ease.OutCubic((float)(cast.Elapsed / Math.Max(0.05, cast.Windup)));
            float lean = gather * (cast.Windup > 0.6 ? 11f : 6f) * (IsMirrored ? -1f : 1f);
            return (Pick(SkillLook.Of(cast.Skill).Windup, "ready"), new Vector2(1f + 0.03f * gather, 1f - 0.04f * gather), lean, 0f);
        }
        if (Unit.Walk.IsMoving && Unit.Walk.Blocked <= 0.0)
            return Stride(time);
        if (_gait == Gait.Tumble)
            return (IsTense ? Pick("ready2", "ready") : "idle", stretch, MathF.Sin(time * 2.3f + _phase) * 4f, 0f);
        return (IsTense ? Pick("ready") : "idle", stretch, 0f, 0f);
    }

    /// <summary>싸우는 중이거나 싸움이 막 끝나 둘러보는 중인지.</summary>
    private bool IsTense => Unit.Target is not null || Unit.Alert > 0.0;

    private (string Pose, Vector2 Stretch, float Degrees, float Lift) Stride(float time)
    {
        float swing = _stride / StepLength + _phase;
        bool left = (int)MathF.Floor(swing) % 2 == 0;
        float bounce = MathF.Abs(MathF.Sin(swing * MathF.PI));
        return _gait switch
        {
            Gait.Tumble => (left ? "walk1" : "walk2", Vector2.One, MathF.Sin(swing * MathF.PI) * 9f, 0f),
            Gait.Hop => ("idle", new Vector2(1f - 0.05f * bounce, 1f + 0.05f * bounce), MathF.Sin(swing * MathF.PI) * 6f, 0.12f * bounce),
            Gait.Roll => ("idle", new Vector2(1f, 1f + 0.015f * MathF.Sin(time * 30f)), MathF.Sin(time * 17f) * 1.2f, 0f),
            _ => (left ? "walk1" : "walk2", Vector2.One, 0f, 0.05f * bounce),
        };
    }

    /// <summary>앞에서부터 시트에 있는 첫 자세.</summary>
    private string Pick(string pose, string otherwise = "ready") =>
        _sheet.Has(pose) ? pose : _sheet.Has(otherwise) ? otherwise : "idle";
}
