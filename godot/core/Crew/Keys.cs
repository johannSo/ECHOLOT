namespace Echolot.Core.Crew;

/// <summary>
/// Port of src/crew/keys.ts: named keys of a stage, claims per slot (in the order of their arrival) and the decisions of the host.
/// The session serves the network.
/// </summary>
public sealed class Keys
{
    /// <summary>Claims of one key. The slots are replaced, never changed: whoever got them from Claims may go on reading.</summary>
    private sealed class Entry
    {
        public int[] Slots = [];
        public readonly Dictionary<int, double[]> Said = [];
    }

    private static readonly int[] Nobody = [];

    private readonly OrderedDictionary<string, Entry> _claimed = [];
    private readonly OrderedDictionary<string, Rec> _done = [];
    private readonly HashSet<string> _undone = [];
    private bool _full;

    /// <summary>In the order of their arrival.</summary>
    public IReadOnlyDictionary<string, Rec> Done => _done;
    /// <summary>Was decided and has been taken back.</summary>
    public IReadOnlySet<string> Undone => _undone;
    /// <summary>Grows with every decision.</summary>
    public int Rev { get; private set; }
    /// <summary>Mistakes of the script (console.error in the browser version).</summary>
    public Action<string> Warn { get; set; } = _ => { };

    public static bool Ok(string? key, double[] v)
    {
        if (!Check.KeyOk(key) || v is not { Length: <= 6 }) return false;
        foreach (var x in v) if (!double.IsFinite(x)) return false;
        return true;
    }

    public void Claim(int slot, string key, params double[] v)
    {
        if (!Ok(key, v))
        {
            Warn($"Schlüssel ungültig: {key}");
            return;
        }
        if (!_claimed.TryGetValue(key, out var entry)) _claimed.Add(key, entry = new Entry());
        if (!entry.Said.ContainsKey(slot)) entry.Slots = [.. entry.Slots, slot];
        entry.Said[slot] = Tidy(v);
    }

    public void Unclaim(int slot, string key)
    {
        if (!_claimed.TryGetValue(key, out var entry) || !entry.Said.Remove(slot)) return;
        entry.Slots = [.. entry.Slots.Where(s => s != slot)];
        if (entry.Slots.Length == 0) _claimed.Remove(key);
    }

    /// <summary>Who claims it, the first one first. The list stays as it is, also when claims change later.</summary>
    public IReadOnlyList<int> Claims(string key) => _claimed.TryGetValue(key, out var entry) ? entry.Slots : Nobody;

    public double[]? Said(string key, int slot) => _claimed.TryGetValue(key, out var entry) ? entry.Said.GetValueOrDefault(slot) : null;

    /// <summary>Exactly these claims of the slot still count.</summary>
    public void Sync(int slot, IReadOnlyDictionary<string, double[]> now)
    {
        for (var i = _claimed.Count - 1; i >= 0; i--)
        {
            var (key, entry) = _claimed.GetAt(i);
            if (entry.Said.ContainsKey(slot) && !now.ContainsKey(key)) Unclaim(slot, key);
        }
        foreach (var (key, v) in now) if (!_done.ContainsKey(key)) Claim(slot, key, v);
    }

    /// <summary>Own open claims for the packet, at most eight: what is decided already stays out.</summary>
    public Dictionary<string, double[]> Open(int slot)
    {
        var open = new Dictionary<string, double[]>();
        var n = 0;
        foreach (var (key, entry) in _claimed)
        {
            if (!entry.Said.TryGetValue(slot, out var v) || _done.ContainsKey(key)) continue;
            if (n++ < Check.Claims) open[key] = v;
        }
        if (n > Check.Claims) Warn($"Zu viele offene Meldungen: {string.Join(",", _claimed.Keys)}");
        return open;
    }

    /// <summary>What <see cref="Open"/> contains, as part of a number that shows changes; allocates nothing.</summary>
    public void AddOpen(int slot, ref HashCode h)
    {
        for (var i = 0; i < _claimed.Count; i++)
        {
            var (key, entry) = _claimed.GetAt(i);
            if (!entry.Said.TryGetValue(slot, out var v) || _done.ContainsKey(key)) continue;
            h.Add(key);
            foreach (var x in v) h.Add(x);
        }
    }

    public Rec? Rec(string key) => _done.GetValueOrDefault(key);

    public void Settle(string key, Rec rec)
    {
        if (!Ok(key, rec.V))
        {
            Warn($"Schlüssel ungültig: {key}");
            return;
        }
        if (!_done.ContainsKey(key) && _done.Count >= Check.Done)
        {
            if (!_full) Warn($"Zu viele Schlüssel in dieser Etappe: {key}, {string.Join(",", _done.Keys)}");
            _full = true;
            return;
        }
        _done[key] = new Rec(rec.Slot, Tidy(rec.V));
        _undone.Remove(key);
        Rev++;
    }

    /// <summary>Takes a decision back. Old claims no longer count, otherwise it would be decided again at once.</summary>
    public void Revoke(string key)
    {
        if (!_done.Remove(key)) return;
        _undone.Add(key);
        _claimed.Remove(key);
        Rev++;
    }

    /// <summary>
    /// Takes over the state of the host. same = the same host as before: what is missing he has taken back. Otherwise the new one
    /// does not know it yet; that is the result.
    /// </summary>
    public Dictionary<string, Rec> Adopt(IReadOnlyDictionary<string, Rec> done, bool same)
    {
        var missing = new Dictionary<string, Rec>();
        for (var i = 0; i < _done.Count; i++)
        {
            var (key, rec) = _done.GetAt(i);
            if (done.ContainsKey(key)) continue;
            if (same)
            {
                Revoke(key);
                i--;
            }
            else missing[key] = rec;
        }
        foreach (var (key, rec) in done)
        {
            _done[key] = rec;
            _undone.Remove(key);
        }
        return missing;
    }

    /// <summary>Rule fulfilled? An empty round never fulfils "all".</summary>
    public bool Met(string key, By by, IReadOnlyList<int> active)
    {
        var claims = Claims(key);
        if (by == By.Any) return claims.Count > 0;
        var n = 0;
        for (var i = 0; i < active.Count; i++) if (Has(claims, active[i])) n++;
        return active.Count > 0 && (by == By.All ? n == active.Count : n * 2 > active.Count);
    }

    private static bool Has(IReadOnlyList<int> slots, int slot)
    {
        for (var i = 0; i < slots.Count; i++) if (slots[i] == slot) return true;
        return false;
    }

    /// <summary>New stage.</summary>
    public void Reset()
    {
        _claimed.Clear();
        _done.Clear();
        _undone.Clear();
        _full = false;
        Rev++;
    }

    /// <summary>Numbers as they stand in the packet: the same for whoever decides and for all others.</summary>
    public static double[] Tidy(IReadOnlyList<double> v)
    {
        if (v.Count == 0) return [];
        var tidy = new double[v.Count];
        for (var i = 0; i < tidy.Length; i++) tidy[i] = double.IsInteger(v[i]) ? v[i] : JsJson.Precise(v[i], 11);
        return tidy;
    }
}
