using Echolot.Core.Game;
using Echolot.Core.Maths;
using static Echolot.Core.World.Sites.IceNoise;

namespace Echolot.Core.World.Sites;

/// <summary>
/// Port of the calculating part of src/entities/sites/verona.ts: Verona Rupes on Miranda, a ledge above the steepest place
/// of the cliff with five kilometres of nothing below. The terrain breaks off sharply at <see cref="Edge"/>; in front of it
/// stands the broken edge as a relief of its own, behind the ledge a wall with slopes of rubble.
/// </summary>
/// <remarks>w runs towards the valley, q along the edge.</remarks>
public sealed partial class VeronaPlan : SitePlan
{
    private const double Edge = 62, Azimuth = 230 * Math.PI / 180;
    private static readonly double OutX = Math.Sin(Azimuth), OutZ = -Math.Cos(Azimuth);

    /// <summary>The broken ice relative to the ground: colour, strength and vertical scale of its layers.</summary>
    public static readonly double[] WallTint = [1.26, 1.29, 1.35];
    public const double LayerStrength = 0.24, LayerHeight = 5;
    public static readonly SiteRockLook RubbleLook = new() { Tint = 1, Gain = 0.6, Dust = 0.9 };

    /// <summary>Heights of the terrain on a grid of 2 m.</summary>
    private readonly Dictionary<(int, int), double> _terrain = [];
    private readonly HeightRaster _raster;

    /// <summary>The broken edge and the wall behind the ledge, in pieces.</summary>
    public List<GroundPatch> Front { get; }
    public List<GroundPatch> Back { get; }
    /// <summary>Blocks on the ledge and at the edge, and those on the slopes behind.</summary>
    public List<RockTile> Near { get; }
    public List<RockTile> Far { get; }
    /// <summary>Grains of ice that trickle from the edge; the fourth random number is the place they come from.</summary>
    public Particles Dust { get; }
    /// <summary>Two numbers per grain: its speed along x and z in m/s.</summary>
    public float[] DustSpeed { get; }
    /// <summary>So many of the grains are also drawn as veils.</summary>
    public const int Veils = 260;

    /// <param name="place">Its entry in places.json.</param>
    /// <param name="field">Only for this plan: no other thread may use it.</param>
    /// <param name="rocks">props/rocks_ice.glb</param>
    public VeronaPlan(Place place, HeightField field, GlbFile rocks) : base(place, field)
    {
        var random = new IceRng(5);
        MeasureEdge();
        ReliefSheet front = BrokenEdge(), back = WallBehind();
        Cover(front);
        Cover(back);
        var brightness = Brightness(0, 0) * 0.6;
        Front = front.Ground(p => ToWorld(p), BodyRadius, brightness, 34);
        Back = back.Ground(p => ToWorld(p), BodyRadius, brightness, 34);
        foreach (var piece in (GroundPatch[])[.. Front, .. Back]) Solids.Add(new SolidPart(piece.Mesh.ToBvh(), Surface.Regolith));
        _raster = new HeightRaster([front, back], -170, -170, 340);

        var set = new RockSet(rocks);
        var (near, far) = Rubble(random);
        Near = Rocks(set, near, 0.7, 0.5, Surface.Ice);
        Far = Rocks(set, far, 2.2, 0.5, Surface.Ice);
        ClearRocks(0, 0, 24);
        (Dust, DustSpeed) = Trickle(random);
        SetAnchor("landing", OnGround(0, 0));
        var (x, z) = At(Edge - 1, 0);
        SetAnchor("edge", OnGround(x, z, 0.1));
    }

    private static (double X, double Z) At(double w, double q) => (OutX * w - OutZ * q, OutZ * w + OutX * q);

    /// <summary>The ground including the walls: slopes, ledges and the top of the edge.</summary>
    public override double Ground(double x, double z)
    {
        var y = base.Ground(x, z);
        return _raster is null ? y : Math.Max(y, _raster.At(x, z));
    }

    /// <summary>Height of the terrain, linear between the points of the grid.</summary>
    private double Terrain(double w, double q)
    {
        double u = w / 2, v = q / 2;
        int a = (int)Math.Floor(u), b = (int)Math.Floor(v);
        double f = u - a, g = v - b;
        return MathX.Lerp(MathX.Lerp(Grid(a, b), Grid(a, b + 1), g), MathX.Lerp(Grid(a + 1, b), Grid(a + 1, b + 1), g), f);
    }

    private double Grid(int a, int b)
    {
        if (_terrain.TryGetValue((a, b), out var y)) return y;
        var (x, z) = At(a * 2, b * 2);
        return _terrain[(a, b)] = base.Ground(x, z);
    }

    /// <summary>Where a wall comes out of the slope, dust of the slope covers it: no cut-out outline.</summary>
    private void Cover(ReliefSheet sheet)
    {
        for (var k = 0; k < sheet.Dust.Length; k++)
        {
            var p = sheet.Position(k);
            double w = p.X * OutX + p.Z * OutZ, q = -p.X * OutZ + p.Z * OutX, ground = Terrain(w, q);
            if (p.Y - ground > 45) continue;
            double a = (Terrain(w + 1, q) - Terrain(w - 1, q)) / 2, b = (Terrain(w, q + 1) - Terrain(w, q - 1)) / 2;
            var away = (p.Y - ground) / Math.Sqrt(1 + a * a + b * b);
            sheet.Dust[k] = (float)Math.Max(sheet.Dust[k], Smooth(3.2, 0.4, away + 1.5 * Noise(q / 3.5, p.Y / 3.5, 13) + 0.7 * Noise(q / 1.2, p.Y / 1.2, 14)));
        }
    }

    /// <summary>Blocks: coarse ones at the foot of the slope, on the ledge, along the edge.</summary>
    private (List<RockItem> Near, List<RockItem> Far) Rubble(IceRng random)
    {
        List<RockItem> near = [], far = [];
        for (var i = 0; i < 560; i++)
        {
            var c = _behind[(int)Math.Floor((0.06 + 0.88 * random.Next()) * _behind.Length)];
            var t = random.Next();
            var size = 0.25 + 3.4 * Math.Pow(random.Next(), 4.6) * (0.35 + 0.65 * t);
            var w = c.W + 1 + (c.Slope * 1.6 + 9 * random.Next()) * t;
            Add(far, w, c.Q + random.Next(), size, 0.24);
        }
        for (var i = 0; i < 60; i++)
        {
            double w = -38 + 92 * random.Next(), q = (random.Next() - 0.5) * 92;
            if (MathX.Hypot(w, q) < 56) Add(near, w, q, 0.22 + 1.5 * Math.Pow(random.Next(), 4), 0.2);
        }
        for (var i = 0; i < 90; i++)
        {
            var q = (random.Next() < 0.5 ? -1 : 1) * (4 + 50 * Math.Pow(random.Next(), 1.4));
            var size = 0.2 + 1.9 * Math.Pow(random.Next(), 4);
            Add(near, Lip(q) - 1.2 - size * 0.6 - 9 * Math.Pow(random.Next(), 1.6), q, size, 0.26);
        }
        return (near, far);

        void Add(List<RockItem> items, double w, double q, double size, double sink)
        {
            var (x, z) = At(w, q);
            if (MathX.Hypot(x, z) < 25 || (Math.Abs(q) < 5 && w > 0)) return;
            var turn = random.Next() * 6.283;
            var variant = (int)Math.Floor(random.Next() * 97);
            items.Add(new RockItem(x, z, size, turn, variant, sink, 0.75 + 0.35 * random.Next()));
        }
    }

    /// <summary>Rills of ice dust: grains in free fall from nine places of the edge.</summary>
    private (Particles Dust, float[] Speed) Trickle(IceRng random)
    {
        const int count = 3600;
        double[] places = [-46, -31, -19, -10, 9, 17, 27, 38, 50];
        var sources = new DVec3[places.Length];
        for (var i = 0; i < places.Length; i++)
        {
            double q = places[i] + 4 * (random.Next() - 0.5), w = Lip(q) + 0.3;
            var (bx, bz) = At(w - 1.6, q);
            var (x, z) = At(w, q);
            sources[i] = new DVec3(x, Ground(bx, bz) - 0.2, z);
        }
        var dust = new Particles(new float[count * 3], new float[count * 4]);
        var speed = new float[count * 2];
        for (var i = 0; i < count; i++)
        {
            var a = sources[i % sources.Length];
            dust.Start[i * 3] = (float)(a.X - OutZ * (random.Next() - 0.5) * 5);
            dust.Start[i * 3 + 1] = (float)a.Y;
            dust.Start[i * 3 + 2] = (float)(a.Z + OutX * (random.Next() - 0.5) * 5);
            for (var k = 0; k < 3; k++) dust.Random[i * 4 + k] = (float)random.Next();
            dust.Random[i * 4 + 3] = i % sources.Length;
            double v = 0.9 + 1.1 * random.Next(), t = (random.Next() - 0.5) * 0.6;
            speed[i * 2] = (float)(OutX * v - OutZ * t);
            speed[i * 2 + 1] = (float)(OutZ * v + OutX * t);
        }
        return (dust, speed);
    }
}
