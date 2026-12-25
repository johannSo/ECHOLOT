using Echolot.Core.Maths;

namespace Echolot.Core.World.Sites;

/// <summary>
/// Port of SkyMap in src/entities/sites/common.ts: the true sky as a small map in the axes of a place, for reflections in
/// liquids. Across: azimuth, 0.5 = north, east to the right; down: root of the height above the horizon / 90 degrees.
/// </summary>
/// <remarks>
/// The browser version draws it with the graphics card and reads it back. Here the processor computes it with the same
/// steps, because the rafts need its values too: together with the two tables of the air (T_FRAG and M_FRAG of
/// src/render/atmosphere.ts, shaders/post/lut_*.glsl) that takes a thread some 0.1 s, later only the map itself is made anew.
/// </remarks>
public sealed class SkyMap
{
    public const int Width = 64, Height = 32;
    private const int TransW = 256, TransH = 64, MultiN = 32, Steps = 40;

    private readonly AtmoParams _air;
    private readonly double _ground, _top;
    private readonly DVec3[] _transmission = new DVec3[TransW * TransH], _multiple = new DVec3[MultiN * MultiN];

    public SkyMap(Atmosphere air)
    {
        _air = air.Params;
        _ground = air.Body.R + _air.Base;
        _top = air.Body.R + _air.Top;
        MakeTransmission();
        MakeMultiple();
    }

    // ---------- Air ----------

    private void Medium(double h, out DVec3 rayleigh, out DVec3 mie, out DVec3 extinction)
    {
        var a = _air;
        double dr = Math.Exp(-h / a.HR), dm = Math.Exp(-h / a.HM), layer = Math.Max(0, 1 - Math.Abs(h - a.AbsC) / a.AbsW);
        rayleigh = Of(a.Rayleigh) * dr;
        mie = Of(a.Mie) * dm;
        extinction = rayleigh + mie + Of(a.MieAbs) * dm + Of(a.Abs) * layer;
    }

    private static DVec3 Of(double[] v) => new(v[0], v[1], v[2]);
    private static DVec3 Exp(in DVec3 v) => new(Math.Exp(v.X), Math.Exp(v.Y), Math.Exp(v.Z));

    /// <summary>Light a step adds: s · (1 − t) / extinction.</summary>
    private static DVec3 Gathered(in DVec3 s, in DVec3 t, in DVec3 extinction) =>
        new((s.X - s.X * t.X) / Math.Max(extinction.X, 1e-12), (s.Y - s.Y * t.Y) / Math.Max(extinction.Y, 1e-12), (s.Z - s.Z * t.Z) / Math.Max(extinction.Z, 1e-12));

    /// <summary>Way to the sphere from inside or outside, −1 = missed.</summary>
    private static double ToSphere(in DVec3 from, in DVec3 to, double radius)
    {
        double b = from.Dot(to), r = from.Length, d = b * b - (r - radius) * (r + radius);
        if (d < 0) return -1;
        d = Math.Sqrt(d);
        return -b - d > 0 ? -b - d : -b + d > 0 ? -b + d : -1;
    }

    private void MakeTransmission()
    {
        const int n = 64;
        var H = Math.Sqrt(_top * _top - _ground * _ground);
        for (var y = 0; y < TransH; y++)
        {
            double rho = H * (y + 0.5) / TransH, r = Math.Sqrt(rho * rho + _ground * _ground);
            for (var x = 0; x < TransW; x++)
            {
                double shortest = _top - r, longest = rho + H, d = shortest + (x + 0.5) / TransW * (longest - shortest);
                var mu = d <= 0 ? 1 : MathX.Clamp((H * H - rho * rho - d * d) / (2 * r * d), -1, 1);
                DVec3 from = new(0, r, 0), to = new(Math.Sqrt(1 - mu * mu), mu, 0), depth = default;
                var step = d / n;
                for (var i = 0; i < n; i++)
                {
                    Medium(Math.Max(0, from.AddScaled(to, (i + 0.5) * step).Length - _ground), out _, out _, out var extinction);
                    depth += extinction * step;
                }
                _transmission[y * TransW + x] = Exp(-depth);
            }
        }
    }

    /// <summary>Read like a picture with linear filter, clamped at the edges.</summary>
    private static DVec3 Read(DVec3[] table, int w, int h, double u, double v)
    {
        double x = MathX.Clamp(u * w - 0.5, 0, w - 1), y = MathX.Clamp(v * h - 0.5, 0, h - 1);
        int i = Math.Min((int)x, w - 2), j = Math.Min((int)y, h - 2), o = j * w + i;
        return table[o].Lerp(table[o + 1], x - i).Lerp(table[o + w].Lerp(table[o + w + 1], x - i), y - j);
    }

    /// <summary>Share of the sunlight that arrives at radius r; mu = cosine of the angle between up and the sun.</summary>
    private DVec3 Sun(double r, double mu)
    {
        double H = Math.Sqrt(Math.Max(0, _top * _top - _ground * _ground)), rho = Math.Sqrt(Math.Max(0, r * r - _ground * _ground));
        var d = Math.Max(0, -r * mu + Math.Sqrt(Math.Max(0, r * r * (mu * mu - 1) + _top * _top)));
        double shortest = _top - r, longest = rho + H, dip = Math.Sqrt(Math.Max(0, 1 - _ground / r * (_ground / r)));
        return Read(_transmission, TransW, TransH, (d - shortest) / Math.Max(1, longest - shortest), rho / H) * MathX.Smoothstep(-0.012, 0.012, mu + dip);
    }

    private DVec3 Multiple(double r, double mu) =>
        Read(_multiple, MultiN, MultiN, mu * 0.5 + 0.5, MathX.Clamp((r - _ground) / (_top - _ground), 0, 1));

    private void MakeMultiple()
    {
        const int directions = 8, n = 20;
        for (var y = 0; y < MultiN; y++)
        {
            var r = _ground + MathX.Clamp((y + 0.5) / MultiN, 0.0005, 0.9995) * (_top - _ground);
            for (var x = 0; x < MultiN; x++)
            {
                var cs = (x + 0.5) / MultiN * 2 - 1;
                DVec3 sun = new(Math.Sqrt(Math.Max(0, 1 - cs * cs)), cs, 0), from = new(0, r, 0), second = default, share = default;
                for (var i = 0; i < directions; i++)
                {
                    for (var j = 0; j < directions; j++)
                    {
                        double th = Math.PI * (i + 0.5) / directions, ph = Math.Acos(1 - 2 * (j + 0.5) / directions);
                        var to = new DVec3(Math.Cos(2 * th) * Math.Sin(ph), Math.Cos(ph), Math.Sin(2 * th) * Math.Sin(ph));
                        var ground = ToSphere(from, to, _ground);
                        var step = (ground > 0 ? ground : ToSphere(from, to, _top)) / n;
                        DVec3 through = DVec3.One, light = default, all = default;
                        for (var k = 0; k < n; k++)
                        {
                            var p = from.AddScaled(to, (k + 0.3) * step);
                            var pr = p.Length;
                            Medium(Math.Max(0, pr - _ground), out var rayleigh, out var mie, out var extinction);
                            var t = Exp(-extinction * step);
                            var one = through * Gathered(rayleigh + mie, t, extinction);
                            all += one;
                            light += one * Sun(pr, p.Dot(sun) / pr) * (1 / (4 * Math.PI));
                            through *= t;
                        }
                        if (ground > 0)
                        {
                            var mu = from.AddScaled(to, ground).Normalized().Dot(sun);
                            light += through * Sun(_ground, mu) * Of(_air.Ground) * (Math.Max(0, mu) / Math.PI);
                        }
                        second += light;
                        share += all;
                    }
                }
                const double each = 1.0 / (directions * directions);
                second *= each;
                share *= each;
                _multiple[y * MultiN + x] = new DVec3(second.X / (1 - Math.Min(share.X, 0.985)), second.Y / (1 - Math.Min(share.Y, 0.985)), second.Z / (1 - Math.Min(share.Z, 0.985)));
            }
        }
    }

    // ---------- The map ----------

    /// <summary>Radiance as four floats per point, row by row from the horizon to the zenith.</summary>
    /// <param name="origin">True position of the place.</param>
    /// <param name="place">Turn from the axes of the place to the true ones.</param>
    /// <param name="sun">Direction to the sun, true.</param>
    /// <param name="light">Sunlight without air (uSunRaw).</param>
    public float[] Make(in DVec3 origin, in DQuat place, in DVec3 sun, in DVec3 light)
    {
        var map = new float[Width * Height * 4];
        var up = DVec3.UnitY.Rotate(place);
        var from = origin.AddScaled(up, 2);
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                double u = (x + 0.5) / Width, v = (y + 0.5) / Height, azimuth = (u - 0.5) * 2 * Math.PI, elevation = Math.Max(v * v, 0.0002) * Math.PI * 0.5;
                var to = new DVec3(Math.Sin(azimuth) * Math.Cos(elevation), Math.Sin(elevation), -Math.Cos(azimuth) * Math.Cos(elevation)).Rotate(place);
                var l = Look(from, to, sun) * light;
                var o = (y * Width + x) * 4;
                (map[o], map[o + 1], map[o + 2], map[o + 3]) = ((float)l.X, (float)l.Y, (float)l.Z, 1);
            }
        }
        return map;
    }

    /// <summary>Light scattered into a ray, for sunlight of strength 1.</summary>
    private DVec3 Look(in DVec3 from, in DVec3 to, in DVec3 sun)
    {
        double length = ToSphere(from, to, _top), c = to.Dot(sun), g = _air.G, before = 0;
        var phaseR = 3 / (16 * Math.PI) * (1 + c * c);
        var phaseM = 3 / (8 * Math.PI) * ((1 - g * g) * (1 + c * c)) / ((2 + g * g) * Math.Pow(Math.Max(1e-4, 1 + g * g - 2 * g * c), 1.5));
        DVec3 through = DVec3.One, sum = default;
        for (var i = 0; i < Steps; i++)
        {
            double a = (i + 1.0) / Steps, end = a * a, middle = (before + end) / 2, step = (end - before) * length;
            before = end;
            var p = from.AddScaled(to, middle * length);
            var r = p.Length;
            Medium(Math.Max(0, r - _ground), out var rayleigh, out var mie, out var extinction);
            var mu = p.Dot(sun) / r;
            var t = Exp(-extinction * step);
            var s = Sun(r, mu) * (rayleigh * phaseR + mie * phaseM) + Multiple(r, mu) * (rayleigh + mie);
            sum += through * Gathered(s, t, extinction);
            through *= t;
        }
        return sum;
    }

    /// <summary>Radiance in a direction: azimuth (0 = north, π/2 = east) and height above the horizon in rad.</summary>
    public static DVec3 At(float[] map, double azimuth, double elevation)
    {
        var x = (int)Math.Floor((azimuth / (2 * Math.PI) + 0.5) * Width) % Width;
        if (x < 0) x += Width;
        var y = Math.Min(Height - 1, (int)Math.Floor(Math.Sqrt(Math.Max(0, elevation) / (Math.PI / 2)) * Height));
        var o = (y * Width + x) * 4;
        return new DVec3(map[o], map[o + 1], map[o + 2]);
    }
}
