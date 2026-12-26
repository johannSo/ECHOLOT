using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Core.Game;

/// <summary>A tiger stripe in the plane of the south pole of Enceladus (km): distance across, and its two ends along.</summary>
public readonly record struct TigerStripe(string Name, double Off, double S0, double S1);

/// <summary>Where a plume comes out of the ground.</summary>
/// <param name="Name">Name.</param>
/// <param name="Dir">Direction from the centre, body-fixed.</param>
/// <param name="H">Height in km (Io).</param>
/// <param name="K">Strength.</param>
public sealed record PlumeSource(string Name, DVec3 Dir, double H = 0, double K = 1);

/// <summary>A single jet on Enceladus.</summary>
/// <param name="S">Place along its stripe in km.</param>
/// <param name="Stripe">Number of the stripe.</param>
/// <param name="K">Strength.</param>
/// <param name="Foot">Where it comes out, in km from the centre.</param>
/// <param name="Axis">Direction in which it blows.</param>
/// <param name="H">Scale height in km.</param>
public sealed record PlumeJet(double S, int Stripe, double K, DVec3 Foot, DVec3 Axis, double H);

/// <summary>The places of the plumes: tables and the generated jets of src/render/plumes.ts. Everything is body-fixed.</summary>
public static class PlumeSources
{
    /// <summary>Direction along the stripes in the plane of the pole, and across.</summary>
    internal static readonly (double X, double Y) Along = (-0.79, 0.613), Across = (0.613, 0.79);
    /// <summary>Radius of Enceladus in km.</summary>
    private const double Radius = 252.1;
    /// <summary>Number of single jets.</summary>
    public const int JetCount = 56;

    /// <summary>From the places of the jets after Spitale and Porco 2007 and Porco 2014.</summary>
    public static readonly TigerStripe[] Stripes =
    [
        new("Damascus Sulcus", 40.2, -58, 74), new("Baghdad Sulcus", 3, -76, 74), new("Cairo Sulcus", -34.7, -68, 62), new("Alexandria Sulcus", -69.5, -24, 88),
    ];

    private static readonly PlumeSource[] Io =
    [
        new("Pele", MathX.LatLonToDir(-18.7, 104.7), 300, 0.45), new("Prometheus", MathX.LatLonToDir(-1.5, 206.1), 80, 1),
        new("Loki", MathX.LatLonToDir(18.2, 57.2), 160, 0.6), new("Tvashtar", MathX.LatLonToDir(62.9, 236.5), 360, 0.5),
        new("Marduk", MathX.LatLonToDir(-28, 150), 90, 0.8), new("Amirani", MathX.LatLonToDir(24.5, 245.3), 95, 0.8),
    ];

    /// <summary>Active geysers (Voyager 2) and two near the field of clear ice.</summary>
    private static readonly PlumeSource[] Triton =
    [
        new("Hili", MathX.LatLonToDir(-57, 28)), new("Mahilani", MathX.LatLonToDir(-49, 359.5)),
        new("Klareis-Geysir Nordwest", MathX.LatLonToDir(-17.466, 77.198)), new("Klareis-Geysir Südwest", MathX.LatLonToDir(-18.869, 75.49)),
    ];

    private static readonly PlumeSource[] Enceladus = [.. Stripes.Select(s => new PlumeSource(s.Name, StripeDir(s.Off, (s.S0 + s.S1) / 2)))];

    /// <summary>
    /// Single jets at the strongest places of the four stripes, the strongest first. Each leans its own way (Porco 2014: up
    /// to more than 20 degrees) and reaches a different height.
    /// </summary>
    public static readonly PlumeJet[] Jets = FindJets();

    /// <summary>Sources of a body with their direction; none on other bodies.</summary>
    public static IReadOnlyList<PlumeSource> Of(string body) => body switch { "io" => Io, "triton" => Triton, "enceladus" => Enceladus, _ => [] };

    /// <summary>Point on a tiger stripe: across and along in km of the plane of the pole.</summary>
    public static DVec3 StripeDir(double off, double s)
    {
        double x = (Along.X * s + Across.X * off) / Radius, z = -(Along.Y * s + Across.Y * off) / Radius;
        return new DVec3(x, -Math.Sqrt(Math.Max(0, 1 - x * x - z * z)), z);
    }

    /// <summary>Strength of the jets along stripe i.</summary>
    private static double Strength(double s, int i)
    {
        var a = 0.5 + 0.5 * Math.Sin(s * 0.93 + i * 2.1) * Math.Cos(s * 0.41 + i * 1.3);
        var b = 0.5 + 0.5 * Math.Sin(s * 2.3 + i * 4.7 + 1) * Math.Cos(s * 0.77 + i);
        return Math.Pow(a, 6) + 0.55 * Math.Pow(b, 6);
    }

    /// <summary>Direction to the nearest strong single jet on Enceladus.</summary>
    public static DVec3 NearestJet(in DVec3 p)
    {
        var r = p.Length;
        double x = p.X / r * Radius, y = -p.Z / r * Radius, nearest = 1e9;
        var best = StripeDir(40.2, 0);
        for (var i = 0; i < Stripes.Length; i++)
        {
            var q = Stripes[i];
            for (var s = q.S0 + 6; s < q.S1 - 6; s += 0.5)
            {
                if (Strength(s, i) < 0.8) continue;
                double px = Along.X * s + Across.X * q.Off, py = Along.Y * s + Across.Y * q.Off, d = MathX.Hypot(px - x, py - y);
                if (d >= nearest) continue;
                nearest = d;
                best = StripeDir(q.Off, s);
            }
        }
        return best;
    }

    private static PlumeJet[] FindJets()
    {
        var found = new List<PlumeJet>();
        for (var i = 0; i < Stripes.Length; i++)
        {
            var q = Stripes[i];
            for (var s = q.S0 + 3; s < q.S1 - 3; s += 0.25)
            {
                var k = Strength(s, i);
                if (k < 0.12 || k <= Strength(s - 0.25, i) || k < Strength(s + 0.25, i)) continue;
                var up = StripeDir(q.Off, s);
                var along = (StripeDir(q.Off, s + 1) - up).Normalized();
                var across = up.Cross(along);
                var strength = 0.25 + 0.75 * Math.Min(1.2, k) * (0.6 + 0.6 * Roll(s, i, 3));
                var axis = up.AddScaled(along, (Roll(s, i, 1) - 0.5) * 0.62).AddScaled(across, (Roll(s, i, 2) - 0.5) * 0.4).Normalized();
                found.Add(new PlumeJet(s, i, strength, up * Radius, axis, 9 + 34 * Math.Pow(Roll(s, i, 4), 1.5)));
            }
        }
        return [.. found.OrderByDescending(j => j.K).Take(JetCount)];
    }

    private static double Roll(double s, int i, int n)
    {
        var x = Math.Sin(s * 12.9898 + i * 78.233 + n * 37.719) * 43758.5453;
        return x - Math.Floor(x);
    }

    // ---------- Density, the same formulas as in the shaders ----------

    private static double Square(double x) => x * x;

    /// <summary>1 is about the foot of a strong jet.</summary>
    internal static double DensityOnEnceladus(in DVec3 p)
    {
        double r = p.Length, R = Bodies.Get("enceladus").R, h = Math.Max(0, (r - R) / 1e3);
        if (h > 330 || p.Y > 0) return 0;
        double x = p.X / r * (R / 1e3), y = -p.Z / r * (R / 1e3);
        double s = x * Along.X + y * Along.Y, c = x * Across.X + y * Across.Y, d = 0;
        for (var i = 0; i < Stripes.Length; i++) d += Curtain(Stripes[i], i, h, s, c);
        foreach (var q in Jets)
        {
            var w = p * 1e-3 - q.Foot;
            var v = w.Dot(q.Axis);
            if (v < 0 || v > 280) continue;
            double d2 = w.AddScaled(q.Axis, -v).LengthSq, w1 = 0.07 + 0.034 * v, w2 = 0.3 + 0.12 * v;
            if (d2 >= w2 * w2 * 6) continue;
            var core = 0.42 * Math.Exp(-d2 / (w1 * w1)) / (w1 * w1);
            var halo = 0.45 * Math.Exp(-d2 / (w2 * w2)) / (w2 * w2);
            d += q.K * (Math.Exp(-v / q.H) + 0.1 * Math.Exp(-v / 95)) * (core + halo) / 1.77;
        }
        return MathX.Saturate(d * 1.6);
    }

    /// <summary>The veil between the jets of one stripe.</summary>
    private static double Curtain(in TigerStripe q, int i, double h, double s, double c)
    {
        var across = c - q.Off - h * 0.1 * Math.Sin(s * 0.11 + i * 1.9);
        var w = 0.35 + h * 0.115 + h * h * 0.0003;
        if (Math.Abs(across) > w * 3.2) return 0;
        var along = s - h * 0.09 * Math.Sin(s * 0.075 + i * 2.7);
        var window = MathX.Smoothstep(q.S0 - 4, q.S0 + 6, along) * MathX.Smoothstep(q.S1 + 4, q.S1 - 6, along);
        var m = MathX.Smoothstep(4, 95, h);
        var j = (0.17 + 0.09 * Math.Sin(along * 0.31 + i * 2.1)) * (1 - m) + 0.42 * m;
        var v = Math.Exp(-h / 42) + 0.16 * Math.Exp(-h / 110);
        return window * j * v * Math.Exp(-across * across / (w * w)) * (0.42 / (w + 0.08));
    }

    internal static double DensityOnIo(in DVec3 p)
    {
        double r = p.Length, R = Bodies.Get("io").R, h = r - R, d = 0;
        if (h > 4e5) return 0;
        foreach (var q in Io)
        {
            double H = q.H * 1e3, dt = p.Dot(q.Dir) / r;
            if (dt < 0) continue;
            double rho = Math.Sqrt(Math.Max(0, 1 - dt * dt)) * R, x = rho / (2.05 * H);
            if (x > 1.05) continue;
            double shell = H * (1 - x * x), w = H * (0.035 + 0.05 * x), jet = H * (0.03 + 0.1 * h / H);
            d += q.K * (Math.Exp(-Square((h - shell) / w)) * 0.6 + (h < shell ? 0.12 : 0) + 1.8 * Math.Exp(-rho * rho / (jet * jet)) * MathX.Smoothstep(H * 1.05, H * 0.5, h));
        }
        return MathX.Saturate(d);
    }

    /// <summary>A dark column over each geyser, and its flag 8 km up in the wind.</summary>
    internal static double DensityOnTriton(in DVec3 p, DVec3[] winds)
    {
        double R = Bodies.Get("triton").R, h = p.Length - R, d = 0;
        if (h > 11e3) return 0;
        for (var i = 0; i < Triton.Length; i++)
        {
            var q = Triton[i];
            var wind = winds[i];
            var v = p.AddScaled(q.Dir, -R);
            double x = v.Dot(wind), y = v.Dot(q.Dir.Cross(wind));
            if (Math.Abs(y) > 2e4) continue;
            double bend = MathX.Smoothstep(6700, 8300, h), s = 80 + h * 0.036 + h * h * 2.4e-6 + 1500 * bend * bend;
            double bx = x - h * 0.035 - 1500 * bend * bend, by = y - h * 0.012 * Math.Sin(h * 7e-4 + i * 2);
            d += Math.Exp(-(bx * bx + by * by) / (s * s)) * MathX.Smoothstep(8900, 7300, h);
            if (x is <= -1600 or >= 13e4) continue;
            double sy = 1100 + x * 0.1, sz = 430 + x * 0.02, my = 2200 * Math.Sin(x * 4.2e-5 + i * 2) * MathX.Smoothstep(0, 3e4, x);
            d += 0.4 * Math.Exp(-Square((y - my) / sy) - Square((h - 7900) / sz) - Math.Max(0, x) / 6e4) * MathX.Smoothstep(-1600, 1500, x);
        }
        return MathX.Saturate(d);
    }
}
