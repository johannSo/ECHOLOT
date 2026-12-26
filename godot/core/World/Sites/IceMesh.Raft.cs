using Echolot.Core.Maths;

namespace Echolot.Core.World.Sites;

/// <summary>A broken raft of ice.</summary>
/// <param name="X">Middle, towards the east.</param>
/// <param name="Z">Middle, towards the south.</param>
/// <param name="HalfX">Half its length, in m.</param>
/// <param name="HalfZ">Half its width, in m.</param>
/// <param name="Turn">In degrees, clockwise from north.</param>
/// <param name="Height">Of its surface above Y.</param>
/// <param name="Y">Height of the ground.</param>
public sealed record IceRaft(double X, double Z, double HalfX, double HalfZ, double Turn, double Height, double Y)
{
    /// <summary>Slope towards the east and the south.</summary>
    public (double X, double Z) Tilt { get; init; }
    /// <summary>Width of the facets of the break, in m.</summary>
    public double Facet { get; init; } = 4;
    /// <summary>Old double ridges on top.</summary>
    public int Ridges { get; init; }
    /// <summary>How far the walls go down into the ground, in m.</summary>
    public double Deep { get; init; } = 2.5;
    /// <summary>Height of the ground at the wall: the salt at its foot and the shadow there follow it.</summary>
    public Func<double, double, double>? Ground { get; init; }
}

/// <summary>A point at the outline of a raft, with the direction outwards.</summary>
public readonly record struct RimPoint(double X, double Z, double OutX, double OutZ);

/// <summary>raft of IceMesh: outline of many corners, walls of facets with ledges, broken upper edge, old ridges on top.</summary>
public sealed partial class IceMesh
{
    /// <summary>One column of the wall: ground, upper edge, where it broke off, the ledge below, foot.</summary>
    private readonly record struct Column(RimPoint Rim, double Ground, DVec3 Top, DVec3 Front, DVec3 Ledge, DVec3 LedgeOut, DVec3 Foot);

    /// <summary>Returns the outline, for rubble at its foot.</summary>
    public List<RimPoint> Raft(IceRaft raft)
    {
        var rim = Outline(raft);
        var columns = Columns(raft, rim);
        var up = DVec3.UnitY;
        var count = columns.Length;
        for (var i = 0; i < count; i++)
        {
            Column a = columns[i], b = columns[(i + 1) % count];
            var outwards = new DVec3(a.Rim.OutX + b.Rim.OutX, 0.15, a.Rim.OutZ + b.Rim.OutZ).Normalized();
            var fresh = 0.25 + 0.6 * Rng.Next();
            Quad(a.Front, b.Front, b.Top, a.Top, a.Ground, b.Ground, fresh + 0.2, outwards with { Y = 0.8 });
            Quad(a.Ledge, b.Ledge, b.Front, a.Front, a.Ground, b.Ground, fresh, outwards);
            Quad(a.LedgeOut, b.LedgeOut, b.Ledge, a.Ledge, a.Ground, b.Ground, 0, up);
            Quad(a.Foot, b.Foot, b.LedgeOut, a.LedgeOut, a.Ground, b.Ground, fresh - 0.2, outwards);
        }
        var middle = new DVec3(raft.X, Top(raft, raft.X, raft.Z), raft.Z);
        for (var i = 0; i < count; i++)
        {
            DVec3 a = columns[i].Top, b = columns[(i + 1) % count].Top, side = b - a;
            var edge = (middle - a).Cross(side).Length / Math.Max(1e-3, side.Length);
            Triangle(middle, a, b, new DVec3(raft.Y, raft.Y, raft.Y), new DVec3(edge, 0, 0), 0, 0.37, up);
        }
        Ridges(raft, columns);
        return rim;
    }

    private static double Top(IceRaft raft, double x, double z) => raft.Y + raft.Height + (x - raft.X) * raft.Tilt.X + (z - raft.Z) * raft.Tilt.Z;

    private List<RimPoint> Outline(IceRaft raft)
    {
        var count = 8 + (int)Math.Floor(Rng.Next() * 4);
        double turn = raft.Turn * Math.PI / 180, cos = Math.Cos(turn), sin = Math.Sin(turn);
        var corners = new (double X, double Z)[count];
        for (var i = 0; i < count; i++)
        {
            var a = (i + (Rng.Next() - 0.5) * 0.75) / count * 6.283;
            double c = Math.Cos(a), s = Math.Sin(a);
            var k = 1 / Math.Pow(Math.Pow(Math.Abs(c), 3) + Math.Pow(Math.Abs(s), 3), 1 / 3.0);
            var q = 0.82 + 0.26 * Rng.Next();
            double u = c * k * raft.HalfX * q, v = s * k * raft.HalfZ * q;
            corners[i] = (raft.X + u * cos + v * sin, raft.Z + u * sin - v * cos);
        }
        var rim = new List<RimPoint>();
        for (var i = 0; i < count; i++)
        {
            var (a, b) = (corners[i], corners[(i + 1) % count]);
            var length = MathX.Hypot(b.X - a.X, b.Z - a.Z);
            var parts = (int)Math.Max(1, MathX.Round(length / raft.Facet));
            double nx = (b.Z - a.Z) / length, nz = -(b.X - a.X) / length;
            if (nx * (a.X - raft.X) + nz * (a.Z - raft.Z) < 0)
            {
                nx = -nx;
                nz = -nz;
            }
            for (var k = 0; k < parts; k++)
            {
                var t = (k + (k > 0 ? (Rng.Next() - 0.5) * 0.8 : 0)) / parts;
                var d = k > 0 ? (Rng.Next() - 0.55) * raft.Facet * 0.8 : 0;
                rim.Add(new RimPoint(a.X + (b.X - a.X) * t + nx * d, a.Z + (b.Z - a.Z) * t + nz * d, nx, nz));
            }
        }
        return rim;
    }

    private Column[] Columns(IceRaft raft, List<RimPoint> rim)
    {
        var columns = new Column[rim.Count];
        double phase = Rng.Next() * 6, facet = raft.Facet;
        for (var i = 0; i < columns.Length; i++)
        {
            var q = rim[i];
            double edge = Top(raft, q.X, q.Z), a = (double)i / columns.Length * 6.283;
            var slide = Math.Max(0, Math.Sin(a * 3 + phase) * 0.6 + Math.Sin(a * 7 + phase * 2.3) * 0.5 - 0.25);
            var large = Rng.Next() < 0.22 + 0.4 * slide;
            var height = Math.Max(0.6, edge - raft.Y);
            var broken = height * Math.Min(0.85, (large ? 0.18 + 0.4 * Rng.Next() : 0.03 + 0.12 * Rng.Next()) + slide * 0.5);
            var back = facet * (large ? 0.5 + 0.8 * Rng.Next() : 0.12 + 0.3 * Rng.Next()) + height * slide * 0.5;
            var ledge = raft.Y + (edge - broken - raft.Y) * (0.22 + 0.45 * Rng.Next());
            var wide = facet * (0.05 + 0.45 * Rng.Next() * Rng.Next());
            double x = q.X - q.OutX * back, z = q.Z - q.OutZ * back, foot = wide + 0.12 * height;
            columns[i] = new Column(q,
                raft.Ground?.Invoke(q.X + q.OutX * 0.8, q.Z + q.OutZ * 0.8) ?? raft.Y,
                new DVec3(x, Top(raft, x, z), z),
                new DVec3(q.X, edge - broken, q.Z),
                new DVec3(q.X, ledge, q.Z),
                new DVec3(q.X + q.OutX * wide, ledge - 0.25 * wide, q.Z + q.OutZ * wide),
                new DVec3(q.X + q.OutX * foot, raft.Y - raft.Deep, q.Z + q.OutZ * foot));
        }
        return columns;
    }

    /// <summary>Old double ridges: narrow roofs across the raft.</summary>
    private void Ridges(IceRaft raft, Column[] columns)
    {
        double direction = Rng.Next() * 3.14, dx = Math.Cos(direction), dz = Math.Sin(direction);
        for (var k = 0; k < raft.Ridges; k++)
        {
            var aside = ((k + 0.5) / raft.Ridges - 0.5) * 2 * Math.Min(raft.HalfX, raft.HalfZ) * 0.9 + (Rng.Next() - 0.5) * 2;
            var size = (0.5 + 0.9 * Rng.Next()) * Math.Min(3, raft.Height * 0.22);
            double x0 = raft.X - dz * aside, z0 = raft.Z + dx * aside;
            var crossings = new List<double>();
            for (var i = 0; i < columns.Length; i++)
            {
                DVec3 a = columns[i].Top, b = columns[(i + 1) % columns.Length].Top;
                double ex = b.X - a.X, ez = b.Z - a.Z, det = dx * ez - dz * ex;
                if (Math.Abs(det) < 1e-6) continue;
                double t = ((a.X - x0) * ez - (a.Z - z0) * ex) / det, q = ((a.X - x0) * dz - (a.Z - z0) * dx) / det;
                if (q is >= 0 and < 1) crossings.Add(t);
            }
            if (crossings.Count < 2) continue;
            crossings.Sort();
            double first = crossings[0] + 1 + 0.12 * raft.Height, last = crossings[^1] - 1 - 0.12 * raft.Height;
            if (last - first < 4) continue;
            var parts = (int)Math.Max(2, MathX.Round((last - first) / 5));
            DVec3 left = default, ridge = default, right = default;
            for (var i = 0; i <= parts; i++)
            {
                var t = first + (last - first) * i / parts;
                double x = x0 + dx * t, z = z0 + dz * t, y = Top(raft, x, z);
                double height = size * (0.35 + 0.5 * Rng.Next()), width = size * (0.8 + 0.5 * Rng.Next());
                var l = new DVec3(x - dz * width, y - 0.1, z + dx * width);
                double shiftX = (Rng.Next() - 0.5) * 0.5, shiftZ = (Rng.Next() - 0.5) * 0.5;
                var top = new DVec3(x + shiftX, y + height, z + shiftZ);
                var r = new DVec3(x + dz * width, y - 0.1, z - dx * width);
                if (i > 0)
                {
                    Quad(left, l, top, ridge, raft.Y, raft.Y, 0.1, new DVec3(-dz, 1, dx));
                    Quad(ridge, top, r, right, raft.Y, raft.Y, 0.1, new DVec3(dz, 1, -dx));
                }
                (left, ridge, right) = (l, top, r);
            }
        }
    }
}
