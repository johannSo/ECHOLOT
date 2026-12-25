namespace Echolot.Core.Audio;

/// <summary>
/// A value that moves on a plan, like AudioParam in WebAudio: jumps, straight ramps, exponential approach and curves.
/// Belongs to the audio thread once the mixer knows it; the game changes it through commands (<see cref="Mixer"/>).
/// Everything is calculated from the time, so nothing is lost if nobody asks for a while.
/// </summary>
public sealed class Param(double value)
{
    private enum Kind { Value, Linear, Target, Curve }

    /// <summary>Time in samples. Extra is the time constant or the duration of a curve, also in samples.</summary>
    private struct Event
    {
        public Kind Kind;
        public double Time, Value, Extra;
        public float[]? Curve;
    }

    /// <summary>More never wait at once: a line of speech plans four, and every ramp removes what comes after it.</summary>
    private const int Most = 8;
    /// <summary>As in Chromium, an approach has arrived after ten time constants, or when so little is left of the way (e to the power of -10).</summary>
    private const double Constants = 10, Arrived = 4.539992976248485e-5;

    private readonly Event[] _next = new Event[Most];
    private int _count;
    private Event _now = new() { Kind = Kind.Value, Value = value, Time = double.NegativeInfinity };
    /// <summary>Value at the time of _now, where an approach begins.</summary>
    private double _from = value;

    /// <summary>
    /// The values of the block that begins at a sample. If nothing moves, it returns the value and leaves the span alone.
    /// </summary>
    public float? Fill(long frame, Span<float> to)
    {
        CatchUp(frame);
        var quiet = _count == 0 || (_next[0].Kind != Kind.Linear && _next[0].Time >= frame + to.Length);
        if (quiet && _now.Kind == Kind.Value) return (float)_now.Value;
        for (var i = 0; i < to.Length;)
        {
            CatchUp(frame + i);
            var end = _count == 0 ? to.Length : (int)Math.Min(to.Length, Math.Max(i + 1, Math.Ceiling(_next[0].Time) - frame));
            Segment(frame + i, to[i..end]);
            i = end;
        }
        return null;
    }

    public double At(double frame)
    {
        CatchUp(frame);
        return Value(frame);
    }

    /// <summary>Starts the events whose time has come.</summary>
    private void CatchUp(double frame)
    {
        while (_count > 0 && _next[0].Time <= frame)
        {
            _from = Value(_next[0].Time);
            _now = _next[0];
            if (_now.Kind == Kind.Linear) _now.Kind = Kind.Value;
            if (_now.Kind == Kind.Value) _from = _now.Value;
            _count--;
            Array.Copy(_next, 1, _next, 0, _count);
        }
        if (_now.Kind == Kind.Target)
        {
            var value = Value(frame);
            var left = Math.Abs(value - _now.Value);
            if (frame > _now.Time + Constants * _now.Extra || left < (_now.Value == 0 ? Arrived : Arrived * Math.Abs(value))) (_now.Kind, _from) = (Kind.Value, _now.Value);
        }
        else if (_now.Kind == Kind.Curve && frame >= _now.Time + _now.Extra)
        {
            (_now.Kind, _now.Value) = (Kind.Value, _now.Curve![^1]);
            _from = _now.Value;
        }
    }

    /// <summary>Value at a time after the last event that has begun and up to the next one.</summary>
    private double Value(double frame)
    {
        if (_count > 0 && _next[0].Kind == Kind.Linear)
        {
            // A ramp begins at the event before it. Before anything was planned that is now, but the engine always sets a value first.
            ref var ramp = ref _next[0];
            var start = double.IsNegativeInfinity(_now.Time) ? 0 : _now.Time;
            if (ramp.Time <= start) return ramp.Value;
            return _from + (ramp.Value - _from) * Math.Clamp((frame - start) / (ramp.Time - start), 0, 1);
        }
        return _now.Kind switch
        {
            Kind.Target => _now.Value + (_from - _now.Value) * Math.Exp(-(frame - _now.Time) / _now.Extra),
            Kind.Curve => OnCurve((frame - _now.Time) / _now.Extra),
            _ => _now.Value,
        };
    }

    private double OnCurve(double part)
    {
        var curve = _now.Curve!;
        var x = Math.Clamp(part, 0, 1) * (curve.Length - 1);
        var i = Math.Min((int)x, curve.Length - 2);
        return curve[i] + (curve[i + 1] - curve[i]) * (x - i);
    }

    private void Segment(long frame, Span<float> to)
    {
        if (_count > 0 && _next[0].Kind == Kind.Linear || _now.Kind == Kind.Curve)
        {
            for (var i = 0; i < to.Length; i++) to[i] = (float)Value(frame + i);
            return;
        }
        if (_now.Kind == Kind.Value)
        {
            to.Fill((float)_now.Value);
            return;
        }
        double distance = Value(frame) - _now.Value, k = Math.Exp(-1 / _now.Extra), target = _now.Value;
        for (var i = 0; i < to.Length; i++)
        {
            to[i] = (float)(target + distance);
            distance *= k;
        }
    }

    // ------------------------------------------------------------------ Plan (audio thread, through commands). Times in s.

    /// <summary>Forgets what is planned for this time and later. An approach that has begun goes on.</summary>
    public void Cancel(double time, long now)
    {
        CatchUp(now);
        var from = Dsp.Frames(time);
        while (_count > 0 && _next[_count - 1].Time >= from) _count--;
    }

    public void SetAt(double value, double time, long now) => Plan(new Event { Kind = Kind.Value, Value = value, Time = Dsp.Frames(time) }, now);

    /// <summary>Straight from the event before to this value at this time.</summary>
    public void LinearTo(double value, double time, long now) => Plan(new Event { Kind = Kind.Linear, Value = value, Time = Dsp.Frames(time) }, now);

    public void Approach(double value, double time, double timeConstant, long now) =>
        Plan(new Event { Kind = Kind.Target, Value = value, Time = Dsp.Frames(time), Extra = timeConstant * Dsp.Rate }, now);

    public void Follow(float[] curve, double time, double duration, long now) =>
        Plan(new Event { Kind = Kind.Curve, Curve = curve, Time = Dsp.Frames(time), Extra = duration * Dsp.Rate }, now);

    private void Plan(in Event e, long now)
    {
        CatchUp(now);
        var at = _count;
        var time = Math.Max(e.Time, now);
        while (at > 0 && _next[at - 1].Time > time) at--;
        if (_count == Most)
        {
            if (at == Most) at--;
            _count--;
        }
        Array.Copy(_next, at, _next, at + 1, _count - at);
        _next[at] = e;
        _next[at].Time = time;
        _count++;
    }
}
