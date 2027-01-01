namespace Grim.Core.Humans;

/// <summary>
/// 자리마다 무엇이 있는지 적어 둔 쪽지. 없다고 확인한 자리도 본 때와 함께 남긴다. 지워 버리면 그보다 먼저 본 말이 뒤늦게 도착해 되살린다.
/// </summary>
internal sealed class SiteNotes
{
    private readonly Dictionary<Cell, (string? Id, double Time)> _notes = [];

    /// <summary>지금도 있다고 아는 것들의 자리와 id.</summary>
    internal IEnumerable<KeyValuePair<Cell, string>> Standing
    {
        get
        {
            foreach (var (cell, note) in _notes)
            {
                if (note.Id is { } id)
                    yield return KeyValuePair.Create(cell, id);
            }
        }
    }

    /// <summary>거기 무엇이 있다고 아는지.</summary>
    internal bool Has(Cell cell) => _notes.TryGetValue(cell, out var note) && note.Id is not null;

    /// <summary>그 자리에 무엇이 있거나(id) 이제 없다는(null) 것을 확인했다.</summary>
    internal void Note(Cell cell, string? id, double time) => _notes[cell] = (id, time);

    /// <summary>다른 쪽지를 옮겨 적는다. 같은 자리를 두고 말이 다르면 나중에 본 쪽을 믿는다.</summary>
    internal void Merge(SiteNotes other)
    {
        foreach (var (cell, note) in other._notes)
        {
            if (!_notes.TryGetValue(cell, out var known) || known.Time < note.Time)
                _notes[cell] = note;
        }
    }
}
