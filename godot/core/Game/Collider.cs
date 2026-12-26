using Echolot.Core.Maths;

namespace Echolot.Core.Game;

public enum Surface { Regolith, Sand, Ice, Snow, Gravel, Metal, Rock }

/// <summary>
/// An obstacle for the suit, also something to stand on. The mesh is in local axes; Origin is the true position of its
/// zero point, Quat its orientation. All three may change at any time. Uneven scaling has to be baked into the mesh.
/// </summary>
public sealed class Collider(TriBvh mesh, in DVec3 origin, in DQuat quat, Surface surface = Surface.Metal, double scale = 1)
{
    public readonly TriBvh Mesh = mesh;
    public DVec3 Origin = origin;
    public DQuat Quat = quat;
    public double Scale = scale;
    public Surface Surface = surface;

    public DVec3 Center => Origin + (Mesh.Center * Scale).Rotate(Quat);
    public double Radius => Mesh.Radius * Scale;

    public DVec3 PointToLocal(in DVec3 p) => (p - Origin).Rotate(Quat.Inverse()) * (1 / Scale);
    public DVec3 DirectionToLocal(in DVec3 d) => d.Rotate(Quat.Inverse()).Normalized();
    public DVec3 DirectionToTrue(in DVec3 d) => d.Rotate(Quat).Normalized();

    /// <summary>Raycast in true coordinates and metres; the normal of the hit is true as well, its point stays local.</summary>
    public bool RaycastFirst(in DVec3 origin, in DVec3 direction, double far, out TriHit hit)
    {
        if (!Mesh.RaycastFirst(PointToLocal(origin), DirectionToLocal(direction), 0, far / Scale, out hit)) return false;
        hit.Distance *= Scale;
        hit.Normal = DirectionToTrue(hit.Normal);
        return true;
    }
}

/// <summary>Puts simple bodies together with the vertices and the triangle order of three.js.</summary>
public sealed class MeshParts
{
    private readonly List<float> _vertices = [];
    private readonly List<int> _indices = [], _groups = [];

    /// <summary>Merged into one mesh without groups.</summary>
    public TriBvh Build() => new([.. _vertices], [.. _indices]);

    /// <summary>
    /// For a box or cylinder that stands alone in the browser version too: three.js gives every side a group, and
    /// three-mesh-bvh builds a tree per group. Who touches two sides at once is pushed in that order.
    /// </summary>
    public TriBvh BuildAlone() => new([.. _vertices], [.. _indices], [.. _groups]);

    /// <summary>Box around a centre (BoxGeometry).</summary>
    public MeshParts Box(in DVec3 center, double width, double height, double depth)
    {
        double w = width / 2, h = height / 2, d = depth / 2;
        Side(center, new(0, 0, -d), new(0, -h, 0), new(w, 0, 0));
        Side(center, new(0, 0, d), new(0, -h, 0), new(-w, 0, 0));
        Side(center, new(w, 0, 0), new(0, 0, d), new(0, h, 0));
        Side(center, new(w, 0, 0), new(0, 0, -d), new(0, -h, 0));
        Side(center, new(w, 0, 0), new(0, -h, 0), new(0, 0, d));
        Side(center, new(-w, 0, 0), new(0, -h, 0), new(0, 0, -d));
        return this;
    }

    /// <summary>The same, then scaled, turned and moved.</summary>
    public MeshParts Box(in DVec3 center, double width, double height, double depth, in DVec3 move, in DQuat turn, double scale)
    {
        var first = _vertices.Count;
        Box(center, width, height, depth);
        for (var i = first; i < _vertices.Count; i += 3)
        {
            var p = (new DVec3(_vertices[i], _vertices[i + 1], _vertices[i + 2]) * scale).Rotate(turn) + move;
            (_vertices[i], _vertices[i + 1], _vertices[i + 2]) = ((float)p.X, (float)p.Y, (float)p.Z);
        }
        return this;
    }

    private void Side(in DVec3 center, in DVec3 u, in DVec3 v, in DVec3 outwards)
    {
        var first = _vertices.Count / 3;
        _groups.Add(_indices.Count / 3);
        Add(outwards - u - v, DQuat.Identity, center);
        Add(outwards + u - v, DQuat.Identity, center);
        Add(outwards - u + v, DQuat.Identity, center);
        Add(outwards + u + v, DQuat.Identity, center);
        _indices.AddRange([first, first + 2, first + 1, first + 2, first + 3, first + 1]);
    }

    /// <summary>Closed cylinder along Y around a centre, then turned (CylinderGeometry).</summary>
    public MeshParts Cylinder(in DVec3 center, in DQuat turn, double top, double bottom, double height, int segments)
    {
        var first = _vertices.Count / 3;
        Ring(top, height / 2, center, turn, segments);
        Ring(bottom, -height / 2, center, turn, segments);
        _groups.Add(_indices.Count / 3);
        for (var i = 0; i < segments; i++)
        {
            int a = first + i, b = a + segments + 1;
            _indices.AddRange([a, b, a + 1, b, b + 1, a + 1]);
        }
        Cap(top, height / 2, center, turn, segments, true);
        Cap(bottom, -height / 2, center, turn, segments, false);
        return this;
    }

    /// <summary>Cylinder from a to b.</summary>
    public MeshParts Rod(in DVec3 a, in DVec3 b, double radius) =>
        Cylinder((a + b) * 0.5, DQuat.FromUnitVectors(DVec3.UnitY, (b - a).Normalized()), radius, radius, a.DistanceTo(b), 8);

    private void Ring(double radius, double y, in DVec3 center, in DQuat turn, int segments)
    {
        for (var i = 0; i <= segments; i++)
        {
            var angle = (double)i / segments * (Math.PI * 2);
            Add(new DVec3(radius * Math.Sin(angle), y, radius * Math.Cos(angle)), turn, center);
        }
    }

    private void Cap(double radius, double y, in DVec3 center, in DQuat turn, int segments, bool top)
    {
        var middle = _vertices.Count / 3;
        _groups.Add(_indices.Count / 3);
        for (var i = 0; i < segments; i++) Add(new DVec3(0, y, 0), turn, center);
        Ring(radius, y, center, turn, segments);
        for (var i = 0; i < segments; i++)
        {
            var rim = middle + segments + i;
            _indices.AddRange(top ? [rim, rim + 1, middle + i] : [rim + 1, rim, middle + i]);
        }
    }

    /// <summary>Rounded to float after every step, as the vertex buffers of three.js do.</summary>
    private void Add(in DVec3 v, in DQuat turn, in DVec3 move)
    {
        var p = Float(Float(v).Rotate(turn)) + move;
        _vertices.AddRange([(float)p.X, (float)p.Y, (float)p.Z]);
    }

    private static DVec3 Float(in DVec3 v) => new((float)v.X, (float)v.Y, (float)v.Z);

    /// <summary>Simplified ship: hull, engine block, four legs with plates, ladder (sizes from tools/ship/hull.py).</summary>
    public static TriBvh Ship()
    {
        var m = new MeshParts();
        m.Box(new(0, 0.35, -6.9), 2.6, 2.1, 3.4).Box(new(0, 0.35, 0), 4.9, 2.5, 10.6).Box(new(0, 0.3, 6.9), 5.6, 2.2, 3.6);
        for (var s = -1; s <= 1; s += 2)
        {
            m.Rod(new(1.6 * s, -0.9, -5.15), new(2.72 * s, -2.78, -5.45), 0.16);
            m.Rod(new(2.14 * s, -0.9, 5.25), new(3.72 * s, -2.78, 5.7), 0.18);
            m.Cylinder(new(2.72 * s, -2.9, -5.45), DQuat.Identity, 0.42, 0.5, 0.2, 12);
            m.Cylinder(new(3.72 * s, -2.9, 5.7), DQuat.Identity, 0.42, 0.5, 0.2, 12);
        }
        return m.Box(new(-3.0, -1.7, -3.26), 0.16, 2.4, 0.5).Build();
    }
}
