using static Echolot.Core.World.Hash;

namespace Echolot.Core.World;

/// <summary>
/// Port of Lines in src/world/height.ts: plane cuts through the sphere give long, slightly curved lines (ridges, cracks,
/// grooves). Each cell holds at most one line at a random place.
/// </summary>
internal sealed class LineFamily
{
    /// <summary>Signed distance in m.</summary>
    public double D;
    /// <summary>Strength along the line, 0…1.</summary>
    public double A;
    /// <summary>Random number of the line.</summary>
    public double H;
    /// <summary>Spacing in m.</summary>
    public readonly double L;

    private readonly double _wx, _wy, _wz, _warp, _prob;
    private readonly int _seed;
    private readonly Noise _bend, _strength;

    public LineFamily(int seed, double spacing, double warp, double prob)
    {
        var a = (Hash3(seed, 1, 2, 3) & 1023) / 1023.0 * 6.2832;
        var z = (Hash3(seed, 4, 5, 6) & 1023) / 1023.0 * 1.7 - 0.85;
        var r = Math.Sqrt(1 - z * z);
        _wx = r * Math.Cos(a);
        _wz = r * Math.Sin(a);
        _wy = z;
        _seed = seed;
        L = spacing;
        _warp = warp;
        _prob = prob;
        _bend = new Noise(seed + 11);
        _strength = new Noise(seed + 12);
    }

    /// <summary>False if no line is near; otherwise D, A and H describe it.</summary>
    public bool At(double px, double py, double pz, double R)
    {
        double s0 = px * _wx + py * _wy + pz * _wz, c = s0 / R, t = Math.Sqrt(Math.Max(0, 1 - c * c));
        if (t < 0.45) return false;
        var q = 1 / (L * 3.4);
        var s = s0 / L + _warp * _bend.At(px * q, py * q, pz * q);
        var i = Math.Floor(s);
        var h = Hash3((int)i, 5, 9, _seed);
        H = ((h >> 10) & 1023) / 1023.0;
        if ((h & 1023) / 1023.0 > _prob) return false;
        D = (s - i - (0.3 + 0.4 * ((h >> 20) / 4095.0))) * L / t;
        double e = 1 / (L * 7), o = i * 3.7;
        A = Smooth(-0.35, 0.05, _strength.At(px * e + o, py * e, pz * e - o)) * Smooth(0.45, 0.6, t);
        return A > 0;
    }
}
