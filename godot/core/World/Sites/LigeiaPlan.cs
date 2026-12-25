using Echolot.Core.Creatures;
using Echolot.Core.Maths;

namespace Echolot.Core.World.Sites;

/// <summary>The sea as a fan of triangles. Depth: one number per point, height of the surface above the ground in m.</summary>
public sealed class SeaMesh
{
    public MeshData Mesh { get; } = new();
    public List<float> Depth { get; } = [];
}

/// <summary>
/// Port of the calculating part of src/entities/sites/ligeia.ts: methane as smooth as a mirror at a flat shore of ice
/// pebbles, on it the film drifters.
/// </summary>
public sealed class LigeiaPlan : SitePlan
{
    /// <summary>Middle of the film, 14 m off the edge of the shore.</summary>
    public const double FilmX = 71, FilmZ = -50;
    /// <summary>The swell that the sea and the rafts share.</summary>
    public static readonly Swell[] Swell = [new(0.86, 0.51, 6.2, 0.0045, 1.15), new(0.4, 0.917, 2.7, 0.0016, 0.76), new(-0.35, 0.937, 1.3, 0.0006, 0.53)];
    /// <summary>Waves behind the gust front (angle to the wind, length, height, speed): in the dense air and low gravity of Titan higher and slower than on Earth.</summary>
    public static readonly (double Angle, double Length, double Height, double Speed)[] StormWaves = [(0.0, 7.4, 0.075, 1.26), (0.52, 3.9, 0.04, 0.92), (-0.44, 2.1, 0.02, 0.67)];

    public static readonly SiteRockLook PebbleLook = new() { Tint = 0.85, Dust = 0.45, Gain = 1.05, Foot = 0.03 };

    public static readonly TitanFilmOptions FilmOptions = new() { Count = 6, Radius = 7, MinSize = 2.5, MaxSize = 11, Swell = Swell, Drift = (0.02, 0.008) };

    private readonly double _seaRadius, _seaY;
    private readonly List<(double X, double Z, double R)> _large = [];

    public SeaMesh Sea { get; }
    public List<RockTile> Pebbles { get; }
    /// <summary>Height of the liquid at the film.</summary>
    public double FilmY { get; }
    /// <summary>Large blocks, with the radius that has to stay free.</summary>
    public IReadOnlyList<(double X, double Z, double R)> Large => _large;

    /// <param name="place">Its entry in places.json.</param>
    /// <param name="field">Only for this plan: no other thread may use it.</param>
    /// <param name="pebbles">props/titan_cobbles.glb</param>
    public LigeiaPlan(Place place, HeightField field, GlbFile pebbles) : base(place, field)
    {
        _seaRadius = field.R + (field.SeaLevel ?? -950);
        _seaY = ToLocal(Origin.WithLength(_seaRadius)).Y;
        // The shore on the way from the landing place: there one stands with the soles just in the methane.
        double shoreX = 60, shoreZ = -40;
        for (var k = 0.3; k < 1.5; k += 0.004)
        {
            double x = 60 * k, z = -40 * k;
            if (!(Ground(x, z) < _seaY - 0.02)) continue;
            (shoreX, shoreZ) = (x, z);
            break;
        }
        Sea = MakeSea();
        FilmY = SeaY(FilmX, FilmZ);
        var items = Shore(shoreX, shoreZ);
        Pebbles = Rocks(new RockSet(pebbles), items, fineFrom: 0.3, solidFrom: 0.42);
        foreach (var i in items) if (i.Size > 0.3) _large.Add((i.X, i.Z, i.Size * 0.6));
        SetAnchor("landing", OnGround(0, 0));
        SetAnchor("shore", OnGround(shoreX, shoreZ));
        SetAnchor("film", new DVec3(FilmX, FilmY + 0.15, FilmZ));
    }

    /// <summary>Height of the liquid, which follows the curve of Titan.</summary>
    private double SeaY(double x, double z) => _seaY - (x * x + z * z) / (2 * _seaRadius);

    /// <summary>Is there no large block within r around a true position?</summary>
    public bool Free(in DVec3 pos, double r)
    {
        var p = ToLocal(pos);
        foreach (var q in _large) if (MathX.Hypot(q.X - p.X, q.Z - p.Z) < r + q.R) return false;
        return true;
    }

    /// <summary>A fan around a point at the shore: fine where the player is, out to 45 km. What lies well below the ground is left out.</summary>
    private SeaMesh MakeSea()
    {
        const double cx = 72, cz = -50, far = 45000;
        const int sides = 168;
        var rings = new List<double> { 0 };
        for (var r = 0.9; r < far; r *= r < 60 ? 1.045 : r < 1500 ? 1.075 : 1.16) rings.Add(r);
        rings.Add(far);
        var sea = new SeaMesh();
        var depth = sea.Depth;
        for (var j = 0; j < rings.Count; j++)
        {
            for (var k = 0; k <= sides; k++)
            {
                var angle = (double)k / sides * Math.PI * 2;
                double x = cx + Math.Cos(angle) * rings[j], z = cz + Math.Sin(angle) * rings[j], y = SeaY(x, z);
                sea.Mesh.AddPoint(new DVec3(x, y, z));
                if (k == sides) depth.Add(depth[^sides]);
                else if (j == 0 && k > 0) depth.Add(depth[0]);
                else depth.Add((float)(y - Ground(x, z)));
                if (j == 0 || k == 0) continue;
                var v = depth.Count - 1;
                var deepest = Math.Max(Math.Max(depth[v], depth[v - 1]), Math.Max(depth[v - sides - 1], depth[v - sides - 2]));
                if (deepest > (rings[j] < 80 ? -0.4 : -4)) sea.Mesh.Indices.AddRange([v - sides - 2, v, v - 1, v - sides - 2, v - sides - 1, v]);
            }
        }
        return sea;
    }

    /// <summary>Ice pebbles: nests at the edge of the liquid, single large blocks, some of them half in the methane.</summary>
    private List<RockItem> Shore(double shoreX, double shoreZ)
    {
        var rng = new Rng(12);
        var items = new List<RockItem>();
        for (var i = 0; i < 16000 && items.Count < 620; i++)
        {
            var near = rng.Next() < 0.6;
            var x = near ? shoreX + (rng.Next() + rng.Next() - 1) * 22 : 20 + 95 * rng.Next();
            var z = near ? shoreZ + (rng.Next() + rng.Next() - 1) * 22 : 25 - 105 * rng.Next();
            var h = Ground(x, z) - _seaY;
            if (h < -0.35 || h > 0.9) continue;
            double t = (h - 0.1) / 0.3, band = Math.Exp(-(t * t)), q = rng.Next(), nest = Nests(x, z);
            if (rng.Next() > (0.12 + 0.88 * band) * (0.12 + nest * nest)) continue;
            var size = 0.05 + 0.19 * Math.Pow(q, 2.2) + (q > 0.965 ? 0.35 + 0.5 * rng.Next() : 0);
            // The place where one steps up to the liquid stays free.
            if (MathX.Hypot(x - shoreX, z - shoreZ) < 1.3 + size && size > 0.12) continue;
            var turn = rng.Next() * 6.28;
            var variant = (int)Math.Floor(rng.Next() * 8);
            var sink = 0.18 + 0.22 * rng.Next();
            items.Add(new RockItem(x, z, size, turn, variant, sink, 0.6 + 0.3 * rng.Next()));
        }
        return items;

        static double Nests(double x, double z) => 0.5 + 0.5 * Math.Sin(x * 0.21 + 2 * Math.Sin(z * 0.13)) * Math.Sin(z * 0.27 + 1.5 * Math.Sin(x * 0.11));
    }
}
