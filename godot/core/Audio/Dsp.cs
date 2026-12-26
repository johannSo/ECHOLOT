using System.Numerics;
using System.Runtime.InteropServices;

namespace Echolot.Core.Audio;

/// <summary>Size and rate everything in the mixer is based on, and the loops that touch every sample.</summary>
public static class Dsp
{
    /// <summary>Samples per second; all files have this rate.</summary>
    public const int Rate = 48000;
    /// <summary>Samples per block, as in WebAudio: values that move only per block move at the same moments.</summary>
    public const int Block = 128;

    public static void Scale(Span<float> x, float k)
    {
        if (k == 1) return;
        var wide = MemoryMarshal.Cast<float, Vector<float>>(x);
        for (var i = 0; i < wide.Length; i++) wide[i] *= k;
        for (var i = wide.Length * Vector<float>.Count; i < x.Length; i++) x[i] *= k;
    }

    public static void Multiply(Span<float> x, ReadOnlySpan<float> k)
    {
        var wide = MemoryMarshal.Cast<float, Vector<float>>(x);
        var by = MemoryMarshal.Cast<float, Vector<float>>(k);
        for (var i = 0; i < wide.Length; i++) wide[i] *= by[i];
        for (var i = wide.Length * Vector<float>.Count; i < x.Length; i++) x[i] *= k[i];
    }

    public static void Add(Span<float> to, ReadOnlySpan<float> x)
    {
        var wide = MemoryMarshal.Cast<float, Vector<float>>(to);
        var more = MemoryMarshal.Cast<float, Vector<float>>(x);
        for (var i = 0; i < wide.Length; i++) wide[i] += more[i];
        for (var i = wide.Length * Vector<float>.Count; i < x.Length; i++) to[i] += x[i];
    }

    /// <summary>
    /// Sample at a time in s. Times are sums of decimal fractions, so a hair beside a whole sample means that sample.
    /// </summary>
    public static double Frames(double seconds)
    {
        var frames = seconds * Rate;
        var whole = Math.Round(frames);
        return Math.Abs(frames - whole) < 1e-5 ? whole : frames;
    }
}

/// <summary>One block of stereo sound on its way through the mixer.</summary>
public sealed class Bus
{
    public readonly float[] Left = new float[Dsp.Block], Right = new float[Dsp.Block];
    /// <summary>Nothing but zeros. Whoever writes sets it to false; the stages behind may then rest.</summary>
    public bool Silent = true;

    public void Clear()
    {
        if (Silent) return;
        Array.Clear(Left);
        Array.Clear(Right);
        Silent = true;
    }

    public void Add(Bus other)
    {
        if (other.Silent) return;
        Dsp.Add(Left, other.Left);
        Dsp.Add(Right, other.Right);
        Silent = false;
    }

    public void CopyFrom(Bus other)
    {
        Silent = other.Silent;
        other.Left.CopyTo(Left, 0);
        other.Right.CopyTo(Right, 0);
    }

    /// <summary>A gain node: times a value that may move from sample to sample.</summary>
    public void Apply(Param gain, long frame, Span<float> scratch)
    {
        if (Silent) return;
        if (gain.Fill(frame, scratch) is not { } k)
        {
            Dsp.Multiply(Left, scratch);
            Dsp.Multiply(Right, scratch);
        }
        else if (k == 0)
        {
            Clear();
        }
        else
        {
            Dsp.Scale(Left, k);
            Dsp.Scale(Right, k);
        }
    }
}
