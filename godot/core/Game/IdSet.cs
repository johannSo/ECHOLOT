using System.Collections;

namespace Echolot.Core.Game;

/// <summary>Set of names that keeps the order in which they were added, as JavaScript's Set does. The save game relies on it.</summary>
public sealed class IdSet : IReadOnlyCollection<string>
{
    private readonly HashSet<string> _known = [];
    private readonly List<string> _order = [];

    public int Count => _order.Count;
    public bool Contains(string id) => _known.Contains(id);

    public bool Add(string id)
    {
        if (!_known.Add(id)) return false;
        _order.Add(id);
        return true;
    }

    public bool Remove(string id) => _known.Remove(id) && _order.Remove(id);

    public void Clear()
    {
        _known.Clear();
        _order.Clear();
    }

    public IEnumerator<string> GetEnumerator() => _order.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
