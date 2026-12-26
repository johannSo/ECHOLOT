using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Echolot.Core.World.Lake;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities.Lake;

/// <summary>Draws the bed of the lake (class Floor of src/entities/dive/floor.ts): ground, the row of chimneys, broken blocks.</summary>
public sealed class BedView
{
    /// <summary>Chimneys and blocks are drawn up to this distance (m).</summary>
    private const double Seen = 135;
    private const int Rocks = 7;
    private const string Blocks = "props/rocks_ice.glb";

    private sealed record Made(ArrayMesh[] Chimneys, (ArrayMesh Mesh, DVec3 At)[] Heaps);

    private readonly LakeBed _bed = new();
    private readonly Node3D _root;
    private readonly List<(LakeBed.Chunk Chunk, MeshInstance3D Node)> _chunks = [];
    private readonly List<(MeshInstance3D Node, DVec3 At)> _standing = [];

    private BedView(LakeKit kit, Node3D root, LampShadows shadows, Made made, ShaderMaterial ground, ShaderMaterial chimney, ShaderMaterial block)
    {
        _root = new Node3D { Name = "bed" };
        root.AddChild(_root);
        foreach (var mesh in made.Chimneys) kit.Keep(mesh);
        foreach (var s in DiveLayout.Spires)
        {
            var node = LakeKit.Show(_root, $"chimney_{_standing.Count}", made.Chimneys[s.Variant], chimney);
            var at = new DVec3(s.X, s.Y, s.Z);
            node.Transform = new Transform3D(new Basis(Vector3.Up, (float)s.Turn).ScaledLocal(Chimneys.Scale(s).ToGodot()), at.ToGodot());
            _standing.Add((node, at));
            shadows.Cast(node);
        }
        foreach (var (mesh, at) in made.Heaps)
        {
            var node = LakeKit.Show(_root, $"blocks_{_standing.Count}", kit.Keep(mesh), block);
            node.Position = at.ToGodot();
            // In the browser version, too, shadows fall on the blocks, but they cast none.
            _standing.Add((node, at));
        }
        _bed.Made += chunk =>
        {
            var node = LakeKit.Show(_root, $"ground_{chunk.I}_{chunk.J}", kit.Keep(LakeKit.Upright(chunk.Mesh).ToGodot()), ground);
            node.Position = chunk.Corner.ToGodot();
            _chunks.Add((chunk, node));
        };
        // The piece below the shaft exists from the start, so that the ground is drawn once behind the black picture.
        _bed.Prepare(0, 0);
    }

    public static async GameTask<BedView> Load(LakeKit kit, Node3D root, LampShadows shadows)
    {
        var ground = await Own(kit, "lake_floor", "regolith_gravel", 0.9f, 1.3f);
        var chimney = await Own(kit, "lake_chimney", "ice_rough_granular", 0.82f, 1.6f);
        chimney.SetShaderParameter(ModelMaterials.Color, new Vector4(1.5f, 1.46f, 1.34f, 1));
        var pictures = await RockPictures.Load(Blocks, "rock_0_lod1");
        var block = kit.Material("lake_block", pictures[0][0]);
        block.SetShaderParameter(ModelMaterials.Color, new Vector4(0.86f, 0.78f, 0.66f, 1));
        var made = await Assets.Run(() =>
        {
            using var file = new GlbFile(Assets.Bytes(Blocks));
            var rocks = Enumerable.Range(0, Rocks).Select(i => file.Mesh($"rock_{i}_lod1")).ToArray();
            return new Made(
                [.. Enumerable.Range(0, Chimneys.Shapes).Select(i => LakeKit.Upright(Chimneys.Shape(i)).ToGodot())],
                [.. Chimneys.Blocks().Select(heap => (Chimneys.Bake(heap, rocks[heap.Rock]).ToGodot(), heap.At))]);
        });
        return new BedView(kit, root, shadows, made, shadows.Fall(ground), shadows.Fall(chimney), shadows.Fall(block));
    }

    private static async GameTask<ShaderMaterial> Own(LakeKit kit, string shader, string surface, float roughness, float relief)
    {
        var color = await kit.Surface(surface + "_albedo", true);
        var normal = await kit.Surface(surface + "_normal", false);
        var made = kit.Material(shader, new RockPictures(color, normal, null));
        made.SetShaderParameter(ModelMaterials.Roughness, roughness);
        made.SetShaderParameter(ModelMaterials.NormalScale, relief);
        return made;
    }

    /// <param name="camera">Local.</param>
    /// <param name="shown">In the shaft no ground can be seen.</param>
    /// <param name="sync">All pieces at once.</param>
    public void Update(in DVec3 camera, bool shown, bool sync)
    {
        if (_root.Visible != shown) _root.Visible = shown;
        if (!shown) return;
        _bed.Update(camera, sync);
        foreach (var (chunk, node) in _chunks) if (node.Visible != chunk.Visible) node.Visible = chunk.Visible;
        foreach (var (node, at) in _standing)
        {
            var near = MathX.Hypot(at.X - camera.X, at.Z - camera.Z) < Seen;
            if (node.Visible != near) node.Visible = near;
        }
    }
}
