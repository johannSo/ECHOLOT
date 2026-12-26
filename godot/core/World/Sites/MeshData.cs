using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.World.Sites;

// Port of tube, smoothPath and merge in src/entities/sites/common.ts, and lathe in daedalus.ts

/// <summary>
/// Triangles in the making, as plain numbers: usable on every thread and without graphics. Front faces run
/// anticlockwise, as in three.js. Everything is rounded to float when it is added, like there.
/// </summary>
public sealed class MeshData
{
    public readonly List<float> Positions = [], Normals = [], Uvs = [];
    public readonly List<int> Indices = [];
    /// <summary>Four numbers 0…1 per point; empty for most meshes.</summary>
    public readonly List<float> Colors = [];
    /// <summary>Four joints and weights per point, for bodies with a skeleton; Rest = height of the point in the rest pose.</summary>
    public readonly List<int> Joints = [];
    public readonly List<float> Weights = [], Rest = [];
    /// <summary>What turns a point of a body with a skeleton into its place in the rest pose, m: point * Scale + Offset.</summary>
    public (DVec3 Scale, DVec3 Offset) Bind { get; set; } = (new DVec3(1, 1, 1), DVec3.Zero);

    public int Points => Positions.Count / 3;

    public void Add(in DVec3 p, in DVec3 normal, double u, double v)
    {
        AddPoint(p);
        Normals.AddRange([(float)normal.X, (float)normal.Y, (float)normal.Z]);
        Uvs.AddRange([(float)u, (float)v]);
    }

    /// <summary>A point without normal and texture, for obstacles.</summary>
    public void AddPoint(in DVec3 p) => Positions.AddRange([(float)p.X, (float)p.Y, (float)p.Z]);

    public DVec3 Position(int i) => new(Positions[i * 3], Positions[i * 3 + 1], Positions[i * 3 + 2]);

    public DVec3 Normal(int i) => new(Normals[i * 3], Normals[i * 3 + 1], Normals[i * 3 + 2]);

    public void SetNormal(int i, in DVec3 n) => (Normals[i * 3], Normals[i * 3 + 1], Normals[i * 3 + 2]) = ((float)n.X, (float)n.Y, (float)n.Z);

    public TriBvh ToBvh() => new([.. Positions], [.. Indices]);

    /// <summary>Tube along points. withLooks = false leaves out normals and textures.</summary>
    public MeshData Tube(ReadOnlySpan<DVec3> path, double radius, int sides = 5, bool withLooks = true)
    {
        var first = Points;
        var length = 0.0;
        for (var i = 0; i < path.Length; i++)
        {
            var along = (path[Math.Min(path.Length - 1, i + 1)] - path[Math.Max(0, i - 1)]).Normalized();
            if (i > 0) length += path[i].DistanceTo(path[i - 1]);
            var side = Math.Abs(along.Y) > 0.9 ? DVec3.UnitX : DVec3.UnitY;
            var other = along.Cross(side).Normalized();
            side = other.Cross(along);
            for (var k = 0; k <= sides; k++)
            {
                var angle = (double)k / sides * Math.PI * 2;
                var outwards = side * Math.Cos(angle) + other * Math.Sin(angle);
                if (withLooks) Add(path[i] + outwards * radius, outwards, (double)k / sides, length);
                else AddPoint(path[i] + outwards * radius);
                if (i == 0 || k == 0) continue;
                var v = first + i * (sides + 1) + k;
                Indices.AddRange([v, v - 1, v - sides - 2, v, v - sides - 2, v - sides - 1]);
            }
        }
        return this;
    }

    public MeshData Tube(in DVec3 a, in DVec3 b, double radius, int sides = 5, bool withLooks = true) => Tube([a, b], radius, sides, withLooks);

    /// <summary>Turned body around the vertical through a centre; profile = radius and height from top to bottom.</summary>
    public MeshData Lathe(ReadOnlySpan<(double R, double H)> profile, in DVec3 center, int segments)
    {
        for (var i = 0; i < profile.Length - 1; i++)
        {
            var ((r0, h0), (r1, h1)) = (profile[i], profile[i + 1]);
            var length = MathX.Hypot(r1 - r0, h1 - h0);
            if (length == 0) length = 1;
            double outwards = -(h1 - h0) / length, up = (r1 - r0) / length;
            var first = Points;
            for (var k = 0; k <= segments; k++)
            {
                var angle = (double)k / segments * 6.28318;
                double c = Math.Cos(angle), s = Math.Sin(angle);
                var normal = new DVec3(c * outwards, up, s * outwards);
                Add(center + new DVec3(c * r0, h0, s * r0), normal, (double)k / segments, 0);
                Add(center + new DVec3(c * r1, h1, s * r1), normal, (double)k / segments, 1);
                if (k == 0) continue;
                var v = first + k * 2;
                Indices.AddRange([v - 2, v, v - 1, v, v + 1, v - 1]);
            }
        }
        return this;
    }

    /// <summary>A copy, stretched, turned and moved.</summary>
    public MeshData Placed(in DVec3 pos, in DQuat turn, in DVec3 scale)
    {
        var made = new MeshData();
        var (x, y, z) = turn.ToBasis();
        for (var i = 0; i < Points; i++)
        {
            var p = Position(i) * scale;
            made.AddPoint(pos + x * p.X + y * p.Y + z * p.Z);
        }
        for (var i = 0; i < Normals.Count; i += 3)
        {
            var n = (x * (Normals[i] / scale.X) + y * (Normals[i + 1] / scale.Y) + z * (Normals[i + 2] / scale.Z)).Normalized();
            made.Normals.AddRange([(float)n.X, (float)n.Y, (float)n.Z]);
        }
        made.Uvs.AddRange(Uvs);
        made.Colors.AddRange(Colors);
        made.Indices.AddRange(Indices);
        return made;
    }

    public MeshData Moved(in DVec3 by) => Placed(by, DQuat.Identity, DVec3.One);

    /// <summary>Adds all of another mesh with the same attributes.</summary>
    public MeshData Append(MeshData other)
    {
        var first = Points;
        Positions.AddRange(other.Positions);
        Normals.AddRange(other.Normals);
        Uvs.AddRange(other.Uvs);
        Colors.AddRange(other.Colors);
        foreach (var i in other.Indices) Indices.Add(first + i);
        return this;
    }

    /// <summary>Half the diagonal of the box around all points.</summary>
    public double Reach
    {
        get
        {
            DVec3 min = Position(0), max = min;
            for (var i = 1; i < Points; i++)
            {
                min = min.Min(Position(i));
                max = max.Max(Position(i));
            }
            return (max - min).Length / 2;
        }
    }

    /// <summary>Divides a large mesh into pieces that can be left out one by one (chunkStatic in src/render/chunk.ts).</summary>
    public List<MeshData> Split() => Pieces().ConvertAll(p => p.Mesh);

    /// <summary>The same, with the points of this mesh that each piece uses, for further numbers per point.</summary>
    public List<(MeshData Mesh, int[] Used)> Pieces()
    {
        var points = new System.Numerics.Vector3[Points];
        for (var i = 0; i < points.Length; i++) points[i] = new(Positions[i * 3], Positions[i * 3 + 1], Positions[i * 3 + 2]);
        var pieces = new List<(MeshData, int[])>();
        foreach (var chunk in MeshChunks.Split(points, Indices.ToArray(), Reach))
        {
            var (used, own) = MeshChunks.Compact(chunk);
            var piece = new MeshData();
            piece.Positions.AddRange(Take(Positions, used, 3));
            piece.Normals.AddRange(Take(Normals, used, 3));
            piece.Uvs.AddRange(Take(Uvs, used, 2));
            piece.Colors.AddRange(Take(Colors, used, 4));
            piece.Indices.AddRange(own);
            pieces.Add((piece, used));
        }
        return pieces.Count > 0 ? pieces : [(this, [.. Enumerable.Range(0, Points)])];
    }

    /// <summary>The numbers of some points out of a list with so many numbers per point; an empty list stays empty.</summary>
    public static List<float> Take(List<float> values, int[] points, int size)
    {
        var taken = new List<float>();
        if (values.Count == 0) return taken;
        foreach (var i in points)
        {
            for (var k = 0; k < size; k++) taken.Add(values[i * size + k]);
        }
        return taken;
    }

    /// <summary>Normals as the mean of the faces around a point, weighted by their size.</summary>
    public void ComputeNormals()
    {
        var sum = new DVec3[Points];
        for (var i = 0; i < Indices.Count; i += 3)
        {
            var (a, b, c) = (Indices[i], Indices[i + 1], Indices[i + 2]);
            var n = (Position(c) - Position(b)).Cross(Position(a) - Position(b));
            sum[a] += n;
            sum[b] += n;
            sum[c] += n;
        }
        Normals.Clear();
        foreach (var n in sum)
        {
            var unit = n.Normalized();
            Normals.AddRange([(float)unit.X, (float)unit.Y, (float)unit.Z]);
        }
    }

    /// <summary>Soft way (Catmull-Rom) through points [east, south], sampled evenly.</summary>
    public static List<(double X, double Z)> SmoothPath(ReadOnlySpan<(double X, double Z)> p, double step)
    {
        var path = new List<(double X, double Z)>();
        for (var i = 0; i < p.Length - 1; i++)
        {
            var (a, b, c, d) = (p[Math.Max(0, i - 1)], p[i], p[i + 1], p[Math.Min(p.Length - 1, i + 2)]);
            var n = (int)Math.Max(1, MathX.Round(MathX.Hypot(c.X - b.X, c.Z - b.Z) / step));
            for (var k = 0; k < n; k++)
            {
                var t = (double)k / n;
                path.Add((Between(a.X, b.X, c.X, d.X, t), Between(a.Z, b.Z, c.Z, d.Z, t)));
            }
        }
        path.Add(p[^1]);
        return path;

        static double Between(double a, double b, double c, double d, double t) =>
            0.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t * t * t);
    }
}
