using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Creatures;

/// <summary>
/// Port of the meshes in src/entities/creatures/eur_singer.ts: the singer of Europa, an electric swimmer of 14 m, straight
/// and in cross-sections. z is the place along the body (0 nose … 1 tail); the shader bends everything along the spine
/// (<see cref="SingerBody"/>).
/// </summary>
public static class EuropaSinger
{
    private const double L = SingerSwim.Length, Tau = Math.PI * 2;

    /// <summary>Smooth curve through key points.</summary>
    private sealed class Curve(params (double S, double V)[] keys)
    {
        public double At(double s)
        {
            if (s <= keys[0].S) return keys[0].V;
            for (var i = 0; i < keys.Length - 1; i++)
            {
                var ((a, va), (b, vb)) = (keys[i], keys[i + 1]);
                if (s > b) continue;
                var t = (s - a) / (b - a);
                var ma = i > 0 ? (vb - keys[i - 1].V) / (b - keys[i - 1].S) : (vb - va) / (b - a);
                var mb = i < keys.Length - 2 ? (keys[i + 2].V - va) / (keys[i + 2].S - a) : (vb - va) / (b - a);
                double h = b - a, t2 = t * t, t3 = t2 * t;
                return (2 * t3 - 3 * t2 + 1) * va + (t3 - 2 * t2 + t) * h * ma + (-2 * t3 + 3 * t2) * vb + (t3 - t2) * h * mb;
            }
            return keys[^1].V;
        }
    }

    private static readonly Curve HalfHeight = new((0, 0.02), (0.008, 0.2), (0.03, 0.37), (0.07, 0.46), (0.14, 0.55), (0.27, 0.62), (0.42, 0.57), (0.6, 0.42), (0.78, 0.25),
        (0.9, 0.13), (0.97, 0.06), (1, 0.02));
    private static readonly Curve Aspect = new((0, 1), (0.1, 0.98), (0.3, 0.86), (0.6, 0.7), (1, 0.5));
    private static readonly Curve FinWidth = new((0.085, 0.02), (0.13, 0.34), (0.24, 0.82), (0.42, 1.02), (0.6, 0.93), (0.78, 0.66), (0.92, 0.34), (0.995, 0.05));

    /// <summary>Parts of the fine body: innards, left, shell, right, soft (veil and hairs).</summary>
    public static Dictionary<string, MeshData> Fine() => new()
    {
        ["innards"] = Innards(5, 190, 10, 250, 8, 8), ["left"] = Fin(-1, 260, 12), ["shell"] = Shell(190, 56), ["right"] = Fin(1, 260, 12), ["soft"] = Soft(3, 176, 10, 46, 22),
    };

    /// <summary>The same for afar, without the soft parts.</summary>
    public static Dictionary<string, MeshData> Coarse() => new()
    {
        ["innards"] = Innards(5, 60, 6, 190, 4, 3), ["left"] = Fin(-1, 84, 4), ["shell"] = Shell(56, 20), ["right"] = Fin(1, 84, 4),
    };

    // ---------- Skin ----------

    private static (double X, double Y) Outline(double th, double s)
    {
        double h = HalfHeight.At(s), w = h * Aspect.At(s);
        // Soft pleats along the body, stronger at the nape, and slow irregularity
        var pleat = 1 + 0.012 * Math.Cos(9 * th + 2 * Math.Sin(s * 9)) * Math.Min(1, s * 12)
            + (0.03 * Math.Sin(s * 23 + 2 * Math.Cos(th)) + 0.022 * Math.Sin(s * 47 + 1.3 * Math.Sin(th)) + 0.014 * Math.Sin(s * 97 + th * 2)) * Math.Min(1, s * 8);
        double x = Math.Sin(th) * w * pleat, y = Math.Cos(th) * h * pleat;
        // Flatter belly
        return (x, y < 0 ? y * 0.88 : y);
    }

    private static MeshData Shell(int along, int around)
    {
        var b = new GeoBuilder(("position", 3), ("normal", 3), ("uv", 2));
        b.Grid(around, along, (u, v, _, _, p) =>
        {
            const double e = 1e-3;
            double s = Math.Pow(v, 1.25), th = u * Math.PI * 2;
            var (x, y) = Outline(th, s);
            var (xa, ya) = Outline(th + e, s);
            var (xb, yb) = Outline(th - e, s);
            double s1 = Math.Min(1, s + 1e-3), s0 = Math.Max(0, s - 1e-3);
            var (xc, yc) = Outline(th, s1);
            var (xd, yd) = Outline(th, s0);
            // z = forward, the body runs backwards
            double tx = xa - xb, ty = ya - yb, sx = xc - xd, sy = yc - yd, sz = -(s1 - s0) * L;
            double nx = ty * sz, ny = -tx * sz, nz = tx * sy - ty * sx;
            var l = MathX.Hypot(nx, ny, nz);
            if (l == 0) l = 1;
            if (nx / l * x + ny / l * y + (s < 0.004 ? nz / l : 0) < 0) l = -l;
            (p[0], p[1], p[2], p[3], p[4], p[5], p[6], p[7]) = (x, y, s, nx / l, ny / l, nz / l, u, s);
        });
        return b.Build();
    }

    private static MeshData Fin(int side, int along, int across)
    {
        var b = new GeoBuilder(("position", 3), ("aFin", 3));
        b.Grid(across, along, (u, v, _, _, p) =>
        {
            double s = 0.085 + 0.91 * v, h = HalfHeight.At(s);
            (p[0], p[1], p[2], p[3], p[4], p[5]) = (side * h * Aspect.At(s) * 0.86, h * 0.02, s, u, FinWidth.At(s), side);
        });
        return b.Build();
    }

    // ---------- Veil and hairs ----------

    /// <summary>aA: x = kind (0 veil, 1 hair), then its parameters; aB: radius and random number of a hair.</summary>
    private static MeshData Soft(uint seed, int around, int along, int hairs, int pieces)
    {
        var b = new GeoBuilder(("position", 3), ("aA", 4), ("aB", 4));
        const double s0 = 0.031;
        double h0 = HalfHeight.At(s0) * 0.985, w0 = h0 * Aspect.At(s0);
        b.Grid(around, along, (u, v, _, _, p) =>
        {
            var th = u * Math.PI * 2;
            p.Clear();
            (p[0], p[1], p[2]) = (Math.Sin(th) * w0, Math.Cos(th) * h0 * (Math.Cos(th) < 0 ? 0.88 : 1), s0);
            (p[4], p[5]) = (th, v);
        });
        var r = new Rng(seed);
        for (var i = 0; i < hairs; i++)
        {
            var tail = i < hairs * 0.3;
            var s = tail ? 0.94 + 0.055 * r.Next() : 0.1 + 0.8 * Math.Pow(r.Next(), 0.8);
            var th = tail ? r.Next() * 6.283 : Math.PI + (r.Next() - 0.5) * 1.9;
            var h = HalfHeight.At(s);
            var length = tail ? 1.6 + 3.8 * r.Next() : 0.5 + 2.2 * r.Next() * r.Next();
            var radius = tail ? 0.0045 : 0.0022 + 0.0016 * r.Next();
            var first = b.Count;
            var random = r.Next();
            for (var j = 0; j <= pieces; j++)
            {
                for (var k = -1; k <= 1; k += 2)
                    b.Add(Math.Sin(th) * h * Aspect.At(s) * 0.97, Math.Cos(th) * h * 0.86, s, 1, (double)j / pieces, k, length, radius, random, 0, 0);
            }
            b.Strip(first, pieces);
        }
        return b.Build();
    }

    // ---------- Inside ----------

    /// <summary>Middle and radius of the cord the lamellae hang on.</summary>
    private static double CordY(double s) => HalfHeight.At(s) * 0.16;
    private static double CordR(double s) => 0.022 + 0.1 * HalfHeight.At(s);

    /// <summary>aK: kind (0 cord, 1 lamella, 2 gut), 0…1 along it, random number, place across.</summary>
    private static MeshData Innards(uint seed, int pieces, int ring, int lamellae, int lu, int lv)
    {
        var b = new GeoBuilder(("position", 3), ("normal", 3), ("aK", 4));
        Tube(b, ring, pieces, 0, 0.012, 0.985, s => 0.012 * Math.Sin(s * 34), s => CordY(s) + 0.01 * Math.Sin(s * 27), CordR);
        Tube(b, ring, pieces, 2, 0.05, 0.9, s => 0.05 * HalfHeight.At(s) * 2 * Math.Sin(s * 41 + 1), s => -HalfHeight.At(s) * 0.52 + 0.03 * Math.Sin(s * 55),
            s => (0.018 + 0.07 * HalfHeight.At(s)) * (1 + 0.25 * Math.Sin(s * 90) * Math.Sin(s * 37)));
        var r = new Rng(seed);
        for (var side = -1; side <= 1; side += 2) Lamellae(b, r, side, lamellae, lu, lv);
        return b.Build();
    }

    private static void Tube(GeoBuilder b, int ring, int pieces, int kind, double s0, double s1, Func<double, double> cx, Func<double, double> cy, Func<double, double> radius) =>
        b.Grid(ring, pieces, (u, vv, _, _, p) =>
        {
            var v = vv < 0.06 ? vv * vv / 0.06 * 0.5 + vv * 0.5 : vv;
            double s = s0 + (s1 - s0) * v, th = u * Math.PI * 2;
            var end = Math.Max(0, 1 - Math.Min(v, 1 - v) * 90);
            var thick = kind == 0 ? 0.16 + 0.84 * Math.Pow(Math.Min(1, Math.Max(0, (v - 0.012) / 0.075)), 0.8) + 0.07 * Math.Sin(v * 210) * Math.Sin(v * 83) : 1;
            var r = radius(s) * Math.Sqrt(Math.Max(0, 1 - end * end)) * thick;
            (p[0], p[1], p[2]) = (cx(s) + Math.Sin(th) * r, cy(s) + Math.Cos(th) * r, s);
            (p[3], p[4], p[5]) = (Math.Sin(th), Math.Cos(th), 0);
            (p[6], p[7], p[8], p[9]) = (kind, v, th / 6.2832, 0);
        });

    /// <summary>The electric organ of one side: bunches of lamellae that swell and taper.</summary>
    private static void Lamellae(GeoBuilder b, Rng r, int side, int count, int lu, int lv)
    {
        double s = 0.065, size = 1, tilt = 0, droop = 0, n = count / 2.0, step = 0.80 / n;
        int left = 0, bunch = 1, k = 0;
        for (var i = 0; i < n; i++)
        {
            if (left <= 0)
            {
                bunch = left = 6 + (int)Math.Floor(r.Next() * 8);
                k = 0;
                s += step * (1.2 + 1.8 * r.Next());
                tilt = 0.35 + 0.5 * r.Next();
                droop = 0.05 + 0.75 * r.Next();
                size = 0.72 + 0.4 * r.Next();
            }
            left--;
            var within = (k++ + 0.5) / bunch;
            s += step * (0.62 + 0.34 * r.Next());
            if (s > 0.95) break;
            Lamella(b, r, side, s, within, size, tilt, droop, lu, lv);
        }
    }

    private static void Lamella(GeoBuilder b, Rng r, int side, double s, double within, double size, double tilt, double droop, int lu, int lv)
    {
        var swell = 0.55 + 0.45 * Math.Sin(Math.PI * Math.Min(1, within * 1.15));
        var body = HalfHeight.At(s);
        var length = Math.Min(body * 0.88, body * (0.70 + 0.28 * r.Next()) * swell * size);
        var width = (0.02 + 0.105 * body) * (0.75 + 0.5 * r.Next()) * (0.6 + 0.4 * size);
        var thick = 0.007 + 0.036 * body * (0.7 + 0.5 * r.Next());
        var back = tilt + (within - 0.3) * 0.5 + (r.Next() - 0.5) * 0.25;
        var down = droop + (r.Next() - 0.5) * 0.3;
        var twist = (r.Next() - 0.5) * 0.7;
        var random = r.Next();
        var bend = 0.2 + 1.0 * r.Next();
        var wobble = (r.Next() - 0.5) * 0.5;
        var ry = 0.05 + 0.6 * r.Next();
        double x0 = side * CordR(s) * 0.93 * Math.Sqrt(1 - ry * ry), y0 = CordY(s) - CordR(s) * ry;
        double c = Math.Cos(twist), q = Math.Sin(twist);
        b.Grid(lu, lv, (u, v0, _, _, p) =>
        {
            double v = 1 - Math.Pow(1 - v0, 1.7), a = u * Math.PI * 2, ca = Math.Cos(a), sa = Math.Sin(a);
            // Round end
            var t = (v - 0.78) / 0.22;
            var tip = v > 0.78 ? Math.Sqrt(Math.Max(0.0004, 1 - t * t)) : 1;
            var profile = (0.34 + 0.66 * Math.Min(1, v * 1.7)) * tip * (1 + 0.1 * Math.Sin(v * 9 + random * 9));
            double outwards = length * v, behind = length * (back * v * v * 0.9 + 0.12 * v + wobble * 0.15 * Math.Sin(v * 3.1));
            double cw = ca * width * profile, ct = sa * thick * profile, drop = down * outwards + bend * 0.45 * length * v * v;
            var nl = MathX.Hypot(ca * thick, sa * width);
            if (nl == 0) nl = 1;
            double nw = ca * thick / nl, nt = sa * width / nl, end = (1 - tip) * 1.2;
            (p[0], p[1], p[2]) = (x0 + side * outwards * (1 - 0.2 * v), y0 - drop + cw * c + ct * q, s - (-behind + ct * c - cw * q) / L);
            (p[3], p[4], p[5]) = (side * (nw * 0.15 + end), nw * c + nt * q, nt * c - nw * q - end * back);
            (p[6], p[7], p[8], p[9]) = (1, v, random, ca);
        });
    }
}
