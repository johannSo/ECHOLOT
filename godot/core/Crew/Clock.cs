namespace Echolot.Core.Crew;

/// <summary>TODO: port of src/crew/clock.ts: the shared clock (CREW.md 3.8).</summary>
/// <param name="real">Real time in ms; without it only the time of the game counts (tests).</param>
/// <param name="wall">Time of day in ms, goes on while the computer sleeps.</param>
public sealed class Clock(Func<double>? real = null, Func<double>? wall = null)
{
    public double Offset => throw new NotImplementedException();
    /// <summary>At least one answer was heard (or host oneself).</summary>
    public bool Synced => throw new NotImplementedException();
    /// <summary>Own clock, never jumps.</summary>
    public double Local => throw new NotImplementedException();
    public void Update(double dt) => throw new NotImplementedException();
    public double Now() => throw new NotImplementedException();
    public ClockPair Ask() => throw new NotImplementedException();
    public void Asked(int from, ClockPair question) => throw new NotImplementedException();
    public ClockPair?[] Answers() => throw new NotImplementedException();
    public void Forget(int slot) => throw new NotImplementedException();
    public void Heard(ClockPair? answer) => throw new NotImplementedException();
    public void Reset() => throw new NotImplementedException();
    public void Lead() => throw new NotImplementedException();
    private readonly Func<double>? _real = real, _wall = wall;
}
