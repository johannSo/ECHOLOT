using System.Runtime.InteropServices;
using System.Text.Json;
using Echolot.Core.Maths;
using static Echolot.Core.World.Hash;

namespace Echolot.Core.World;

// Port of HeightField in src/world/height.ts; the styles are in HeightField.Styles.cs.

/// <summary>Global elevation grid: heights are Data·Scale + Offset in m.</summary>
public sealed record HeightGrid(int W, int H, double Scale, double Offset, short[] Data);

/// <summary>A finer square of elevations around a place.</summary>
public sealed record HeightSite(string Name, double Lat, double Lon, double SizeMeters, int Res, double Scale, double Offset, short[] Data);

/// <summary>Everything a height function needs. Immutable, so all threads may share it.</summary>
public sealed record HeightInit(string Id, string Style, double R, HeightGrid Global, IReadOnlyList<HeightSite> Sites, IReadOnlyList<Pad> Pads, double? SeaLevel)
{
    /// <summary>
    /// Loads a body from the assets (bodyHeights in src/render/assets.ts). open returns a file below assets/ as bytes;
    /// height files are unpacked 16-bit numbers.
    /// </summary>
    public static HeightInit Load(string id, Func<string, byte[]> open)
    {
        using var manifest = JsonDocument.Parse(open("bodies/manifest.json"));
        var root = manifest.RootElement;
        if (!root.TryGetProperty(id, out var m) && !root.GetProperty("bodies").TryGetProperty(id, out m))
            throw new InvalidDataException("no height data: " + id);
        string PathOf(string file) => "bodies/" + (file.Contains('/') ? file : id + "/" + file);
        short[] Read(string file, int count)
        {
            var bytes = open(PathOf(file));
            if (bytes.Length != count * 2) throw new InvalidDataException($"{file}: {bytes.Length} bytes, expected {count * 2}");
            return MemoryMarshal.Cast<byte, short>(bytes).ToArray();
        }

        var g = m.GetProperty("height");
        int w = g.GetProperty("w").GetInt32(), h = g.GetProperty("h").GetInt32();
        var global = new HeightGrid(w, h, g.GetProperty("scale").GetDouble(), g.GetProperty("offset").GetDouble(), Read(g.GetProperty("file").GetString()!, w * h));
        var sites = new List<HeightSite>();
        double? sea = m.TryGetProperty("seaLevel", out var level) && level.ValueKind == JsonValueKind.Number ? level.GetDouble() : null;
        if (m.TryGetProperty("sites", out var list))
        {
            foreach (var t in list.EnumerateArray())
            {
                var name = t.GetProperty("name").GetString()!;
                var res = (t.TryGetProperty("res", out var r) ? r : t.GetProperty("w")).GetInt32();
                var file = t.TryGetProperty("file", out var f) ? f.GetString()! : $"site_{name}.bin";
                sites.Add(new HeightSite(name, t.GetProperty("lat").GetDouble(), t.GetProperty("lon").GetDouble(), t.GetProperty("sizeMeters").GetDouble(),
                    res, t.GetProperty("scale").GetDouble(), t.GetProperty("offset").GetDouble(), Read(file, res * res)));
                if (sea is null && t.TryGetProperty("seaLevel", out var own) && own.ValueKind == JsonValueKind.Number) sea = own.GetDouble();
            }
        }
        var body = Bodies.Get(id);
        var pads = Places.All.Where(p => p.Body == id).SelectMany(p => p.Pads).ToArray();
        return new HeightInit(id, body.Style ?? "ice", body.R, global, sites, pads, sea);
    }
}

/// <summary>
/// Height of a body: real elevation model, finer local squares, and procedural detail. The same code serves pictures and
/// collision. One instance per thread; instances over the same HeightInit give identical results.
/// </summary>
/// <remarks>
/// The browser version keeps the roughness of crater walls in a module variable and clears only the octaves it looks at,
/// so its heights can depend on the call before. Here every call starts clean.
/// </remarks>
public sealed partial class HeightField
{
    private readonly record struct Frame(DVec3 Up, double Ex, double Ez, DVec3 North);
    private sealed record SiteAt(HeightSite Data, Frame F, double CosMax);
    private sealed record PadAt(DVec3 Up, double R0, double R1, double H, double Rough, double CosMax);
    private sealed record Addition(Frame F, double C, double S, double OffEast, double OffNorth, double Hx, double Hz, double R0, double R1,
        double Raise, double Front, double Jag, double Alb, double AlbR, double Rag, double Cell, double CosMax);
    private sealed record Octave(double L, double A, Noise N, double O);

    public readonly double R;
    public readonly double? SeaLevel;
    /// <summary>Light or dark at the last evaluated point, −1…1.</summary>
    public double Alb { get; private set; }
    /// <summary>Blockiness at the last evaluated point, 0…1.</summary>
    public double Rock { get; private set; }
    /// <summary>0…1: inside a levelled site.</summary>
    public double Pad { get; private set; }

    private readonly HeightInit _init;
    private readonly HeightStyle _style;
    private readonly HeightChannels _ch = new();
    private readonly CraterLayer[] _layers;
    private readonly SiteAt[] _sites;
    private readonly PadAt[] _pads;
    private readonly Addition[] _adds;
    private readonly Octave[] _octaves;
    private readonly LineFamily[][] _lines;
    private readonly Noise[] _n = new Noise[16];
    private readonly Noise _region;
    private readonly int _seed;
    private double _siteW, _siteRes;

    /// <summary>The same heights for another thread.</summary>
    public HeightField Fork() => new(_init);

    public HeightField(HeightInit init)
    {
        _init = init;
        R = init.R;
        SeaLevel = init.SeaLevel;
        _style = HeightStyle.Get(init.Style);
        var s = 7;
        foreach (var c in init.Id) s = unchecked(s * 31 + c);
        _seed = s;
        _region = new Noise(unchecked(s + 5));
        for (var i = 0; i < _n.Length; i++) _n[i] = new Noise(unchecked(s + 300 + i));
        _sites = [.. init.Sites.Select(t => new SiteAt(t, MakeFrame(t.Lat, t.Lon), Math.Cos(Math.Min(1.5, t.SizeMeters * 0.75 / R))))];

        // The resolution of the elevation model decides from which wavelength on detail is added.
        var demL = 2 * Math.PI * R / init.Global.W * 2.2;
        var octaves = new List<Octave>();
        for (var l = Math.Min(_style.L0, demL); l > 0.7; l *= 0.47)
        {
            var i = octaves.Count;
            var a = _style.Amp100 * Math.Pow(l / 100, _style.Hurst) * (1 - (1 - _style.Fine) * Smooth(900, 250, l));
            octaves.Add(new Octave(l, a, new Noise(unchecked(s + i)), i * 17.13));
        }
        _octaves = [.. octaves];
        _layers = MakeLayers(s, demL);
        _lines = MakeLines(s);

        var pads = new List<PadAt>();
        var adds = new List<Addition>();
        foreach (var p in init.Pads)
        {
            var f = MakeFrame(p.Lat, p.Lon);
            if (!p.Add)
            {
                var h = Base(f.Up.X, f.Up.Y, f.Up.Z) + (p.Raise ?? 0);
                pads.Add(new PadAt(f.Up, p.R0, p.R1, h, p.Rough ?? 0.25, Math.Cos(Math.Min(1.5, p.R1 * 1.05 / R))));
                continue;
            }
            double oe = p.Off?[0] ?? 0, on = p.Off?[1] ?? 0, hx = p.Hx ?? 0, hz = p.Hz ?? 0, a = (p.Rot ?? 0) * MathX.Deg;
            double albR = Math.Max(1, p.AlbR ?? 1), rag = p.Rag ?? 0;
            var reach = (MathX.Hypot(hx, hz) + p.R1 * albR + rag) * 1.05 + MathX.Hypot(oe, on);
            adds.Add(new Addition(f, Math.Cos(a), Math.Sin(a), oe, on, hx, hz, p.R0, p.R1, p.Raise ?? 0, p.R1 / (p.Front ?? p.R1), p.Jag ?? 0,
                p.Alb ?? 0, albR, rag, p.Cell ?? 0, Math.Cos(Math.Min(1.5, reach / R))));
        }
        _pads = [.. pads];
        _adds = [.. adds];
    }

    private static Frame MakeFrame(double lat, double lon)
    {
        var up = MathX.LatLonToDir(lat, lon);
        double ex = up.Z, ez = -up.X, n = MathX.Hypot(ex, ez);
        if (n == 0) n = 1;
        ex /= n;
        ez /= n;
        return new Frame(up, ex, ez, new DVec3(up.Y * ez, up.Z * ex - up.X * ez, -up.Y * ex));
    }

    private CraterLayer[] MakeLayers(int s, double demL)
    {
        var layers = new List<CraterLayer>();
        var style = _style;
        void Add(CraterMode mode, double cell, double prob, double rmin, double rmax, double qmax,
            double? depth = null, double? fresh = null, double? albedo = null, double? azimuth = null, CraterMask? mask = null) =>
            layers.Add(new CraterLayer(new LayerOptions
            {
                Mode = mode, Cell = cell, Prob = prob, RMin = rmin, RMax = rmax, QMax = qmax,
                DepthRatio = depth ?? style.DepthRatio, Fresh = fresh ?? style.Fresh, ComplexFrom = style.ComplexFrom,
                Albedo = albedo ?? style.CraterAlbedo, R = R, Seed = unchecked(s + 101 * (layers.Count + 1)), Azimuth = azimuth, Mask = mask,
            }, _ch));

        var id = _init.Style;
        if (style.Craters > 0)
        {
            for (var c = Math.Min(demL * 2, id is "enceladus" or "triton" ? 6000 : 40000); c > style.MinCrater; c /= 2.05)
                Add(CraterMode.Crater, c, style.Craters * 1.25, 0.16, 0.33, 2.15);
        }
        if (style.Rays > 0)
        {
            foreach (var c in (double[])[5200, 1500, 430, 120, 38])
                if (c < demL * 6) Add(CraterMode.Ray, c, style.Rays, 0.05, 0.11, 6);
        }
        if (style.Secondary > 0)
        {
            foreach (var c in (double[])[520, 170, 56])
                Add(CraterMode.Secondary, c, style.Secondary, 0.15, 0.3, 1.8, style.DepthRatio * 0.6, 0.9, style.CraterAlbedo * 0.4, mask: new(6500, 0.12, 0.5));
        }
        switch (id)
        {
            case "io":
                Add(CraterMode.Patera, 21000, 0.5, 0.09, 0.24, 2.4, 0.08, 0.3);
                Add(CraterMode.Knob, 2600, 0.12, 0.1, 0.3, 1.4, 0.12, 1, 0.2);
                break;
            case "callisto":
                foreach (var c in (double[])[900, 260, 75, 24]) Add(CraterMode.Knob, c, 0.4, 0.1, 0.28, 1.5, 0.24, 0.8, 0.95);
                break;
            case "triton":
                foreach (var c in (double[])[34000, 15000]) Add(CraterMode.Dimple, c, 1, 0.24, 0.33, 1.6, 0.022, 0.5, 0.2);
                foreach (var c in (double[])[70, 26, 10]) Add(CraterMode.Dimple, c, 0.95, 0.24, 0.33, 1.6, 0.035, 0.6, 0);
                foreach (var c in (double[])[150000, 64000, 30000])
                    Add(CraterMode.Fahne, c, 0.95, 0.2, 0.34, 1.05, albedo: 1.3, azimuth: 1.15, mask: new(260000, -0.5, 0));
                break;
            case "europa":
                foreach (var c in (double[])[120, 36]) Add(CraterMode.Knob, c, 0.35, 0.08, 0.28, 1.3, 0.2, 1, 0.35, mask: new(2600, -0.1, 0.35));
                break;
        }
        // Stable like JavaScript's sort: equal cells keep their order.
        var sorted = layers.OrderByDescending(l => l.O.Cell).ToArray();
        foreach (var layer in sorted)
        {
            var r = layer.O.Cell * layer.O.RMin * 1.4;
            var first = Array.FindIndex(_octaves, o => o.L < r);
            layer.Octave = first < 0 ? 23 : Math.Min(23, first);
        }
        return sorted;
    }

    private LineFamily[][] MakeLines(int s)
    {
        // Spacing, number of directions, curvature, frequency.
        (double L, int N, double Warp, double Prob)[] families = _init.Style switch
        {
            "europa" => [(70, 3, 0.4, 0.9), (230, 3, 0.35, 0.95), (800, 3, 0.35, 0.95), (2600, 3, 0.4, 0.75), (9000, 3, 0.5, 0.5)],
            "enceladus" => [(34, 2, 0.6, 0.6), (110, 3, 0.55, 0.75), (380, 3, 0.55, 0.7), (1500, 3, 0.6, 0.6)],
            "ganymede" => [(62000, 3, 0.5, 0.42)],
            "miranda" => [(46000, 2, 0.5, 0.45)],
            "triton" => [(90000, 2, 0.5, 0.4), (30, 3, 0.8, 0.5)],
            _ => [],
        };
        var q = 0;
        return [.. families.Select(f => Enumerable.Range(0, f.N)
            .Select(k => new LineFamily(unchecked(s + 900 + 37 * ++q), f.L * (1 + 0.23 * k), f.Warp, f.Prob)).ToArray())];
    }

    /// <summary>Bicubic (Catmull-Rom) from the global grid, continuing across the poles on the opposite meridian.</summary>
    private double SampleGrid(double u, double v)
    {
        var g = _init.Global;
        int w = g.W, h = g.H, half = w >> 1;
        double x = u * w - 0.5, y = v * h - 0.5;
        int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y), wx = xi + 2 * w;
        double fx = x - xi, fy = y - yi;
        var d = g.Data;
        var a0 = fx * (-0.5 + fx * (1 - 0.5 * fx));
        var a1 = 1 + fx * fx * (-2.5 + 1.5 * fx);
        var a2 = fx * (0.5 + fx * (2 - 1.5 * fx));
        var a3 = fx * fx * (-0.5 + 0.5 * fx);
        double r = 0;
        for (var j = -1; j <= 2; j++)
        {
            int yy = yi + j, shift = 0;
            if (yy < 0)
            {
                yy = -1 - yy;
                shift = half;
            }
            else if (yy >= h)
            {
                yy = 2 * h - 1 - yy;
                shift = half;
            }
            var o = yy * w;
            int x0 = (wx - 1 + shift) % w, x1 = (wx + shift) % w, x2 = (wx + 1 + shift) % w, x3 = (wx + 2 + shift) % w;
            var b = j switch
            {
                -1 => fy * (-0.5 + fy * (1 - 0.5 * fy)),
                0 => 1 + fy * fy * (-2.5 + 1.5 * fy),
                1 => fy * (0.5 + fy * (2 - 1.5 * fy)),
                _ => fy * fy * (-0.5 + 0.5 * fy),
            };
            r += b * (a0 * d[o + x0] + a1 * d[o + x1] + a2 * d[o + x2] + a3 * d[o + x3]);
        }
        return r * g.Scale + g.Offset;
    }

    private static double Cubic(double a, double b, double c, double e, double q) =>
        b + 0.5 * q * (c - a + q * (2 * a - 5 * b + 4 * c - e + q * (3 * (b - c) + e - a)));

    private static double SampleSite(HeightSite t, double e, double n)
    {
        var r = t.Res;
        double x = (e / t.SizeMeters + 0.5) * r - 0.5, y = (0.5 - n / t.SizeMeters) * r - 0.5;
        int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y);
        double fx = x - xi, fy = y - yi;
        return Cubic(SiteRow(t, yi - 1, xi, fx), SiteRow(t, yi, xi, fx), SiteRow(t, yi + 1, xi, fx), SiteRow(t, yi + 2, xi, fx), fy) * t.Scale + t.Offset;
    }

    private static double SiteRow(HeightSite t, int row, int xi, double fx)
    {
        var last = t.Res - 1;
        var o = Math.Clamp(row, 0, last) * t.Res;
        var d = t.Data;
        return Cubic(d[o + Math.Clamp(xi - 1, 0, last)], d[o + Math.Clamp(xi, 0, last)], d[o + Math.Clamp(xi + 1, 0, last)], d[o + Math.Clamp(xi + 2, 0, last)], fx);
    }

    /// <summary>Elevation model with local squares, without procedural detail. x, y, z is a unit vector.</summary>
    public double Base(double x, double y, double z)
    {
        double lon = Math.Atan2(-z, x), lat = Math.Asin(y < -1 ? -1 : y > 1 ? 1 : y);
        var h = SampleGrid(lon / (2 * Math.PI) + 0.5, 0.5 - lat / Math.PI);
        _siteW = 0;
        _siteRes = 0;
        foreach (var t in _sites)
        {
            var c = x * t.F.Up.X + y * t.F.Up.Y + z * t.F.Up.Z;
            if (c < t.CosMax) continue;
            var e = (x * t.F.Ex + z * t.F.Ez) / c * R;
            var n = (x * t.F.North.X + y * t.F.North.Y + z * t.F.North.Z) / c * R;
            var m = Math.Max(Math.Abs(e), Math.Abs(n)) / (t.Data.SizeMeters * 0.5);
            if (m >= 1) continue;
            var w = 1 - Smooth(0.7, 0.98, m);
            if (w <= 0) continue;
            h += (SampleSite(t.Data, e, n) - h) * w;
            if (w <= _siteW) continue;
            _siteW = w;
            _siteRes = t.Data.SizeMeters / t.Data.Res * 2.2;
        }
        return h;
    }

    public double Height(in DVec3 dir, double spacing = 0.3) => Height(dir.X, dir.Y, dir.Z, spacing);

    /// <summary>
    /// Height in m above the reference radius. spacing is the distance between the points of a tile; below 0.3 m nothing
    /// changes any more, so that collision and picture agree.
    /// </summary>
    public double Height(double x, double y, double z, double spacing = 0.3)
    {
        if (spacing < 0.3) spacing = 0.3;
        var h = Base(x, y, z);
        double siteW = _siteW, siteRes = _siteRes;
        double px = x * R, py = y * R, pz = z * R;
        double flat = 0, rough = 1;
        _ch.Alb = 0;
        _ch.Rock = 0;
        Array.Clear(_ch.Wall);

        foreach (var p in _pads)
        {
            var c = x * p.Up.X + y * p.Up.Y + z * p.Up.Z;
            if (c < p.CosMax) continue;
            var distance = Math.Sqrt(Math.Max(0, 2 - 2 * c)) * R;
            var w = 1 - Smooth(p.R0, p.R1, distance);
            if (w <= flat) continue;
            flat = w;
            h += (p.H - h) * w;
            rough = p.Rough;
        }
        foreach (var p in _adds)
        {
            if (x * p.F.Up.X + y * p.F.Up.Y + z * p.F.Up.Z >= p.CosMax) h += Raise(p, x, y, z, px, py, pz, spacing);
        }

        var k = 1 - flat * (1 - rough); // damps the detail inside levelled sites
        var lim = spacing * 2.2;
        var region = 0.7 + 0.6 * _region.At(px / 9000, py / 9000, pz / 9000);
        double d = 0, sand = 0;

        foreach (var layer in _layers)
        {
            var c = layer.O.Cell;
            var isRay = layer.O.Mode == CraterMode.Ray;
            var f = (isRay ? c * 0.14 : c * 0.34) / lim;
            if (f < 1)
            {
                if (c * 0.34 < lim) break;
                continue;
            }
            var a = f < 2 ? f - 1 : 1;
            if (siteW > 0 && c * (isRay ? 0.2 : 0.6) > siteRes)
            {
                a *= 1 - siteW;
                if (a <= 0) continue;
            }
            d += layer.Eval(px, py, pz, a);
        }

        var style = _init.Style;
        if (style == "mars") sand = MarsSand(px, py, pz);
        else if (style == "titan") sand = 0.55;
        else if (style == "triton") sand = Smooth(0.05, -0.12, y) * 0.75;

        // Basic roughness; crater walls are rougher, sand is smoother.
        double smoothness = 1 - 0.8 * sand, mottle = 0, wall = 0;
        for (var i = 0; i < _octaves.Length; i++)
        {
            var o = _octaves[i];
            if (i < 24 && _ch.Wall[i] > wall) wall = _ch.Wall[i];
            var f = o.L / lim;
            if (f < 1) break;
            var a = f < 2 ? f - 1 : 1;
            var n = o.N.At(px / o.L + o.O, py / o.L - o.O, pz / o.L + o.O * 0.3);
            mottle += a * ((i & 1) != 0 ? n : -n) * (o.L > 3000 ? 0.4 : 1);
            if (siteW > 0 && o.L > siteRes) a *= 1 - siteW;
            if (a > 0) d += a * o.A * region * (o.L < 1200 ? smoothness * (1 + 1.2 * wall) : 1) * n;
        }
        _ch.Alb += mottle * _style.Mottle * (style == "mars" ? 1 - sand * 0.8 : 1);
        d = k * d;

        switch (style)
        {
            case "europa": d = Europa(px, py, pz, lim, d, siteW, siteRes, k); break;
            case "enceladus": d = Enceladus(px, py, pz, lim, y, d, siteW, siteRes, k); break;
            case "triton": d = Triton(px, py, pz, lim, y, d, k); break;
            case "mars": d = Mars(px, py, pz, lim, h, d, sand, k); break;
            case "titan": d = Titan(px, py, pz, lim, y, d, k); break;
            case "io": d += k * Io(px, py, pz, lim); break;
            case "ganymede": d += k * Grooves(px, py, pz, lim, 1500, 0.05, 11000, 0.35); break;
            case "miranda": d += k * Grooves(px, py, pz, lim, 2600, 0.09, 9000, 0.15) * (1 - siteW); break;
        }
        h += d;
        Alb = _ch.Alb < -1 ? -1 : _ch.Alb > 1 ? 1 : _ch.Alb;
        Rock = _ch.Rock > 1 ? 1 : _ch.Rock;
        Pad = flat;
        if (SeaLevel is { } sea && h < sea + 6)
        {
            var q = h - sea;
            h = sea + (q > 0 ? q * (0.35 + 0.65 * Smooth(0, 6, q)) : q);
        }
        return h;
    }

    /// <summary>One additive shape of a site; also shifts the brightness channel.</summary>
    private double Raise(Addition p, double x, double y, double z, double px, double py, double pz, double spacing)
    {
        var e = (x * p.F.Ex + z * p.F.Ez) * R - p.OffEast;
        var n = (x * p.F.North.X + y * p.F.North.Y + z * p.F.North.Z) * R - p.OffNorth;
        var m = e * p.S + n * p.C;
        var a = Math.Abs(e * p.C - n * p.S) - p.Hx;
        var b = (Math.Abs(m) - p.Hz) * (m < 0 ? p.Front : 1);
        double A = a > 0 ? a : 0, B = b > 0 ? b : 0;
        var d = Math.Sqrt(A * A + B * B);
        if (d < p.R1 && p.Jag > 0) d *= 1 + p.Jag * (_n[12].At(px / 27, py / 27, pz / 27) + 0.4 * _n[13].At(px / 8, py / 8, pz / 8));
        if (p.Rag != 0 && d < p.R1 * p.AlbR + p.Rag)
        {
            double wide = p.Rag * 5, narrow = p.Rag * 1.4;
            d = Math.Max(0, d + p.Rag * (_n[14].At(px / wide, py / wide, pz / wide) + 0.4 * _n[15].At(px / narrow, py / narrow, pz / narrow)));
        }
        if (p.Alb != 0 && d < p.R1 * p.AlbR) _ch.Alb += p.Alb * (1 - Smooth(p.R0, p.R1 * p.AlbR, d));
        return d < p.R1 ? p.Raise * (1 - Smooth(p.R0, p.R1, d)) * (p.Cell != 0 ? RidgeNet(px, py, pz, p.Cell, spacing) : 1) : 0;
    }
}
