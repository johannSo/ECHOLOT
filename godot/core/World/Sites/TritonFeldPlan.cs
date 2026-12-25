using Echolot.Core.Creatures;
using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.World.Sites;

/// <summary>
/// Port of the calculating part of src/entities/sites/triton_feld.ts: the field of clear ice on Triton, a lake of clear
/// nitrogen ice (a circle of 2.1 km in the northwest; its basin is in places.json), below it the choir of light.
/// </summary>
/// <remarks>
/// One lands in the east at the shore. The way onto the ice leads straight to Neptune and its reflection; the story stops
/// the player 9 m before the anchor "klareis" and makes them look down.
/// </remarks>
public sealed partial class TritonFeldPlan : SitePlan
{
    private const double LakeX = -1124, LakeZ = -1749, LakeRadius = 2072, Level = -0.4;
    private const double ChoirX = -92, ChoirZ = -50, LandX = 105, LandZ = -30, IceX = -32, IceZ = -40, KnockerX = -40, KnockerZ = -51;
    /// <summary>Radius of the field of rosettes, and how far the glow goes on, in m.</summary>
    public const double ChoirRadius = 125, Horizon = 2400;

    /// <summary>The blocks of ice at the shore.</summary>
    public static readonly IceLook BlockLook = new()
    {
        Old = [0.46, 0.52, 0.56], Fresh = [0.34, 0.52, 0.60], Frost = [0.80, 0.74, 0.70], Stain = [0.62, 0.50, 0.45], Amounts = [0.25, 0.15, 0.6, 0], Glint = 0.8, Scatter = 1.0,
        Edge = 0.5,
    };

    /// <summary>uOff: middle of the choir in the axes of the place; the shader of the ice counts from there.</summary>
    public DVec3 Offset { get; }
    /// <summary>uLake: middle of the lake seen from there, and its radius.</summary>
    public static DVec3 Lake => new(LakeX - ChoirX, LakeZ - ChoirZ, LakeRadius);
    /// <summary>Surface of the clear ice.</summary>
    public MeshData Ice { get; }
    public IceMesh Blocks { get; } = new(7);
    /// <summary>uBl: blocks on the ice with a wreath of frost: x, z seen from the choir, size.</summary>
    public DVec3[] BlocksOnIce { get; }
    public DVec3 KnockerPos { get; }
    public DQuat KnockerTurn { get; } = DQuat.FromAxisAngle(DVec3.UnitY, -0.35);
    /// <summary>Where the knocker stands, seen from the choir.</summary>
    public static (double X, double Z) KnockerAt => (KnockerX - ChoirX, KnockerZ - ChoirZ);

    /// <param name="place">Its entry in places.json.</param>
    /// <param name="field">Only for this plan: no other thread may use it.</param>
    /// <param name="knocker">props/knocker.glb</param>
    /// <param name="neptune">Where Neptune is, in the axes of Triton: the colonies lie on the way towards it.</param>
    public TritonFeldPlan(Place place, HeightField field, GlbFile knocker, in DVec3 neptune) : base(place, field)
    {
        Spots = Compose(((neptune - Origin).Rotate(Quat.Inverse()) with { Y = 0 }).Normalized());
        Offset = new DVec3(ChoirX, IceLevel(ChoirX, ChoirZ), ChoirZ);

        Ice = Surface();
        Solids.Add(new SolidPart(Ice.ToBvh(), Game.Surface.Ice));

        KnockerPos = new DVec3(KnockerX, IceLevel(KnockerX, KnockerZ), KnockerZ);
        var solid = knocker.Stand("collider_knocker");
        Solids.Add(new SolidPart(knocker.Mesh("collider_knocker").Placed(solid.Pos.Rotate(KnockerTurn) + KnockerPos, KnockerTurn * solid.Turn, DVec3.One).ToBvh(), Game.Surface.Metal));

        var foot = new List<DVec3>();
        Shore(foot);
        BlocksOnIce = [.. foot.Where(b => MathX.Hypot(b.X - LakeX, b.Y - LakeZ) < LakeRadius + 4).TakeLast(12).Select(b => new DVec3(b.X - ChoirX, b.Y - ChoirZ, b.Z))];
        Solids.Add(new SolidPart(Blocks.Mesh.ToBvh(), Game.Surface.Ice));

        ClearRocks(LandX, LandZ, 28);
        ClearRocks(LakeX, LakeZ, LakeRadius);
        SetAnchor("landing", OnGround(LandX, LandZ));
        SetAnchor("klareis", new DVec3(IceX, IceLevel(IceX, IceZ) + 0.1, IceZ));
        SetAnchor("klopfer", new DVec3(KnockerX, IceLevel(KnockerX, KnockerZ) + 1, KnockerZ));
        SetAnchor("geyser", OnGround(400, -300));
    }

    /// <summary>The living choir; its object stands at <see cref="Offset"/>.</summary>
    public TriChoir MakeChoir() => new(new TriChoirOptions { Spots = Spots, Radius = ChoirRadius, Horizon = Horizon, Intensity = 1, Seed = 19, WaveSpeed = 45 })
    {
        FrostFrom = 0.66, Clear = Clearing,
    };

    /// <summary>Port of level: the surface of the ice follows the sphere.</summary>
    private double IceLevel(double x, double z) => Level - (x * x + z * z) / (2 * BodyRadius);

    /// <summary>A net of rings around the part one walks on, coarser outwards, up to 80 m beyond the shore.</summary>
    private MeshData Surface()
    {
        const int rings = 46, around = 96;
        var mesh = new MeshData();
        mesh.AddPoint(new DVec3(KnockerX, IceLevel(KnockerX, KnockerZ), KnockerZ));
        for (var i = 1; i <= rings; i++)
        {
            var share = (double)i / rings;
            var r = 4 * share + 4500 * Math.Pow(share, 3.2);
            for (var a = 0; a < around; a++)
            {
                var t = (double)a / around * 6.28318;
                double x = KnockerX + Math.Cos(t) * r, z = KnockerZ + Math.Sin(t) * r;
                double dx = x - LakeX, dz = z - LakeZ, d = MathX.Hypot(dx, dz);
                const double most = LakeRadius + 80;
                if (d > most)
                {
                    x = LakeX + dx / d * most;
                    z = LakeZ + dz / d * most;
                }
                mesh.AddPoint(new DVec3(x, IceLevel(x, z), z));
            }
        }
        for (var a = 0; a < around; a++) mesh.Indices.AddRange([0, 1 + (a + 1) % around, 1 + a]);
        for (var i = 0; i < rings - 1; i++)
        {
            for (var a = 0; a < around; a++)
            {
                int p = 1 + i * around + a, q = 1 + i * around + (a + 1) % around;
                mesh.Indices.AddRange([p, q, p + around, q, q + around, p + around]);
            }
        }
        return mesh;
    }

    /// <summary>Floes pushed up at the shore, blocks, single lumps frozen in. "foot" gets the blocks with a wreath of frost: x, z, size.</summary>
    private void Shore(List<DVec3> foot)
    {
        var random = Blocks.Rng;
        var middle = Math.Atan2(-35 - LakeZ, 40 - LakeX);
        for (var i = 0; i < 150; i++)
        {
            var near = i < 90;
            var a = middle + (random.Next() - 0.5) * (near ? 0.13 : 0.5);
            var nest = Math.Sin(a * 310) + Math.Sin(a * 127);
            if (nest < -0.2 && random.Next() < 0.8) continue;
            var q = LakeRadius - 7 + random.Next() * random.Next() * 20;
            double x = LakeX + Math.Cos(a) * q, z = LakeZ + Math.Sin(a) * q;
            if (OnTheWay(x, z) || MathX.Hypot(x - KnockerX, z - KnockerZ) < 9) continue;
            var size = 0.35 + (near ? 2.6 : 5) * Math.Pow(random.Next(), 2.8);
            var box = new DVec3(1, 0.16 + 0.2 * random.Next(), 0.55 + 0.4 * random.Next());
            Blocks.Block(x, Foot(x, z), z, size, new IceBlock { Box = box, Tilt = 0.8, Sink = 0.35, Fresh = 0.3 + 0.6 * random.Next(), Cuts = 4 });
        }
        foreach (var (x, z, size) in ((double, double, double)[])[(-34, 26, 3.4), (-37, 22.5, 1.5), (58, 14, 3.6), (62.5, 9.6, 1.8), (53, 11.5, 0.9), (105, 60, 5.5), (-88, 74, 4.2),
            (31, 128, 3.2), (-20, 140, 1.7), (71, -118, 2.6)])
        {
            Blocks.Block(x, Foot(x, z), z, size, new IceBlock { Sink = 0.4, Cuts = 10, Fresh = 0.75 });
            foot.Add(new DVec3(x, z, size));
        }
        // A low group behind the knocker: plates lifted by the frost, with splinters.
        for (var i = 0; i < 7; i++)
        {
            double x = -54 + (random.Next() - 0.5) * 8, z = -65 + (random.Next() - 0.5) * 7, size = 0.7 + 1.1 * random.Next();
            var box = new DVec3(1, 0.14 + 0.12 * random.Next(), 0.6 + 0.3 * random.Next());
            Blocks.Block(x, Foot(x, z), z, size, new IceBlock { Box = box, Tilt = 0.5, Sink = 0.35, Fresh = 0.7, Cuts = 5 });
            foot.Add(new DVec3(x, z, size));
        }
        for (var i = 0; i < 16; i++)
        {
            double x = -54 + (random.Next() - 0.5) * 13, z = -65 + (random.Next() - 0.5) * 11;
            Blocks.Block(x, Foot(x, z), z, 0.12 + 0.2 * random.Next(), new IceBlock { Sink = 0.3, Cuts = 4, Fresh = 0.6 });
        }
        for (var i = 0; i < 46; i++)
        {
            double a = random.Next() * 6.28, q = 24 + 190 * random.Next(), x = 80 + Math.Cos(a) * q, z = -5 + Math.Sin(a) * q;
            if (MathX.Hypot(x - LakeX, z - LakeZ) < LakeRadius + 5 || OnTheWay(x, z)) continue;
            Blocks.Block(x, Ground(x, z), z, 0.25 + 1.4 * Math.Pow(random.Next(), 4), new IceBlock { Sink = 0.35, Cuts = 5 });
        }

        double Foot(double x, double z) => Math.Max(Ground(x, z), IceLevel(x, z) - 0.05);

        static bool OnTheWay(double x, double z) => (x > IceX - 14 && x < LandX && Math.Abs(z + 36) < 9) || MathX.Hypot(x - LandX, z - LandZ) < 27;
    }
}
