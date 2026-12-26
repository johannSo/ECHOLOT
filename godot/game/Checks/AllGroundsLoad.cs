using Echolot.Core.Maths;
using Echolot.Core.World;
using Echolot.Core.World.Sites;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Checks;

/// <summary>
/// The ground of every body one can land on, as far as it goes without a graphics card: pictures, materials of all kinds with
/// every number their shaders ask for, both quality levels, the model of the rocks. Two rounds leave nothing behind.
/// Works without graphics: godot --headless --path game -- --check AllGroundsLoad
/// </summary>
public sealed class AllGroundsLoad : Check
{
    /// <summary>Set elsewhere: per frame, by the terrain itself, or right by default.</summary>
    private static readonly HashSet<string> Others = ["uPix", "uFern", "uFern2", "uFernC", "uPos", "uNrm", "uRows", "uSplits"];

    private readonly Dictionary<string, string> _rocks = [];

    protected override async Task Run()
    {
        var landable = Bodies.All.Where(b => b.Landable).ToArray();
        Expect(landable.Length == 11, $"{landable.Length} bodies to land on");
        // The map of a world ends at the poles, but its sampler repeats: every read goes through world_map.gdshaderinc.
        foreach (var file in (string[])["terrain.gdshaderinc", "rocks.gdshader", "site_rock.gdshaderinc"])
        {
            var code = Godot.FileAccess.GetFileAsString("res://shaders/" + file);
            Expect(code.Contains("worldMap(uMap,") || code.Contains("worldMapLod(uMap,"), $"{file}: no read of uMap found");
            foreach (var read in (string[])["texture", "textureLod", "textureGrad"]) Expect(!code.Contains($"{read}(uMap,"), $"{file}: {read} of uMap reaches across the poles");
        }
        // The browser version reads its pictures with 8 samples along the view (src/render/assets.ts), Godot's own default is 4.
        var samples = ((SceneTree)Engine.GetMainLoop()).Root.AnisotropicFilteringLevel;
        Expect(samples == Viewport.AnisotropicFiltering.Anisotropy8X, $"pictures are read with {samples} along the view");
        foreach (var body in landable) Ground(body.Id, 1024, true);
        var before = await Objects();
        // A second round with the small pictures of the lowest quality level: the engine's objects of the first must be gone.
        foreach (var body in landable) Ground(body.Id, 512, false);
        var after = await Objects();
        GD.Print($"info {before} objects of the engine after the first round, {after} after the second");
        Expect(after <= before + 5, $"{after - before} objects are left over");
    }

    private async Task<double> Objects()
    {
        for (var i = 0; i < 3; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            await NextFrame(2);
        }
        return Performance.GetMonitor(Performance.Monitor.ObjectCount);
    }

    private static string[] UniformsOf(ShaderMaterial material) => [.. material.Shader.GetShaderUniformList().Select(u => u.AsGodotDictionary()["name"].AsString())];

    private void Ground(string id, int size, bool report)
    {
        var look = Looks.Get(Bodies.Get(id).Style);
        var init = HeightInit.Load(id, Assets.Bytes);
        var maps = SurfaceMaps.Load(id, look, size, (text, error) => Fail($"{id}: {text}: {error}"));
        var map = maps.Map;
        Expect(map.GetWidth() == (id is "moon" or "mars" ? 8192 : 4096) && map.GetHeight() * 2 == map.GetWidth(), $"{id}: map of {map.GetWidth()} x {map.GetHeight()}");
        Expect(maps.Relief.GetWidth() == 1024, $"{id}: relief of {maps.Relief.GetWidth()}");
        foreach (var grain in (Texture2DArray[])[maps.Albedo, maps.Normal])
        {
            Expect(grain.GetLayers() == 3 && grain.GetWidth() == size && grain.GetHeight() == size && grain.HasMipmaps(), $"{id}: grain of {grain.GetLayers()} x {grain.GetWidth()}");
        }

        var materials = new GroundMaterials(look, maps, init.SeaLevel);
        var splits = new ShadowSplits();
        var volume = new OccVolume(new byte[64], (2, 2, 2), new DVec3(-1, -1, -1), new DVec3(1, 1, 1), [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1], DQuat.Identity);
        ImageTexture3D sky = GroundMaterials.Picture(volume, 0), light = GroundMaterials.Picture(volume, 1);
        var cave = materials.Make(GroundKind.Cave, 3);
        GroundMaterials.SetVolume(cave, volume, sky, light);
        (GroundKind Kind, ShaderMaterial Material)[] all =
        [
            (GroundKind.Tiles, materials.Tiles),
            (GroundKind.Patch, materials.Make(GroundKind.Patch, 2)),
            (GroundKind.Cave, cave),
            (GroundKind.Cliff, materials.MakeCliff(4, Basis.Identity, new CliffLook(Scatter: 0.4))),
            (GroundKind.CliffEdge, materials.MakeCliff(5, Basis.Identity, new CliffLook(), edge: true)),
        ];
        foreach (var micro in (bool[])[true, false])
        {
            materials.Update(micro, 0.001, micro ? 0.5 : 0, splits);
            foreach (var (kind, material) in all)
            {
                Expect(material.Shader == GroundMaterials.ShaderOf(kind, micro), $"{id}: wrong shader for {kind}, small shadows {micro}");
                var asked = UniformsOf(material);
                Expect(asked.Length > 20, $"{kind} has only {asked.Length} uniforms");
                foreach (var name in asked) Expect(Others.Contains(name) || material.GetShaderParameter(name).VariantType != Variant.Type.Nil, $"{id} {kind}: nobody sets {name}");
            }
        }
        // Every number of the look reaches the shader of the tiles under its name.
        var names = UniformsOf(materials.Tiles);
        var p = maps.Pictures;
        foreach (var u in GroundLook.Shared(look, p.Gain).Concat(GroundLook.Ground(look, p.Sizes, p.Means, p.Ranges, init.SeaLevel))) Expect(names.Contains(u.Name), $"the ground has no {u.Name}");

        if (report)
        {
            var rocks = RockSet(look.Rocks!.Glb);
            GD.Print($"info {id}: map {map.GetWidth()} {map.GetFormat()}, grain {string.Join(" / ", p.Sizes)} m, relief {look.Relief}, sea {init.SeaLevel?.ToString() ?? "none"}, {rocks}");
        }
        foreach (var (kind, material) in all) if (kind != GroundKind.Tiles) materials.Drop(material);
        materials.Dispose();
        maps.Free();
        sky.Dispose();
        light.Dispose();
    }

    /// <summary>Model of scattered rocks: fine and coarse meshes, three pictures with mip levels, the gaps in the colour filled.</summary>
    private string RockSet(string glb)
    {
        if (_rocks.TryGetValue(glb, out var known)) return known;
        using var scene = ResourceLoader.Load<PackedScene>("res://assets/" + glb, cacheMode: ResourceLoader.CacheMode.Ignore);
        var node = scene.Instantiate<Node3D>();
        int fine = 0, coarse = 0;
        BaseMaterial3D? material = null;
        void Walk(Node n)
        {
            if (n is MeshInstance3D mesh)
            {
                material ??= mesh.GetActiveMaterial(0) as BaseMaterial3D;
                if (n.Name.ToString().Contains("lod1")) coarse++;
                else fine++;
            }
            foreach (var child in n.GetChildren()) Walk(child);
        }
        Walk(node);
        Expect(fine >= 7 && fine == coarse, $"{glb}: {fine} fine and {coarse} coarse rocks");
        var mean = 0f;
        if (material is null) Fail(glb + ": no material");
        else
        {
            Expect(material.HasMeta("mean"), $"{glb}: mean brightness unknown, its pictures have gaps (import/rock_pictures.gd)");
            if (material.HasMeta("mean")) mean = material.GetMeta("mean").AsSingle();
            foreach (var t in (Texture2D?[])[material.AlbedoTexture, material.NormalTexture, material.GetTexture(BaseMaterial3D.TextureParam.Roughness) ?? material.GetTexture(BaseMaterial3D.TextureParam.AmbientOcclusion)])
            {
                Expect(t is not null && t.GetWidth() >= 1024, $"{glb}: a picture is missing ({t?.GetWidth()})");
            }
            GapsAreFilled(glb, material.AlbedoTexture);
        }
        node.Free();
        return _rocks[glb] = $"{glb}: {fine} rocks, mean {mean:0.0000}";
    }

    /// <summary>Mean linear brightness of every nth point.</summary>
    private static double Light(Image image, int every)
    {
        double sum = 0;
        var points = 0;
        for (var y = every / 2; y < image.GetHeight(); y += every)
        {
            for (var x = every / 2; x < image.GetWidth(); x += every, points++)
            {
                var c = image.GetPixel(x, y).SrgbToLinear();
                sum += c.R + c.G + c.B;
            }
        }
        return sum / points;
    }

    private void GapsAreFilled(string glb, Texture2D colour)
    {
        using var image = colour.GetImage();
        if (image is null)
        {
            Fail(glb + ": the colour cannot be read");
            return;
        }
        Expect(image.HasMipmaps(), glb + ": the colour has no mip levels");
        image.Decompress();
        int black = 0, points = 0;
        for (var y = 2; y < image.GetHeight(); y += 16)
        {
            for (var x = 2; x < image.GetWidth(); x += 16, points++)
            {
                if (image.GetPixel(x, y).V < 0.004f) black++;
            }
        }
        Expect(black < points / 100, $"{glb}: {black} of {points} points of the colour are black");
        // Averaged as light, not as stored values: a rock keeps its brightness in the distance.
        const int level = 5;
        using var coarse = Image.CreateFromData(image.GetWidth() >> level, image.GetHeight() >> level, false, image.GetFormat(),
            image.GetData()[(int)image.GetMipmapOffset(level)..(int)image.GetMipmapOffset(level + 1)]);
        double near = Light(image, 7), far = Light(coarse, 1);
        GD.Print($"info {glb}: level {level} of the colour has {far / near:0.000} of the brightness of level 0");
        Expect(Math.Abs(far / near - 1) < 0.015, $"{glb}: level {level} of the colour has {far / near:0.000} of the brightness of level 0");
    }
}
