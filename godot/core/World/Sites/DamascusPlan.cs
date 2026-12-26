using Echolot.Core.Creatures;
using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.World.Sites;

/// <summary>Ice of the crevice. Look: two numbers per point, share of the light 0…1 and frost 0…1 (aO, aF).</summary>
public sealed record CreviceMesh(MeshData Mesh, List<float> Look);

/// <summary>Cards or points that move by themselves in the shader: where each starts, and four random numbers for it.</summary>
public sealed record Particles(float[] Start, float[] Random)
{
    public int Count => Start.Length / 3;
}

/// <summary>
/// Port of the calculating part of src/entities/sites/damascus.ts: Damascus Sulcus on Enceladus in the polar night. A
/// crevice in the ice above a pit in the terrain (props/enc_crevice.glb), vapour out of four vents, the colony of fans.
/// </summary>
public sealed partial class DamascusPlan : SitePlan
{
    /// <summary>Middle and turn of the crevice: the entrance lies in the southwest, the floor falls to the northeast.</summary>
    private const double MiddleX = 70, MiddleZ = -60, Angle = -Math.PI / 4;
    private static readonly DQuat Turn = DQuat.FromAxisAngle(DVec3.UnitY, Angle);
    private static readonly double Cos = Math.Cos(Angle), Sin = Math.Sin(Angle);

    /// <summary>Along the crevice, wall −1 left or 1 right, height above the pulpit (−9.6 m), size. Large ones stand beyond the pulpit.</summary>
    private static readonly (double Z, int Side, double Height, double Size)[] FanRows =
    [
        (0.2, 1, 0.9, 1.5), (-2.6, -1, 0.5, 2.0), (-4.6, 1, -0.6, 2.5), (-7.2, -1, 0.9, 2.7), (-8.8, 1, -2.0, 2.1), (-11, 1, 1.5, 2.2), (-12.6, -1, -1.9, 2.5),
        (-15.5, 1, -0.9, 2.5), (-17.5, -1, 0.7, 2.1), (-19.8, -1, -3.0, 2.3), (-21.5, 1, -2.6, 2.2), (-9.6, -1, -3.2, 1.5), (-14.2, 1, -4.2, 1.7), (-18.5, 1, -5.8, 1.5),
        (3.0, -1, 1.1, 0.8), (4.6, 1, 1.5, 0.55), (7.2, -1, 1.4, 0.4), (1.9, -1, 2.0, 0.6),
    ];

    /// <summary>Snow around the crevice: runs out into spots towards the wall.</summary>
    public static readonly double[] SnowTint = [1.12, 1.14, 1.18];

    private readonly CreviceSnow _snow;
    private readonly CreviceWall _wall;
    /// <summary>Vents in the axes of the crevice.</summary>
    private readonly DVec3[] _vents;

    /// <summary>uBase: height of the edge.</summary>
    public double Base { get; }
    /// <summary>uAx: direction along the crevice.</summary>
    public static DVec3 Axis => new(Math.Sin(Angle), 0, Math.Cos(Angle));
    /// <summary>uCol0: middle of the colony.</summary>
    public DVec3 Colony { get; }
    public CreviceMesh Wall { get; }
    public CreviceMesh Frost { get; }
    public List<GroundPatch> Snow { get; } = [];
    public List<FanPlacement> Fans { get; }
    /// <summary>Middles of the large fans, counted from the pulpit.</summary>
    public DVec3[] Large { get; }
    public Particles Vapour { get; }
    public Particles Crystals { get; }
    public IceMesh Boulders { get; } = new(5);
    public IceLook BoulderLook { get; }

    /// <param name="place">Its entry in places.json.</param>
    /// <param name="field">Only for this plan: no other thread may use it.</param>
    /// <param name="model">props/enc_crevice.glb</param>
    public DamascusPlan(Place place, HeightField field, GlbFile model) : base(place, field)
    {
        var height = 0.0;
        foreach (var (a, b) in ((double, double)[])[(-15, 0), (15, 0), (0, 38), (-13, -30), (13, 28), (14, -26), (-14, 20)]) height += GroundIn(a, b);
        Base = height / 7 - 0.12;
        Colony = Outwards(new DVec3(2.2, -10.2, -8));

        _snow = new CreviceSnow(model.Mesh("collider"));
        _vents = new DVec3[4];
        for (var i = 0; i < _vents.Length; i++)
        {
            var v = model.Stand("vent_" + i).Pos;
            _vents[i] = v with { Y = Math.Max(v.Y, CreviceSnow.Height(v.Z) - 0.1) };
        }
        _wall = new CreviceWall(_snow, Bridged, _vents);

        // The roots of the fans first: there the wall is darker, and a cushion of frost surrounds the stem.
        var roots = new List<FanPlacement>();
        foreach (var f in FanRows)
        {
            int side = f.Side > 0 ? 1 : 0;
            var y = f.Height - 9.6;
            roots.Add(new FanPlacement(Outwards(new DVec3(_wall.X(side, f.Z, y), y, f.Z)), _wall.Normal(side, f.Z, y).Rotate(Turn), f.Size));
        }
        Fans = WithYoung(roots);
        Large = [.. roots.Take(6).Select(f => f.Position.AddScaled(f.Normal, 0.45 * f.Size))];

        var fallen = Fallen();
        var solid = new MeshData();
        (Wall, Frost, var floor) = BuildIce(fallen, solid);
        Solids.Add(new SolidPart(solid.ToBvh(), Surface.Ice));
        Solids.Add(new SolidPart(floor.ToBvh(), Surface.Snow));
        // A plate at every large fan, so that nobody stands in a net.
        Solids.Add(new SolidPart(MakeFans().Boxes(0.9).Build(), Surface.Ice));

        (Vapour, Crystals) = Spray([.. _vents.Select(Outwards)]);
        DVec3 entrance = Outwards(model.Stand("path_0").Pos), below = Outwards(model.Stand("path_2").Pos);
        Scatter(entrance, ((entrance - below) with { Y = 0 }).Normalized());
        BoulderLook = new IceLook
        {
            Old = [0.84, 0.88, 0.92], Fresh = [0.42, 0.68, 0.86], Frost = [0.93, 0.95, 0.97], Stain = [0.90, 0.93, 0.96], Amounts = [0.7, 0.1, 1, 0], Scatter = 0.7, Glint = 1,
            Pit = (Ground(entrance.X, entrance.Z), 0.05),
        };
        Solids.Add(new SolidPart(Boulders.Mesh.ToBvh(), Surface.Ice));

        ClearRocks(0, 0, 26);
        ClearRocks(MiddleX, MiddleZ, 46);
        SetAnchor("landing", OnGround(0, 0));
        SetAnchor("crack", entrance + new DVec3(0, 0.2, 0));
        // Between the first large fans: who stops 7 m before it stands at the beginning of the pulpit.
        SetAnchor("fans", Outwards(new DVec3(_snow.Middle(-2.6), CreviceSnow.Height(-2.6) + 1.6, -2.6)));
    }

    /// <summary>The living fans; the stream of vapour bends them.</summary>
    public EncFan MakeFans() => new(Fans, new DVec3(-0.62, 0.38, 0.62), 11);

    /// <summary>From the axes of the crevice to those of the place.</summary>
    private DVec3 Outwards(DVec3 p) => p.Rotate(Turn) + new DVec3(MiddleX, Base, MiddleZ);

    /// <summary>Height of the terrain at a point of the crevice, in the axes of the place.</summary>
    private double GroundIn(double x, double z) => Ground(MiddleX + x * Cos + z * Sin, MiddleZ - x * Sin + z * Cos);

    /// <summary>Terrain in the axes of the crevice; the pit is bridged from edge to edge.</summary>
    private double Bridged(double x, double z)
    {
        const double edge = 13.2;
        if (Math.Abs(x) >= edge || Math.Abs(z) > 35) return GroundIn(x, z) - Base;
        var t = (x + edge) / (2 * edge);
        return (GroundIn(-edge, z) - Base) * (1 - t) + (GroundIn(edge, z) - Base) * t;
    }

    /// <summary>At every root a grown fan and one or two young ones close to it.</summary>
    private static List<FanPlacement> WithYoung(List<FanPlacement> roots)
    {
        var random = new IceRng(5);
        var fans = new List<FanPlacement>();
        for (var i = 0; i < roots.Count; i++)
        {
            var (p, n, size, _) = roots[i];
            fans.Add(roots[i] with { Variant = i % 2 });
            if (size < 1) continue;
            for (var k = 0; k < 1 + i % 2; k++)
            {
                var aside = new DVec3(-n.Z, 0, n.X).Normalized();
                var at = p.AddScaled(aside, (k == 1 ? -1 : 1) * (0.45 + 0.4 * random.Next())).AddScaled(n, -0.06) + new DVec3(0, 0.9 * (random.Next() - 0.6), 0);
                fans.Add(new FanPlacement(at, n, 0.35 + 0.45 * random.Next()));
            }
        }
        return fans;
    }

    /// <summary>Vapour as cards that rise and fray, and crystals of ice in the stream above.</summary>
    private static (Particles Vapour, Particles Crystals) Spray(DVec3[] vents)
    {
        const int cards = 150, points = 2600;
        var random = new IceRng(77);
        Particles vapour = new(new float[cards * 3], new float[cards * 4]), crystals = new(new float[points * 3], new float[points * 4]);
        for (var i = 0; i < cards; i++)
        {
            for (var k = 0; k < 3; k++) vapour.Random[i * 4 + k] = (float)random.Next();
            vapour.Random[i * 4 + 3] = i % 4;
            Put(vapour.Start, i, vents[i % 4]);
        }
        for (var i = 0; i < points; i++)
        {
            double r = Math.Sqrt(random.Next()) * 2.6, t = random.Next() * 6.283;
            Put(crystals.Start, i, vents[i % 4] + new DVec3(Math.Cos(t) * r, 0, Math.Sin(t) * r));
            for (var k = 0; k < 3; k++) crystals.Random[i * 4 + k] = (float)random.Next();
        }
        return (vapour, crystals);

        static void Put(float[] to, int i, in DVec3 p) => (to[i * 3], to[i * 3 + 1], to[i * 3 + 2]) = ((float)p.X, (float)p.Y, (float)p.Z);
    }

    /// <summary>Blocks along the edge of the crevice, quickly fewer outwards, none in the way.</summary>
    private void Scatter(DVec3 entrance, DVec3 ahead)
    {
        var random = new IceRng(5);
        for (var i = 0; i < 260; i++)
        {
            var z = -470 + 520 * Math.Pow(random.Next(), 0.55);
            var side = random.Next() < 0.5 ? -1 : 1;
            var x = side * ((z < -40 ? 6 : 10.5) + 26 * Math.Pow(random.Next(), 2.6));
            double px = MiddleX + x * Cos + z * Sin, pz = MiddleZ - x * Sin + z * Cos;
            var way = new DVec3(px - entrance.X, 0, pz - entrance.Z);
            double along = way.Dot(ahead), off = Math.Sqrt(Math.Max(0, way.LengthSq - along * along));
            if ((along > -4 && off < 4.5) || MathX.Hypot(px, pz) < 30) continue;
            var size = (0.3 + 3.6 * Math.Pow(random.Next(), 2.8)) * (Math.Abs(x) < 18 ? 1 : 0.6);
            Boulders.Block(px, Ground(px, pz), pz, size, new IceBlock { Sink = 0.36, Tilt = 0.8, Cuts = size > 1 ? 7 : 4, Fresh = 0.25 + 0.5 * random.Next() });
        }
    }
}
