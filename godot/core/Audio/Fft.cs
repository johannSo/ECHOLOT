using System.Numerics;
using System.Runtime.InteropServices;

namespace Echolot.Core.Audio;

/// <summary>Fourier transform of a fixed size (power of two) with real and imaginary parts in arrays of their own.</summary>
public sealed class Fft
{
    private readonly int _size;
    private readonly int[] _swap;
    /// <summary>For the step that joins halves of length h: h numbers from index h on.</summary>
    private readonly float[] _cos, _sin;

    public Fft(int size)
    {
        if (!BitOperations.IsPow2(size)) throw new ArgumentException("not a power of two", nameof(size));
        _size = size;
        _cos = new float[size];
        _sin = new float[size];
        for (var h = 1; h < size; h *= 2)
        {
            for (var j = 0; j < h; j++) (_sin[h + j], _cos[h + j]) = ((float)-Math.Sin(Math.PI * j / h), (float)Math.Cos(Math.PI * j / h));
        }
        var bits = BitOperations.Log2((uint)size);
        var swaps = new List<int>();
        for (var i = 0; i < size; i++)
        {
            var mirrored = 0;
            for (var b = 0; b < bits; b++) if ((i >> b & 1) != 0) mirrored |= 1 << (bits - 1 - b);
            if (i < mirrored) swaps.AddRange([i, mirrored]);
        }
        _swap = [.. swaps];
    }

    /// <summary>Forward, not scaled. The way back is the same with both arrays exchanged, divided by the size.</summary>
    public void Transform(float[] re, float[] im)
    {
        for (var i = 0; i < _swap.Length; i += 2)
        {
            int a = _swap[i], b = _swap[i + 1];
            (re[a], re[b]) = (re[b], re[a]);
            (im[a], im[b]) = (im[b], im[a]);
        }
        for (var h = 1; h < _size; h *= 2)
        {
            if (h >= Vector<float>.Count) Wide(re, im, h);
            else Narrow(re, im, h);
        }
    }

    private void Narrow(float[] re, float[] im, int h)
    {
        for (var start = 0; start < _size; start += 2 * h)
        {
            for (var j = 0; j < h; j++)
            {
                int a = start + j, b = a + h;
                float c = _cos[h + j], s = _sin[h + j];
                float x = re[b] * c - im[b] * s, y = re[b] * s + im[b] * c;
                re[b] = re[a] - x;
                im[b] = im[a] - y;
                re[a] += x;
                im[a] += y;
            }
        }
    }

    private void Wide(float[] re, float[] im, int h)
    {
        var cos = MemoryMarshal.Cast<float, Vector<float>>(_cos.AsSpan(h, h));
        var sin = MemoryMarshal.Cast<float, Vector<float>>(_sin.AsSpan(h, h));
        for (var start = 0; start < _size; start += 2 * h)
        {
            var ra = MemoryMarshal.Cast<float, Vector<float>>(re.AsSpan(start, h));
            var ia = MemoryMarshal.Cast<float, Vector<float>>(im.AsSpan(start, h));
            var rb = MemoryMarshal.Cast<float, Vector<float>>(re.AsSpan(start + h, h));
            var ib = MemoryMarshal.Cast<float, Vector<float>>(im.AsSpan(start + h, h));
            for (var j = 0; j < cos.Length; j++)
            {
                Vector<float> x = rb[j] * cos[j] - ib[j] * sin[j], y = rb[j] * sin[j] + ib[j] * cos[j];
                rb[j] = ra[j] - x;
                ib[j] = ia[j] - y;
                ra[j] += x;
                ia[j] += y;
            }
        }
    }
}
