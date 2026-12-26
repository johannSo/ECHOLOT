using System.IO.Compression;
using System.Text.Json;
using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.World;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Checks;

/// <summary>
/// Everything the views of the distant bodies load and build, without a picture: tiles the right way up, the profile of
/// Saturn's rings as the engine reads it against the one of the browser version, maps, meshes, materials, and that a view
/// says when it is complete. Works with --headless.
/// </summary>
public sealed class BodyViewsLoad : Check
{
    protected override async Task Run()
    {
        Tiles();
        Rings();
        Poles();
        await Views();
    }

    /// <summary>
    /// The samplers repeat in both directions, so every read of a map of a whole world goes through world_map.gdshaderinc.
    /// Otherwise the dark Arctic Ocean shows as a flower around the South Pole.
    /// </summary>
    private void Poles()
    {
        foreach (var (file, maps) in ((string, string[])[])[("earth.gdshader", ["uDay", "uNight", "uWater", "uCloud"]), ("gas.gdshaderinc", ["uMap", "uUvp"]), ("body.gdshader", ["uMap"]), ("sun.gdshader", ["uPhotosphere", "uFaculae"])])
        {
            var code = Godot.FileAccess.GetFileAsString("res://shaders/" + file);
            foreach (var map in maps)
            {
                Expect(code.Contains($"worldMap({map},"), $"{file}: no read of {map} found");
                foreach (var read in (string[])["texture", "textureLod", "textureGrad"]) Expect(!code.Contains($"{read}({map},"), $"{file}: {read} of {map} reaches across the poles");
            }
        }
    }

    /// <summary>
    /// What glows in the distance is drawn after haze and clouds, so its shader has to weaken it by both (AirVeil). Without
    /// that, the corona of the sun shines through the closed clouds of Venus.
    /// </summary>
    private void BehindTheAir(RenderHost host)
    {
        var seen = 0;
        foreach (var node in host.FindChildren("*", nameof(MeshInstance3D), true, false).Cast<MeshInstance3D>())
        {
            if (node.MaterialOverride is not ShaderMaterial { RenderPriority: < 0 } material) continue;
            seen++;
            Expect(material.Shader.Code.Contains("behind_air.gdshaderinc") || material.Shader.Code.Contains("rings.gdshaderinc"), $"{node.Name} does not know what stands in front of it");
            foreach (var picture in (string[])["uAirT", "uAirL", "uCloudL"])
                Expect(material.GetShaderParameter(picture).As<Texture2Drd>() is not null, $"{node.Name} has no picture {picture}");
        }
        Expect(seen == 9, $"{seen} transparent things in the distance: corona, airglow, 2 of polar light, 5 of rings expected");
    }

    /// <summary>What the views hand to their shaders, against GasView.update of the browser version (bodies.json, "views").</summary>
    private void SameAsWeb(GameCore g, RenderHost host, GasSystem gas, JsonElement rows)
    {
        foreach (var e in rows.EnumerateArray())
        {
            var id = e.GetProperty("id").GetString()!;
            var what = $"{id} at {e.GetProperty("h").GetDouble():0} m";
            g.World.SetRef(id);
            g.World.Jd = WorldModel.JdStart + e.GetProperty("days").GetDouble();
            g.World.Update(0);
            var camera = e.GetProperty("camera");
            g.World.Camera = new Core.Maths.DVec3(camera[0].GetDouble(), camera[1].GetDouble(), camera[2].GetDouble());
            g.Atmos = new Atmosphere(Bodies.Get(id));
            g.Pipeline.SceneGain = e.GetProperty("gain").GetDouble();
            host.Seconds = e.GetProperty("time").GetDouble();
            var view = gas.View(id)!;
            view.Update(false);
            var globe = view.Node.GetNode<MeshInstance3D>("globe_" + id);
            var material = (ShaderMaterial)globe.MaterialOverride;
            Expect(globe.Visible == e.GetProperty("visible").GetBoolean(), what + ": visible " + globe.Visible);
            Near(e.GetProperty("h").GetDouble(), view.Height, 1e-3 + 1e-9 * g.World.Camera.Length, what + ": height");
            Near(e.GetProperty("strength").GetDouble(), host.Post.Air.Strength, 1e-9, what + ": strength of the air");
            foreach (var name in (string[])["uAir", "uNight", "uT"])
            {
                var expected = e.GetProperty(name).GetDouble();
                Near(expected, material.GetShaderParameter(name).AsSingle(), 1e-9 + 1e-6 * Math.Abs(expected), $"{what}: {name}");
            }
            for (var i = 0; i < 4; i++)
            {
                var m = e.GetProperty("moons")[i];
                var given = material.GetShaderParameter("uMoon" + i);
                // Places without a moon hold a ball of 1 m in the browser version, here nothing.
                if (m[3].GetDouble() <= 1) Expect(given.VariantType == Variant.Type.Nil, $"{what}: moon {i} without a moon");
                else for (var k = 0; k < 4; k++) Near(m[k].GetDouble(), given.AsVector4()[k], 200, $"{what}: moon {i}, part {k}");
            }
        }
        g.Pipeline.SceneGain = 1;
    }

    /// <summary>Nothing on the heap per frame. The smallest of many frames counts, because the runtime itself allocates now and then.</summary>
    private void Allocations(GameCore g, RenderHost host, FarBodies bodies)
    {
        var sun = host.Part<SunView>();
        foreach (var id in (string[])["jupiter", "saturn", "earth", "io", "mercury"])
        {
            g.World.SetRef(id);
            g.World.Camera = new Core.Maths.DVec3(0.3, 0.4, 0.86).Normalized() * (Bodies.Get(id).R * 2);
            g.World.Update(0);
            var least = long.MaxValue;
            for (var i = 0; i < 60; i++)
            {
                var before = GC.GetAllocatedBytesForCurrentThread();
                bodies.FrameDone(1 / 60.0);
                sun.FrameDone(1 / 60.0);
                least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
            }
            GD.Print($"info near {id}: {least} bytes per frame");
            Expect(least == 0, $"near {id}: {least} bytes per frame");
        }
    }

    private void Tiles()
    {
        using var turned = Render.Tiles.ReadTurbulence();
        using var plain = Assets.ReadImage("gas/turb.webp", mipmaps: false);
        int w = plain.GetWidth(), h = plain.GetHeight();
        Expect(turned.HasMipmaps(), "turbulence without small copies");
        for (var i = 0; i < 40; i++)
            Expect(turned.GetPixel(i * 7 % w, i * 13 % h).IsEqualApprox(plain.GetPixel(i * 7 % w, h - 1 - i * 13 % h)), $"turbulence is not upside down at {i}");
        using var clouds = Render.Tiles.Unstack();
        Expect(clouds.GetWidth() == clouds.GetHeight() && clouds.HasMipmaps(), "cloud tile");
        using var noise = Render.Tiles.LoadNoise();
        Expect(noise.GetWidth() == 128 && noise.GetHeight() == 128 && noise.GetDepth() == 128 && noise.HasMipmaps(), "noise in three dimensions");
        byte[] cube = [.. Enumerable.Range(0, 64).Select(i => (byte)(i * 4))], half = Render.Tiles.Halved(cube, 4);
        Expect(half.Length == 8 && half[0] == (0 + 1 + 4 + 5 + 16 + 17 + 20 + 21) * 4 / 8, "mean of eight");
    }

    private void Rings()
    {
        var profile = GasView.Saturn();
        using var data = Golden();
        var saturn = data.RootElement.GetProperty("rings").EnumerateArray().First(r => r.GetProperty("id").GetString() == "saturn");
        var different = 0;
        foreach (var row in saturn.GetProperty("samples").EnumerateArray())
            for (var c = 0; c < 4; c++)
                if (Math.Abs(row[c + 1].GetInt32() - profile.Level(0)[row[0].GetInt32() * 4 + c]) > 1) different++;
        Expect(different == 0, $"{different} values of Saturn's rings differ from the browser version");
        using var picture = RingsView.Picture(profile);
        Expect(picture.GetWidth() == RingProfile.Points && picture.GetHeight() == 1 && picture.GetFormat() == Image.Format.Rgbah, "picture of the rings");
    }

    private async Task Views()
    {
        var g = new GameCore(new MemoryStorage(), 1) { Warn = (text, error) => Fail($"{text}: {error?.Message}") };
        var host = new RenderHost();
        Root.AddChild(host);
        host.Setup(g);
        host.Add(new AirVeil(host));
        host.Add(new SunView(g, host));
        var bodies = new FarBodies(g, host);
        var earth = new EarthView(g, host);
        bodies.SetView("earth", earth);
        var gas = g.Add(new GasSystem(g, host, bodies));
        host.Add(bodies);
        TaskQueue.Current = g.Tasks;
        foreach (var look in GasLooks.All)
        {
            var body = Bodies.Get(look.Id);
            g.World.SetRef(look.Id);
            g.World.Camera = new Core.Maths.DVec3(0.3, 0.4, 0.86).Normalized() * (body.R * 1.4);
            g.World.Update(0);
            g.Atmos = new Atmosphere(body);
            var view = gas.View(look.Id)!;
            Expect(view.Complete && !view.Ready, look.Id + " is ready before it is wanted");
            view.Want(1);
            Expect(view.Complete, look.Id + " loads although it is tiny");
            view.Want(2000);
            Expect(!view.Complete, look.Id + " does not load");
            var start = Time.GetTicksMsec();
            do
            {
                await NextFrame();
                g.Tasks.Run();
                view.Want(2000);
            }
            while (!view.Complete && Time.GetTicksMsec() - start < 60000);
            Expect(view.Ready && view.Complete, look.Id + " does not get ready");
            view.Update(false);
            var globe = view.Node.GetNode<MeshInstance3D>("globe_" + look.Id);
            Expect(globe.Visible, look.Id + ": no globe");
            Expect(Math.Abs(view.Height - (0.4 * body.R - look.Deck)) < 0.1 * body.R, $"{look.Id}: height {view.Height}");
            var share = GasField.VolumeShare(body.Atmo!.HR, view.Height);
            Near(GasField.AirStrength(look, share), host.Post.Air.Strength, 1e-9, look.Id + ": strength of the air");
            var layers = view.Node.GetChildCount() - 1;
            Expect(layers == (look.Id == "venus" ? 0 : look.Id == "saturn" ? 2 : 1), $"{look.Id}: {layers} parts of rings");
            var at = look.Id switch { "saturn" => 105e6, "uranus" => 51149e3, "neptune" => 62932e3, "jupiter" => 126200e3, _ => 1e8 };
            Expect(look.Id == "venus" ? view.RingDepth(at) == 0 : view.RingDepth(at) > 0, $"{look.Id}: depth of the rings {view.RingDepth(at)}");
            GD.Print($"info {look.Id}: complete after {Time.GetTicksMsec() - start} ms, map {view.Map!.GetWidth()} x {view.Map.GetHeight()}, depth {view.RingDepth(at):g3}");
            if (look.FineMap is not null)
            {
                var sharp = view.Map.GetWidth();
                view.Want(30);
                Expect(view.Map.GetWidth() < sharp, look.Id + " keeps its large map in the distance");
            }
            view.HideGlobe = true;
            view.Update(false);
            Expect(globe.Visible, look.Id + ": hidden without clouds");
        }
        earth.Want(2000);
        for (var start = Time.GetTicksMsec(); !earth.Ready && Time.GetTicksMsec() - start < 60000; g.Tasks.Run()) await NextFrame();
        Expect(earth.Ready, "the Earth does not get ready");
        BehindTheAir(host);
        using var data = Golden();
        SameAsWeb(g, host, gas, data.RootElement.GetProperty("views"));
        Allocations(g, host, bodies);
        Root.RemoveChild(host);
        host.Free();
    }

    private static JsonDocument Golden()
    {
        using var zipped = new GZipStream(File.OpenRead(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", "goldens", "bodies.json.gz")), CompressionMode.Decompress);
        return JsonDocument.Parse(zipped);
    }
}
