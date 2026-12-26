using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.World.Sites;

/// <summary>A node of a model that stands somewhere in the axes of a place.</summary>
public readonly record struct Thing(string Node, DVec3 Pos, DQuat Turn);

/// <summary>One of the further capsules on the ice, with what it is made of as an obstacle.</summary>
public sealed record CapsuleStand(DVec3 Pos, DQuat Turn, SolidPart Solid);

/// <summary>
/// Port of the calculating part of src/entities/sites/conamara.ts: the camp of the given-up station in Conamara Chaos on
/// Europa. The diving capsule LOT hangs in the derrick above the melted shaft; around it lie broken rafts of ice.
/// </summary>
public sealed partial class ConamaraPlan : SitePlan
{
    /// <summary>Middle of the shaft.</summary>
    private const double ShaftX = -58, ShaftZ = 1;
    /// <summary>The front of the derrick looks to the east, towards the landing place.</summary>
    private static readonly DQuat Front = DQuat.FromAxisAngle(DVec3.UnitY, Math.PI / 2);
    /// <summary>Hinge of the dome in the axes of the capsule.</summary>
    public static readonly DVec3 Hinge = new(0, 0.95, -0.24);

    /// <summary>The broken ice.</summary>
    public static readonly IceLook Look = new()
    {
        Old = [0.56, 0.61, 0.66], Fresh = [0.33, 0.50, 0.64], Frost = [0.64, 0.67, 0.70], Stain = [0.30, 0.165, 0.10], Amounts = [0.35, 0.6, 0.9, 0.12], Glint = 1,
    };

    /// <summary>The derrick.</summary>
    public (DVec3 Pos, DQuat Turn) Rig { get; }
    /// <summary>The capsule in the axes of the derrick; its front faces the walkway.</summary>
    public static (DVec3 Pos, DQuat Turn) CapsuleInRig => (new DVec3(0, 1.66, 0), DQuat.FromAxisAngle(DVec3.UnitY, Math.PI));
    /// <summary>What the capsule is made of as an obstacle; it is always the last of Solids.</summary>
    public SolidPart Capsule { get; }
    /// <summary>
    /// For a crew: Johanna ordered more capsules than she needed (docs/CREW.md 6.2). They stand in a row on the ice, the domes
    /// towards the way.
    /// </summary>
    public IReadOnlyList<CapsuleStand> Row { get; } = [];
    /// <summary>The station and small parts around it.</summary>
    public List<Thing> Things { get; } = [];
    /// <summary>From the derrick into the shaft, in the axes of the derrick; only to be seen without the capsule.</summary>
    public MeshData Rope { get; }
    /// <summary>Two dark ones and an orange one that ends nowhere.</summary>
    public MeshData[] Cables { get; }
    public IceMesh Near { get; } = new(11);
    public IceMesh Far { get; } = new(23);
    /// <summary>Splinters: they cast no shadow and nobody bumps into them.</summary>
    public IceMesh Chips { get; } = new(37);

    /// <param name="place">Its entry in places.json.</param>
    /// <param name="field">Only for this plan: no other thread may use it.</param>
    /// <param name="camp">props/lot_camp.glb</param>
    /// <param name="capsule">props/capsule.glb</param>
    /// <param name="crew">With capsules for the others.</param>
    public ConamaraPlan(Place place, HeightField field, GlbFile camp, GlbFile capsule, bool crew = false) : base(place, field)
    {
        // The feet stand on the mean height of the ground, pressed into the ice: so the walkway stays low enough to step on.
        var y = 0.0;
        for (var i = 0; i < 8; i++)
        {
            var a = i * 0.785 + 0.39;
            y += Ground(ShaftX + Math.Cos(a) * 4, ShaftZ + Math.Sin(a) * 4) / 8;
        }
        y -= 0.2;
        Rig = (new DVec3(ShaftX, y, ShaftZ), Front);
        Solid(camp, "collider_derrick", Rig.Pos, Front);
        var hull = capsule.Mesh("collider_capsule");
        var (pos, turn) = Hanging;
        Capsule = new SolidPart(hull.Placed(pos, turn, DVec3.One).ToBvh(), Surface.Metal);
        // An invisible barrier around the opening of the shaft, also beside the capsule: nobody falls down 16 m.
        Solids.Add(new SolidPart(new MeshParts().Box(new DVec3(ShaftX, y - 0.1, ShaftZ), 3.4, 3.8, 3.4).BuildAlone(), Surface.Metal));
        Rope = new SmoothCurve([new DVec3(0, 3.1, 0), new DVec3(0, -2, 0), new DVec3(0, -15, 0)]).Tube(6, 0.013, 6);

        Station(camp);
        Cables =
        [
            CableOn([(-88, -33), (-85, -30), (-81.5, -30.4), (-78, -26), (-75.4, -22.6), (-74.6, -20.4)], 0.02),
            CableOn([(-71.2, -18.6), (-69.6, -15), (-70.3, -10.5), (-67.6, -7), (-66.2, -3), (-63.4, 0.5), (-61.8, 1)], 0.017),
            CableOn([(-63.6, -6.6), (-62.2, -9.4), (-58.6, -10.2), (-56.9, -13.8), (-52, -15), (-47.5, -13.2), (-44, -16.6)], 0.014),
        ];
        BreakIce();
        Solids.Add(new SolidPart(Near.Mesh.ToBvh(), Surface.Ice));
        Solids.Add(new SolidPart(Far.Mesh.ToBvh(), Surface.Ice));
        if (crew) Row = Others(hull);
        Solids.Add(Capsule);

        foreach (var r in Rafts) ClearRocks(r.East, -r.North, Math.Max(r.HalfX, r.HalfZ) * 0.9);
        ClearRocks(0, 0, 28);
        ClearRocks(ShaftX, ShaftZ, 9);
        ClearRocks(-73, -20, 5);
        ClearRocks(-30, 0, 6);
        SetAnchor("landing", OnGround(0, 0));
        SetAnchor("capsule", new DVec3(ShaftX + 2.28, y + 0.4, ShaftZ));
        SetAnchor("crack", OnGround(-57, -16));
        SetAnchor("dicht_0", new DVec3(ShaftX + 0.4, y + 2.5, ShaftZ));
    }

    /// <summary>The capsule in the derrick, in the axes of the place.</summary>
    private (DVec3 Pos, DQuat Turn) Hanging => (Rig.Pos + CapsuleInRig.Pos.Rotate(Front), Front * CapsuleInRig.Turn);

    /// <summary>The further capsules, with the anchors capsule_1… (in front of them) and dicht_1… (the ring of the seal).</summary>
    private List<CapsuleStand> Others(MeshData hull)
    {
        var row = new List<CapsuleStand>();
        foreach (var (x, z, angle) in ((double, double, double)[])[(-53.6, 5.6, -0.2), (-49.4, 6.3, 0.08), (-45.2, 5.7, 0.24)])
        {
            var no = row.Count + 1;
            var pos = OnGround(x, z, 1.24);
            var turn = DQuat.FromAxisAngle(DVec3.UnitY, angle);
            var solid = new SolidPart(hull.Placed(pos, turn, DVec3.One).ToBvh(), Surface.Metal);
            Solids.Add(solid);
            row.Add(new CapsuleStand(pos, turn, solid));
            ClearRocks(x, z, 2.4);
            var (aheadX, aheadZ) = (-Math.Sin(angle), -Math.Cos(angle));
            SetAnchor("capsule_" + no, OnGround(x + aheadX * 2.2, z + aheadZ * 2.2, 0.4));
            SetAnchor("dicht_" + no, new DVec3(x + aheadX * 0.3, pos.Y + 0.9, z + aheadZ * 0.3));
        }
        return row;
    }

    /// <summary>seat(i): place in capsule i, 0 = the one in the derrick; null = there is no such capsule.</summary>
    public CapsuleSeat? Seat(int i)
    {
        if (i < 0 || i > Row.Count) return null;
        var (pos, turn) = i == 0 ? Hanging : (Row[i - 1].Pos, Row[i - 1].Turn);
        return new CapsuleSeat(ToWorld(pos), ToWorld(pos + new DVec3(0, 0, -1).Rotate(turn)));
    }

    private void Solid(GlbFile model, string node, in DVec3 pos, in DQuat turn) =>
        Solids.Add(new SolidPart(model.Mesh(node).Placed(pos, turn, DVec3.One).ToBvh(), Surface.Metal));

    private void Station(GlbFile camp)
    {
        var shelter = Put("shelter", -73, -20, -0.55, 0.3, -0.12, aside: 0.035);
        Solid(camp, "collider_shelter", shelter.Pos, shelter.Turn);
        Thing[] small =
        [
            Put("crate_a", -50.6, -6.2, 0.35), Put("crate_b", -52.4, -8.1, 1.1), Put("reel", -64.2, -6.4, 0.6, above: -0.03), Put("rtg", -88, -33, 0.4, above: -0.03),
            Put("dish", -65.5, -26.5, 2.2, above: 0.52, ahead: 1.15, aside: 0.3),
        ];
        // A second crate has tipped over.
        var (pos, turn) = Stand(-66.6, -13.4, 1.9, 0.8, -0.02);
        var fallen = new Thing("crate_a", pos + new DVec3(0, 0.44, 0), turn * DQuat.FromAxisAngle(DVec3.UnitZ, 1.45));
        Things.Add(fallen);
        foreach (var thing in small)
            if (thing.Node != "dish") Box(camp.Mesh(thing.Node), thing);
        Box(camp.Mesh(fallen.Node), fallen);
    }

    private Thing Put(string node, double x, double z, double turn, double lean = 0.8, double above = 0, double ahead = 0, double aside = 0)
    {
        var (pos, stands) = Stand(x, z, turn, lean, above, 1);
        var thing = new Thing(node, pos, stands * DQuat.FromAxisAngle(DVec3.UnitX, ahead) * DQuat.FromAxisAngle(DVec3.UnitZ, aside));
        Things.Add(thing);
        return thing;
    }

    /// <summary>The box around a small part is its obstacle.</summary>
    private void Box(MeshData mesh, in Thing thing)
    {
        DVec3 min = mesh.Position(0), max = min;
        for (var i = 1; i < mesh.Points; i++)
        {
            min = min.Min(mesh.Position(i));
            max = max.Max(mesh.Position(i));
        }
        var size = max - min;
        Solids.Add(new SolidPart(new MeshParts().Box((min + max) / 2, size.X, size.Y, size.Z, thing.Pos, thing.Turn, 1).BuildAlone(), Surface.Metal));
    }

    /// <summary>A cable that lies on the ice.</summary>
    private MeshData CableOn(ReadOnlySpan<(double X, double Z)> points, double radius)
    {
        var knots = new DVec3[points.Length];
        for (var i = 0; i < knots.Length; i++) knots[i] = new DVec3(points[i].X, 0, points[i].Z);
        var way = new SmoothCurve(knots);
        var count = (int)MathX.Round(way.Length / 0.35);
        var laid = new DVec3[count + 1];
        for (var i = 0; i <= count; i++)
        {
            var p = way.Point((double)i / count);
            var x = p.X + 0.05 * Math.Sin(i * 0.9);
            laid[i] = OnGround(x, p.Z, radius * 0.7);
        }
        return new SmoothCurve(laid).Tube(count * 2, radius, 6);
    }
}
