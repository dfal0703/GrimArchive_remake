using System.Numerics;
using Grim.Adapter.Play;
using Grim.Core.Data;
using Grim.Core.Units;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.UI;

/// <summary>첫 침입을 맞는 동안 띄우는 조작 안내. 시키지는 않는다. 다 해 보거나 침입이 끝나면 사라진다.</summary>
internal sealed class Lesson(Desk desk, Ui ui)
{
    /// <summary>안내의 위 끝.</summary>
    public const float Top = Hud.MenuTop - 70f;

    private const float FadeSeconds = 0.6f;

    /// <summary>다 해 본 것을 알아볼 만큼은 남겨 둔다(초).</summary>
    private const float LastSeconds = 1.2f;

    private static readonly (string Keys, string Use)[] Steps =
        [("왼쪽 누르기", "고르기"), ("오른쪽 누르기", "이동, 공격"), ("Space", "일시정지"), ("1  2  3", "배속")];

    private readonly bool[] _isDone = new bool[Steps.Length];
    private float _alpha;
    private float _left = LastSeconds;

    public bool IsShown => _alpha > 0f;

    public void Update(float dt)
    {
        if (_left <= 0f && !IsShown)
            return;
        _isDone[0] |= !desk.Selection.IsEmpty;
        _isDone[1] |= desk.Game.Units.Any(u => u is { Side: Side.Dungeon, Order: MoveOrder or AttackOrder });
        _isDone[2] |= desk.IsPaused;
        _isDone[3] |= desk.Speed > 1;
        bool isOver = desk.Game.Invasions.Arrived > 0 && !desk.Game.Expeditions.Parties.Any(p => p.Present.Any());
        if (isOver || _isDone.All(d => d))
            _left -= dt;
        // 카드 줄이나 큰 창과 자리가 겹치면 비켜 준다.
        bool isShown = _left > 0f && desk is { Tool: ToolKind.Hand, Window: WindowKind.None };
        _alpha = Math.Clamp(_alpha + (isShown ? dt : -dt) / FadeSeconds, 0f, 1f);
    }

    public void Run()
    {
        if (!ui.IsDrawing || !IsShown)
            return;
        const float Size = 22f;
        const float Gap = 34f;
        float width = Gap;
        foreach (var (keys, use) in Steps)
            width += Canvas.TextWidth(keys, Size, true) + 10f + Canvas.TextWidth(use, Size) + Gap;
        var area = new Rectangle((Canvas.Width - width) / 2f, Top, width, 48f);
        ui.Theme.Draw(Slice.Tooltip, area, Color.White.WithAlpha(0.94f * _alpha));
        var at = new Vector2(area.X + Gap, area.Y + 12f);
        for (int i = 0; i < Steps.Length; i++)
        {
            var (keys, use) = Steps[i];
            Canvas.Text(keys, at, Size, (_isDone[i] ? Palette.Off : Palette.BronzeLight).WithAlpha(_alpha), bold: true);
            at.X += Canvas.TextWidth(keys, Size, true) + 10f;
            Canvas.Text(use, at, Size, (_isDone[i] ? Palette.Off : Palette.Text).WithAlpha(_alpha));
            at.X += Canvas.TextWidth(use, Size) + Gap;
        }
    }
}
