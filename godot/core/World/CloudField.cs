using Echolot.Core.Maths;

namespace Echolot.Core.World;

/// <summary>
/// Port of the fields on the processor in src/render/clouds.ts: how dense the clouds are at a place, by the same formulas as
/// the shader (clouds_march.glsl) with smaller pictures. The herd looks for clear air with it, the light on the ship and the
/// lightning depend on it.
/// </summary>
public sealed class CloudField
{
    /// <summary>Place on a world: longitude and latitude in rad, and the same as a place in its map, north at v = 0.</summary>
    public readonly record struct Spot(double Lon, double Lat, double U, double V);

    /// <summary>Mean brightness of the map, on which the shift of the eddies depends.</summary>
    public const double Brightness = 0.55;

    private const double Turn = 6.2831853;
    private readonly VenusStreaks _streaks = new();

    /// <summary>Null while they load: no clouds.</summary>
    public CloudTiles? Tiles { get; set; }
    /// <summary>uTime of the shaders.</summary>
    public double Seconds { get; set; }
    /// <summary>How far the cells have drifted to the east in m.</summary>
    public double Wind { get; set; }
    /// <summary>
    /// Clear air around the floaters of Jupiter: the clouds move on after the herd has settled, and would wrap it within a
    /// minute or two. Radius 0 = off.
    /// </summary>
    public DVec3 ClearingPos;
    public double ClearingR;

    public VenusStreaks Streaks => _streaks;

    public static Spot Locate(in DVec3 p, double flat)
    {
        var f = new DVec3(p.X, p.Y / (1 - flat), p.Z).Normalized();
        double lon = Math.Atan2(-f.Z, f.X), lat = Math.Asin(MathX.Clamp(f.Y, -1, 1));
        return new Spot(lon, lat, lon / (2 * Math.PI) + 0.5, 0.5 - lat / Math.PI);
    }

    /// <summary>Place in the tile of cells.</summary>
    public (double X, double Y) Cell(in Spot f, BodyDef body, CloudLook look) => (f.Lon * body.R / look.Pc + Wind / look.Pc, f.Lat * body.R / look.Pc);

    private (double X, double Y) Eddies(GasLook look, in Spot f, int scale) =>
        GasField.Tile(look, scale, f.U, f.V, Brightness * 2, GasField.Drift(Seconds));

    /// <summary>
    /// Density 0…1 (share of the full extinction) at a true position on a body.
    /// </summary>
    public double Density(in DVec3 p, BodyDef body)
    {
        if (CloudLooks.Find(body.Id) is not { } look || Tiles is not { } tiles) return 0;
        var h = p.Length - Game.GameCore.EllipsoidRadius(p, body);
        if (h > look.Top || h < look.Floor - 5e3) return h < look.Floor ? 1 : 0;
        var f = Locate(p, body.Flat);
        var gas = GasLooks.Get(body.Id);
        var cell = Cell(f, body, look);
        var q = Eddies(gas, f, 1);
        double b0 = tiles.Threads.Read(q.X, q.Y, 0), b1 = tiles.Threads.Read(q.X, q.Y, 1);
        var r = Eddies(gas, f, 2);
        double rx = r.X + (b0 - 0.5) * 0.35, ry = r.Y + (b1 - 0.5) * 0.35, c0 = tiles.BlurredThreads.Read(rx, ry, 0);
        double k1 = 1 / look.P1, k2 = 1 / look.P2;
        double n1 = tiles.Noise(p.X * k1, p.Y * k1, p.Z * k1), n2 = tiles.Noise(p.X * k2, p.Y * k2, p.Z * k2);
        if (body.Id == "venus")
        {
            var heap = tiles.Heaps.Read(cell.X + (c0 - 0.5) * 12000 / look.Pc, cell.Y, 0);
            return MathX.Saturate(VenusBanks(h, c0, heap, n1, n2) + _streaks.Strength(p) * 0.33);
        }

        double qx = cell.X * Turn, qy = cell.Y * Turn, ha = h / 5200, c1 = tiles.BlurredThreads.Read(rx, ry, 1);
        var swirlX = (tiles.Noise(p.X * k1 * 2, p.Y * k1 * 2, p.Z * k1 * 2) - 0.5) * 8600;
        var swirlY = (tiles.Noise(p.X * k1 * 2 + 0.37, p.Y * k1 * 2 + 0.61, p.Z * k1 * 2 + 0.13) - 0.5) * 8600;
        var d = tiles.Heaps.Read(
            cell.X + ((c0 - 0.5) * 12000 + 600 * Math.Sin(ha + 3 * Math.Sin(qy * 2)) + swirlX) / look.Pc,
            cell.Y + ((c1 - 0.5) * 12000 + 600 * Math.Cos(ha * 0.83 + 3 * Math.Sin(qx * 2)) + swirlY) / look.Pc, 0);
        var spread = MathX.Smoothstep(look.Cover - 0.16, look.Cover + 0.3, 0.3 * b0 + 0.38 * c0 + 0.32 * d);
        var tower = spread * MathX.Smoothstep(0.5, 0.9, d) * MathX.Smoothstep(0.42, 0.74, c1 * 0.6 + b1 * 0.4);
        var billow = MathX.Saturate(tower * 1.5 + MathX.Smoothstep(0.45, 0.95, d) * spread * 0.45);
        var e = (n2 - 0.6) * look.D2 * (0.3 + 0.9 * billow);

        // Distance to the skin of the cloud in m, inside is positive: from above, from below, and to the anvils.
        var top = look.H0 + (look.H1 - look.H0) * spread + look.Tower * tower * (1.4 - 0.4 * tower);
        var above = (top - h) / MathX.Hypot(1, look.Tower * tower / 9500) + (n1 - 0.52) * look.D1 * (0.2 + 0.6 * billow) + e;
        var below = (h - look.Base + (n1 - 0.35) * look.D1 * 0.5 + (b1 - 0.5) * 13e3 + (d - 0.5) * 5e3 + e * 0.6) * 1.4;
        var skin = Math.Min(above, below);
        if (look.Anv != 0)
        {
            var s = MathX.Smoothstep(0.1, 0.55, tower + (d - 0.6) * 0.25);
            skin = Math.Max(skin, 2300 * s * look.Anv - Math.Abs(h - 23500 - 1500 * s) * 0.9 + (n1 - 0.62) * 3600 + e * 0.5 - 500);
        }
        if (body.Id == "jupiter" && ClearingR > 0)
        {
            var outside = ClearingPos.DistanceTo(p) - ClearingR;
            if (outside < 6e3) skin = Math.Min(skin, outside + (n1 - 0.52) * 3500 + e * 0.4);
        }
        return Math.Max(MathX.Saturate(skin / (look.Soft * (1 - 0.58 * billow))), 0.25 * MathX.Smoothstep(look.Base + 6e3, look.Floor, h));
    }

    /// <summary>Banks, billows and thin sheets of Venus, with a wavy upper end.</summary>
    private static double VenusBanks(double h, double c, double d, double n1, double n2)
    {
        var bank = MathX.Smoothstep(0.45, 0.63, n1 * 0.52 + n2 * 0.24 + d * 0.24);
        var z = h + (c - 0.5) * 3400 + (n1 - 0.5) * 1500 + (n2 - 0.5) * 380;
        var sheet = Math.Pow(0.5 + 0.5 * Math.Cos(z * 2 * Math.PI / 2900), 4);
        var broken = MathX.Smoothstep(0.3, 0.62, d * 0.6 + n1 * 0.4);
        var end = h > 6e4 ? 1 / (1 + Math.Exp((h - 66600 - (c - 0.5) * 3000 - (n1 - 0.5) * 2600 - (n2 - 0.5) * 700) / 330)) : 1;
        return VenusProfile(h) * (0.036 + 2.1 * bank * (0.55 + 0.45 * n2) + 1.5 * sheet * broken) * end;
    }

    /// <summary>Mean density of the clouds of Venus with height: three decks, with a clearer layer around 53 km where the streaks drift.</summary>
    private static double VenusProfile(double h)
    {
        var gap = 1 - 0.82 * MathX.Smoothstep(51000, 51900, h) * (1 - MathX.Smoothstep(54600, 55500, h));
        var deck = h switch
        {
            < 47500 => 0.07 * Math.Exp(-(47500 - h) / 3000) + 0.93 * MathX.Smoothstep(46800, 47900, h),
            < 50500 => 1,
            < 56500 => 1 - 0.45 * MathX.Smoothstep(50500, 52500, h),
            _ => 0.55 - 0.15 * MathX.Smoothstep(56500, 60000, h),
        };
        return gap * deck;
    }

    /// <summary>venusAbove: mean optical depth of the clouds of Venus above a height.</summary>
    public static double VenusAbove(double h) =>
        (0.34 * 2300 * Math.Exp(-Math.Max(0, h - 68000) / 2300) + 0.38 * MathX.Clamp(68000 - h, 0, 11500) + 0.6 * MathX.Clamp(56500 - h, 0, 6000)
            + MathX.Clamp(50500 - h, 0, 3000) + 0.07 * MathX.Clamp(47500 - h, 0, 17000)) * CloudLooks.Find("venus")!.Ext * 0.85;
}
