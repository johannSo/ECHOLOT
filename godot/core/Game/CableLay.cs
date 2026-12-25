using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Core.Game;

/// <summary>
/// Port of lay in src/story/carry.ts: the way of a cable that lies loosely on the ground from the socket of a thing to the
/// foot of a post. All points are relative to the foot of the thing, on true axes.
/// </summary>
public static class CableLay
{
    /// <summary>Half the thickness of a cable in m, and corners of its cross section.</summary>
    public const double Radius = 0.0125;
    public const int Sides = 5;

    /// <param name="from">Foot of the thing, true position.</param>
    /// <param name="turn">Its orientation.</param>
    /// <param name="to">Foot of the post.</param>
    /// <param name="ground">Terrain below it.</param>
    /// <param name="radius">Reference radius of the body.</param>
    public static DVec3[] Way(in DVec3 from, in DQuat turn, in DVec3 to, ITerrain ground, double radius)
    {
        var length = to.DistanceTo(from);
        var socket = Story.Carry.Socket.Rotate(turn);
        var up = from.Normalized();
        var ahead = new DVec3(0, 0, -1).Rotate(turn);
        var end = to - from;
        var side = end.Cross(up).Normalized();
        var n = (int)Math.Max(6, MathX.Round(length * 2.2));
        var first = socket.AddScaled(ahead, 0.24);
        var knots = new DVec3[n + 3];
        (knots[0], knots[1]) = (socket, socket.AddScaled(ahead, 0.1).AddScaled(up, -0.05));
        for (var i = 0; i <= n; i++)
        {
            var k = (double)i / n;
            var p = first.Lerp(end, k * (1 - 0.16 / length)).AddScaled(side, 0.24 * Math.Sin(k * 7.5) * Math.Sin(Math.PI * k) + 0.09 * Math.Sin(k * 19 + 1) * Math.Sin(Math.PI * k)) + from;
            p = p.Normalized();
            knots[i + 2] = p * (radius + ground.HeightAt(p) + 0.013 + 0.03 * MathX.Smoothstep(0.96, 1, k)) - from;
        }
        // The curve would swing into the ground at the bend below the socket.
        var way = new DVec3[n * 5 + 1];
        for (var i = 0; i < way.Length; i++)
        {
            var p = Centripetal(knots, (double)i / (n * 5));
            var h = radius + ground.HeightAt(p + from) + 0.02;
            way[i] = (p + from).Length < h ? (p + from).WithLength(h) - from : p;
        }
        return way;
    }

    /// <summary>Point of an open centripetal curve through the knots at t = 0…1, as three.js' CatmullRomCurve3 has it.</summary>
    internal static DVec3 Centripetal(ReadOnlySpan<DVec3> knots, double t)
    {
        var l = knots.Length;
        var at = (l - 1) * t;
        var i = (int)Math.Floor(at);
        var weight = at - i;
        if (weight == 0 && i == l - 1)
        {
            i = l - 2;
            weight = 1;
        }
        var p1 = knots[i % l];
        var p2 = knots[(i + 1) % l];
        // Beyond the ends the curve goes on straight.
        var p0 = i > 0 ? knots[(i - 1) % l] : knots[0] * 2 - knots[1];
        var p3 = i + 2 < l ? knots[(i + 2) % l] : knots[l - 1] * 2 - knots[l - 2];
        double d0 = Math.Pow(p0.DistanceToSq(p1), 0.25), d1 = Math.Pow(p1.DistanceToSq(p2), 0.25), d2 = Math.Pow(p2.DistanceToSq(p3), 0.25);
        if (d1 < 1e-4) d1 = 1;
        if (d0 < 1e-4) d0 = d1;
        if (d2 < 1e-4) d2 = d1;
        var start = ((p1 - p0) * (1 / d0) - (p2 - p0) * (1 / (d0 + d1)) + (p2 - p1) * (1 / d1)) * d1;
        var stop = ((p2 - p1) * (1 / d1) - (p3 - p1) * (1 / (d1 + d2)) + (p3 - p2) * (1 / d2)) * d1;
        var c2 = p1 * -3 + p2 * 3 - start * 2 - stop;
        var c3 = p1 * 2 - p2 * 2 + start + stop;
        return p1 + start * weight + c2 * (weight * weight) + c3 * (weight * weight * weight);
    }

    /// <summary>
    /// A tube around the way: a ring of <see cref="Sides"/> points at every point, turned from ring to ring as little as
    /// possible. three.js puts its rings at equal distances instead, which cannot be seen at five rings per half metre.
    /// </summary>
    public static (float[] Points, float[] Normals, int[] Indices) Tube(ReadOnlySpan<DVec3> way)
    {
        var points = new float[way.Length * Sides * 3];
        var normals = new float[points.Length];
        var indices = new int[(way.Length - 1) * Sides * 6];
        var normal = DVec3.Zero;
        var last = DVec3.Zero;
        for (var i = 0; i < way.Length; i++)
        {
            var along = (way[Math.Min(way.Length - 1, i + 1)] - way[Math.Max(0, i - 1)]).Normalized();
            if (i == 0) normal = along.Cross(Math.Abs(along.Y) < 0.9 ? DVec3.UnitY : DVec3.UnitX).Normalized();
            else normal = normal.Rotate(DQuat.FromUnitVectors(last, along));
            last = along;
            var other = along.Cross(normal);
            for (var k = 0; k < Sides; k++)
            {
                var (sin, cos) = Math.SinCos(k * Math.Tau / Sides);
                var n = normal * cos + other * sin;
                Put(points, i * Sides + k, way[i] + n * Radius);
                Put(normals, i * Sides + k, n);
                if (i == 0) continue;
                int a = (i - 1) * Sides + k, b = (i - 1) * Sides + (k + 1) % Sides, at = ((i - 1) * Sides + k) * 6;
                (indices[at], indices[at + 1], indices[at + 2]) = (a, a + Sides, b);
                (indices[at + 3], indices[at + 4], indices[at + 5]) = (b, a + Sides, b + Sides);
            }
        }
        return (points, normals, indices);

        static void Put(float[] to, int i, in DVec3 v) => (to[i * 3], to[i * 3 + 1], to[i * 3 + 2]) = ((float)v.X, (float)v.Y, (float)v.Z);
    }
}
