using System.Runtime.InteropServices;

namespace Echolot.Core.World;

/// <summary>
/// Port of the profiles in src/render/rings.ts: albedo and optical depth of a system of rings by radius, as a row of half
/// floats with its smaller copies. Saturn from measurements (Cassini UVIS), the others from a list of narrow rings.
/// </summary>
public sealed class RingProfile
{
    /// <summary>Points of the first level.</summary>
    public const int Points = 4096;

    /// <summary>Radius and width in km, optical depth, albedo.</summary>
    private readonly record struct Narrow(double R, double W, double Tau, double[] Albedo);

    private static readonly double[] Dark = [0.05, 0.05, 0.05];
    private readonly List<ushort[]> _levels = [];

    public int N => Points;
    /// <summary>Inner and outer edge in m.</summary>
    public double R0 { get; }
    public double R1 { get; }
    public int Levels => _levels.Count;

    private RingProfile(double r0, double r1, float[] values)
    {
        (R0, R1) = (r0, r1);
        var first = new ushort[values.Length];
        for (var i = 0; i < values.Length; i++) first[i] = ToHalf(values[i]);
        _levels.Add(first);
        while (_levels[^1].Length > 4) _levels.Add(Halved(_levels[^1]));
    }

    /// <summary>Red, green, blue of the albedo and the optical depth of every point; level 0 has <see cref="Points"/> of them.</summary>
    public ReadOnlySpan<ushort> Level(int level) => _levels[level];

    /// <summary>Optical depth at a point of level 0.</summary>
    public double Depth(int i) => (double)BitConverter.UInt16BitsToHalf(_levels[0][i * 4 + 3]);

    /// <summary>Optical depth at a radius in m, 0 beside the rings.</summary>
    public double TauAt(double r)
    {
        var i = Math.Floor((r - R0) / (R1 - R0) * Points);
        return i < 0 || i >= Points ? 0 : Depth((int)i);
    }

    /// <summary>All levels one after the other, as a texture wants them.</summary>
    public byte[] Bytes()
    {
        var bytes = new List<byte>();
        foreach (var level in _levels) bytes.AddRange(MemoryMarshal.AsBytes(level.AsSpan()));
        return [.. bytes];
    }

    /// <summary>
    /// tau: optical depth of every point. pixels: a row of RGBA whose alpha is the cover; colours are averaged by cover, over
    /// a wider range where the rings are thin and 8 bits are coarse.
    /// </summary>
    public static RingProfile Saturn(ReadOnlySpan<float> tau, ReadOnlySpan<byte> pixels)
    {
        if (tau.Length < Points || pixels.Length < Points * 4) throw new InvalidDataException("the profile of Saturn's rings is too short");
        var linear = new double[256];
        for (var i = 0; i < 256; i++) linear[i] = Linear(i / 255.0);
        var values = new float[Points * 4];
        double lastR = 0.4, lastG = 0.35, lastB = 0.3;
        for (var i = 0; i < Points; i++)
        {
            int k = i * 4, cover = pixels[k + 3], width = cover > 150 ? 1 : cover > 60 ? 4 : 14;
            double r = 0, g = 0, b = 0, sum = 0;
            for (var j = Math.Max(0, i - width); j <= Math.Min(Points - 1, i + width); j++)
            {
                int q = j * 4, a = pixels[q + 3];
                if (a < 8) continue;
                r += linear[pixels[q]] * a;
                g += linear[pixels[q + 1]] * a;
                b += linear[pixels[q + 2]] * a;
                sum += a;
            }
            if (sum > 20) (lastR, lastG, lastB) = (r / sum, g / sum, b / sum);
            values[k] = (float)lastR;
            values[k + 1] = (float)lastG;
            values[k + 2] = (float)lastB;
            values[k + 3] = tau[i];
        }
        return new RingProfile(66900e3, 140600e3, values);
    }

    /// <summary>The narrow rings of Uranus, Neptune and Jupiter; null for all others.</summary>
    public static RingProfile? Of(string id) => id switch
    {
        "uranus" => Of(36e6, 52e6,
        [
            new(41837, 2, 0.3, Dark), new(42234, 2, 0.4, Dark), new(42570, 2.5, 0.3, Dark), new(44718, 8, 0.4, Dark), new(45661, 9, 0.4, Dark), new(47176, 3, 0.8, Dark),
            new(47627, 4, 1.2, Dark), new(48300, 6, 0.4, Dark), new(51149, 58, 1.4, Dark), new(39500, 1800, 0.0012, [0.3, 0.3, 0.3]),
        ]),
        "neptune" => Of(40e6, 64e6,
        [
            new(41900, 1500, 1.2e-4, [0.25, 0.22, 0.2]), new(53200, 90, 0.004, [0.25, 0.22, 0.2]), new(55200, 2200, 1e-4, [0.25, 0.22, 0.2]), new(62932, 40, 0.009, [0.25, 0.22, 0.2]),
        ]),
        "jupiter" => Of(92e6, 1.29e8 + 4e6, [new(112000, 9000, 3e-7, [0.3, 0.24, 0.18]), new(126200, 2600, 5e-6, [0.3, 0.24, 0.18])]),
        _ => null,
    };

    private static RingProfile Of(double r0, double r1, Narrow[] rings)
    {
        var values = new float[Points * 4];
        var km = (r1 - r0) / 1e3 / Points;
        for (var i = 0; i < Points; i++)
        {
            var r = r0 / 1e3 + (i + 0.5) * km;
            var tau = 1e-7;
            var albedo = Dark;
            foreach (var ring in rings)
            {
                // Never narrower than the points can show; the depth makes up for it.
                var w = Math.Max(ring.W, km * 1.2);
                var x = (r - ring.R) / w;
                var k = Math.Exp(-(x * x) * 2) * ring.Tau * Math.Min(1, ring.W / w);
                tau += k;
                if (k > 1e-6) albedo = ring.Albedo;
            }
            values[i * 4] = (float)albedo[0];
            values[i * 4 + 1] = (float)albedo[1];
            values[i * 4 + 2] = (float)albedo[2];
            values[i * 4 + 3] = (float)tau;
        }
        return new RingProfile(r0, r1, values);
    }

    private static double Linear(double x) => x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);

    private static ushort[] Halved(ushort[] from)
    {
        var to = new ushort[from.Length / 2];
        for (var i = 0; i < to.Length; i++)
        {
            var at = i / 4 * 8 + i % 4;
            var mean = ((float)BitConverter.UInt16BitsToHalf(from[at]) + (float)BitConverter.UInt16BitsToHalf(from[at + 4])) / 2;
            to[i] = BitConverter.HalfToUInt16Bits((Half)mean);
        }
        return to;
    }

    /// <summary>DataUtils.toHalfFloat of three.js: cuts bits off where C# would round. Only for values from 0 to 65504.</summary>
    private static ushort ToHalf(float value)
    {
        var bits = BitConverter.SingleToUInt32Bits(Math.Clamp(value, 0, 65504));
        int e = (int)(bits >> 23) - 127;
        var mantissa = bits & 0x007fffff;
        return e switch
        {
            < -27 => 0,
            < -14 => (ushort)((0x0400 >> (-e - 14)) + (mantissa >> (-e - 1))),
            _ => (ushort)(((e + 15) << 10) + (mantissa >> 13)),
        };
    }
}
