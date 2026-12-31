using System.Diagnostics;
using System.Numerics;
using Grim.Adapter.UI;
using Grim.Core.Commands;
using Grim.Engine;
using Raylib_cs;

namespace Grim.Adapter.Scenes;

/// <summary>저장한 판을 되살리는 장면. 처음부터 다시 돌리므로 몇 초가 걸린다.</summary>
public sealed class LoadScene(GameContext context, GameRecord record) : Scene
{
    /// <summary>한 프레임에 이만큼(밀리초) 돌리고 화면을 새로 그린다.</summary>
    private const int SliceMilliseconds = 28;

    private readonly Replay _replay = new(context.Data, record, context.Save.Codex.Open(record.Seed));
    private Ui _ui = null!;
    private bool _hasFailed;

    public override void Enter() => _ui = new Ui(Host);

    public override void Update(float dt)
    {
        if (Host.Input.Pressed(KeyboardKey.Escape))
            Host.SwitchTo(new TitleScene(context));
        _ui.Update([Failure]);
        if (_hasFailed)
            return;
        var watch = Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < SliceMilliseconds)
        {
            if (!_replay.Advance(120))
                continue;
            if (_replay.IsFaithful)
                Host.SwitchTo(PlayScene.Resume(context, _replay.Session));
            else
                _hasFailed = true;
            return;
        }
    }

    public override void Draw()
    {
        TitleScene.DrawBackdrop(Host, 0.7f);
        var bar = new Rectangle(Canvas.Width / 2f - 320f, Canvas.Height / 2f, 640f, 26f);
        if (!_hasFailed)
        {
            Canvas.OutlinedText("던전을 되살리는 중", new Vector2(Canvas.Width / 2f, bar.Y - 56f), 34f, Palette.Text, Color.Black, TextAlign.Center);
            _ui.Theme.Draw(Slice.BarTrack, bar);
            float width = (bar.Width - 4f) * (float)_replay.Progress;
            if (width >= 4f)
                _ui.Theme.Draw(Slice.BarBronze, new Rectangle(bar.X + 2f, bar.Y + 2f, width, bar.Height - 4f));
        }
        _ui.Draw([Failure]);
    }

    private void Failure()
    {
        if (!_hasFailed)
            return;
        var area = Menus.Centered(720f, 260f);
        _ui.Panel("failure", area);
        var inner = _ui.Window(area, "이어하기");
        _ui.Label(new Rectangle(inner.X, inner.Y + 14f, inner.Width, 40f), "저장한 판을 되살리지 못했습니다.", 26f, align: TextAlign.Center);
        if (_ui.Button(new Rectangle(area.X + area.Width / 2f - 130f, area.Y + area.Height - 92f, 260f, 58f), "타이틀로", size: 26f))
            Host.SwitchTo(new TitleScene(context));
    }
}
