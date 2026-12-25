using Echolot.Core.Maths;

namespace Echolot.Core.World;

/// <summary>A box in any orientation: centre, three unit axes, half edges.</summary>
public struct OrientedBox
{
    public DVec3 Center, AxisX, AxisY, AxisZ;
    public double HalfX, HalfY, HalfZ;

    /// <summary>Half the size along a direction.</summary>
    public readonly double Extent(in DVec3 d) => Math.Abs(d.Dot(AxisX)) * HalfX + Math.Abs(d.Dot(AxisY)) * HalfY + Math.Abs(d.Dot(AxisZ)) * HalfZ;
}

/// <summary>
/// What Godot draws into each split of the sun's shadow map: everything whose shadow can fall into the split's slice of the
/// view. Terrain and rocks choose their casters with it. Takes the place of the cascades in src/render/csm.ts; same
/// calculation as _light_instance_setup_directional_shadow in the engine. All positions are relative to the camera.
/// </summary>
public sealed class ShadowSplits
{
    public const int Max = 4;
    private const int MaxEdges = 8;

    private struct Split
    {
        public DVec3 Center;
        public double Radius, Texel, Depth, Low;
        /// <summary>Range along the view.</summary>
        public double From, To;
        public int Edges;
        /// <summary>Box of the receivers across the light, if Limited.</summary>
        public bool Limited;
        public double MinX, MaxX, MinY, MaxY;
    }

    private readonly Split[] _splits = new Split[Max];
    /// <summary>Outline of each slice as the sun sees it: per edge the outward normal in the plane across the light, and its distance.</summary>
    private readonly (double X, double Y, double D)[] _edges = new (double, double, double)[Max * MaxEdges];
    private DVec3 _x = DVec3.UnitX, _y = DVec3.UnitZ, _z = DVec3.UnitY, _forward = -DVec3.UnitZ;

    /// <summary>Splits in use, 0 = no shadows.</summary>
    public int Count { get; private set; }
    /// <summary>Far end of each split in m.</summary>
    public double[] Ends { get; } = new double[Max];
    /// <summary>Direction to the sun.</summary>
    public DVec3 ToSun => _z;

    public double Radius(int k) => _splits[k].Radius;
    /// <summary>Edge of a texel in m.</summary>
    public double Texel(int k) => _splits[k].Texel;
    public DVec3 Center(int k) => _splits[k].Center;

    public void Clear() => Count = 0;

    /// <param name="ends">Far end of each split in m.</param>
    /// <param name="mapSize">Edge of one split's map in texels.</param>
    /// <param name="toSun">Direction to the sun.</param>
    /// <param name="view">Orientation of the camera.</param>
    /// <param name="fovDegrees">Vertical field of view.</param>
    /// <param name="aspect">Width over height.</param>
    /// <param name="near">Near plane in m.</param>
    public void Update(ReadOnlySpan<double> ends, int mapSize, in DVec3 toSun, in DQuat view, double fovDegrees, double aspect, double near)
    {
        Count = ends.Length;
        _z = toSun;
        (_x, _y) = MathX.EastNorth(toSun);
        DVec3 right = DVec3.UnitX.Rotate(view), up = DVec3.UnitY.Rotate(view), forward = (-DVec3.UnitZ).Rotate(view);
        _forward = forward;
        double ty = Math.Tan(fovDegrees * Math.PI / 360), tx = ty * aspect;
        Span<DVec3> corners = stackalloc DVec3[8];
        var from = near;
        for (var k = 0; k < Count; k++)
        {
            var to = Ends[k] = ends[k];
            for (var i = 0; i < 8; i++)
            {
                var d = i < 4 ? from : to;
                corners[i] = forward * d + right * ((i & 1) == 0 ? -tx * d : tx * d) + up * ((i & 2) == 0 ? -ty * d : ty * d);
            }
            ref var s = ref _splits[k];
            s.Center = forward * ((from + to) / 2);
            s.Radius = (corners[7] - s.Center).Length * mapSize / (mapSize - 2.0);
            s.Texel = 2 * s.Radius / mapSize;
            // Beyond this height towards the sun the far shadow maps take over, as in the browser version.
            s.Depth = Math.Max(60, s.Radius * 4);
            s.Low = double.MaxValue;
            foreach (ref readonly var c in corners) s.Low = Math.Min(s.Low, c.Dot(_z));
            s.From = from;
            s.To = to;
            s.Limited = false;
            s.Edges = Outline(corners, _edges.AsSpan(k * MaxEdges, MaxEdges));
            from = to;
        }
    }

    /// <summary>Convex outline of the corners in the plane across the light (Andrew's monotone chain).</summary>
    private int Outline(ReadOnlySpan<DVec3> corners, Span<(double X, double Y, double D)> edges)
    {
        Span<(double X, double Y)> p = stackalloc (double, double)[8];
        for (var i = 0; i < 8; i++) p[i] = (corners[i].Dot(_x), corners[i].Dot(_y));
        for (var i = 1; i < 8; i++)
        {
            for (var j = i; j > 0 && (p[j].X < p[j - 1].X || p[j].X == p[j - 1].X && p[j].Y < p[j - 1].Y); j--) (p[j], p[j - 1]) = (p[j - 1], p[j]);
        }
        Span<(double X, double Y)> hull = stackalloc (double, double)[17];
        var n = 0;
        for (var pass = 0; pass < 2; pass++)
        {
            var start = n;
            for (var i = 0; i < 8; i++)
            {
                var q = pass == 0 ? p[i] : p[7 - i];
                while (n >= start + 2 && (hull[n - 1].X - hull[n - 2].X) * (q.Y - hull[n - 2].Y) - (hull[n - 1].Y - hull[n - 2].Y) * (q.X - hull[n - 2].X) <= 0) n--;
                hull[n++] = q;
            }
            n--;
        }
        var count = 0;
        for (var i = 0; i < n && count < MaxEdges; i++)
        {
            var (a, b) = (hull[i], hull[(i + 1) % n]);
            double dx = b.X - a.X, dy = b.Y - a.Y, l = Math.Sqrt(dx * dx + dy * dy);
            if (l < 1e-9) continue;
            // The chain runs anticlockwise, so outside is to the right.
            edges[count++] = (dy / l, -dx / l, (dy * a.X - dx * a.Y) / l);
        }
        return count;
    }

    /// <summary>
    /// From now on split k only counts where receivers are, none so far. A slice of the view reaches deep below the ground
    /// when the camera looks down, and everything between there and the sun would cast.
    /// </summary>
    public void LimitToReceivers(int k)
    {
        ref var s = ref _splits[k];
        s.Limited = true;
        (s.MinX, s.MaxX, s.MinY, s.MaxY) = (1e30, -1e30, 1e30, -1e30);
    }

    /// <summary>Adds something visible to split k if it lies in its range. margin leaves room for what stands on it.</summary>
    public void AddReceiver(int k, in OrientedBox box, double margin)
    {
        ref var s = ref _splits[k];
        double depth = box.Center.Dot(_forward), half = box.Extent(_forward);
        if (depth - half > s.To || depth + half < s.From) return;
        double x = box.Center.Dot(_x), ex = box.Extent(_x) + margin, y = box.Center.Dot(_y), ey = box.Extent(_y) + margin;
        s.MinX = Math.Min(s.MinX, x - ex);
        s.MaxX = Math.Max(s.MaxX, x + ex);
        s.MinY = Math.Min(s.MinY, y - ey);
        s.MaxY = Math.Max(s.MaxY, y + ey);
    }

    /// <summary>Can the shadow of a box fall into split k, onto a receiver if they are known?</summary>
    public bool Reaches(int k, in OrientedBox box, double margin = 0)
    {
        ref readonly var s = ref _splits[k];
        double z = box.Center.Dot(_z), ez = box.Extent(_z);
        if (z + ez < s.Low - margin || z - ez > s.Center.Dot(_z) + s.Depth + margin) return false;
        double x = box.Center.Dot(_x), y = box.Center.Dot(_y);
        double xx = _x.Dot(box.AxisX) * box.HalfX, xy = _x.Dot(box.AxisY) * box.HalfY, xz = _x.Dot(box.AxisZ) * box.HalfZ;
        double yx = _y.Dot(box.AxisX) * box.HalfX, yy = _y.Dot(box.AxisY) * box.HalfY, yz = _y.Dot(box.AxisZ) * box.HalfZ;
        if (s.Limited)
        {
            double ex = Math.Abs(xx) + Math.Abs(xy) + Math.Abs(xz), ey = Math.Abs(yx) + Math.Abs(yy) + Math.Abs(yz);
            if (x - ex > s.MaxX || x + ex < s.MinX || y - ey > s.MaxY || y + ey < s.MinY) return false;
        }
        foreach (ref readonly var e in _edges.AsSpan(k * MaxEdges, s.Edges))
        {
            var reach = Math.Abs(e.X * xx + e.Y * yx) + Math.Abs(e.X * xy + e.Y * yy) + Math.Abs(e.X * xz + e.Y * yz);
            if (x * e.X + y * e.Y - reach > e.D + margin) return false;
        }
        return true;
    }

    /// <summary>
    /// Does the engine draw a caster with this box into split k? It knows neither receivers nor an upper end towards the sun.
    /// </summary>
    public bool ReachesSlice(int k, in OrientedBox box)
    {
        ref readonly var s = ref _splits[k];
        if (box.Center.Dot(_z) + box.Extent(_z) < s.Low) return false;
        foreach (ref readonly var e in _edges.AsSpan(k * MaxEdges, s.Edges))
        {
            var outward = _x * e.X + _y * e.Y;
            if (box.Center.Dot(outward) - box.Extent(outward) > e.D) return false;
        }
        return true;
    }

    /// <summary>The same for a ball, whether there are receivers or not.</summary>
    public bool Reaches(int k, in DVec3 center, double radius)
    {
        ref readonly var s = ref _splits[k];
        var z = center.Dot(_z);
        if (z + radius < s.Low || z - radius > s.Center.Dot(_z) + s.Depth) return false;
        double x = center.Dot(_x), y = center.Dot(_y);
        foreach (ref readonly var e in _edges.AsSpan(k * MaxEdges, s.Edges))
        {
            if (x * e.X + y * e.Y - radius > e.D) return false;
        }
        return true;
    }
}

/// <summary>
/// Casters are drawn in groups, each with a box of its own, so that the engine can leave whole groups out of a split. A
/// group holds what is needed from split Low to split High: that keeps the fine casters around the camera out of the far maps.
/// </summary>
public static class CasterRange
{
    public const int Count = ShadowSplits.Max * (ShadowSplits.Max + 1) / 2;

    public static int Of(int low, int high) => high * (high + 1) / 2 + low;

    public static (int Low, int High) Splits(int range)
    {
        var high = 0;
        while (Of(0, high + 1) <= range) high++;
        return (range - Of(0, high), high);
    }
}

/// <summary>Box along the axes that grows around what is put into it.</summary>
public struct Bounds
{
    public DVec3 Min, Max;

    public static readonly Bounds Empty = new() { Min = new DVec3(1e30, 1e30, 1e30), Max = new DVec3(-1e30, -1e30, -1e30) };

    public void Add(in OrientedBox b)
    {
        var e = new DVec3(b.Extent(DVec3.UnitX), b.Extent(DVec3.UnitY), b.Extent(DVec3.UnitZ));
        Min = Min.Min(b.Center - e);
        Max = Max.Max(b.Center + e);
    }

    public void Add(in DVec3 center, double radius)
    {
        var e = new DVec3(radius, radius, radius);
        Min = Min.Min(center - e);
        Max = Max.Max(center + e);
    }

    public readonly OrientedBox ToBox()
    {
        var half = (Max - Min) * 0.5;
        return new OrientedBox { Center = Min + half, AxisX = DVec3.UnitX, AxisY = DVec3.UnitY, AxisZ = DVec3.UnitZ, HalfX = half.X, HalfY = half.Y, HalfZ = half.Z };
    }
}
