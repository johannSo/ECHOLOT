using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.World.Sites;

/// <summary>Something solid of a place: its mesh in the axes of the place.</summary>
public sealed record SolidPart(TriBvh Mesh, Surface Surface);

/// <summary>A circle without scattered rocks, true position.</summary>
public readonly record struct ClearCircle(DVec3 Center, double Radius);

/// <summary>One old boot print in the axes of the place; Dir and Normal are true directions.</summary>
public readonly record struct OldPrint(DVec3 Pos, DVec3 Dir, DVec3 Normal, double Side, double Strength, double Random);

/// <summary>
/// The calculating part of SiteBase in src/entities/sites/common.ts: where a place lies on its terrain, and everything
/// that is built from the shape of the ground. A plan is made on a worker thread with a height field of its own; the
/// Godot side (Entities/Sites) turns it into nodes. Local axes: X east, Y up, Z south, origin on the ground.
/// </summary>
public abstract partial class SitePlan
{
    private readonly HeightField _field;
    private readonly DQuat _inverse;
    private readonly Dictionary<string, DVec3> _anchors = [];

    public Place Place { get; }
    /// <summary>True position of the origin, and the turn from local to reference axes.</summary>
    public DVec3 Origin { get; }
    public DQuat Quat { get; }
    /// <summary>Named points in local axes.</summary>
    public IReadOnlyDictionary<string, DVec3> Anchors => _anchors;
    public List<SolidPart> Solids { get; } = [];
    public List<ClearCircle> Clear { get; } = [];

    protected SitePlan(Place place, HeightField field)
    {
        Place = place;
        _field = field;
        var up = MathX.LatLonToDir(place.Lat, place.Lon);
        var (east, north) = MathX.EastNorth(up);
        Origin = up * (field.R + field.Height(up));
        Quat = DQuat.FromBasis(east, up, -north);
        _inverse = Quat.Inverse();
    }

    // ---------- Points ----------

    public DVec3 ToWorld(in DVec3 local) => local.Rotate(Quat) + Origin;
    public DVec3 ToLocal(in DVec3 pos) => (pos - Origin).Rotate(_inverse);

    /// <summary>Height of the ground as local y at (x, z). Places with walls of their own raise it.</summary>
    public virtual double Ground(double x, double z)
    {
        var p = ToWorld(new DVec3(x, 0, z));
        var l = p.Length;
        var h = _field.Height(p.X / l, p.Y / l, p.Z / l);
        return ToLocal(p * ((_field.R + h) / l)).Y;
    }

    /// <summary>Radius of the body in m.</summary>
    protected double BodyRadius => _field.R;

    /// <summary>How bright or dark the ground is at (x, z), −1…1.</summary>
    protected double Brightness(double x, double z)
    {
        Ground(x, z);
        return _field.Alb;
    }

    /// <summary>Port of put: something stands on the ground and leans with it.</summary>
    /// <param name="x">Towards the east.</param>
    /// <param name="z">Towards the south.</param>
    /// <param name="turn">Around the vertical, in rad.</param>
    /// <param name="lean">0 = upright, 1 = as steep as the ground.</param>
    /// <param name="above">Height above the ground.</param>
    /// <param name="eps">Half the distance over which the slope is taken.</param>
    protected (DVec3 Pos, DQuat Turn) Stand(double x, double z, double turn, double lean, double above = 0, double eps = 0.6)
    {
        var up = Normal(x, z, eps).Lerp(DVec3.UnitY, 1 - lean).Normalized();
        return (OnGround(x, z, above), DQuat.FromUnitVectors(DVec3.UnitY, up) * DQuat.FromAxisAngle(DVec3.UnitY, turn));
    }

    /// <summary>A point on the ground.</summary>
    protected DVec3 OnGround(double x, double z, double above = 0) => new(x, Ground(x, z) + above, z);

    public DVec3 Normal(double x, double z, double eps = 0.4)
    {
        double a = Ground(x + eps, z) - Ground(x - eps, z), b = Ground(x, z + eps) - Ground(x, z - eps);
        return new DVec3(-a, 2 * eps, -b).Normalized();
    }

    protected void SetAnchor(string name, in DVec3 at) => _anchors[name] = at;
    protected void ClearRocks(double x, double z, double radius) => Clear.Add(new ClearCircle(ToWorld(OnGround(x, z)), radius));

    // ---------- Ground, old tracks, cables ----------

    /// <summary>A piece of ground of its own with the material of the terrain.</summary>
    /// <param name="x0">Its western edge.</param>
    /// <param name="z0">Its northern edge.</param>
    /// <param name="width">Towards the east.</param>
    /// <param name="depth">Towards the south.</param>
    /// <param name="step">Distance of the points, in m.</param>
    /// <param name="height">Gets x, z and the height of the terrain, returns the new height.</param>
    /// <param name="sky">Share of the sky 0…1 seen from x, z; null = everything.</param>
    /// <param name="hole">True where there is no ground, asked for the middle of each square.</param>
    protected GroundPatch Patch(double x0, double z0, double width, double depth, double step, Func<double, double, double, double> height,
        Func<double, double, double>? sky = null, Func<double, double, bool>? hole = null)
    {
        int nx = (int)Math.Max(1, MathX.Round(width / step)), nz = (int)Math.Max(1, MathX.Round(depth / step));
        var patch = new GroundPatch();
        double k = Math.PI / 4 * _field.R, baseU = double.NaN, baseV = 0, wideU = 0, wideV = 0;
        for (var j = 0; j <= nz; j++)
        {
            for (var i = 0; i <= nx; i++)
            {
                double x = x0 + width * i / nx, z = z0 + depth * j / nz, before = Ground(x, z), brightness = _field.Alb;
                var p = new DVec3(x, height(x, z, before), z);
                patch.Mesh.AddPoint(p);
                var pos = ToWorld(p);
                var l = pos.Length;
                var (face, u, v) = CubeSphere.FromDir(pos * (1 / l));
                if (double.IsNaN(baseU))
                {
                    patch.Face = face;
                    baseU = Math.Floor(u * k / 1024) * 1024;
                    baseV = Math.Floor(v * k / 1024) * 1024;
                    wideU = Modulo(baseU, 2097152) - baseU;
                    wideV = Modulo(baseV, 2097152) - baseV;
                }
                patch.Grain.AddRange([(float)(u * k - baseU), (float)(v * k - baseV), (float)(l - _field.R), (float)(u * k + wideU)]);
                patch.Look.AddRange([(float)(v * k + wideV), (float)brightness, (float)(sky?.Invoke(x, z) ?? 1), 0]);
            }
        }
        for (var j = 0; j < nz; j++)
        {
            for (var i = 0; i < nx; i++)
            {
                if (hole is not null && hole(x0 + width * (i + 0.5) / nx, z0 + depth * (j + 0.5) / nz)) continue;
                int a = j * (nx + 1) + i, b = a + nx + 1;
                patch.Mesh.Indices.AddRange(((i + j) & 1) != 0 ? [a, b, a + 1, a + 1, b, b + 1] : [a, b, b + 1, a, b + 1, a + 1]);
            }
        }
        // Cavities as in the tiles of the terrain: curvature over the spacing of the points
        for (var j = 1; j < nz; j++)
        {
            for (var i = 1; i < nx; i++)
            {
                var a = j * (nx + 1) + i;
                double Y(int at) => patch.Mesh.Positions[at * 3 + 1];
                var bend = (Y(a) * 4 - Y(a + 1) - Y(a - 1) - Y(a + nx + 1) - Y(a - nx - 1)) / (4 * step) * 3;
                patch.Look[a * 4 + 3] = (float)MathX.Clamp(bend, -1, 1);
            }
        }
        patch.Mesh.ComputeNormals();
        return patch;
    }

    private static double Modulo(double a, double m) => (a % m + m) % m;

    /// <summary>Wheel tracks along points [east, south]: a strip on the ground. Uvs: across, along in widths.</summary>
    protected TrackStrip Ruts(ReadOnlySpan<(double X, double Z)> points, double strength = 1, double width = 2.6)
    {
        const int across = 8;
        var path = MeshData.SmoothPath(points, 0.4);
        var strip = new TrackStrip { Strength = strength };
        var length = 0.0;
        for (var i = 0; i < path.Count; i++)
        {
            var (next, before) = (path[Math.Min(path.Count - 1, i + 1)], path[Math.Max(0, i - 1)]);
            double dx = next.X - before.X, dz = next.Z - before.Z, l = MathX.Hypot(dx, dz);
            if (l == 0) l = 1;
            double rx = -dz / l, rz = dx / l;
            if (i > 0) length += MathX.Hypot(path[i].X - path[i - 1].X, path[i].Z - path[i - 1].Z);
            var ends = Math.Min(1, Math.Min(i / 8.0, (path.Count - 1 - i) / 8.0));
            for (var j = 0; j <= across; j++)
            {
                var s = ((double)j / across - 0.5) * width;
                double x = path[i].X + rx * s, z = path[i].Z + rz * s;
                strip.Mesh.Add(OnGround(x, z), Normal(x, z), (double)j / across, length / width);
                strip.Across.AddRange([(float)rx, (float)rz, (float)ends, 0]);
                if (i == 0 || j == 0) continue;
                var v = i * (across + 1) + j;
                strip.Mesh.Indices.AddRange([v, v - 1, v - across - 2, v, v - across - 2, v - across - 1]);
            }
        }
        return strip;
    }

    /// <summary>Old boot prints: steps along paths [east, south]; single = [x, z, direction].</summary>
    protected List<OldPrint> Prints(ReadOnlySpan<(double X, double Z)[]> paths, ReadOnlySpan<(double X, double Z, double Angle)> single, Rng rng)
    {
        var steps = new List<(double X, double Z, double Angle, double Side)>();
        foreach (var points in paths)
        {
            var p = MeshData.SmoothPath(points, 0.08);
            double way = 0, side = 1;
            for (var i = 1; i < p.Count; i++)
            {
                double dx = p[i].X - p[i - 1].X, dz = p[i].Z - p[i - 1].Z, l = MathX.Hypot(dx, dz);
                way += l;
                if (way < 0.62 + 0.2 * rng.Next()) continue;
                way = 0;
                side = -side;
                var s = side * (0.1 + 0.05 * rng.Next());
                var angle = Math.Atan2(dx, -dz) + (rng.Next() - 0.5) * 0.22 + side * 0.1;
                steps.Add((p[i].X - dz / l * s, p[i].Z + dx / l * s, angle, side));
            }
        }
        foreach (var (x, z, angle) in single) steps.Add((x, z, angle, rng.Next() < 0.5 ? -1 : 1));
        var prints = new List<OldPrint>(steps.Count);
        foreach (var (x, z, angle, side) in steps)
        {
            var strength = 0.72 + 0.2 * rng.Next();
            prints.Add(new OldPrint(OnGround(x, z), new DVec3(Math.Sin(angle), 0, -Math.Cos(angle)).Rotate(Quat), Normal(x, z, 0.25).Rotate(Quat),
                side, strength, side * (0.2 + 0.8 * rng.Next())));
        }
        return prints;
    }

    /// <summary>Adds a cable that lies on the ground along points [east, south].</summary>
    /// <param name="mesh">Where it is added.</param>
    /// <param name="points">Way of the cable.</param>
    /// <param name="radius">In m.</param>
    /// <param name="seed">Another seed gives other curves.</param>
    /// <param name="wander">How far it strays from the way, in m.</param>
    /// <param name="sink">Share of the radius it sinks into the ground at most.</param>
    protected void Cable(MeshData mesh, ReadOnlySpan<(double X, double Z)> points, double radius, double seed = 0, double wander = 0.12, double sink = 0.7)
    {
        var path = MeshData.SmoothPath(points, 0.45);
        var line = new DVec3[path.Count];
        for (var i = 0; i < path.Count; i++)
        {
            var middle = Math.Sin(Math.PI * (i / (path.Count - 1.0)));
            var x = path[i].X + wander * middle * Math.Sin(i * 0.31 + seed) + wander * 0.5 * middle * Math.Sin(i * 0.83 + seed * 2.1);
            var z = path[i].Z + wander * middle * Math.Cos(i * 0.27 + seed * 1.7);
            line[i] = OnGround(x, z, radius * (1 - sink * (0.5 + 0.5 * Math.Sin(i * 0.19 + seed))));
        }
        mesh.Tube(line, radius, 6);
    }
}

/// <summary>A piece of ground. Grain: ground coordinates for the grain (2), height, wide coordinate u; Look: wide v, brightness, share of the sky, cavity.</summary>
public sealed class GroundPatch
{
    public MeshData Mesh { get; internal init; } = new();
    public List<float> Grain { get; } = [];
    public List<float> Look { get; } = [];
    /// <summary>Side of the cube the coordinates belong to.</summary>
    public int Face { get; internal set; }

    /// <summary>In pieces that can be left out one by one, if it is as large as chunkStatic in src/render/chunk.ts wants it.</summary>
    public List<GroundPatch> Split()
    {
        if (Mesh.Indices.Count / 3 < MeshChunks.MinTriangles || Mesh.Reach < MeshChunks.MinRadius) return [this];
        var pieces = new List<GroundPatch>();
        foreach (var (mesh, used) in Mesh.Pieces())
        {
            var piece = new GroundPatch { Mesh = mesh, Face = Face };
            piece.Grain.AddRange(MeshData.Take(Grain, used, 4));
            piece.Look.AddRange(MeshData.Take(Look, used, 4));
            pieces.Add(piece);
        }
        return pieces;
    }
}

/// <summary>A wheel track. Across: direction across the track (x, z), 0…1 at its ends, unused.</summary>
public sealed class TrackStrip
{
    public MeshData Mesh { get; } = new();
    public List<float> Across { get; } = [];
    public double Strength { get; init; }
}
