using Echolot.Core.Maths;

namespace Echolot.Core.World.Sites;

/// <summary>How a single block of <see cref="IceMesh"/> looks.</summary>
public readonly record struct IceBlock()
{
    /// <summary>How much it may be tilted, in rad.</summary>
    public double Tilt { get; init; } = 0.35;
    /// <summary>Edges relative to the size; null = by chance.</summary>
    public DVec3? Box { get; init; }
    /// <summary>Number of planes that cut it.</summary>
    public int Cuts { get; init; } = 5;
    /// <summary>0 = weathered, 1 = blue fresh break.</summary>
    public double Fresh { get; init; } = 0.35;
    /// <summary>Share of its height that lies in the ground.</summary>
    public double Sink { get; init; } = 0.25;
}

/// <summary>
/// Port of IceMesh in src/entities/sites/icekit.ts: ice broken with sharp edges, made from few flat polygons. Every polygon
/// knows the distance to its edge; from it the material makes bevels, bright edges and frost without another triangle.
/// </summary>
public sealed partial class IceMesh(long seed)
{
    /// <summary>Triangles without shared points.</summary>
    public MeshData Mesh { get; } = new();
    /// <summary>Four numbers per point: distance to the edge in m, height above the ground, freshness 0…1, random number of the face.</summary>
    public List<float> Edges { get; } = [];
    /// <summary>The places use the same numbers for their scatter.</summary>
    public IceRng Rng { get; } = new(seed);

    /// <summary>A flat polygon.</summary>
    /// <param name="points">In order around it.</param>
    /// <param name="ground">Height of the ground, one for all or one per point.</param>
    /// <param name="fresh">Freshness.</param>
    /// <param name="inside">A point inside of the body, or, with towards, the direction outwards.</param>
    /// <param name="towards">Inside is a direction.</param>
    private void Poly(ReadOnlySpan<DVec3> points, ReadOnlySpan<double> ground, double fresh, in DVec3 inside, bool towards = false)
    {
        var count = points.Length;
        double middleGround = 0;
        DVec3 middle = default, normal = default;
        for (var i = 0; i < count; i++)
        {
            middleGround += Ground(ground, i) / count;
            middle += points[i];
            DVec3 a = points[i], b = points[(i + 1) % count];
            normal += new DVec3((a.Y - b.Y) * (a.Z + b.Z), (a.Z - b.Z) * (a.X + b.X), (a.X - b.X) * (a.Y + b.Y));
        }
        if (normal.LengthSq < 1e-10) return;
        middle /= count;
        normal = normal.Normalized();
        var flip = (towards ? normal.Dot(inside) : (middle - inside).Dot(normal)) < 0;
        if (flip) normal = -normal;
        double random = Rng.Next(), f = Freshness(fresh);
        for (var i = 0; i < count; i++)
        {
            int from = flip ? (i + 1) % count : i, to = flip ? i : (i + 1) % count;
            DVec3 a = points[from], b = points[to], side = b - a;
            var length = side.Length;
            if (length < 1e-4) continue;
            var edge = (middle - a).Cross(side).Length / length;
            Point(middle, normal, edge, middle.Y - middleGround, f, random);
            Point(a, normal, 0, a.Y - Ground(ground, from), f, random);
            Point(b, normal, 0, b.Y - Ground(ground, to), f, random);
        }
    }

    private static double Ground(ReadOnlySpan<double> ground, int i) => ground.Length == 1 ? ground[0] : ground[i];

    private double Freshness(double fresh) => Math.Min(1, Math.Max(0, fresh + (Rng.Next() - 0.5) * 0.35));

    private void Point(in DVec3 p, in DVec3 normal, double edge, double height, double fresh, double random)
    {
        Mesh.Indices.Add(Mesh.Points);
        Mesh.AddPoint(p);
        Mesh.Normals.AddRange([(float)normal.X, (float)normal.Y, (float)normal.Z]);
        Edges.AddRange([(float)edge, (float)height, (float)fresh, (float)random]);
    }

    /// <summary>A triangle with given distances to the edge, so that only true edges of the break show and no dividing lines.</summary>
    private void Triangle(in DVec3 a, in DVec3 b, in DVec3 c, in DVec3 ground, in DVec3 edge, double fresh, double random, in DVec3 outwards)
    {
        var normal = (b - a).Cross(c - a);
        if (normal.LengthSq < 1e-10) return;
        normal = normal.Normalized();
        var flip = normal.Dot(outwards) < 0;
        if (flip) normal = -normal;
        Point(a, normal, edge.X, a.Y - ground.X, fresh, random);
        if (flip) Point(c, normal, edge.Z, c.Y - ground.Z, fresh, random);
        Point(b, normal, edge.Y, b.Y - ground.Y, fresh, random);
        if (!flip) Point(c, normal, edge.Z, c.Y - ground.Z, fresh, random);
    }

    /// <summary>Half of a quad, a-b-c, whose side a-c is only a crease.</summary>
    private void Half(in DVec3 a, in DVec3 b, in DVec3 c, in DVec3 ground, double fresh, double random, in DVec3 outwards)
    {
        var middle = (a + c) * 0.5;
        var edge = Math.Min(Distance(middle, a, b), Distance(middle, b, c));
        var between = (ground.X + ground.Z) / 2;
        Triangle(a, b, middle, new DVec3(ground.X, ground.Y, between), new DVec3(0, 0, edge), fresh, random, outwards);
        Triangle(b, c, middle, new DVec3(ground.Y, ground.Z, between), new DVec3(0, 0, edge), fresh, random, outwards);
    }

    private static double Distance(in DVec3 p, in DVec3 from, in DVec3 to)
    {
        var side = to - from;
        var length = side.Length;
        return length < 1e-4 ? 0 : (p - from).Cross(side).Length / length;
    }

    /// <summary>A quad; if it is not flat, two faces with a soft crease in between. The ground is known at the sides a/d and b/c.</summary>
    private void Quad(in DVec3 a, in DVec3 b, in DVec3 c, in DVec3 d, double groundA, double groundB, double fresh, in DVec3 outwards)
    {
        var normal = (b - a).Cross(c - a).Normalized();
        if (Math.Abs((d - a).Dot(normal)) < 0.03)
        {
            Poly([a, b, c, d], [groundA, groundB, groundB, groundA], fresh, outwards, true);
            return;
        }
        double random = Rng.Next(), f = Freshness(fresh);
        if (Rng.Next() < 0.5)
        {
            Half(a, b, c, new DVec3(groundA, groundB, groundB), f, random, outwards);
            Half(c, d, a, new DVec3(groundB, groundA, groundA), f, random, outwards);
        }
        else
        {
            Half(b, c, d, new DVec3(groundB, groundB, groundA), f, random, outwards);
            Half(d, a, b, new DVec3(groundA, groundA, groundB), f, random, outwards);
        }
    }

    /// <summary>A block with edges: a box, cut by random planes.</summary>
    public void Block(double x, double y, double z, double size, in IceBlock look)
    {
        var box = look.Box ?? new DVec3(1, 0.45 + 0.5 * Rng.Next(), 0.55 + 0.45 * Rng.Next());
        var half = box / 2;
        var faces = Box(half);
        for (var k = 0; k < look.Cuts; k++) faces = Cut(faces, half);

        var turn = Rng.Next() * 6.283;
        var tilt = look.Tilt * (Rng.Next() - 0.5) * 2;
        var direction = Rng.Next() * 6.283;
        var axis = new DVec3(Math.Cos(direction), 0, Math.Sin(direction));
        var middle = new DVec3(x, y + size * (half.Y - box.Y * look.Sink), z);
        foreach (var face in faces)
        {
            var points = new DVec3[face.Length];
            var highest = -1e9;
            for (var i = 0; i < points.Length; i++)
            {
                points[i] = (face[i] * size).RotateAxisAngle(DVec3.UnitY, turn).RotateAxisAngle(axis, tilt) + middle;
                highest = Math.Max(highest, points[i].Y);
            }
            if (highest < y - 0.05 * size) continue;   // completely in the ground
            Poly(points, [y], look.Fresh, middle);
        }
    }

    private static List<DVec3[]> Box(in DVec3 half)
    {
        var faces = new List<DVec3[]>();
        for (var a = 0; a < 3; a++)
        {
            for (var side = -1; side <= 1; side += 2)
            {
                int u = (a + 1) % 3, w = (a + 2) % 3;
                var face = new DVec3[4];
                for (var i = 0; i < 4; i++)
                {
                    face[i][a] = side * half[a];
                    face[i][u] = (i is 1 or 2 ? 1 : -1) * half[u];
                    face[i][w] = (i is 2 or 3 ? 1 : -1) * half[w];
                }
                faces.Add(face);
            }
        }
        return faces;
    }

    /// <summary>Takes away what lies beyond a random plane and closes the cut.</summary>
    private List<DVec3[]> Cut(List<DVec3[]> faces, in DVec3 half)
    {
        double t = Rng.Next() * 6.283, c = Rng.Next() * 1.7 - 0.7, s = Math.Sqrt(1 - Math.Min(1, c * c));
        var n = new DVec3(Math.Cos(t) * s, c, Math.Sin(t) * s);
        var reach = Math.Abs(n.X) * half.X + Math.Abs(n.Y) * half.Y + Math.Abs(n.Z) * half.Z;
        var distance = reach * (0.52 + 0.36 * Rng.Next());
        var cap = new List<DVec3>();
        var kept = new List<DVec3[]>();
        foreach (var face in faces)
        {
            var rest = new List<DVec3>();
            for (var i = 0; i < face.Length; i++)
            {
                DVec3 a = face[i], b = face[(i + 1) % face.Length];
                double da = a.Dot(n) - distance, db = b.Dot(n) - distance;
                if (da <= 0) rest.Add(a);
                if (da < 0 == db < 0) continue;
                var q = a.Lerp(b, da / (da - db));
                rest.Add(q);
                cap.Add(q);
            }
            if (rest.Count > 2) kept.Add([.. rest]);
        }
        if (cap.Count <= 2) return kept;

        DVec3 middle = default;
        foreach (var q in cap) middle += q;
        middle /= cap.Count;
        var e = new DVec3(n.Y, -n.X, 0);
        if (e.LengthSq < 0.01) e = new DVec3(0, n.Z, -n.Y);
        e = e.Normalized();
        var g = n.Cross(e);
        var around = cap.OrderBy(q => Math.Atan2((q - middle).Dot(g), (q - middle).Dot(e))).ToArray();
        kept.Add([.. around.Where((q, i) => q.DistanceToSq(around[(i + 1) % around.Length]) > 1e-6)]);
        return kept;
    }
}
