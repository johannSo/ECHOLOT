namespace Echolot.Core.Crew;

/// <summary>TODO: port of src/crew/keys.ts: named keys of a stage, claims per slot and decisions of the host.</summary>
public sealed class Keys
{
    /// <summary>In the order of their arrival.</summary>
    public IReadOnlyDictionary<string, Rec> Done => throw new NotImplementedException();
    public IReadOnlySet<string> Undone => throw new NotImplementedException();
    /// <summary>Grows with every decision.</summary>
    public int Rev => throw new NotImplementedException();
    public static bool Ok(string? key, double[] v) => throw new NotImplementedException();
    public void Claim(int slot, string key, params double[] v) => throw new NotImplementedException();
    public void Unclaim(int slot, string key) => throw new NotImplementedException();
    public IReadOnlyList<int> Claims(string key) => throw new NotImplementedException();
    public double[]? Said(string key, int slot) => throw new NotImplementedException();
    /// <summary>Exactly these claims of the slot still count.</summary>
    public void Sync(int slot, IReadOnlyDictionary<string, double[]> now) => throw new NotImplementedException();
    /// <summary>Own open claims for the packet, at most eight.</summary>
    public Dictionary<string, double[]> Open(int slot) => throw new NotImplementedException();
    public Rec? Rec(string key) => throw new NotImplementedException();
    public void Settle(string key, Rec rec) => throw new NotImplementedException();
    public void Revoke(string key) => throw new NotImplementedException();
    /// <summary>Takes over the state of the host. same = the same host as before. Result: what a new host does not know yet.</summary>
    public Dictionary<string, Rec> Adopt(IReadOnlyDictionary<string, Rec> done, bool same) => throw new NotImplementedException();
    public bool Met(string key, By by, IReadOnlyList<int> active) => throw new NotImplementedException();
    /// <summary>New stage.</summary>
    public void Reset() => throw new NotImplementedException();
    /// <summary>Numbers as they stand in the packet.</summary>
    public static double[] Tidy(IReadOnlyList<double> v) => throw new NotImplementedException();
}
