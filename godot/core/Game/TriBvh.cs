using Echolot.Core.Maths;

namespace Echolot.Core.Game;

/// <summary>What a query found: point, distance and face normal in the axes of the mesh, triangle as numbered in the index array.</summary>
public struct TriHit
{
    public DVec3 Point, Normal;
    public double Distance;
    public int Triangle;
}

/// <summary>A shape that is tested against a <see cref="TriBvh"/>. Implement it as a struct, then nothing is allocated.</summary>
public interface ITriShape
{
    /// <summary>False skips everything inside this box.</summary>
    bool TouchesBox(in DVec3 min, in DVec3 max);
    /// <summary>True ends the search.</summary>
    bool TouchesTriangle(in Triangle triangle);
}

/// <summary>Corners of a triangle, with the formulas of three.js and three-mesh-bvh. Degenerate triangles are allowed.</summary>
public readonly struct Triangle(in DVec3 a, in DVec3 b, in DVec3 c)
{
    public readonly DVec3 A = a, B = b, C = c;

    /// <summary>Unit normal, or zero if the triangle has no area.</summary>
    public DVec3 Normal()
    {
        var n = (C - B).Cross(A - B);
        var l = n.LengthSq;
        return l > 0 ? n * (1 / Math.Sqrt(l)) : DVec3.Zero;
    }

    public DVec3 ClosestToPoint(in DVec3 p)
    {
        // Real-Time Collision Detection, 5.1.5
        DVec3 ab = B - A, ac = C - A, ap = p - A;
        double d1 = ab.Dot(ap), d2 = ac.Dot(ap);
        if (d1 <= 0 && d2 <= 0) return A;
        var bp = p - B;
        double d3 = ab.Dot(bp), d4 = ac.Dot(bp);
        if (d3 >= 0 && d4 <= d3) return B;
        var vc = d1 * d4 - d3 * d2;
        if (vc <= 0 && d1 >= 0 && d3 <= 0 && d1 - d3 > 0) return A.AddScaled(ab, d1 / (d1 - d3));
        var cp = p - C;
        double d5 = ab.Dot(cp), d6 = ac.Dot(cp);
        if (d6 >= 0 && d5 <= d6) return C;
        var vb = d5 * d2 - d1 * d6;
        if (vb <= 0 && d2 >= 0 && d6 <= 0) return A.AddScaled(ac, d2 / (d2 - d6));
        var va = d3 * d6 - d5 * d4;
        if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0) return B.AddScaled(C - B, (d4 - d3) / (d4 - d3 + (d5 - d6)));
        var denominator = 1 / (va + vb + vc);
        return A.AddScaled(ab, vb * denominator).AddScaled(ac, vc * denominator);
    }

    /// <summary>Distance to the segment start–end, with the nearest points on both. Zero if it goes through.</summary>
    public double ClosestToSegment(in DVec3 start, in DVec3 end, out DVec3 onTriangle, out DVec3 onSegment)
    {
        var normal = Normal();
        var constant = -A.Dot(normal);
        double startSide = normal.Dot(start) + constant, endSide = normal.Dot(end) + constant;
        if (startSide * endSide < 0)
        {
            var direction = end - start;
            var denominator = normal.Dot(direction);
            var t = -(start.Dot(normal) + constant) / denominator;
            if (denominator != 0 && !(t < 0 || t > 1))
            {
                var cut = start.AddScaled(direction, t);
                if (Contains(cut))
                {
                    onTriangle = onSegment = cut;
                    return 0;
                }
            }
        }

        var best = double.PositiveInfinity;
        onTriangle = onSegment = default;
        Edge(A, B, start, end, ref best, ref onTriangle, ref onSegment);
        Edge(B, C, start, end, ref best, ref onTriangle, ref onSegment);
        Edge(C, A, start, end, ref best, ref onTriangle, ref onSegment);
        End(start, ref best, ref onTriangle, ref onSegment);
        End(end, ref best, ref onTriangle, ref onSegment);
        return Math.Sqrt(best);
    }

    private static void Edge(in DVec3 a, in DVec3 b, in DVec3 start, in DVec3 end, ref double best, ref DVec3 onTriangle, ref DVec3 onSegment)
    {
        SegmentToSegment(a, b, start, end, out var p, out var q);
        var d = p.DistanceToSq(q);
        if (!(d < best)) return;
        best = d;
        onTriangle = p;
        onSegment = q;
    }

    private void End(in DVec3 point, ref double best, ref DVec3 onTriangle, ref DVec3 onSegment)
    {
        var p = ClosestToPoint(point);
        var d = point.DistanceToSq(p);
        if (!(d < best)) return;
        best = d;
        onTriangle = p;
        onSegment = point;
    }

    private bool Contains(in DVec3 point)
    {
        DVec3 v0 = C - A, v1 = B - A, v2 = point - A;
        double d00 = v0.Dot(v0), d01 = v0.Dot(v1), d02 = v0.Dot(v2), d11 = v1.Dot(v1), d12 = v1.Dot(v2);
        var denominator = d00 * d11 - d01 * d01;
        if (denominator == 0) return false;
        var inverse = 1 / denominator;
        double u = (d11 * d02 - d01 * d12) * inverse, v = (d00 * d12 - d01 * d02) * inverse;
        return 1 - u - v >= 0 && v >= 0 && 1 - u - v + v <= 1;
    }

    /// <summary>Nearest points of two segments (MathGeoLib).</summary>
    private static void SegmentToSegment(in DVec3 a0, in DVec3 a1, in DVec3 b0, in DVec3 b1, out DVec3 onA, out DVec3 onB)
    {
        DVec3 v02 = a0 - b0, da = a1 - a0, db = b1 - b0;
        double d0232 = v02.Dot(db), d3210 = db.Dot(da), d3232 = db.Dot(db), d0210 = v02.Dot(da), d1010 = da.Dot(da);
        var denominator = d1010 * d3232 - d3210 * d3210;
        var s = denominator != 0 ? (d0232 * d3210 - d0210 * d3232) / denominator : 0;
        var t = (d0232 + s * d3210) / d3232;
        bool sInside = s >= 0 && s <= 1, tInside = t >= 0 && t <= 1;
        if (sInside && tInside)
        {
            onA = da * s + a0;
            onB = db * t + b0;
        }
        else if (sInside)
        {
            onB = t < 0 ? b0 : db + b0;
            onA = OnSegment(a0, a1, onB);
        }
        else if (tInside)
        {
            onA = s < 0 ? a0 : da + a0;
            onB = OnSegment(b0, b1, onA);
        }
        else
        {
            DVec3 endA = s < 0 ? a0 : a1, endB = t < 0 ? b0 : b1;
            DVec3 nearB = OnSegment(a0, a1, endB), nearA = OnSegment(b0, b1, endA);
            if (nearB.DistanceToSq(endB) <= nearA.DistanceToSq(endA))
            {
                onA = nearB;
                onB = endB;
            }
            else
            {
                onA = endA;
                onB = nearA;
            }
        }
    }

    private static DVec3 OnSegment(in DVec3 a, in DVec3 b, in DVec3 point)
    {
        var d = b - a;
        var l = d.Dot(d);
        return l == 0 ? a : d * MathX.Clamp(d.Dot(point - a) / l, 0, 1) + a;
    }
}

/// <summary>
/// Search tree over the triangles of a mesh, in the axes of the mesh. Built and walked like three-mesh-bvh with its
/// default options (split at the middle of the longest axis, up to ten triangles per leaf): shapes that move while they
/// are tested see the triangles in the same order as in the browser version. Queries allocate nothing.
/// </summary>
public sealed class TriBvh
{
    private const int LeafSize = 10, MaxDepth = 40;
    private const float Epsilon = 1f / (1 << 24);

    /// <summary>Inner node: Count = 0, the left child follows directly, Next is the right child. Leaf: triangles Next … Next + Count.</summary>
    private struct Node
    {
        public float MinX, MinY, MinZ, MaxX, MaxY, MaxZ;
        public int Next, Count, Axis;
    }

    private readonly float[] _vertices;
    private readonly int[] _indices, _original;
    private readonly Node[] _nodes;
    /// <summary>First node of the tree of each group.</summary>
    private readonly int[] _roots;

    /// <summary>Smallest box around all vertices; its middle and the farthest vertex give the sphere for coarse tests.</summary>
    public DVec3 Min { get; }
    public DVec3 Max { get; }
    public DVec3 Center { get; }
    public double Radius { get; }
    public int Count => _original.Length;
    /// <summary>The mesh as the tree holds it, with its triangles sorted.</summary>
    public ReadOnlySpan<float> Vertices => _vertices;
    public ReadOnlySpan<int> Indices => _indices;

    /// <param name="vertices">x, y, z of every vertex.</param>
    /// <param name="indices">Three per triangle. Both are copied.</param>
    /// <param name="groups">First triangle of each material group, from 0 on; every group gets a tree of its own. Empty = one tree.</param>
    public TriBvh(ReadOnlySpan<float> vertices, ReadOnlySpan<int> indices, ReadOnlySpan<int> groups = default)
    {
        if (vertices.Length % 3 != 0 || indices.Length % 3 != 0) throw new ArgumentException("Vertices and triangles need three numbers each");
        _vertices = vertices.ToArray();
        _indices = indices.ToArray();
        foreach (var i in _indices)
            if (i < 0 || i >= _vertices.Length / 3) throw new ArgumentException($"Index {i} without a vertex");
        var count = _indices.Length / 3;
        _original = new int[count];
        for (var i = 0; i < count; i++) _original[i] = i;

        if (_vertices.Length > 0)
        {
            DVec3 min = Vertex(0), max = min;
            for (var i = 1; i < _vertices.Length / 3; i++)
            {
                min = min.Min(Vertex(i));
                max = max.Max(Vertex(i));
            }
            Min = min;
            Max = max;
            Center = (min + max) * 0.5;
            var far = 0.0;
            for (var i = 0; i < _vertices.Length / 3; i++) far = Math.Max(far, Center.DistanceToSq(Vertex(i)));
            Radius = Math.Sqrt(far);
        }
        _roots = count == 0 ? [] : groups.IsEmpty ? [0] : groups.ToArray();
        _nodes = count == 0 ? [] : new Builder(this).Build(_roots);
    }

    private DVec3 Vertex(int i) => new(_vertices[i * 3], _vertices[i * 3 + 1], _vertices[i * 3 + 2]);

    /// <summary>Triangle by its place in the tree.</summary>
    private Triangle At(int i) => new(Vertex(_indices[i * 3]), Vertex(_indices[i * 3 + 1]), Vertex(_indices[i * 3 + 2]));

    // ---------- Build ----------

    private sealed class Builder(TriBvh bvh)
    {
        /// <summary>Middle and half size of every triangle: x, x, y, y, z, z.</summary>
        private readonly float[] _bounds = new float[bvh.Count * 6];
        private readonly List<Node> _nodes = [];
        private readonly float[] _low = new float[3], _high = new float[3];

        /// <param name="roots">First triangle of every group; becomes the first node of its tree.</param>
        public Node[] Build(int[] roots)
        {
            for (var i = 0; i < bvh.Count; i++)
            {
                for (var axis = 0; axis < 3; axis++)
                {
                    double a = Coordinate(i, 0, axis), b = Coordinate(i, 1, axis), c = Coordinate(i, 2, axis);
                    double min = Math.Min(a, Math.Min(b, c)), half = (Math.Max(a, Math.Max(b, c)) - min) / 2;
                    _bounds[i * 6 + axis * 2] = (float)(min + half);
                    // Slightly larger, so that rounding to float never cuts anything off.
                    _bounds[i * 6 + axis * 2 + 1] = (float)(half + (Math.Abs(min) + half) * Epsilon);
                }
            }
            for (var i = 0; i < roots.Length; i++)
            {
                var (first, end) = (roots[i], i + 1 < roots.Length ? roots[i + 1] : bvh.Count);
                roots[i] = _nodes.Count;
                Split(first, end - first, 0);
            }
            return [.. _nodes];
        }

        private float Coordinate(int triangle, int corner, int axis) => bvh._vertices[bvh._indices[triangle * 3 + corner] * 3 + axis];

        private void Split(int offset, int count, int depth)
        {
            var at = _nodes.Count;
            var node = Measure(offset, count);
            _nodes.Add(node);
            var axis = 0;
            for (var i = 1; i < 3; i++) if ((double)_high[i] - _low[i] > (double)_high[axis] - _low[axis]) axis = i;
            var middle = ((double)_low[axis] + _high[axis]) / 2;
            var right = count <= LeafSize || depth >= MaxDepth ? offset : Partition(offset, count, axis, middle);
            if (right == offset || right == offset + count)
            {
                node.Next = offset;
                node.Count = count;
                _nodes[at] = node;
                return;
            }
            node.Axis = axis;
            Split(offset, right - offset, depth + 1);
            node.Next = _nodes.Count;
            _nodes[at] = node;
            Split(right, offset + count - right, depth + 1);
        }

        /// <summary>Box around the triangles, and around their middles in _low and _high.</summary>
        private Node Measure(int offset, int count)
        {
            Span<double> min = [double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity];
            Span<double> max = [double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity];
            Array.Fill(_low, float.PositiveInfinity);
            Array.Fill(_high, float.NegativeInfinity);
            for (var i = offset; i < offset + count; i++)
            {
                for (var axis = 0; axis < 3; axis++)
                {
                    float middle = _bounds[i * 6 + axis * 2], half = _bounds[i * 6 + axis * 2 + 1];
                    min[axis] = Math.Min(min[axis], (double)middle - half);
                    max[axis] = Math.Max(max[axis], (double)middle + half);
                    _low[axis] = Math.Min(_low[axis], middle);
                    _high[axis] = Math.Max(_high[axis], middle);
                }
            }
            return new Node
            {
                MinX = (float)min[0], MinY = (float)min[1], MinZ = (float)min[2],
                MaxX = (float)max[0], MaxY = (float)max[1], MaxZ = (float)max[2],
            };
        }

        /// <summary>Sorts everything left of the plane to the front, returns the first one right of it.</summary>
        private int Partition(int offset, int count, int axis, double plane)
        {
            int left = offset, right = offset + count - 1;
            while (true)
            {
                while (left <= right && _bounds[left * 6 + axis * 2] < plane) left++;
                while (left <= right && _bounds[right * 6 + axis * 2] >= plane) right--;
                if (left >= right) return left;
                Swap(_bounds, left, right, 6);
                Swap(bvh._indices, left, right, 3);
                Swap(bvh._original, left, right, 1);
                left++;
                right--;
            }
        }

        private static void Swap<T>(T[] array, int a, int b, int stride)
        {
            for (var i = 0; i < stride; i++) (array[a * stride + i], array[b * stride + i]) = (array[b * stride + i], array[a * stride + i]);
        }
    }

    // ---------- Queries ----------

    /// <summary>First triangle on a ray, seen from both sides. The direction has unit length.</summary>
    public bool RaycastFirst(in DVec3 origin, in DVec3 direction, double near, double far, out TriHit hit)
    {
        hit = default;
        if (_nodes.Length == 0) return false;
        var ray = new Ray(origin, direction, near, far);
        var best = double.PositiveInfinity;
        var found = -1;
        var point = DVec3.Zero;
        foreach (var root in _roots) if (ray.Touches(_nodes[root])) Cast(root, ray, ref best, ref found, ref point);
        if (found < 0) return false;
        hit = new TriHit { Point = point, Distance = best, Triangle = _original[found], Normal = At(found).Normal() };
        return true;
    }

    private readonly struct Ray(in DVec3 origin, in DVec3 direction, double near, double far)
    {
        public readonly DVec3 Origin = origin, Direction = direction;
        private readonly double _ix = 1 / direction.X, _iy = 1 / direction.Y, _iz = 1 / direction.Z;
        public readonly double Near = near, Far = far;

        public bool Touches(in Node n)
        {
            double tmin, tmax, low, high;
            if (_ix >= 0)
            {
                tmin = (n.MinX - Origin.X) * _ix;
                tmax = (n.MaxX - Origin.X) * _ix;
            }
            else
            {
                tmin = (n.MaxX - Origin.X) * _ix;
                tmax = (n.MinX - Origin.X) * _ix;
            }
            if (_iy >= 0)
            {
                low = (n.MinY - Origin.Y) * _iy;
                high = (n.MaxY - Origin.Y) * _iy;
            }
            else
            {
                low = (n.MaxY - Origin.Y) * _iy;
                high = (n.MinY - Origin.Y) * _iy;
            }
            // NaN (ray in the plane of a side) never excludes anything.
            if (tmin > high || low > tmax) return false;
            if (low > tmin || double.IsNaN(tmin)) tmin = low;
            if (high < tmax || double.IsNaN(tmax)) tmax = high;
            if (_iz >= 0)
            {
                low = (n.MinZ - Origin.Z) * _iz;
                high = (n.MaxZ - Origin.Z) * _iz;
            }
            else
            {
                low = (n.MaxZ - Origin.Z) * _iz;
                high = (n.MinZ - Origin.Z) * _iz;
            }
            if (tmin > high || low > tmax) return false;
            if (low > tmin || double.IsNaN(tmin)) tmin = low;
            if (high < tmax || double.IsNaN(tmax)) tmax = high;
            return tmin <= Far && tmax >= Near;
        }

        /// <summary>Watertight test (Woop, Benthin, Wald 2013).</summary>
        public bool Hits(in Triangle t, out DVec3 point)
        {
            point = default;
            double ax = Math.Abs(Direction.X), ay = Math.Abs(Direction.Y), az = Math.Abs(Direction.Z);
            // Axes turned so that the ray runs along z.
            var (x, y, z) = ax >= ay && ax >= az ? (1, 2, 0) : ay >= az ? (2, 0, 1) : (0, 1, 2);
            if (Direction[z] < 0) (x, y) = (y, x);
            DVec3 d = Turned(Direction), a = Turned(t.A - Origin), b = Turned(t.B - Origin), c = Turned(t.C - Origin);
            if (d.Z == 0) return false;
            double sx = d.X / d.Z, sy = d.Y / d.Z, sz = 1 / d.Z;
            double pax = a.X - sx * a.Z, pay = a.Y - sy * a.Z, pbx = b.X - sx * b.Z, pby = b.Y - sy * b.Z, pcx = c.X - sx * c.Z, pcy = c.Y - sy * c.Z;
            double u = pcx * pby - pcy * pbx, v = pax * pcy - pay * pcx, w = pbx * pay - pby * pax;
            if ((u < 0 || v < 0 || w < 0) && (u > 0 || v > 0 || w > 0)) return false;
            var det = u + v + w;
            if (det == 0) return false;
            var scaled = sz * (u * a.Z + v * b.Z + w * c.Z);
            if (det > 0 ? scaled < 0 : scaled > 0) return false;
            point = Origin.AddScaled(Direction, scaled / det);
            return true;

            DVec3 Turned(in DVec3 v) => new(v[x], v[y], v[z]);
        }
    }

    private void Cast(int at, in Ray ray, ref double best, ref int found, ref DVec3 point)
    {
        ref readonly var node = ref _nodes[at];
        if (node.Count > 0)
        {
            for (var i = node.Next; i < node.Next + node.Count; i++)
            {
                if (!ray.Hits(At(i), out var p)) continue;
                var distance = ray.Origin.DistanceTo(p);
                if (distance < ray.Near || distance > ray.Far || distance >= best) continue;
                best = distance;
                found = i;
                point = p;
            }
            return;
        }
        // The side the ray comes from first.
        var forward = ray.Direction[node.Axis] >= 0;
        int first = forward ? at + 1 : node.Next, second = forward ? node.Next : at + 1;
        if (ray.Touches(_nodes[first])) Cast(first, ray, ref best, ref found, ref point);
        if (found >= 0 && ray.Direction[node.Axis] != 0)
        {
            // Nothing on the other side can be nearer than a hit in front of its box.
            var p = point[node.Axis];
            if (forward ? p <= Side(_nodes[second], node.Axis, false) : p >= Side(_nodes[second], node.Axis, true)) return;
        }
        if (ray.Touches(_nodes[second])) Cast(second, ray, ref best, ref found, ref point);
    }

    private static float Side(in Node n, int axis, bool max) => axis switch
    {
        0 => max ? n.MaxX : n.MinX,
        1 => max ? n.MaxY : n.MinY,
        _ => max ? n.MaxZ : n.MinZ,
    };

    /// <summary>Nearest point of the mesh, if there is one within the given distance.</summary>
    /// <param name="point">In the axes of the mesh.</param>
    /// <param name="within">Largest distance.</param>
    /// <param name="hit">What was found.</param>
    /// <param name="alsoBeyond">As three-mesh-bvh does it: a triangle further off counts too, if a box around it is within reach.</param>
    public bool ClosestPoint(in DVec3 point, double within, out TriHit hit, bool alsoBeyond = false)
    {
        hit = default;
        if (_nodes.Length == 0) return false;
        double best = double.PositiveInfinity, limit = within * within;
        var found = -1;
        var nearest = DVec3.Zero;
        foreach (var root in _roots) Closest(root, point, limit, ref best, ref found, ref nearest);
        // A single leaf is searched without a look at its box.
        if (found < 0 || (best > limit && !alsoBeyond)) return false;
        hit = new TriHit { Point = nearest, Distance = Math.Sqrt(best), Triangle = _original[found], Normal = At(found).Normal() };
        return true;
    }

    private void Closest(int at, in DVec3 point, double limit, ref double best, ref int found, ref DVec3 nearest)
    {
        ref readonly var node = ref _nodes[at];
        if (node.Count > 0)
        {
            for (var i = node.Next; i < node.Next + node.Count; i++)
            {
                var p = At(i).ClosestToPoint(point);
                var d = point.DistanceToSq(p);
                if (!(d < best)) continue;
                best = d;
                found = i;
                nearest = p;
            }
            return;
        }
        int first = at + 1, second = node.Next;
        double near = BoxDistanceSq(_nodes[first], point), far = BoxDistanceSq(_nodes[second], point);
        if (far < near)
        {
            (first, second) = (second, first);
            (near, far) = (far, near);
        }
        if (near < best && near <= limit) Closest(first, point, limit, ref best, ref found, ref nearest);
        if (far < best && far <= limit) Closest(second, point, limit, ref best, ref found, ref nearest);
    }

    private static double BoxDistanceSq(in Node n, in DVec3 p)
    {
        double x = p.X - MathX.Clamp(p.X, n.MinX, n.MaxX), y = p.Y - MathX.Clamp(p.Y, n.MinY, n.MaxY), z = p.Z - MathX.Clamp(p.Z, n.MinZ, n.MaxZ);
        return x * x + y * y + z * z;
    }

    /// <summary>Shows every triangle in a touched box to the shape. True if the shape ended the search.</summary>
    public bool ShapeCast<T>(ref T shape) where T : struct, ITriShape
    {
        foreach (var root in _roots) if (Walk(root, ref shape)) return true;
        return false;
    }

    private bool Walk<T>(int at, ref T shape) where T : struct, ITriShape
    {
        ref readonly var node = ref _nodes[at];
        if (node.Count > 0)
        {
            for (var i = node.Next; i < node.Next + node.Count; i++) if (shape.TouchesTriangle(At(i))) return true;
            return false;
        }
        return (Touches(at + 1, ref shape) && Walk(at + 1, ref shape)) || (Touches(node.Next, ref shape) && Walk(node.Next, ref shape));
    }

    private bool Touches<T>(int at, ref T shape) where T : struct, ITriShape
    {
        ref readonly var n = ref _nodes[at];
        return shape.TouchesBox(new DVec3(n.MinX, n.MinY, n.MinZ), new DVec3(n.MaxX, n.MaxY, n.MaxZ));
    }
}
