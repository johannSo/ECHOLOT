using System.Runtime.CompilerServices;

namespace Echolot.Core.World;

// Port of the hash and noise part of src/world/height.ts.

public static class Hash
{
    /// <summary>Hash of a grid cell. JavaScript's |0, Math.imul and >>> are wrapping int and uint arithmetic here.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint Hash3(int x, int y, int z, int s)
    {
        unchecked
        {
            var h = ((uint)x * 0x27d4eb2du) ^ ((uint)y * 0x165667b1u) ^ ((uint)z * 0x9e3779b1u) ^ ((uint)s * 0x85ebca6bu);
            h = (h ^ (h >> 15)) * 0x2c1b3c6du;
            h = (h ^ (h >> 12)) * 0x297a2d39u;
            return h ^ (h >> 15);
        }
    }

    public static double Smooth(double a, double b, double x)
    {
        var t = (x - a) / (b - a);
        t = t < 0 ? 0 : t > 1 ? 1 : t;
        return t * t * (3 - 2 * t);
    }

    public static double Clamp01(double x) => x < 0 ? 0 : x > 1 ? 1 : x;
}

/// <summary>
/// Gradient noise, about −1…1, twice differentiable. Remembers the eight gradients of the last cell, so neighbouring
/// samples are nearly free. Because of that memory an instance belongs to one thread.
/// </summary>
public sealed class Noise(int seed)
{
    private static readonly double[] Gradients = MakeGradients();

    [ThreadStatic] private static Dictionary<int, Noise>? _shared;

    private readonly double[] _g = new double[24];
    private double _xi = double.NaN, _yi = double.NaN, _zi = double.NaN;

    private static double[] MakeGradients()
    {
        var g = new double[64 * 3];
        for (var i = 0; i < 64; i++)
        {
            double z = 1 - (2 * i + 1) / 64.0, r = Math.Sqrt(1 - z * z), a = i * 2.399963229728653;
            g[i * 3] = r * Math.Cos(a);
            g[i * 3 + 1] = r * Math.Sin(a);
            g[i * 3 + 2] = z;
        }
        return g;
    }

    /// <summary>Single evaluation for props and scattering (noise3 in the browser version).</summary>
    public static double Sample(double x, double y, double z, int seed = 0)
    {
        _shared ??= [];
        if (!_shared.TryGetValue(seed, out var n)) _shared[seed] = n = new Noise(seed);
        return n.At(x, y, z);
    }

    public double At(double x, double y, double z)
    {
        double xi = Math.Floor(x), yi = Math.Floor(y), zi = Math.Floor(z);
        if (xi != _xi || yi != _yi || zi != _zi) EnterCell(xi, yi, zi);
        double fx = x - xi, fy = y - yi, fz = z - zi, ex = fx - 1, ey = fy - 1, ez = fz - 1;
        var u = fx * fx * fx * (fx * (fx * 6 - 15) + 10);
        var v = fy * fy * fy * (fy * (fy * 6 - 15) + 10);
        var w = fz * fz * fz * (fz * (fz * 6 - 15) + 10);
        ReadOnlySpan<double> g = _g;
        g = g[..24];
        var a = g[0] * fx + g[1] * fy + g[2] * fz;
        var b = g[3] * ex + g[4] * fy + g[5] * fz;
        var c = g[6] * fx + g[7] * ey + g[8] * fz;
        var d = g[9] * ex + g[10] * ey + g[11] * fz;
        var e = g[12] * fx + g[13] * fy + g[14] * ez;
        var f = g[15] * ex + g[16] * fy + g[17] * ez;
        var h = g[18] * fx + g[19] * ey + g[20] * ez;
        var k = g[21] * ex + g[22] * ey + g[23] * ez;
        double p = a + u * (b - a), q = c + u * (d - c), r = e + u * (f - e), t = h + u * (k - h);
        double m = p + v * (q - p), n = r + v * (t - r);
        return (m + w * (n - m)) * 1.55;
    }

    private void EnterCell(double x, double y, double z)
    {
        _xi = x;
        _yi = y;
        _zi = z;
        int xi = (int)x, yi = (int)y, zi = (int)z;
        for (int i = 0, o = 0; i < 8; i++, o += 3)
        {
            var a = (int)(Hash.Hash3(xi + (i & 1), yi + ((i >> 1) & 1), zi + (i >> 2), seed) & 63) * 3;
            _g[o] = Gradients[a];
            _g[o + 1] = Gradients[a + 1];
            _g[o + 2] = Gradients[a + 2];
        }
    }
}
