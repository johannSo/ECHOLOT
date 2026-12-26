using System.IO.Compression;
using System.Text.Json;
using Echolot.Core;
using Echolot.Core.Creatures;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Echolot.Game.Render;
using Echolot.Game.Render.Creatures;
using Echolot.Game.Render.Post;
using Godot;

namespace Echolot.Game.Checks;

/// <summary>
/// Clouds and their creatures, as far as they go without a picture: the density made from the real pictures of the game is
/// that of the browser version (goldens/clouds.json.gz, "real"; the unit tests use pictures made up from random numbers),
/// every creature loads, shows and hides itself with the state of the game and leaves nothing behind. Works with --headless.
/// </summary>
public sealed class CloudsLoad : Check
{
    protected override async Task Run()
    {
        await Density();
        await SunInCloud();
        await Round();
        await Round();
        var before = await Objects();
        await Round();
        await Round();
        var after = await Objects();
        GD.Print($"info {before} objects of the engine after the second round, {after} after the fourth");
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

    private static JsonElement Recorded(string name)
    {
        using var file = File.OpenRead(ProjectSettings.GlobalizePath("res://") + $"../goldens/{name}.json.gz");
        using var plain = new GZipStream(file, CompressionMode.Decompress);
        return JsonDocument.Parse(plain).RootElement;
    }

    private static DVec3 Vector(JsonElement e) => new(e[0].GetDouble(), e[1].GetDouble(), e[2].GetDouble());

    private async Task Density()
    {
        var field = new CloudField { Tiles = await Task.Run(Tiles.ReadAll) };
        double worst = 0, sum = 0;
        var rows = Recorded("clouds").GetProperty("real");
        foreach (var row in rows.EnumerateArray())
        {
            double Of(string key) => row.GetProperty(key).GetDouble();
            (field.Seconds, field.Wind, field.ClearingR, field.ClearingPos) = (Of("time"), Of("wind"), Of("r"), Vector(row.GetProperty("at")));
            var off = Math.Abs(field.Density(Vector(row.GetProperty("p")), Bodies.Get(row.GetProperty("id").GetString()!)) - Of("d"));
            worst = Math.Max(worst, off);
            sum += off;
        }
        GD.Print($"info density with the real pictures: {rows.GetArrayLength()} points, largest difference {worst:0.0000}, mean {sum / rows.GetArrayLength():0.00000}");
        Expect(worst < 0.02, "the density differs from the browser version");
    }

    /// <summary>Threads and herd come, move and go as in a session.</summary>
    private async Task Round()
    {
        var g = new GameCore(new MemoryStorage(), 7) { Warn = (text, error) => Fail($"{text}: {error?.Message}") };
        var host = new RenderHost();
        Root.AddChild(host);
        host.Setup(g);
        TaskQueue.Current = g.Tasks;
        g.Add(new Globes());
        var clouds = g.Add(new Clouds(g, Tiles.ForProcessor));
        host.Add(new CloudStage(g, host, clouds));
        host.Add(new AirVeil(host));
        var view = new CloudLifeView(g, host);
        g.Add(view.Life);
        host.Add(view);
        var flurry = new FlurryView(host, clouds.Flurry, Clouds.FlurryCount);
        host.Add(flurry);

        var warm = view.Warm();
        await Until(g, () => warm.IsDone, "the warm-up does not end");
        await NextFrame(2);
        Expect(host.Camera.GetChildCount() == 0, "samples are left over");

        await Threads(g, host);
        await Herd(g, host);
        Root.RemoveChild(host);
        host.Free();
        await NextFrame();
    }

    private async Task Until(GameCore g, Func<bool> done, string otherwise)
    {
        for (var i = 0; i < 600 && !done(); i++)
        {
            await NextFrame();
            g.Tasks.Run();
        }
        Expect(done(), otherwise);
    }

    private static Node3D? Find(RenderHost host, string name) => host.FindChild(name, true, false) as Node3D;

    /// <summary>The shader compiles, and what it reads from pictures and rows is there.</summary>
    private void Asked(ShaderMaterial material, string what)
    {
        var names = material.Shader.GetShaderUniformList().Select(u => u.AsGodotDictionary()["name"].AsString()).ToArray();
        Expect(names.Length > 0, what + ": the shader has no uniforms, so it does not compile");
        foreach (var name in (string[])["uRing", "tNormal", "tDetail", "uCloudL", "uCloudD"])
            if (names.Contains(name)) Expect(material.GetShaderParameter(name).VariantType != Variant.Type.Nil, $"{what} has no {name}");
    }

    private void Asked(RenderHost host, string node)
    {
        if (Find(host, node) is not GeometryInstance3D thing)
        {
            Fail(node + " is not there");
            return;
        }
        if (thing.MaterialOverride is ShaderMaterial one)
        {
            Asked(one, node);
            return;
        }
        var mesh = ((MultiMeshInstance3D)thing).Multimesh.Mesh;
        for (var i = 0; i < mesh.GetSurfaceCount(); i++) Asked((ShaderMaterial)mesh.SurfaceGetMaterial(i), $"{node} {i}");
    }

    /// <summary>Places in the drawing order of the surfaces of a group of animals.</summary>
    private static int[] Order(RenderHost host, string node)
    {
        var mesh = ((MultiMeshInstance3D)Find(host, node)!).Multimesh.Mesh;
        return [.. Enumerable.Range(0, mesh.GetSurfaceCount()).Select(i => mesh.SurfaceGetMaterial(i).RenderPriority)];
    }

    /// <summary>A globe with a map, all the clouds want to know of it.</summary>
    private sealed class Globes : IGas, IGasView, IGameSystem
    {
        public string Name => "gas";
        public string Id { get; set; } = "venus";
        public GasLook Look => GasLooks.Get(Id);
        public double Height => 0;
        public bool HideGlobe { get; set; }
        public bool HasMap => true;
        public double RingDepth(double r) => 0;
        public IGasView? View(string id) => id == Id ? this : null;
    }

    /// <summary>Lets frames pass at a place until something has happened.</summary>
    private async Task Until(GameCore g, RenderHost host, DVec3 at, Func<bool> done, string otherwise)
    {
        var clouds = g.Get<Clouds>("clouds")!;
        var life = g.Get<CloudLife>("cloudlife")!;
        g.View.Pos = g.World.Camera = at;
        for (var i = 0; i < 600 && !done(); i++)
        {
            await NextFrame();
            g.Tasks.Run();
            g.World.Update(0);
            life.Update(0.02);
            clouds.Late(0.02);
            life.Late(0.02);
            foreach (var part in host.Parts) if (part is CloudLifeView or FlurryView) part.FrameDone(0.02);
        }
        Expect(done(), otherwise);
    }

    private static DVec3 Above(GameCore g, double lat, double lon, double height)
    {
        var up = MathX.LatLonToDir(lat, lon);
        return up * (GameCore.EllipsoidRadius(up, g.World.Ref) + height);
    }

    private void Change(GameCore g, string to)
    {
        var from = g.World.Ref.Id;
        g.World.SetRef(to);
        ((Globes)g.Get<IGas>("gas")!).Id = to;
        g.Get<CloudLife>("cloudlife")!.OnRef(from, to);
    }

    private async Task Threads(GameCore g, RenderHost host)
    {
        Change(g, "venus");
        var life = g.Get<CloudLife>("cloudlife")!;
        // 53.2 km above Venus a few threads drift everywhere.
        var at = Above(g, 10, 20, 53200);
        await Until(g, host, at, () => life.ThreadsHere > 0.02, "no threads");
        await Until(g, host, at, () => Find(host, "threads") is { Visible: true }, "the threads are not drawn");
        Asked(host, "venus_threads");
        Asked(host, "venus_droplets");
        Expect(((MultiMeshInstance3D)Find(host, "venus_threads")!).Multimesh.VisibleInstanceCount == life.Threads!.Threads, "wrong number of threads");
        await Until(g, host, at + at.Normalized() * 1e5, () => Find(host, "threads") is null, "the threads do not go");
    }

    private async Task Herd(GameCore g, RenderHost host)
    {
        Change(g, "jupiter");
        var herd = g.Get<CloudLife>("cloudlife")!.Jupiter;
        await Until(g, host, Above(g, 7, 20, 7500), () => herd.Placed && Find(host, "floaters") is { Visible: true }, "the herd is not drawn");
        foreach (var name in (string[])["floaters_far", "floaters_near", "floater_arms", "sinkers"]) Asked(host, name);
        // The skin hides what is drawn after it, and a calf in front of the lead animal is already "far": as in the browser version, the fine ones come first.
        Expect(Order(host, "floaters_near").Max() < Order(host, "floaters_far").Min(), "the far animals are drawn before the near ones");
        Expect(Order(host, "floaters_far").Max() < Order(host, "floater_arms").Min(), "the tentacles are drawn before the skins");
        // Beside the lead animal it gets the fine skin.
        await Until(g, host, herd.Origin + new DVec3(0, 0, 400).Rotate(herd.Quat), () => Find(host, "floaters_near") is { Visible: true }, "no animal has the fine skin");
        Change(g, "earth");
        await Until(g, host, Above(g, 7, 20, 7e5), () => Find(host, "floaters") is null, "the herd does not go");
    }

    /// <summary>Clouds dim the sun only in their Late. The light of the engine has to follow in the same picture: animals are lit by it.</summary>
    private async Task SunInCloud()
    {
        var g = new GameCore(new MemoryStorage(), 7);
        var host = new RenderHost();
        Root.AddChild(host);
        host.Setup(g);
        TaskQueue.Current = g.Tasks;
        g.Add(new Globes { Id = "jupiter" });
        var clouds = g.Add(new Clouds(g, Tiles.ForProcessor));
        g.World.SetRef("jupiter");
        g.World.Update(0);
        IFrameHost frame = host;
        var up = g.World.SunDir;
        g.View.Pos = g.World.Camera = up * (GameCore.EllipsoidRadius(up, g.World.Ref) - 3e4);
        clouds.Late(0.02);
        await Until(g, () => clouds.Field.Tiles is not null, "the pictures of the clouds do not load");
        frame.CameraFixed(0.02);
        var clear = g.Light.Sun.X;
        clouds.Late(0.02);
        frame.FrameDone(0.02);
        var left = Math.Max(g.Light.Sun.X, Math.Max(g.Light.Sun.Y, g.Light.Sun.Z));
        GD.Print($"info sun 30 km below the clouds: {clear:0.000000} without them, {left:0.000000} with them, {host.Sun.LightEnergy * Math.PI:0.000000} in the engine");
        Expect(clear > 0 && left < 0.9 * clear, "the clouds do not dim the sun");
        Expect(Math.Abs(host.Sun.LightEnergy * Math.PI - left) <= 1e-3 * left + 1e-9, "the sun of the engine has another strength than that of the game");
        Root.RemoveChild(host);
        host.Free();
    }
}
