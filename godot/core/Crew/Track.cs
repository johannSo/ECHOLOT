using Echolot.Core.Maths;

namespace Echolot.Core.Crew;

/// <summary>A state received: clock of the crew (s), body, true position in its axes.</summary>
public readonly record struct Sample<TData>(double T, string? Ref, DVec3 Pos, DVec3 Vel, DQuat Quat, TData? Data = null) where TData : class;

/// <summary>TODO: port of src/crew/track.ts: path of somebody else's body (CREW.md 3.8).</summary>
public sealed class Track<T> where T : class
{
    /// <summary>Delay of the display, s.</summary>
    public double Delay => throw new NotImplementedException();
    /// <summary>Pair shown and share of it: whoever asks takes the rest (view, switches) from there.</summary>
    public Sample<T>? A => throw new NotImplementedException();
    public Sample<T>? B => throw new NotImplementedException();
    public double K => throw new NotImplementedException();
    public Sample<T>? Last => throw new NotImplementedException();
    public void Push(in Sample<T> sample, double? now = null) => throw new NotImplementedException();
    /// <summary>False = nothing there yet.</summary>
    public bool At(double t, out Sample<T> shown) => throw new NotImplementedException();
    public double Age(double t) => throw new NotImplementedException();
    public void Clear() => throw new NotImplementedException();
}
