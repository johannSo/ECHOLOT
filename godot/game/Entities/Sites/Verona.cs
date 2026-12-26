using Echolot.Core.Game;
using Echolot.Core.World;
using Echolot.Core.World.Sites;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities.Scenery;

/// <summary>
/// Port of src/entities/sites/verona.ts, the part that draws: the edge of Verona Rupes on Miranda and the wall behind the
/// ledge, blocks of ice, and trickles of ice dust that fall over the edge. What is calculated is in <see cref="VeronaPlan"/>.
/// </summary>
public sealed class Verona(GameCore game, RenderHost host) : SiteBase(game, host, "verona")
{
    private const string Blocks = "props/rocks_ice.glb";
    /// <summary>Order among transparent things.</summary>
    private const int VeilOrder = 12, GrainOrder = 13;

    /// <summary>Everything made on the thread.</summary>
    private sealed record Parts(VeronaPlan Plan, ArrayMesh[] Front, ArrayMesh[] Back, ArrayMesh[] Near, ArrayMesh[] Far, ArrayMesh Grains);

    private static Parts Make(HeightField shared, Place place)
    {
        using var rocks = new GlbFile(Assets.Bytes(Blocks));
        var plan = new VeronaPlan(place, shared.Fork(), rocks);
        return new Parts(plan, Ground(plan.Front), Ground(plan.Back), Rocks(plan.Near), Rocks(plan.Far), FarMesh.Points(plan.Dust.Start, plan.Dust.Random, plan.DustSpeed));

        static ArrayMesh[] Ground(List<GroundPatch> patches) => [.. patches.Select(p => p.Mesh.ToGodot(custom0: p.Grain, custom1: p.Look))];
        static ArrayMesh[] Rocks(List<RockTile> tiles) => [.. tiles.Select(t => t.Rock.Mesh.ToGodot(custom0: t.Rock.Ground))];
    }

    /// <summary>Draws every kind of material of this place once, with points of the same make-up.</summary>
    internal static GameTask Prepare(RenderHost host) => WarmUp.Draw(host,
        WarmUp.Sample("site_cliff", custom: 2, casts: true), WarmUp.Sample("site_cliff_low", custom: 2, casts: true), WarmUp.Sample("site_rock", custom: 1, casts: true),
        WarmUp.Sample("verona_grains", custom: 1, points: true), WarmUp.Sample("verona_veil", uvs: false, normals: false, many: true));

    protected override async GameTask Build(Terrain terrain)
    {
        // Loading of the files starts now and goes on beside the calculation.
        var blocks = RockPictures.Load(Blocks, (string?)null);
        var parts = await Assets.Run(() => Make(terrain.Tree.Field, Place));
        Adopt(parts.Plan);
        var block = (await blocks)[0][0];
        // Meanwhile somewhere else: the loader takes everything down again.
        if (g.Terrain != terrain) return;
        AddWall(terrain, "Edge", parts.Plan.Front, parts.Front);
        AddWall(terrain, "Back", parts.Plan.Back, parts.Back);
        await Assets.NextFrame();
        if (g.Terrain != terrain) return;
        var rubble = RockMaterial(terrain, "site_rock", VeronaPlan.RubbleLook, block);
        AddRocks("Blocks", parts.Plan.Near, parts.Near, rubble);
        AddRocks("Scree", parts.Plan.Far, parts.Far, rubble);
        AddDust(parts);
    }

    private void AddWall(Terrain terrain, string name, List<GroundPatch> patches, ArrayMesh[] meshes)
    {
        var look = new CliffLook(VeronaPlan.WallTint.ToGodot(), Layers: (VeronaPlan.LayerStrength, VeronaPlan.LayerHeight));
        var material = terrain.Materials.MakeCliff(patches[0].Face, Quat.ToGodotBasis(), look);
        Own(new Undo(() => terrain.Materials.Drop(material)));
        for (var i = 0; i < meshes.Length; i++) Add(name + i, meshes[i]).MaterialOverride = material;
    }

    private void AddDust(Parts parts)
    {
        var grains = Own(Dust("verona_grains", GrainOrder));
        var node = FarMesh.Create("Grains", Own(parts.Grains), grains);
        node.Visible = true;
        Root.AddChild(node);

        var plan = parts.Plan;
        var veils = Own(new RowInstances("Veils", Own(RowInstances.Quad(1)), Dust("verona_veil", VeilOrder), VeronaPlan.Veils));
        for (var i = 0; i < VeronaPlan.Veils; i++)
        {
            var row = veils.Rows.Row(i);
            plan.Dust.Start.AsSpan(i * 3, 3).CopyTo(row);
            plan.Dust.Random.AsSpan(i * 4, 4).CopyTo(row[4..]);
            plan.DustSpeed.AsSpan(i * 2, 2).CopyTo(row[8..]);
        }
        veils.Rows.Upload();
        veils.Count = VeronaPlan.Veils;
        Root.AddChild(veils.Node);
    }

    private static ShaderMaterial Dust(string shader, int order) => new() { Shader = ModelMaterials.Shader(shader), RenderPriority = order };

    /// <summary>The story needs nothing from this place but its anchors.</summary>
    public override object? Call(string api, params object?[] args) => null;

    protected override void Apply() { }
}
