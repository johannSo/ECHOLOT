using System.Runtime.InteropServices;
using Echolot.Core.Creatures;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Echolot.Core.World.Sites;
using Echolot.Game.Render;
using Echolot.Game.Render.Creatures;
using Godot;

namespace Echolot.Game.Entities.Scenery;

/// <summary>
/// Port of src/entities/sites/damascus.ts, the part that draws: a crevice in the ice of Enceladus with the colony of net
/// fans at its walls, vapour out of the vents and glittering crystals in it. What is calculated is in
/// <see cref="DamascusPlan"/> and <see cref="DamascusLife"/>.
/// </summary>
public sealed class Damascus(GameCore game, RenderHost host) : SiteBase(game, host, "damascus")
{
    private const string Crevice = "props/enc_crevice.glb";
    /// <summary>Order among transparent things; the nets of the fans come first.</summary>
    private const int VapourOrder = 12, CrystalOrder = 13;
    private static readonly StringName Light = "uLum", Glow = "uPu";

    private readonly DamascusLife _life = new(game);
    /// <summary>Everything lit by what seeps in from above and by the colony: walls, frost, vapour, crystals.</summary>
    private readonly List<Rid> _lit = [];
    private DamascusPlan? _plan;
    private EncFan? _fans;
    private EncFanView? _view;

    /// <summary>Everything made on the thread.</summary>
    private sealed record Parts(DamascusPlan Plan, ArrayMesh Wall, ArrayMesh Frost, ArrayMesh[] Snow, ArrayMesh Boulders, ArrayMesh Crystals, EncFan Fans);

    private static Parts Make(HeightField shared, Place place)
    {
        using var model = new GlbFile(Assets.Bytes(Crevice));
        var plan = new DamascusPlan(place, shared.Fork(), model);
        return new Parts(plan, Ice(plan.Wall), Ice(plan.Frost), [.. plan.Snow.Select(p => p.Mesh.ToGodot(custom0: p.Grain, custom1: p.Look))], plan.Boulders.Mesh.ToGodot(custom0: plan.Boulders.Edges),
            FarMesh.Points(plan.Crystals.Start, plan.Crystals.Random), plan.MakeFans());

        static ArrayMesh Ice(CreviceMesh made)
        {
            made.Mesh.Uvs.Clear();
            made.Mesh.Uvs.AddRange(made.Look);   // the shader reads shade and frost there
            return made.Mesh.ToGodot();
        }
    }

    /// <summary>Draws every kind of material of this place once, with points of the same make-up.</summary>
    internal static async GameTask Prepare(RenderHost host)
    {
        // The real meshes of the fans: what their points carry comes from the model.
        var parts = await EncFanView.Load();
        using var fans = new EncFan([new FanPlacement(default, DVec3.UnitZ, 1, 0), new FanPlacement(default, DVec3.UnitZ, 1, 1)], DVec3.UnitY, 1);
        using var view = new EncFanView(fans, parts);
        Node3D[] some =
        [
            WarmUp.Sample("site_crevice"), WarmUp.Sample("site_crevice_frost"), WarmUp.Sample("site_cliff_edge", custom: 2), WarmUp.Sample("site_cliff_edge_low", custom: 2),
            WarmUp.Sample("site_ice", custom: 1, uvs: false), WarmUp.Sample("crevice_vapour", uvs: false, normals: false, many: true),
            WarmUp.Sample("crevice_crystals", custom: 1, uvs: false, points: true), .. view.Samples(),
        ];
        await WarmUp.Draw(host, some);
        await Assets.NextFrame();   // the samples are gone before their meshes are
    }

    protected override async GameTask Build(Terrain terrain)
    {
        // Loading of the files starts now and goes on beside the calculation.
        var fans = EncFanView.Load();
        var parts = await Assets.Run(() => Make(terrain.Tree.Field, Place));
        // Meanwhile somewhere else: the loader takes everything down again.
        if (g.Terrain != terrain) return;
        Adopt(parts.Plan);
        _fans = Own(parts.Fans);
        AddCrevice(terrain, parts);
        await Assets.NextFrame();
        AddVapour(parts);
        _view = Own(new EncFanView(parts.Fans, await fans));
        Root.AddChild(_view.Node);
        await Assets.NextFrame();
        if (g.Terrain != terrain) return;
        AddIce("Boulders", parts.Boulders, IceMaterial(terrain, parts.Plan.BoulderLook), casts: false);
        _plan = parts.Plan;
    }

    private void AddCrevice(Terrain terrain, Parts parts)
    {
        var plan = parts.Plan;
        foreach (var (name, mesh, shader) in ((string, ArrayMesh, string)[])[("Wall", parts.Wall, "site_crevice"), ("Frost", parts.Frost, "site_crevice_frost")])
        {
            var material = GrainMaterial(terrain, shader);
            Lit(material, plan);
            material.SetShaderParameter("uAx", DamascusPlan.Axis.ToGodot());
            Add(name, mesh, casts: false).MaterialOverride = material;
        }
        var snow = terrain.Materials.MakeCliff(plan.Snow[0].Face, Quat.ToGodotBasis(), new CliffLook(DamascusPlan.SnowTint.ToGodot()), edge: true);
        Own(new Undo(() => terrain.Materials.Drop(snow)));
        for (var i = 0; i < parts.Snow.Length; i++) Add("Snow" + i, parts.Snow[i], casts: false).MaterialOverride = snow;
    }

    private void AddVapour(Parts parts)
    {
        var plan = parts.Plan;
        var cards = plan.Vapour;
        var vapour = new ShaderMaterial { Shader = ModelMaterials.Shader("crevice_vapour"), RenderPriority = VapourOrder };
        Lit(vapour, plan);
        var rows = Own(new RowInstances("Vapour", Own(RowInstances.Quad(1)), vapour, cards.Count));
        for (var i = 0; i < cards.Count; i++)
        {
            var row = rows.Rows.Row(i);
            cards.Start.AsSpan(i * 3, 3).CopyTo(row);
            cards.Random.AsSpan(i * 4, 4).CopyTo(row[4..]);
        }
        rows.Rows.Upload();
        rows.Count = cards.Count;
        Root.AddChild(rows.Node);

        var crystals = Own(new ShaderMaterial { Shader = ModelMaterials.Shader("crevice_crystals"), RenderPriority = CrystalOrder });
        Lit(crystals, plan);
        var points = FarMesh.Create("Crystals", Own(parts.Crystals), crystals);
        points.Visible = true;
        Root.AddChild(points);
    }

    private void Lit(ShaderMaterial material, DamascusPlan plan)
    {
        material.SetShaderParameter("uBase", (float)plan.Base);
        material.SetShaderParameter("uCol0", plan.Colony.ToGodot());
        _lit.Add(material.GetRid());
    }

    public override void Clear()
    {
        _lit.Clear();
        _plan = null;
        _fans = null;
        _view = null;
        base.Clear();
    }

    /// <summary>
    /// pulse(voices): the colony clearly beats with so many voices, 0 = rest. fan(i): true position of the middle of the
    /// i-th large fan, counted from the pulpit, or null.
    /// </summary>
    public override object? Call(string api, params object?[] args)
    {
        switch (api)
        {
            case "pulse":
                _life.Pulse(args.Length > 0 ? System.Convert.ToDouble(args[0]) : 2);
                break;
            case "fan":
                var i = System.Convert.ToInt32(args[0]);
                return _plan is { } plan && i >= 0 && i < plan.Large.Length ? plan.ToWorld(plan.Large[i]) : null;
        }
        return null;
    }

    protected override void Apply() { }

    public override void Late(double dt)
    {
        _life.Late(dt, _plan!, _fans!);
        foreach (var material in CollectionsMarshal.AsSpan(_lit))
        {
            RenderingServer.MaterialSetParam(material, Light, (float)_life.Light);
            RenderingServer.MaterialSetParam(material, Glow, (float)_life.Glow);
        }
        _view!.Node.Visible = _life.FansVisible;
        if (_life.FansVisible) _view.Update();
    }
}
