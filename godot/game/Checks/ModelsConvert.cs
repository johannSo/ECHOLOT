using Echolot.Core;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Checks;

/// <summary>
/// Every model in assets gets our materials: none keeps a material of Godot, all maps arrive, and each is drawn once. Colours
/// keep their brightness in the distance, also those with writing in both languages.
/// </summary>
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
            foreach (var m in before.Keys.Cast<BaseMaterial3D>())
            {
                KeepsBrightness(path, m.AlbedoTexture, 0.03);
                if (m.EmissionEnabled) KeepsBrightness(path, m.EmissionTexture, 0.13);
            }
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
        GD.Print($"{models} models, {materials} materials, {surfaces} surfaces; brightness of {_colours} colour pictures in the distance: {_least:0.000} to {_most:0.000}");
    }

    private readonly HashSet<ulong> _compared = [];
    private int _colours;
    private double _least = 9, _most;

    /// <summary>The coarse mip levels are averaged as light, as the browser does it, and not as stored values, which darkens every colour with contrast.</summary>
    /// <param name="path">Model.</param>
    /// <param name="texture">Its picture.</param>
    /// <param name="slack">What the block compression may change: little, but more where thin bright lettering stands on black.</param>
    private void KeepsBrightness(string path, Texture2D? texture, double slack)
    {
        if (texture is null || !_compared.Add(texture.GetInstanceId())) return;
        using var image = texture.GetImage();
        if (image is null || !image.HasMipmaps()) return;
        Compare(texture.ResourceName, image);
        if (texture is not ImageTexture labels || !labels.HasMeta("labels")) return;
        foreach (var language in (Lang[])[Lang.De, Lang.En])
        {
            using var written = Labels.Read(labels, language);
            Compare($"{texture.ResourceName}, {language}", written);
        }

        void Compare(string name, Image picture)
        {
            if (picture.IsCompressed()) picture.Decompress();
            double near = Light(picture, 0), far = Light(picture, 4);
            if (near < 1e-4) return;   // almost black: 8 bits have no steps for it
            _colours++;
            (_least, _most) = (Math.Min(_least, far / near), Math.Max(_most, far / near));
            Expect(Math.Abs(far / near - 1) < slack, $"{path}: {name} has {far / near:0.000} of its brightness at level 4");
        }
    }

    /// <summary>Mean light of a mip level of an uncompressed picture with 8 bits per channel.</summary>
    private static double Light(Image picture, int level)
    {
        var channels = picture.GetFormat() == Image.Format.Rgba8 ? 4 : 3;
        var from = (int)picture.GetMipmapOffset(level);
        int w = Math.Max(1, picture.GetWidth() >> level), h = Math.Max(1, picture.GetHeight() >> level);
        var data = picture.GetData().AsSpan(from, w * h * channels);
        Span<double> linear = stackalloc double[256];
        for (var i = 0; i < 256; i++) linear[i] = new Color(i / 255f, 0, 0).SrgbToLinear().R;
        double sum = 0;
        for (var i = 0; i < data.Length; i += channels) sum += linear[data[i]] + linear[data[i + 1]] + linear[data[i + 2]];
        return sum / (w * h * 3.0);
    }

    private static void Each(Node node, Action<Mesh, int> visit)
    {
        if (node is MeshInstance3D { Mesh: { } mesh }) for (var i = 0; i < mesh.GetSurfaceCount(); i++) visit(mesh, i);
        foreach (var child in node.GetChildren()) Each(child, visit);
    }
}
