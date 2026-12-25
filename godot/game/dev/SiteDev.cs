using System.Text.Json;
using System.Text.Json.Nodes;
using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Core.World;
using Echolot.Game.Checks;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Dev;

/// <summary>
/// Test bench for the Daedalus station and the figure. Builds the scenes of tools/site_scenes.json as tools/siteweb.mjs does
/// in the browser version, saves the pictures and prints what they cost.
/// godot … res://dev/site.tscn -- [--scenes a,b] [--web folder] [--out folder] [--quality mittel] [--exposure recorded] [--times [--nocast]]
/// </summary>
public partial class SiteDev : Node
{
    private const double Dt = 1 / 30.0, Still = 1e-9, SecondsToWait = 30;
    private const int Frames = 40;

    private readonly ErrorCounter _errors = new();
    private GameCore g = null!;
    private RenderHost _host = null!;
    private StorySystem _story = null!;
    private string[] _args = [];

    private string? Value(string option)
    {
        var i = Array.IndexOf(_args, option);
        return i >= 0 && i + 1 < _args.Length ? _args[i + 1] : null;
    }

    public override async void _Ready()
    {
        _args = OS.GetCmdlineUserArgs();
        var code = 1;
        try
        {
            code = await Run();
        }
        catch (Exception e)
        {
            GD.Print("FAILED ", e);
        }
        _host.Post.Measured.Stopped = true;
        for (var i = 0; i < 10 && !_host.Post.Measured.Idle; i++) await NextFrame();
        _host.Post.Close();
        GetTree().Quit(code);
    }

    /// <summary>Others wait for the graphics card: better no picture than a program that hangs.</summary>
    public override void _Process(double delta)
    {
        if (Time.GetTicksMsec() < _until) return;
        GD.Print("FAILED, no picture for too long");
        GetTree().Quit(1);
    }

    private ulong _until = 60000;

    private async Task NextFrame() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

    private async Task<int> Run()
    {
        string web = Value("--web") ?? "/tmp/echolot-site/web", target = Value("--out") ?? "/tmp/echolot-site/godot";
        System.IO.Directory.CreateDirectory(target);
        var window = GetWindow();
        window.Borderless = true;
        window.Size = new Vector2I(1280, 720);
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);

        g = new GameCore(new MemoryStorage(), 1) { Warn = (text, error) => GD.PushError($"{text}: {error}") };
        g.Settings.Quality = Value("--quality") ?? "mittel";
        g.Settings.Resolution = 1;
        g.Settings.DynamicRes = false;
        g.Settings.Grain = false;
        _host = Main.BuildPicture(this, g);
        g.Add(new Eva(g));
        Main.AddPictureSystems(this, g, _host);
        g.Add(new Scan(g));
        g.Add(new Posts(g));
        _story = g.Add(new StorySystem(g));
        g.SetRef("moon");
        g.SetMode("cinematic");
        await NextFrame();
        OS.AddLogger(_errors);
        // Continuations only run inside of steps.
        for (var init = g.Init(); !init.IsDone;)
        {
            g.Step(Still);
            await NextFrame();
        }

        var scenes = JsonDocument.Parse(File.ReadAllBytes(ProjectSettings.GlobalizePath("res://") + "../tools/site_scenes.json")).RootElement.GetProperty("scenes");
        var names = Value("--scenes")?.Split(',') ?? [.. scenes.EnumerateObject().Select(s => s.Name)];
        var failed = 0;
        foreach (var name in names)
        {
            var state = JsonDocument.Parse(File.ReadAllBytes($"{web}/{name}.json")).RootElement.GetProperty("state");
            _until = Time.GetTicksMsec() + 40000;
            if (await Take(name, scenes.GetProperty(name), state, $"{target}/{name}.png")) continue;
            failed++;
            if (_errors.Count > 0) break;
        }
        return failed;
    }

    /// <summary>To see what the shadows of station and figure cost.</summary>
    private static void NoShadows(Node node)
    {
        if (node is GeometryInstance3D m && !node.GetPath().ToString().Contains("Terrain") && !node.GetPath().ToString().Contains("Rocks")) m.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        foreach (var child in node.GetChildren()) NoShadows(child);
    }

    private static double Number(JsonElement e, string key, double fallback) => e.TryGetProperty(key, out var v) ? v.GetDouble() : fallback;
    private static DVec3 Vector(JsonElement e) => new(e[0].GetDouble(), e[1].GetDouble(), e[2].GetDouble());
    private static DQuat Quat(JsonElement e) => new(e[0].GetDouble(), e[1].GetDouble(), e[2].GetDouble(), e[3].GetDouble());

    /// <summary>True point so many metres east and north of the middle of the place, height above the ground.</summary>
    private DVec3 Point(double east, double north, double height)
    {
        var site = g.Get<ISites>("sites")!.Site("daedalus")!;
        var dir = (new DVec3(east, 0, -north).Rotate(site.Quat) + site.Origin).Normalized();
        return dir * (g.World.Ref.R + g.Terrain!.HeightAt(dir) + height);
    }

    private bool Broken(string name)
    {
        if (_errors.Count == 0) return false;
        GD.Print($"{name}: FAILED, {_errors.Count} errors of the engine, the first: {_errors.First}");
        return true;
    }

    /// <summary>Lets loading go on while game time stands still.</summary>
    private async Task<bool> Settle(string name)
    {
        var start = Time.GetTicksMsec();
        for (var steady = 0; steady < 6; steady = _host.AllReady ? steady + 1 : 0)
        {
            if (Broken(name)) return false;
            if (Time.GetTicksMsec() - start > SecondsToWait * 1000)
            {
                GD.Print($"{name}: FAILED, not ready after {SecondsToWait} s");
                return false;
            }
            g.Step(Still);
            await NextFrame();
        }
        return true;
    }

    private async Task Play(int frames, double dt)
    {
        for (var i = 0; i < frames; i++)
        {
            g.Step(dt);
            await NextFrame();
        }
    }

    private async Task<bool> Take(string name, JsonElement scene, JsonElement web, string file)
    {
        g.World.Jd = web.GetProperty("jd").GetDouble();
        g.World.Update(0);
        g.Ship.Pos = Vector(web.GetProperty("ship").GetProperty("pos"));
        var camera = web.GetProperty("camera");
        var walks = scene.TryGetProperty("walker", out var walker);
        g.SetMode("cinematic");
        g.View.Pos = Vector(camera.GetProperty("pos"));
        g.View.Quat = Quat(camera.GetProperty("quat"));
        g.View.Fov = camera.GetProperty("fov").GetDouble();
        g.View.Near = camera.GetProperty("near").GetDouble();
        g.View.FocusOn = false;
        if (!await Settle(name)) return false;
        // The small lamps blink with 2.4 s: the same moment as in the browser version, where the clock starts at 100 s.
        g.Step((100 % 2.4 - g.Time % 2.4 + 2.4) % 2.4 + Still);
        g.Get<ISites>("sites")!.Site("daedalus")!.Call("state", (int)Number(scene, "state", 0));

        if (scene.TryGetProperty("carry", out var load)) _story.Carry.Take(load.GetString()!);
        else _story.Carry.Drop();
        if (scene.TryGetProperty("stand", out var stand))
        {
            JsonElement at = stand.GetProperty("at"), face = stand.GetProperty("face");
            _story.Carry.Stand("scene", stand.GetProperty("kind").GetString()!, Point(at[0].GetDouble(), at[1].GetDouble(), 0), Point(face[0].GetDouble(), face[1].GetDouble(), 0));
        }
        else _story.Carry.Remove("scene");
        _story.Flags.Remove("posts");
        if (scene.TryGetProperty("post", out var post))
        {
            var at = post.GetProperty("at");
            var (lat, lon) = MathX.DirToLatLon(Point(at[0].GetDouble(), at[1].GetDouble(), 0));
            _story.Flags["posts"] = new JsonObject
            {
                ["moon"] = new JsonObject { ["body"] = "moon", ["lat"] = lat, ["lon"] = lon, ["h"] = post.GetProperty("heading").GetDouble(), ["k"] = post.GetProperty("kind").GetString() },
            };
        }

        var eva = g.Get<Eva>("eva")!;
        if (walks)
        {
            eva.View = scene.GetProperty("view").GetString()!;
            eva.Lamp = scene.TryGetProperty("lamp", out _);
            eva.LampAuto = false;
            eva.Visor = scene.TryGetProperty("visor", out _);
            Stand();
            g.SetMode("eva");
            Stand();
            if (!await Settle(name)) return false;
        }
        g.Rng = new Rng(4711);
        eva.Gait.Phase = 0;
        _host.Seconds = 100;
        if (walks) Stand();
        if (scene.TryGetProperty("hold", out var hold)) foreach (var key in hold.EnumerateObject()) g.Input.Virtual[key.Name] = key.Value.GetDouble();
        var recorded = web.GetProperty("exposure").GetProperty("value").GetDouble();
        _host.Post.FixedExposure = Value("--exposure") == "recorded" ? recorded : 0;
        var press = scene.TryGetProperty("press", out var pressed) ? pressed.EnumerateObject().ToDictionary(k => k.Value.GetInt32(), k => k.Name) : [];
        for (var i = 0; i < (int)Number(scene, "frames", Frames) - 14; i++)
        {
            if (press.TryGetValue(i, out var action)) g.Input.Press(action);
            await Play(1, Dt);
        }
        g.Pipeline.ResetExposure = true;
        await Play(4, Dt);
        g.Pipeline.ResetExposure = true;
        await Play(10, Dt);
        g.Input.Virtual.Clear();
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        if (Broken(name)) return false;
        GetViewport().GetTexture().GetImage().SavePng(file);

        var viewport = GetViewport().GetViewportRid();
        ulong Info(RenderingServer.ViewportRenderInfoType type, RenderingServer.ViewportRenderInfo info) => (ulong)RenderingServer.ViewportGetRenderInfo(viewport, type, info);
        const RenderingServer.ViewportRenderInfoType seen = RenderingServer.ViewportRenderInfoType.Visible, shadow = RenderingServer.ViewportRenderInfoType.Shadow;
        const RenderingServer.ViewportRenderInfo calls = RenderingServer.ViewportRenderInfo.DrawCallsInFrame, triangles = RenderingServer.ViewportRenderInfo.PrimitivesInFrame;
        GD.Print($"{name}: exposure {g.Pipeline.Exposure:0.0000} (web {recorded:0.0000}, {100 * (g.Pipeline.Exposure / recorded - 1):+0.0;-0.0} %), " +
            $"picture {Info(seen, calls)} calls {Info(seen, triangles) / 1e6:0.00} M, shadows {Info(shadow, calls)} calls {Info(shadow, triangles) / 1e6:0.00} M triangles" +
            (walks ? $", {eva.Pos.DistanceTo(Vector(web.GetProperty("eva").GetProperty("pos"))):0.000} m beside the web" : ""));
        if (Array.IndexOf(_args, "--times") >= 0)
        {
            if (Array.IndexOf(_args, "--nocast") >= 0) NoShadows(_host);
            RenderingServer.ViewportSetMeasureRenderTime(viewport, true);
            var gpu = new List<double>();
            var cpu = new List<double>();
            for (var i = 0; i < 250; i++)
            {
                var start = Time.GetTicksUsec();
                g.Step(Still);
                var step = (Time.GetTicksUsec() - start) / 1000.0;
                await NextFrame();
                if (i < 100) continue;
                gpu.Add(RenderingServer.ViewportGetMeasuredRenderTimeGpu(viewport));
                cpu.Add(step + RenderingServer.ViewportGetMeasuredRenderTimeCpu(viewport));
            }
            gpu.Sort();
            cpu.Sort();
            GD.Print($"    median gpu {gpu[gpu.Count / 2]:0.00} ms, cpu {cpu[cpu.Count / 2]:0.00} ms (game and drawing), shadows {Info(shadow, triangles) / 1e6:0.00} M");
        }
        return true;

        void Stand()
        {
            eva.SetPose(Point(walker[0].GetDouble(), walker[1].GetDouble(), 1.2), scene.GetProperty("head").GetDouble() * MathX.Deg);
            eva.Pitch = scene.GetProperty("pitch").GetDouble() * MathX.Deg;
        }
    }
}
