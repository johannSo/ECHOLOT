using Echolot.Core.Maths;

namespace Echolot.Core.Game;

/// <summary>
/// Port of src/entities/dive/layout.ts: the lake below Conamara. Local axes: X east, Y up (0 = mean lower side of the
/// ice), Z south, metres. The true position for camera, anchors and Dive.Pos is local + (0, <see cref="RY"/>, 0): then
/// pos.Normalized() points straight up everywhere, as on every body.
/// </summary>
public static class DiveLayout
{
    public const double RY = 1.5608e6;
    /// <summary>Thickness of the ice down to the lake (m), almost three kilometres.</summary>
    public const double Ice = 2790;

    public static readonly DVec3 Start = new(0, 0, 0), Graze = new(46, 0, -196), Singer = new(-30, -27, -452), Nereus = new(120, 0, -914);
    /// <summary>Point of view at the wreck: the readable side of the probe looks here (+Z of the probe).</summary>
    public static readonly DVec3 Stage = new(115.6, -4.4, -906.6);

    /// <summary>Way from the shaft to the wreck (x, z).</summary>
    public static readonly (double X, double Z)[] Route = [(0, 0), (30, -95), (46, -196), (12, -320), (-30, -452), (2, -575), (58, -695), (90, -808), (120, -914)];
    private static readonly double[] Along = Lengths();
    public static double RouteLength => Along[^1];

    /// <summary>Distance to the way, length of the way to its nearest point, and that point.</summary>
    public readonly record struct NearWay(double D, double S, double X, double Z);

    /// <summary>A chimney of salt and mineral: foot, height, radius, one of three shapes, turn.</summary>
    public readonly record struct Spire(double X, double Z, double Y, double H, double R, int Variant, double Turn);

    /// <summary>Chimneys, placed by hand around the way and the line of sight to the wreck.</summary>
    public static readonly Spire[] Spires = PlaceSpires();

    private static double[] Lengths()
    {
        var s = new double[Route.Length];
        for (var i = 1; i < s.Length; i++) s[i] = s[i - 1] + MathX.Hypot(Route[i].X - Route[i - 1].X, Route[i].Z - Route[i - 1].Z);
        return s;
    }

    public static NearWay NearRoute(double x, double z)
    {
        var best = new NearWay(1e9, 0, 0, 0);
        for (var i = 1; i < Route.Length; i++)
        {
            var (ax, az) = Route[i - 1];
            double ux = Route[i].X - ax, uz = Route[i].Z - az;
            var t = MathX.Clamp(((x - ax) * ux + (z - az) * uz) / (ux * ux + uz * uz), 0, 1);
            double px = ax + ux * t, pz = az + uz * t, d = MathX.Hypot(x - px, z - pz);
            if (d < best.D) best = new NearWay(d, Along[i - 1] + (Along[i] - Along[i - 1]) * t, px, pz);
        }
        return best;
    }

    /// <summary>Point of the way after so many metres, at y = 0.</summary>
    public static DVec3 RouteAt(double s)
    {
        s = MathX.Clamp(s, 0, RouteLength);
        var i = 1;
        while (i < Route.Length - 1 && s > Along[i]) i++;
        var t = (s - Along[i - 1]) / (Along[i] - Along[i - 1]);
        return new DVec3(Route[i - 1].X + (Route[i].X - Route[i - 1].X) * t, 0, Route[i - 1].Z + (Route[i].Z - Route[i - 1].Z) * t);
    }

    // ---------- Noise ----------

    /// <summary>0…1 from two whole numbers.</summary>
    public static double Hash(int x, int y)
    {
        unchecked
        {
            var n = (uint)(x * 374761393 + y * 668265263);
            n = (n ^ (n >> 13)) * 1274126177u;
            return (n ^ (n >> 16)) / 4294967296.0;
        }
    }

    public static double Vn(double x, double y)
    {
        double i = Math.Floor(x), j = Math.Floor(y), f = x - i, g = y - j;
        f = f * f * f * (f * (f * 6 - 15) + 10);
        g = g * g * g * (g * (g * 6 - 15) + 10);
        int a = (int)i, b = (int)j;
        double p = Hash(a, b), q = Hash(a + 1, b), r = Hash(a, b + 1), s = Hash(a + 1, b + 1);
        return p + (q - p) * f + (r - p) * g + (p - q - r + s) * f * g;
    }

    public static double Fbm(double x, double y, int octaves)
    {
        double s = 0, a = 0.5;
        for (var i = 0; i < octaves; i++)
        {
            s += a * (Vn(x, y) * 2 - 1);
            var t = x * 1.62 + y * 1.18 + 5.3;
            y = -x * 1.18 + y * 1.62 + 1.7;
            x = t;
            a *= 0.5;
        }
        return s;
    }

    // ---------- Shapes ----------

    /// <summary>The large shape of the ice: swells, and keels of pressure ridges that hang down as far as 11 m.</summary>
    public static double CeilingLarge(double x, double z)
    {
        var calm = MathX.Smoothstep(9, 42, MathX.Hypot(x, z)) * MathX.Smoothstep(12, 46, MathX.Hypot(x - Nereus.X, z - Nereus.Z))
            * (0.25 + 0.75 * MathX.Smoothstep(8, 30, MathX.Hypot(x - Graze.X, z - Graze.Z)));
        var u = 1.7 * Math.Sin(x * 0.031 + 1.3 * Math.Sin(z * 0.017)) + 1.4 * Math.Sin(z * 0.041 + 0.9 * Math.Sin(x * 0.023) + 2) + 1.2 * Fbm(x * 0.03 + 7, z * 0.03, 2);
        var w = 5 * Fbm(x * 0.02, z * 0.02 + 40, 3);
        var a = Math.Abs(Math.Sin((x * 0.42 + z * 0.91 + w) * 0.0255 + 0.9 * Math.Sin((x * 0.91 - z * 0.42) * 0.012) + 0.6)) / 0.0255;
        var b = Math.Abs(Math.Sin((x * 0.95 - z * 0.3 + w) * 0.021 + 0.7 * Math.Sin(z * 0.011) + 1.1)) / 0.021;
        var keelA = Math.Exp(-Math.Pow(a / 5.5, 1.4)) * (0.35 + 0.65 * Vn(x * 0.019 + 3, z * 0.019));
        var keelB = Math.Exp(-Math.Pow(b / 4.5, 1.4)) * Vn(x * 0.017, z * 0.017 + 9);
        var rough = 1 + 0.55 * Fbm(x * 0.21, z * 0.21, 3);
        return calm * (u - (11 * keelA + 7 * keelB) * rough);
    }

    /// <summary>Flattens the relief of the tiles at the wreck, so that the reef sits in the ice.</summary>
    public static double TileFlat(double x, double z) => 0.18 + 0.82 * MathX.Smoothstep(3.4, 10, MathX.Hypot(x - Nereus.X, z - Nereus.Z));

    /// <summary>Lake bed: 125 m below the ice at the shaft; at the wreck it rises to the row of chimneys.</summary>
    public static double FloorY(double x, double z)
    {
        double n = MathX.Hypot(x - Nereus.X, z - Nereus.Z) / 190, s = MathX.Hypot(x - Singer.X, z - Singer.Z) / 150;
        var rise = 82 * Math.Exp(-(n * n)) + 26 * Math.Exp(-(s * s));
        double r = Fbm(x * 0.011, z * 0.011 + 21, 3), ridge = 1 - Math.Abs(Fbm(x * 0.024 + 3, z * 0.024, 3)) * 2.2;
        return -126 + rise + 9 * r + 3.5 * ridge * ridge + 1.1 * Fbm(x * 0.13, z * 0.13, 3);
    }

    private static Spire[] PlaceSpires()
    {
        // x and z relative to the wreck, height, radius
        (double X, double Z, double H, double R)[] list =
        [
            (-17, -23, 34, 5.2), (9, -31, 29, 4.4), (-33, -13, 26, 4.2), (30, -21, 24, 4.6), (-4, -47, 33, 5.4), (-52, -38, 30, 5),
            (48, -45, 28, 4.8), (24, 16, 19, 3.6), (-41, 21, 23, 3.9), (-22, 48, 20, 3.4), (-74, 30, 27, 4.4), (-60, 72, 22, 3.8),
            (6, 62, 18, 3.2), (-30, 96, 21, 3.9), (-98, 92, 26, 4.6), (-128, 118, 20, 3.6), (-66, 138, 23, 4.1), (-140, 176, 22, 4),
        ];
        var spires = new Spire[list.Length];
        for (var i = 0; i < list.Length; i++)
        {
            double x = Nereus.X + list[i].X, z = Nereus.Z + list[i].Z;
            spires[i] = new Spire(x, z, FloorY(x, z) - 1.6, list[i].H, list[i].R, i % 3, i * 2.399);
        }
        return spires;
    }

    /// <summary>
    /// Radius of a chimney at the height y (for collisions). The browser version means to go 4 % higher than the top, but
    /// gets no number there, and with it no collision.
    /// </summary>
    public static double SpireR(in Spire s, double y)
    {
        var t = (y - s.Y) / s.H;
        return t is > 1 or < 0 ? 0 : s.R * (0.25 + 0.85 * Math.Pow(1 - t, 1.2));
    }
}
