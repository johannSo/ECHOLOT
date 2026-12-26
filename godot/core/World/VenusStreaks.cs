using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.World;

/// <summary>
/// Port of venusStreaks in src/render/clouds.ts: dark streaks of the unknown ultraviolet absorber in the clouds of Venus at
/// about 53 km. The shader of the clouds has the same formula (streak in clouds_march.glsl), because the mission flies through
/// them. East and north are lengths along the ground: longitude and latitude times <see cref="Radius"/>.
/// </summary>
public sealed class VenusStreaks : IVenusStreaks
{
    public const double Radius = 6.0518e6 + 53e3;
    /// <summary>From one streak to the next.</summary>
    private const double Spacing = 7000;

    private readonly record struct Middle(double North, double Altitude, double Strength);

    private readonly double _r = Bodies.Get("venus").R;

    /// <summary>Middle of streak k at a place to the east.</summary>
    private static Middle At(double e, double k) => new(
        k * Spacing + 1500 * Math.Sin(e / 9000 + k * 2.1) + 500 * Math.Sin(e / 3300 + k * 4.7),
        53200 + 900 * Math.Sin(e / 8000 + k * 1.3) + ((k % 3 + 3) % 3 - 1) * 600,
        MathX.Smoothstep(-0.3, 0.45, Math.Sin(e / 13000 + k * 5)));

    private DVec3 Place(double e, double n, double altitude)
    {
        double lon = e / Radius, lat = n / Radius, c = Math.Cos(lat);
        return new DVec3(c * Math.Cos(lon), Math.Sin(lat), -c * Math.Sin(lon)) * (_r + altitude);
    }

    /// <summary>The best point of each streak near a place, the nearest first.</summary>
    public IReadOnlyList<DVec3> Nearest(in DVec3 pos, int count)
    {
        var f = CloudField.Locate(pos, 0);
        double e0 = f.Lon * Radius, n0 = f.Lat * Radius;
        var k0 = MathX.Round(n0 / Spacing);
        var found = new List<(DVec3 P, double D)>();
        for (var k = k0 - 4; k <= k0 + 4; k++)
        {
            (DVec3 P, double D)? best = null;
            for (var j = -24; j <= 24; j++)
            {
                var e = e0 + j * 1500;
                var c = At(e, k);
                if (c.Strength < 0.95) continue;
                var q = Place(e, c.North, c.Altitude);
                var d = q.DistanceTo(pos);
                if (best is null || d < best.Value.D) best = (q, d);
            }
            if (best is { } b) found.Add(b);
        }
        return [.. found.OrderBy(x => x.D).Take(count).Select(x => x.P)];
    }

    public DVec3? Nearest(in DVec3 pos) => Nearest(pos, 1) is [var first, ..] ? first : null;

    public DVec3 Along(in DVec3 pos, double metres)
    {
        var f = CloudField.Locate(pos, 0);
        var e = f.Lon * Radius + metres;
        var k = MathX.Round(f.Lat * Radius / Spacing);
        var best = At(e, k);
        var nearest = 1e9;
        for (var i = k - 1; i <= k + 1; i++)
        {
            var d = Math.Abs(At(f.Lon * Radius, i).North - f.Lat * Radius);
            if (d >= nearest) continue;
            nearest = d;
            best = At(e, i);
        }
        return Place(e, best.North, best.Altitude);
    }

    public double Strength(in DVec3 pos)
    {
        var f = CloudField.Locate(pos, 0);
        double e = f.Lon * Radius, n = f.Lat * Radius, a = pos.Length - _r;
        var k = MathX.Round(n / Spacing);
        double g = 0;
        for (var i = k - 1; i <= k + 1; i++)
        {
            var c = At(e, i);
            double dn = (n - c.North) / 950, da = (a - c.Altitude) / 430;
            g = Math.Max(g, c.Strength * Math.Exp(-(dn * dn + da * da)));
        }
        return g;
    }
}
