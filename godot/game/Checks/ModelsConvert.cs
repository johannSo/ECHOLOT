using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Checks;

/// <summary>Every model in assets gets our materials: none keeps a material of Godot, all maps arrive, and each is drawn once.</summary>
public sealed class ModelsConvert : Check
{
    private static IEnumerable<string> Models(string folder)
    {
        foreach (var file in DirAccess.GetFilesAt("res://assets" + folder)) if (file.EndsWith(".glb")) yield return folder[1..] + "/" + file;
        foreach (var sub in DirAccess.GetDirectoriesAt("res://assets" + folder)) foreach (var file in Models(folder + "/" + sub)) yield return file;
    }

    protected override async Task Run()
    {
        var camera = new Camera3D { Position = new Vector3(0, 2, 12) };
        Root.AddChild(camera);
        camera.MakeCurrent();
        Root.AddChild(new DirectionalLight3D());
        int models = 0, materials = 0, surfaces = 0;
        foreach (var path in Models(""))
        {
            var node = GD.Load<PackedScene>("res://assets/" + path).Instantiate<Node3D>();
            // What the source had, to compare with
            var before = new Dictionary<Material, (string Name, int Maps)>();
            Each(node, (mesh, i) =>
            {
                if (mesh.SurfaceGetMaterial(i) is not BaseMaterial3D m || before.ContainsKey(m)) return;
                var maps = new Texture2D?[] { m.AlbedoTexture, m.NormalEnabled ? m.NormalTexture : null, m.RoughnessTexture ?? m.MetallicTexture, m.EmissionEnabled ? m.EmissionTexture : null };
                before[m] = (m.ResourceName, maps.Count(t => t is not null));
            });
            var ship = path == "ship/cockpit.glb";
            ModelMaterials.Apply(node, ship ? Entities.Ship.CockpitRig.ShaderFor : null);
            var after = new HashSet<Material>();
            Each(node, (mesh, i) =>
            {
                surfaces++;
                var m = mesh.SurfaceGetMaterial(i);
                if (m is not ShaderMaterial ours) Fail($"{path}: a surface of {mesh.ResourceName} has {m?.GetType().Name ?? "no material"}");
                else after.Add(ours);
            });
            Expect(after.Count == before.Count, $"{path}: {before.Count} materials became {after.Count}");
            foreach (var (source, (name, maps)) in before)
            {
                var ours = ModelMaterials.From((BaseMaterial3D)source);
                var got = new[] { ModelMaterials.AlbedoMap, ModelMaterials.NormalMap, ModelMaterials.OrmMap, ModelMaterials.EmissiveMap }.Count(n => ours.GetShaderParameter(n).VariantType != Variant.Type.Nil);
                Expect(ours.ResourceName == name, $"{path}: {name} is now called {ours.ResourceName}");
                Expect(got == maps, $"{path}: {name} had {maps} pictures, now {got}");
            }
            Root.AddChild(node);
            await NextFrame(2);
            node.Free();
            models++;
            materials += before.Count;
        }
        Expect(models >= 29, $"only {models} models found");
        GD.Print($"{models} models, {materials} materials, {surfaces} surfaces");
    }

    private static void Each(Node node, Action<Mesh, int> visit)
    {
        if (node is MeshInstance3D { Mesh: { } mesh }) for (var i = 0; i < mesh.GetSurfaceCount(); i++) visit(mesh, i);
        foreach (var child in node.GetChildren()) Each(child, visit);
    }
}
