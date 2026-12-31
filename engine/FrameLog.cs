using System.Diagnostics;

namespace Grim.Engine;

/// <summary>프레임마다 걸린 시간과 새로 잡은 메모리를 모아 요약한다. 느려진 곳을 찾을 때 쓴다.</summary>
internal sealed class FrameLog
{
    private readonly List<double> _updates = [];
    private readonly List<double> _draws = [];
    private readonly List<double> _frames = [];
    private long _started;
    private long _updated;
    private long _allocated;
    private long _allocatedBefore;

    public void Start()
    {
        _allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        _started = Stopwatch.GetTimestamp();
    }

    public void NoteUpdate() => _updated = Stopwatch.GetTimestamp();

    public void NoteDraw()
    {
        double update = Stopwatch.GetElapsedTime(_started, _updated).TotalMilliseconds;
        double draw = Stopwatch.GetElapsedTime(_updated).TotalMilliseconds;
        _updates.Add(update);
        _draws.Add(draw);
        _frames.Add(update + draw);
        _allocated += GC.GetAllocatedBytesForCurrentThread() - _allocatedBefore;
    }

    public string Summary =>
        $"""
        프레임 {_frames.Count}개
          갱신    {Line(_updates)}
          그리기  {Line(_draws)}
          합계    {Line(_frames)}
          가장 느린 프레임 {string.Join(", ", Slowest)}
          새 메모리 {_allocated / 1024.0 / Math.Max(1, _frames.Count):0.0} KB/프레임, 가비지 수집 {GC.CollectionCount(0)}/{GC.CollectionCount(1)}/{GC.CollectionCount(2)}번
        """;

    private IEnumerable<string> Slowest => _frames
        .Select((time, index) => (time, index))
        .OrderByDescending(f => f.time).Take(8).OrderBy(f => f.index)
        .Select(f => $"#{f.index} {_updates[f.index]:0.0}+{_draws[f.index]:0.0}ms");

    private static string Line(List<double> times)
    {
        if (times.Count == 0)
            return "-";
        var sorted = times.Order().ToList();
        return $"평균 {times.Average():0.00}ms, 95% {sorted[(int)(sorted.Count * 0.95)]:0.00}ms, 99% {sorted[(int)(sorted.Count * 0.99)]:0.00}ms, 최대 {sorted[^1]:0.00}ms";
    }
}
