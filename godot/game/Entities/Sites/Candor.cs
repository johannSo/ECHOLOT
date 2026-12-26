using Echolot.Core.Creatures;
using Echolot.Core.Game;
using Echolot.Core.World;
using Echolot.Core.World.Sites;
using Echolot.Game.Render;
using Echolot.Game.Render.Creatures;
using Godot;
using RockMesh = Echolot.Core.World.Sites.RockMesh;

namespace Echolot.Game.Entities.Scenery;

/// <summary>
/// Port of src/entities/sites/candor.ts, the part that draws: overhang in the head of a step of the ground, sand and fallen
/// blocks around it, and the rust veil on its back wall. What is calculated is in <see cref="CandorPlan"/> and <see cref="CandorLife"/>.
/// </summary>
public sealed class Candor(GameCore game, RenderHost host) : SiteBase(game, host, "candor")
{
    private const string Overhang = "props/mars_overhang.glb", Blocks = "props/rocks_mars.glb", Light = "sites/candor_occ.bin";

    private readonly CandorLife _life = new(game);
    private CandorPlan? _plan;
    private MarsMat? _mat;
    private MarsMatView? _view;

    public override double Indoor => _life.Indoor;

    /// <summary>Everything made on the thread.</summary>
    private sealed record Parts(CandorPlan Plan, ArrayMesh[] Rock, ArrayMesh[] Scree, ArrayMesh[] Sand, ArrayMesh[] Rubble, ImageTexture3D Sky, ImageTexture3D Ground, MarsMat Mat, MarsMatView.Parts MatParts);

    private static Parts Make(HeightField shared, Place place)
    {
        using var model = new GlbFile(Assets.Bytes(Overhang));
        using var rocks = new GlbFile(Assets.Bytes(Blocks));
        var plan = new CandorPlan(place, shared.Fork(), model, rocks, Assets.Bytes(Light));
        var mat = new MarsMat(plan.FilmOptions);
        return new Parts(plan, [.. plan.Rock.Select(Rock)], [.. plan.Scree.Select(Rock)], [.. plan.Sand.Split().Select(p => p.Mesh.ToGodot(custom0: p.Grain, custom1: p.Look))],
            [.. plan.Rubble.Select(t => Rock(t.Rock))], GroundMaterials.Picture(plan.Volume, 0), GroundMaterials.Picture(plan.Volume, 1), mat, MarsMatView.Parts.Of(mat));

        static ArrayMesh Rock(RockMesh r) => r.Mesh.ToGodot(custom0: r.Ground);
    }

    /// <summary>Draws every kind of material of this place once, with points of the same make-up.</summary>
    internal static GameTask Prepare(RenderHost host) => WarmUp.Draw(host,
        WarmUp.Sample("site_rock_wall", custom: 1, colors: true, casts: true), WarmUp.Sample("site_rock_scree", custom: 1, colors: true, casts: true), WarmUp.Sample("site_rock_cave", custom: 1, casts: true),
        WarmUp.Sample("site_cave", custom: 2, uvs: false), WarmUp.Sample("site_cave_low", custom: 2, uvs: false),
        WarmUp.Sample("mars_veil"), WarmUp.Sample("mars_knob", uvs: false, many: true));

    protected override async GameTask Build(Terrain terrain)
    {
        // Loading of the files starts now and goes on beside the calculation.
        var walls = RockPictures.Load(Overhang, "rock", "talus");
        var blocks = RockPictures.Load(Blocks, (string?)null);
        var veil = MarsMatView.Pictures();
        var parts = await Assets.Run(() => Make(terrain.Tree.Field, Place));
        Adopt(parts.Plan);
        Own(parts.Sky);
        Own(parts.Ground);
        var pictures = await walls;
        AddWalls(terrain, parts, pictures[0], pictures[1]);
        var block = (await blocks)[0][0];
        // Meanwhile somewhere else: the loader takes everything down again.
        if (g.Terrain != terrain) return;
        AddGround(terrain, parts, block);
        await Assets.NextFrame();
        _mat = Own(parts.Mat);
        _view = Own(new MarsMatView(parts.Mat, parts.MatParts, await veil));
        Root.AddChild(_view.Node);
        _plan = parts.Plan;
    }

    private void AddWalls(Terrain terrain, Parts parts, RockPictures[] rock, RockPictures[] scree)
    {
        for (var i = 0; i < parts.Rock.Length; i++) AddWall("Rock" + i, parts.Rock[i], RockMaterial(terrain, "site_rock_wall", parts.Plan.RockLook, rock[i]), parts);
        for (var i = 0; i < parts.Scree.Length; i++) AddWall("Scree" + i, parts.Scree[i], RockMaterial(terrain, "site_rock_scree", CandorPlan.ScreeLook, scree[i]), parts);
    }

    private void AddWall(string name, ArrayMesh mesh, ShaderMaterial material, Parts parts)
    {
        GroundMaterials.SetVolume(material, parts.Plan.Volume, parts.Sky, parts.Ground);
        Add(name, mesh).MaterialOverride = material;
    }

    private void AddGround(Terrain terrain, Parts parts, RockPictures block)
    {
        var sand = terrain.Materials.Make(GroundKind.Cave, parts.Plan.Sand.Face);
        Own(new Undo(() => terrain.Materials.Drop(sand)));
        GroundMaterials.SetVolume(sand, parts.Plan.Volume, parts.Sky, parts.Ground);
        for (var i = 0; i < parts.Sand.Length; i++) Add("Sand" + i, parts.Sand[i], casts: false).MaterialOverride = sand;

        var rubble = RockMaterial(terrain, "site_rock_cave", CandorPlan.RubbleLook, block);
        GroundMaterials.SetVolume(rubble, parts.Plan.Volume, parts.Sky, parts.Ground);
        AddRocks("Rubble", parts.Plan.Rubble, parts.Rubble, rubble);
    }

    public override void Clear()
    {
        _life.Clear();
        _plan = null;
        _mat = null;
        _view = null;
        base.Clear();
    }

    /// <summary>react: the veil clearly draws back, even if the lamp does not quite hit it. "light" needs nothing here.</summary>
    public override object? Call(string api, params object?[] args)
    {
        if (api == "react") _life.React();
        return null;
    }

    protected override void Apply() { }

    public override void Update(double dt) => _life.Update(dt);

    public override void Late(double dt)
    {
        _life.Late(dt, _plan!, _mat!);
        _view!.Node.Visible = _life.FilmVisible;
        if (_life.FilmVisible) _view.Update(_plan!.FilmOpen / Math.Max(0.001, Host.Sky.Intensity));
    }
}
