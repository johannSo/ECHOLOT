namespace Echolot.Core.Audio;

/// <summary>Where a <see cref="Player"/> takes its samples from. Belongs to the audio thread once the player is added.</summary>
public abstract class SampleSource
{
    public abstract int Channels { get; }
    /// <summary>Position before the first sample, in samples (may lie between two).</summary>
    public abstract void Begin(double sample);
    /// <summary>Fills both spans; right only if there are two channels. Returns how many samples there were before the end.</summary>
    public abstract int Read(Span<float> left, Span<float> right, double rate);
    /// <summary>Goes on without sound. False if the end is reached.</summary>
    public abstract bool Skip(long samples, double rate);
}

/// <summary>
/// AudioBufferSourceNode: a clip at any speed, with a straight line between two samples, as Chromium does it. Loop times are in s;
/// loopEnd 0 = no loop.
/// </summary>
public sealed class ClipSource(Clip clip, double loopStart = 0, double loopEnd = 0) : SampleSource
{
    private readonly bool _loop = loopEnd > loopStart;
    private readonly double _end = loopEnd > loopStart ? Math.Min(Dsp.Frames(loopEnd), clip.Samples) : clip.Samples;
    private readonly double _first = Dsp.Frames(loopStart);
    private double _at;

    public override int Channels => clip.Channels.Length;

    public override void Begin(double sample) => _at = _loop && sample >= _end ? _first : sample;

    public override int Read(Span<float> left, Span<float> right, double rate)
    {
        var stereo = clip.Channels.Length > 1;
        var l = clip.Channels[0];
        var r = stereo ? clip.Channels[1] : l;
        var length = _end - _first;
        if (rate == 1 && _at == Math.Floor(_at) && _end == Math.Floor(_end) && _first == Math.Floor(_first))
        {
            for (var done = 0; done < left.Length;)
            {
                if (_at >= _end)
                {
                    if (!_loop) return done;
                    _at -= length;
                }
                var n = Math.Min(left.Length - done, (int)(_end - _at));
                l.AsSpan((int)_at, n).CopyTo(left[done..]);
                if (stereo) r.AsSpan((int)_at, n).CopyTo(right[done..]);
                _at += n;
                done += n;
            }
            return left.Length;
        }
        for (var i = 0; i < left.Length; i++)
        {
            if (_at >= _end)
            {
                if (!_loop) return i;
                _at -= length;
                if (_at >= _end || _at < 0) _at = _first;
            }
            var a = (int)_at;
            var part = _at - a;
            var b = a + 1;
            if (b < l.Length || _loop)
            {
                if (b >= l.Length) b = Math.Clamp((int)(_at + 1 - length), 0, l.Length - 1);
                left[i] = (float)((1 - part) * l[a] + part * l[b]);
                if (stereo) right[i] = (float)((1 - part) * r[a] + part * r[b]);
            }
            else
            {
                // Behind the last sample the line goes on.
                var before = Math.Max(0, a - 1);
                left[i] = (float)(l[a] + (l[a] - l[before]) * part);
                if (stereo) right[i] = (float)(r[a] + (r[a] - r[before]) * part);
            }
            _at += rate;
        }
        return left.Length;
    }

    public override bool Skip(long samples, double rate)
    {
        _at += samples * rate;
        if (_at < _end) return true;
        if (!_loop) return false;
        _at = _first + (_at - _first) % (_end - _first);
        return true;
    }
}
