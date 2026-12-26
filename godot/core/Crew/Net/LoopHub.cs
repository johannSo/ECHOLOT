namespace Echolot.Core.Crew.Net;

public sealed record LoopOptions
{
    public uint Seed { get; init; } = 1;
    /// <summary>Travel time from, to, in s.</summary>
    public (double From, double To) Delay { get; init; }
    /// <summary>Share of packets that get lost.</summary>
    public double Loss { get; init; }
    /// <summary>So long the others still see somebody who was cut off, s.</summary>
    public double Gone { get; init; } = 6;
}

/// <summary>TODO: port of src/crew/net/loop.ts: all players in one process, for tests. Time passes only by Tick.</summary>
public sealed class LoopHub(LoopOptions? options = null)
{
    public LoopOptions Options { get; } = options ?? new();
    /// <summary>Largest object sent in bytes, number of packets sent, lost ones among them.</summary>
    public int Max => throw new NotImplementedException();
    public int Sent => throw new NotImplementedException();
    public int Lost => throw new NotImplementedException();
    public double T => throw new NotImplementedException();
    public void Tick(double dt) => throw new NotImplementedException();
    /// <summary>Cuts a connection for so many seconds; from 120 s on it counts as lost.</summary>
    public void Cut(string id, double seconds) => throw new NotImplementedException();
    public void End(string id, LinkEnd why) => throw new NotImplementedException();
    public INet Net() => throw new NotImplementedException();
}
