using Echolot.Core.Maths;
using static Echolot.Core.World.Hash;

namespace Echolot.Core.World;

// Port of the crater part of src/world/height.ts.

/// <summary>What an evaluation yields besides the height: light or dark (−1…1), blockiness (0…1), roughness of fresh crater walls per octave.</summary>
internal sealed class HeightChannels
{
    public double Alb;
    public double Rock;
    public readonly double[] Wall = new double[24];
}

/// <summary>Fahne is the soot of Triton's geysers: a plume of colour without height.</summary>
internal enum CraterMode { Crater, Ray, Secondary, Patera, Knob, Dimple, Fahne }

internal sealed record CraterMask(double L, double Lo, double Hi);

internal sealed record LayerOptions
{
    public required CraterMode Mode { get; init; }
    public required double Cell { get; init; }
    public required double Prob { get; init; }
    public required double RMin { get; init; }
    public required double RMax { get; init; }
    /// <summary>Reach in crater radii.</summary>
    public required double QMax { get; init; }
    public required double DepthRatio { get; init; }
    public required double Fresh { get; init; }
    public required int Seed { get; init; }
    public required double R { get; init; }
    public required double ComplexFrom { get; init; }
    public required double Albedo { get; init; }
    /// <summary>Fixed direction (azimuth in rad) the plumes blow to.</summary>
    public double? Azimuth { get; init; }
    public CraterMask? Mask { get; init; }
}

/// <summary>
/// Craters of one size class in a 3D grid of cells. Centres are projected onto the sphere, which makes them exact and
/// seamless everywhere. Belongs to one thread.
/// </summary>
internal sealed class CraterLayer
{
    private struct Crater
    {
        public double X, Y, Z, Ax, Ay, Az, Bx, By, Bz;
        public double R, Depth, Rim, K, Fresh, Ray;
        public bool Complex;
        public double N1, N2, A2, B2, A3, B3, A5, B5, Phase;
    }

    private const int CacheSize = 128;

    public readonly LayerOptions O;
    /// <summary>First octave below the size of the craters.</summary>
    public int Octave = 23;

    /// <summary>Copies of the craters in the eight cells around the last point: two of these cells may share a cache slot.</summary>
    private readonly Crater[] _near = new Crater[8];
    private int _nearCount;
    private int _kx = int.MinValue, _ky, _kz;
    private readonly int[] _cacheKeys = new int[CacheSize * 3];
    // Values instead of objects: nothing is allocated while terrain is evaluated.
    private readonly Crater[] _cache = new Crater[CacheSize];
    private readonly bool[] _exists = new bool[CacheSize];
    private readonly Noise? _mask;
    private readonly double _q2Max;
    private readonly HeightChannels _out;

    public CraterLayer(LayerOptions options, HeightChannels channels)
    {
        O = options;
        _out = channels;
        _mask = options.Mask is null ? null : new Noise(options.Seed ^ 0x3c3c);
        _q2Max = options.QMax * options.QMax;
        Array.Fill(_cacheKeys, int.MaxValue);
    }

    private static double SmoothMin(double a, double b, double k)
    {
        var d = k - Math.Abs(a - b);
        return (a < b ? a : b) - (d > 0 ? d * d / (4 * k) : 0);
    }

    private static double SmoothMax(double a, double b, double k) => -SmoothMin(-a, -b, k);

    /// <summary>Ten bits of a hash as 0…1.</summary>
    private static double Bits(uint h, int shift) => ((h >> shift) & 1023) / 1023.0;

    /// <summary>The crater of a cell; false if it has none.</summary>
    private bool Make(int ix, int iy, int iz, out Crater crater)
    {
        crater = default;
        var o = O;
        var c = o.Cell;
        var h = Hash3(ix, iy, iz, o.Seed);
        if (Bits(h, 0) > o.Prob) return false;
        var h2 = Hash3(iz, ix, iy, o.Seed ^ 0x55aa);
        var h3 = Hash3(iy, iz, ix, o.Seed ^ 0x1234);
        var x = (ix + 0.3 + 0.4 * Bits(h2, 0)) * c;
        var y = (iy + 0.3 + 0.4 * Bits(h2, 10)) * c;
        var z = (iz + 0.3 + 0.4 * Bits(h2, 20)) * c;
        var l = Math.Sqrt(x * x + y * y + z * z);
        if (Math.Abs(l - o.R) > c * 0.3) return false;
        if (o.Mask is { } m && (h3 & 255) / 255.0 > Smooth(m.Lo, m.Hi, _mask!.At(x / m.L, y / m.L, z / m.L))) return false;

        // Local axes (a, b), turned at random.
        double ux = x / l, uy = y / l, uz = z / l, ex = -uz, ez = ux;
        var n = MathX.Hypot(ex, ez);
        if (n < 1e-3)
        {
            ex = 1;
            ez = 0;
            n = 1;
        }
        ex /= n;
        ez /= n;
        double fx = uy * ez, fy = uz * ex - ux * ez, fz = -uy * ex;
        var angle = o.Azimuth is { } az
            ? Math.Atan2(-Math.Cos(az), -Math.Sin(az)) + (Bits(h3, 8) - 0.5) * 0.35
            : Bits(h3, 8) * 6.2832;
        double ca = Math.Cos(angle), sa = Math.Sin(angle);

        double t = Bits(h, 10), age = Bits(h, 20), q = o.RMin / o.RMax;
        var r = o.RMin / Math.Sqrt(1 - t * (1 - q * q)) * c;
        var D = 2 * r;
        var elongation = o.Mode == CraterMode.Secondary ? 1.35 : 1 + 0.04 * ca;
        var big = o.Mode == CraterMode.Patera ? 2.6 : 1;
        var complex = D > o.ComplexFrom;
        var fresh = o.Mode == CraterMode.Ray ? 0.75 + 0.25 * age : Math.Pow(age, o.Fresh);
        var ratio = o.DepthRatio * (0.16 + 0.84 * fresh) * (D < 60 ? 0.6 + 0.4 * D / 60 : 1);
        if (complex) ratio *= Math.Pow(o.ComplexFrom / D, 0.62) * 0.8;
        double depth = D * ratio, rim = depth * (0.1 + 0.14 * fresh), soft = 1 - fresh;
        var ray = ((h3 >> 18) & 255) / 255.0;
        crater = new Crater
        {
            X = ux * o.R, Y = uy * o.R, Z = uz * o.R,
            Ax = (ex * ca + fx * sa) / (r * elongation), Ay = fy * sa / (r * elongation), Az = (ez * ca + fz * sa) / (r * elongation),
            Bx = (fx * ca - ex * sa) / r * elongation, By = fy * ca / r * elongation, Bz = (fz * ca - ez * sa) / r * elongation,
            R = r, Depth = depth, Rim = rim, K = (depth + rim) * (0.05 + 0.85 * soft * soft), Fresh = fresh, Complex = complex,
            Ray = 0.15 + 0.85 * (ray * ray), N1 = 2 + h2 % 5, N2 = 6 + (h2 >> 4) % 7,
            A2 = Random(1) * 0.05, B2 = Random(2) * 0.05, A3 = Random(3) * 0.045, B3 = Random(4) * 0.045,
            A5 = Random(5) * 0.028, B5 = Random(6) * 0.028, Phase = angle * 7,
        };
        return true;

        double Random(int k) => ((Hash3(ix + k, iy, iz, o.Seed ^ 77) & 1023) / 511.5 - 1) * big;
    }

    private void EnterCell(int qx, int qy, int qz)
    {
        _kx = qx;
        _ky = qy;
        _kz = qz;
        _nearCount = 0;
        for (var i = 0; i < 8; i++)
        {
            int ix = qx + (i & 1), iy = qy + ((i >> 1) & 1), iz = qz + (i >> 2);
            var slot = unchecked((ix * 73) ^ (iy * 149) ^ (iz * 37)) & (CacheSize - 1);
            var key = slot * 3;
            if (_cacheKeys[key] != ix || _cacheKeys[key + 1] != iy || _cacheKeys[key + 2] != iz)
            {
                _exists[slot] = Make(ix, iy, iz, out _cache[slot]);
                _cacheKeys[key] = ix;
                _cacheKeys[key + 1] = iy;
                _cacheKeys[key + 2] = iz;
            }
            if (_exists[slot]) _near[_nearCount++] = _cache[slot];
        }
    }

    /// <summary>Contribution in m; amp fades it (blending of levels, sites).</summary>
    public double Eval(double px, double py, double pz, double amp)
    {
        var o = O;
        var c = o.Cell;
        int qx = (int)Math.Floor(px / c - 0.5), qy = (int)Math.Floor(py / c - 0.5), qz = (int)Math.Floor(pz / c - 0.5);
        if (qx != _kx || qy != _ky || qz != _kz) EnterCell(qx, qy, qz);
        double sum = 0;
        for (var i = 0; i < _nearCount; i++)
        {
            ref readonly var k = ref _near[i];
            double dx = px - k.X, dy = py - k.Y, dz = pz - k.Z;
            var X = dx * k.Ax + dy * k.Ay + dz * k.Az;
            if (X * X > _q2Max) continue; // most craters are out already here
            var Y = dx * k.Bx + dy * k.By + dz * k.Bz;
            var q0 = X * X + Y * Y;
            if (q0 > _q2Max) continue;
            if (o.Mode == CraterMode.Fahne)
            {
                Plume(in k, X, Y, px, py, pz, amp);
                continue;
            }
            sum += Shape(in k, X, Y, q0, amp);
        }
        return sum * amp;
    }

    /// <summary>Geyser soot: narrow and dark at the foot (X = −0.9), wider and paler downwind.</summary>
    private void Plume(in Crater k, double X, double Y, double px, double py, double pz, double amp)
    {
        var u = (X + 0.9) / 1.8;
        if (u < -0.06 || u > 1) return;
        var f = 5 / k.R;
        var n = Noise.Sample(px * f, py * f, pz * f, 61) + 0.5 * Noise.Sample(px * f * 2.7, py * f * 2.7, pz * f * 2.7, 62);
        var w = 0.05 + 0.2 * Math.Max(0, u) * (0.6 + 0.8 * k.Fresh);
        var v = Math.Abs(Y + 0.07 * Math.Sin(u * 5 + k.Phase) * u + 0.045 * n) / w;
        if (v < 1.5)
        {
            _out.Alb -= O.Albedo * amp * (0.55 + 0.45 * k.Fresh) * Smooth(1.4, 0.35, v + 0.5 * n) * Smooth(-0.06, 0.03, u)
                * Math.Pow(1 - Math.Max(0, u), 0.8);
        }
    }

    private double Shape(in Crater k, double X, double Y, double q0, double amp)
    {
        var o = O;
        var q = Math.Sqrt(q0);
        // Multiples of the direction angle without trigonometry.
        double iq = 1 / (q + 1e-6), c1 = X * iq, s1 = Y * iq;
        double c2 = c1 * c1 - s1 * s1, s2 = 2 * c1 * s1;
        double c3 = c2 * c1 - s2 * s1, s3 = s2 * c1 + c2 * s1;
        double c5 = c3 * c2 - s3 * s2, s5 = s3 * c2 + c3 * s2;
        var w5 = k.A5 * c5 + k.B5 * s5;
        var irregular = k.A2 * c2 + k.B2 * s2 + k.A3 * c3 + k.B3 * s3 + w5;
        q /= 1 + irregular * (q < 1.2 ? 1 : Math.Max(0, 1 - (q - 1.2) / (o.QMax - 1.2)));
        if (q >= o.QMax) return 0;
        double q2 = q * q, t = (o.QMax - q) / (o.QMax - 1);

        switch (o.Mode)
        {
            case CraterMode.Knob:
            {
                var g = 1 - q2 / (o.QMax * o.QMax);
                _out.Alb += o.Albedo * amp * g * g * (0.4 + 0.6 * k.Fresh);
                _out.Rock += 0.4 * amp * g;
                return k.Depth * g * g * g * (1 + 3 * irregular * Math.Min(1, q * 1.5));
            }
            case CraterMode.Patera:
            {
                var e = Smooth(0.8, 1.02, q);
                var g = q > 1 ? t * t : 0;
                _out.Alb += amp * (q < 1 ? -0.95 * (1 - e) : 0.4 * g);
                return -k.Depth * (1 - e) - k.Depth * 0.18 * Smooth(0.62, 0.55, q);
            }
            case CraterMode.Dimple:
            {
                var g = q < 1 ? (1 - q2) * (1 - q2) : 0;
                var e = (q - 1.02) / 0.2;
                if (o.Albedo != 0) _out.Alb += o.Albedo * amp * (0.5 * Math.Exp(-e * e) * Math.Min(1, t * 3) - 0.6 * g);
                return -k.Depth * g + k.Depth * 0.35 * Math.Exp(-e * e) * Math.Min(1, t * 3);
            }
        }

        double inner;
        if (k.Complex)
        {
            var u = Clamp01((q - 0.42) / 0.58);
            u += 0.05 * Math.Sin(u * 12.57 + 14 * irregular) * Math.Min(1, u * 4) * (1 - u) * (1 + 12 * w5);
            inner = -k.Depth + (k.Depth + k.Rim) * u * Math.Sqrt(Math.Max(0, u)) + (q > 1 ? (q - 1) * k.Depth * 3 : 0)
                + k.Depth * 0.4 * Math.Exp(-q2 * 55) * (1 + 5 * irregular * Math.Min(1, q * 4));
        }
        else
        {
            inner = SmoothMax(-k.Depth + (k.Depth + k.Rim) * q2, -k.Depth * 0.9, k.Depth * 0.35);
        }
        var h = inner;
        if (q > 0.45)
        {
            var outer = k.Rim * t * t / (q * q2) * (1 + 9 * w5 * (q > 1 ? 1 : 0));
            h = SmoothMin(inner, outer, k.K);
        }

        var wall = q < 1 ? q2 : t * t;
        if (k.Fresh <= 0.35)
        {
            _out.Alb -= o.Albedo * 0.12 * amp * (q < 1 ? 1 - q2 : 0);
            return h;
        }
        var f = (k.Fresh - 0.35) / 0.65 * amp;
        if (f * wall > _out.Wall[Octave]) _out.Wall[Octave] = f * wall;
        _out.Rock += f * f * wall * (o.Mode == CraterMode.Ray ? 1.1 : 0.7);
        if (o.Mode == CraterMode.Ray)
        {
            var angle = Math.Atan2(Y, X);
            var a = Math.Sin(angle * k.N1 + k.Phase) + 0.8 * Math.Sin(angle * k.N2 - k.Phase * 1.7)
                + 0.7 * Math.Sin(angle * (k.N1 + k.N2 + 3) + k.Phase * 3.1);
            var ray = Clamp01(0.38 + a * 0.36);
            _out.Alb += o.Albedo * f * k.Ray * (q < 1.1 ? 0.95 : t * Math.Sqrt(t) * (0.2 + 1.1 * ray * ray));
        }
        else
        {
            _out.Alb += o.Albedo * f * f * f * (q < 1 ? 0.55 : 0.5 * t * t) * (1 + 6 * w5);
        }
        return h;
    }
}
