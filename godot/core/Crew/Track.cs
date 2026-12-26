using Echolot.Core.Maths;

namespace Echolot.Core.Crew;

/// <summary>A state received: clock of the crew (s), body, true position in its axes. Data = the whole packet.</summary>
public readonly record struct Sample<TData>(double T, string? Ref, DVec3 Pos, DVec3 Vel, DQuat Quat, TData? Data = null) where TData : class;

/// <summary>
/// Port of src/crew/track.ts: path of somebody else's body, from the last 24 states. It is shown 120 to 350 ms in the past (as much
/// as the line needs), in between Hermite curves with the speeds (CREW.md 3.8).
/// </summary>
public sealed class Track<T> where T : class
{
    private const int Capacity = 24;
    /// <summary>It is never calculated ahead further than this, s.</summary>
    private const double Ahead = 0.25;
    /// <summary>Time to make up for an error, s.</summary>
    private const double Blend = 0.2;
    private const double MinDelay = 0.12, MaxDelay = 0.35;

    private readonly List<Sample<T>> _states = new(Capacity + 1);
    private double _late = 0.15, _told = -1e9;
    /// <summary>Error that is still being made up for, and for how long.</summary>
    private DVec3 _error;
    private DQuat _errorQuat = DQuat.Identity;
    private double _left;
    /// <summary>Shown last.</summary>
    private Sample<T>? _was;
    /// <summary>A new state has come in: what was shown may have been wrong.</summary>
    private bool _raw;

    /// <summary>Delay of the display, s.</summary>
    public double Delay { get; private set; } = 0.2;
    /// <summary>Pair shown and share of it: whoever asks takes the rest (view, switches) from there.</summary>
    public Sample<T>? A { get; private set; }
    public Sample<T>? B { get; private set; }
    public double K { get; private set; }
    public Sample<T>? Last => _states.Count > 0 ? _states[^1] : null;

    /// <param name="sample">Older ones than the last are left out.</param>
    /// <param name="now">Clock of the crew when it came in; the delay learns from it.</param>
    public void Push(in Sample<T> sample, double? now = null)
    {
        if (_states.Count > 0)
        {
            var last = _states[^1].T;
            if (sample.T <= last) return;
            var gap = Math.Min(0.2, sample.T - last);
            var late = (now ?? sample.T) - sample.T + gap;
            _late = late > _late ? Math.Min(MaxDelay, late) : _late + (late - _late) * 0.02;
        }
        _states.Add(sample);
        if (_states.Count > Capacity) _states.RemoveAt(0);
        _raw = true;
    }

    /// <summary>State at the time t (clock of the crew), shown later by the delay. False = nothing there yet.</summary>
    public bool At(double t, out Sample<T> shown)
    {
        if (_states.Count == 0)
        {
            shown = default;
            return false;
        }
        var dt = Math.Max(0, Math.Min(0.1, t - _told));
        var want = Math.Max(MinDelay, Math.Min(MaxDelay, _late + 0.02));
        Delay += Math.Max(-0.05 * dt, Math.Min(0.15 * dt, want - Delay));
        var x = t - Delay;
        var i = _states.Count - 1;
        while (i > 0 && _states[i].T > x) i--;
        var a = _states[i];
        Sample<T>? next = i + 1 < _states.Count ? _states[i + 1] : null;
        A = a;
        B = next;
        K = 0;
        DVec3 pos, vel;
        DQuat quat;
        if (next is { } b && b.Ref == a.Ref && x > a.T && !Cut(a, b))
        {
            var h = b.T - a.T;
            double k = K = (x - a.T) / h, k2 = k * k, k3 = k2 * k;
            pos = (a.Pos * (2 * k3 - 3 * k2 + 1)).AddScaled(a.Vel, (k3 - 2 * k2 + k) * h).AddScaled(b.Pos, 3 * k2 - 2 * k3).AddScaled(b.Vel, (k3 - k2) * h);
            vel = a.Vel.Lerp(b.Vel, k);
            quat = a.Quat.Slerp(b.Quat, k);
        }
        else
        {
            pos = a.Pos.AddScaled(a.Vel, Math.Max(0, Math.Min(Ahead, x - a.T)));
            vel = x - a.T > Ahead ? DVec3.Zero : a.Vel;
            quat = a.Quat;
        }

        // Error: the new state says something else about now than what was just shown.
        if (_raw && _was is { } w && w.Ref == a.Ref && dt > 0)
        {
            var d = w.Vel * (t - _told) + w.Pos - pos;
            var distance = d.Length;
            var speed = vel.Length;
            if (distance > Math.Max(30, speed * 0.3)) _left = 0;
            else if (distance > 0.02 + speed * dt * 0.25)
            {
                _error = d;
                _errorQuat = w.Quat * quat.Inverse();
                _left = Blend;
            }
        }
        _raw = false;
        if (_was is { } before && before.Ref != a.Ref) _left = 0;
        if (_left > 0)
        {
            _left = Math.Max(0, _left - dt);
            var k = _left / Blend;
            pos = pos.AddScaled(_error, k * k * (3 - 2 * k));
            quat = DQuat.Identity.Slerp(_errorQuat, k) * quat;
        }
        _told = t;
        _was = shown = new Sample<T>(x, a.Ref, pos, vel, quat);
        return true;
    }

    /// <summary>A jump instead of a movement: the way fits the speed neither from the front nor from behind.</summary>
    private static bool Cut(in Sample<T> a, in Sample<T> b)
    {
        var h = b.T - a.T;
        var limit = Math.Max(30, 0.5 * (a.Vel.Length + b.Vel.Length) * h * 0.6);
        return (a.Vel * h + a.Pos).DistanceTo(b.Pos) > limit && (b.Vel * -h + b.Pos).DistanceTo(a.Pos) > limit;
    }

    /// <summary>Age of the newest state.</summary>
    public double Age(double t) => _states.Count > 0 ? t - _states[^1].T : double.PositiveInfinity;

    public void Clear()
    {
        _states.Clear();
        _was = A = B = null;
        _left = 0;
    }
}
