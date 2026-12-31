using System.Numerics;
using Raylib_cs;

namespace Grim.Adapter.Play;

/// <summary>알릴 일 하나.</summary>
/// <param name="At">누르면 화면이 옮겨 갈 자리</param>
internal sealed record Notice(string Text, Color Color, Vector2? At)
{
    public float Age { get; set; }
}

/// <summary>화면 왼쪽에 쌓이는 알림. 오래된 것은 저절로 사라진다.</summary>
internal sealed class Notices
{
    public const float Life = 9f;
    private const int Most = 6;

    private readonly List<Notice> _all = [];

    public IReadOnlyList<Notice> All => _all;

    public void Add(string text, Color color, Vector2? at = null)
    {
        // 같은 일이 거듭되면 줄을 늘리지 않고 새로 고친다.
        _all.RemoveAll(n => n.Text == text);
        _all.Add(new Notice(text, color, at));
        if (_all.Count > Most)
            _all.RemoveAt(0);
    }

    /// <param name="dt">화면의 시간(초). 게임이 멈춰 있어도 흐른다</param>
    public void Update(float dt)
    {
        foreach (var notice in _all)
            notice.Age += dt;
        _all.RemoveAll(n => n.Age >= Life);
    }

    public void Remove(Notice notice) => _all.Remove(notice);
}
