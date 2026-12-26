using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Echolot.Core.World.Sites;
using Echolot.Game.Entities.Ship;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities.Scenery;

/// <summary>
/// Port of src/entities/sites/conamara.ts, the part that draws: camp of the given-up station on Europa. The diving capsule
/// LOT hangs in the derrick above the melted shaft, around it broken rafts of ice. What is calculated is in
/// <see cref="ConamaraPlan"/> and <see cref="ConamaraLife"/>.
/// </summary>
public sealed class Conamara(GameCore game, RenderHost host) : SiteBase(game, host, "conamara")
{
    private const string Camp = "props/lot_camp.glb", Lot = "props/capsule.glb";
    /// <summary>Order of the dome among transparent things.</summary>
    private const int DomeOrder = 9;
    /// <summary>Only the coarse shadow maps show the rafts at the horizon, in m.</summary>
    private const double FarShadows = 100;

    private readonly ConamaraLife _life = new(game);
    private ConamaraPlan? _plan;
    private Node3D? _capsule, _dome, _rope, _left, _right;
    private Glow? _lenses, _screens;
    /// <summary>The further capsules of a crew, and their domes.</summary>
    private readonly List<(Node3D Capsule, Node3D Dome)> _row = [];

    /// <summary>Everything made on the thread.</summary>
    private sealed record Parts(ConamaraPlan Plan, ArrayMesh Rope, ArrayMesh[] Cables, ArrayMesh Near, ArrayMesh Far, ArrayMesh Chips);

    private static Parts Make(HeightField shared, Place place, bool crew)
    {
        using var camp = new GlbFile(Assets.Bytes(Camp));
        using var capsule = new GlbFile(Assets.Bytes(Lot));
        var plan = new ConamaraPlan(place, shared.Fork(), camp, capsule, crew);
        return new Parts(plan, plan.Rope.ToGodot(), [.. plan.Cables.Select(c => c.ToGodot())], Ice(plan.Near), Ice(plan.Far), Ice(plan.Chips));

        static ArrayMesh Ice(IceMesh ice) => ice.Mesh.ToGodot(custom0: ice.Edges);
    }

    /// <summary>Draws every kind of material of this place once, with points of the same make-up.</summary>
    internal static async GameTask Prepare(RenderHost host)
    {
        var camp = await ModelMaterials.Load(Camp);
        var capsule = await ModelMaterials.Load(Lot);
        foreach (var node in camp.FindChildren("collider_*", "", true, false).Concat(capsule.FindChildren("collider_*", "", true, false))) node.Free();
        var rubber = WarmUp.Sample("standard", casts: true);
        await WarmUp.Draw(host, camp, capsule, rubber, WarmUp.Sample("site_ice", custom: 1, uvs: false, casts: true));
        Assets.Release(Camp);
        Assets.Release(Lot);
    }

    protected override async GameTask Build(Terrain terrain)
    {
        // Loading of the files starts now and goes on beside the calculation.
        var camp = Model(Camp);
        var capsule = Model(Lot);
        var crew = g.Crew is not null;
        var parts = await Assets.Run(() => Make(terrain.Tree.Field, Place, crew));
        Adopt(parts.Plan);
        // One piece per frame: every new material costs the engine time.
        AddStation(await camp, await capsule, parts);
        await Assets.NextFrame();
        // Meanwhile somewhere else: the loader takes everything down again.
        if (g.Terrain != terrain) return;
        var ice = IceMaterial(terrain, ConamaraPlan.Look);
        AddIce("Rafts", parts.Near, ice);
        AddIce("FarRafts", parts.Far, ice, beyond: FarShadows);
        AddIce("Chips", parts.Chips, ice, casts: false);
        _plan = parts.Plan;
        _life.Start();
    }

    private void AddStation(Node3D camp, Node3D capsule, Parts parts)
    {
        var plan = parts.Plan;
        var rig = new Node3D { Name = "Derrick", Transform = At(plan.Rig.Pos, plan.Rig.Turn) };
        Root.AddChild(rig);
        Take(camp, "derrick", rig);
        _left = Take(camp, "gate_l", rig);
        _right = Take(camp, "gate_r", rig);
        var orange = Own(ModelMaterials.Plain(0x8a3b0c, 0, 0.6));
        _rope = new MeshInstance3D { Name = "Rope", Mesh = Own(parts.Rope), MaterialOverride = orange, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
        rig.AddChild(_rope);
        AddCapsule(capsule, rig);
        for (var i = 0; i < plan.Row.Count; i++) AddAnother(capsule, plan.Row[i], i + 1);

        var used = new HashSet<string>();
        foreach (var thing in plan.Things)
        {
            // Of the first crate there are two.
            var source = Part(camp, thing.Node);
            var node = (Node3D)source.Duplicate();
            node.Name = used.Add(thing.Node) ? thing.Node : thing.Node + "_2";
            node.Transform = At(thing.Pos, thing.Turn);
            Root.AddChild(node);
        }
        camp.Free();

        var dark = Own(ModelMaterials.Plain(0x14151a, 0, 0.6));
        for (var i = 0; i < parts.Cables.Length; i++) Add("Cable" + i, parts.Cables[i]).MaterialOverride = i < 2 ? dark : orange;
    }

    private void AddCapsule(Node3D capsule, Node3D rig)
    {
        var (pos, turn) = ConamaraPlan.CapsuleInRig;
        capsule.Transform = At(pos, turn);
        rig.AddChild(capsule);
        Part(capsule, "collider_capsule").Free();
        // The dome turns around a hinge at its top.
        var dome = new Node3D { Name = "Dome", Position = ConamaraPlan.Hinge.ToGodot() };
        capsule.AddChild(dome);
        ShaderMaterial? acrylic = null;
        foreach (var name in (string[])["acrylic", "acrylic_in"])
        {
            var pane = (MeshInstance3D)Take(capsule, name, dome);
            pane.Position -= dome.Position;
            pane.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            acrylic ??= Copy(pane);
            acrylic.RenderPriority = DomeOrder;
            pane.MaterialOverride = acrylic;
        }
        _capsule = capsule;
        _dome = dome;
        _lenses = Lit(capsule, "lamp_lenses", new Vector3(1, 0.93f, 0.82f));
        _screens = Lit(capsule, "cabin_screens", new Vector3(0.35f, 0.75f, 0.8f));
    }

    /// <summary>A further capsule: same materials, so its lights go on together with the first ones.</summary>
    private void AddAnother(Node3D first, CapsuleStand stand, int no)
    {
        // Node by node: made anew from its file, the model would lose the dome and the materials.
        var copy = (Node3D)first.Duplicate(0);
        copy.Name = "Capsule_" + no;
        copy.Transform = At(stand.Pos, stand.Turn);
        Root.AddChild(copy);
        _row.Add((copy, Part(copy, "Dome")));
    }

    private Glow Lit(Node3D capsule, string node, Vector3 color)
    {
        var mesh = (MeshInstance3D)Part(capsule, node);
        var own = Copy(mesh);
        mesh.MaterialOverride = own;
        return new Glow(own, color);
    }

    private ShaderMaterial Copy(MeshInstance3D node) => Own((ShaderMaterial)node.GetActiveMaterial(0).Duplicate());

    private static Transform3D At(in DVec3 pos, in DQuat turn) => new(turn.ToGodotBasis(), pos.ToGodot());

    private static Node3D Part(Node3D model, string name) => model.FindChild(name, true, false) as Node3D ?? throw new InvalidDataException($"{model.Name} lacks {name}");

    /// <summary>Moves a part of a model to another node; its place there is the one it had in the model.</summary>
    private static Node3D Take(Node3D model, string name, Node3D to)
    {
        var part = Part(model, name);
        part.GetParent().RemoveChild(part);
        part.Owner = null;
        to.AddChild(part);
        return part;
    }

    public override void Clear()
    {
        _plan = null;
        _capsule = _dome = _rope = _left = _right = null;
        _lenses = _screens = null;
        _row.Clear();
        base.Clear();
    }

    /// <summary>
    /// openCapsule(): the dome opens, the light goes on. capsuleGone(on): only the rope is left in the shaft. For a crew:
    /// spare(n) further capsules beside the derrick, shut(i) closes a dome, seat(i) is the place inside.
    /// </summary>
    public override object? Call(string api, params object?[] args)
    {
        switch (api)
        {
            case "openCapsule":
                _life.OpenCapsule();
                break;
            case "capsuleGone":
                _life.SetGone(args is not [false, ..]);
                Apply();
                break;
            case "spare":
                _life.Spare(args is [int n, ..] ? n : 0);
                Apply();
                break;
            case "shut":
                if (args is [int shut, ..]) _life.Shut(shut);
                break;
            case "seat":
                return Ready && args is [int seat, ..] ? _plan?.Seat(seat) : null;
        }
        return null;
    }

    protected override void Apply()
    {
        if (_plan is null) return;
        _capsule!.Visible = !_life.Gone;
        _rope!.Visible = _life.Gone;
        Place(_left!, -_life.Gate);
        Place(_right!, _life.Gate);
        SetSolid(_plan.Capsule, !_life.Gone);
        for (var i = 0; i < _row.Count; i++)
        {
            var on = _life.Stands(i + 1);
            _row[i].Capsule.Visible = on;
            SetSolid(_plan.Row[i].Solid, on);
        }

        static void Place(Node3D gate, double x) => gate.Position = gate.Position with { X = (float)x };
    }

    public override void Update(double dt)
    {
        _life.Update(dt);
        _dome!.Rotation = new Vector3((float)_life.Dome, 0, 0);
        for (var i = 0; i < _row.Count; i++) _row[i].Dome.Rotation = new Vector3((float)_life.Domes[i + 1], 0, 0);
        _lenses!.Set(_life.Lenses);
        _screens!.Set(_life.Screens);
    }
}
