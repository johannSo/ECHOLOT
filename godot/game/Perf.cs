using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Godot;

namespace Echolot.Game;

/// <summary>
/// Measures frame times in the scenes of tools/webperf.mjs, for Gate 1 and later:
///   --perf [--scenes cockpit,landing,moon,station] [--seconds 20] [--quality niedrig,mittel] [--out folder]
/// </summary>
/// <remarks>
/// Same places, date, resolution (1280×720, no dynamic resolution, no grain) and game time = real time as in the browser
/// version. The display must not slow the frames down, and Wayland does not always allow that. So most frames are drawn
/// without being shown; only the time between two such frames counts. The graphics card may be two frames behind, then
/// Godot waits for it: the frame time is close to the larger one of processor and graphics card, as in webperf.mjs.
/// </remarks>
public sealed class Perf(GameSession session, string[] args)
{
    private const double HiddenPart = 0.05;
    private const double MoonDate = 2480839.4900724962, OrbitDate = 2480825.260078446;

    private sealed record Scene(string Title, Action Start);

    private readonly GameCore g = session.G;
    private readonly CultureInfo _format = CultureInfo.InvariantCulture;

    private string Value(string option, string fallback)
    {
        var i = Array.IndexOf(args, option);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
    }

    public async Task Run()
    {
        var scenes = new Dictionary<string, Scene>
        {
            ["cockpit"] = new("Cockpit in orbit", CockpitInOrbit),
            ["landing"] = new("Moon landing", Landing),
            ["moon"] = new("Moon on foot", () => Walk(-850, -850, 0, -850, -700, true)),
            ["station"] = new("Daedalus station", () => Walk(0, -12, 38, 19, 9, false)),
        };
        var seconds = double.Parse(Value("--seconds", "20"), _format);
        var folder = Value("--out", OS.GetUserDataDir());
        DirAccess.MakeDirRecursiveAbsolute(folder);
        var window = session.GetWindow();
        window.Borderless = true;
        window.Size = new Vector2I(1280, 720);
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        var viewport = session.GetViewport().GetViewportRid();
        RenderingServer.ViewportSetMeasureRenderTime(viewport, true);
        g.Settings.DynamicRes = false;
        g.Settings.Grain = false;
        g.Settings.Resolution = 1;
        g.Ui?.Hud(false);

        var gpu = RenderingServer.GetVideoAdapterName();
        var results = new JsonObject();
        var table = new StringBuilder($"ECHOLOT, Godot {Engine.GetVersionInfo()["string"]}, {gpu}, {OS.GetProcessorName()}\n\n");
        table.AppendLine("Quality  Scene               median    95 %     cpu     gpu   draws  triangles   (ms)");
        foreach (var quality in Value("--quality", "mittel,niedrig").Split(','))
        {
            g.Settings.Quality = quality;
            foreach (var name in Value("--scenes", string.Join(',', scenes.Keys)).Split(','))
            {
                var scene = scenes[name];
                GD.Print($"{quality}: {scene.Title} …");
                scene.Start();
                await Settle();
                await Measure(Math.Min(seconds, 6), viewport); // warming up: shaders, tiles along the way
                scene.Start();
                await Settle();
                var r = await Measure(seconds, viewport);
                var line = string.Format(_format, "{0,-8} {1,-18} {2,7:0.0} {3,7:0.0} {4,7:0.0} {5,7:0.0} {6,7} {7,10}",
                    quality, scene.Title, r.Frame.Median, r.Frame.P95, r.Cpu.Median, r.Gpu.Median, r.Draws, r.Triangles);
                GD.Print(line);
                table.AppendLine(line);
                results[$"{quality}/{name}"] = JsonSerializer.SerializeToNode(r);
                session.GetViewport().GetTexture().GetImage().SavePng($"{folder}/perf-{quality}-{name}.png");
            }
        }
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmm", _format);
        var report = new JsonObject
        {
            ["gpu"] = gpu, ["driver"] = RenderingServer.GetVideoAdapterApiVersion(), ["cpu"] = OS.GetProcessorName(), ["system"] = OS.GetDistributionName(),
            ["seconds"] = seconds, ["scenes"] = results,
        };
        File.WriteAllText($"{folder}/perf-{stamp}.json", report.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        File.WriteAllText($"{folder}/perf-{stamp}.txt", table.ToString());
        GD.Print($"\n{table}\nWritten: {folder}/perf-{stamp}.txt and .json");
    }

    // ---------- Scenes ----------

    private void Begin(string body, double date)
    {
        g.World.Jd = date;
        g.World.Update(0);
        g.SetRef(body);
        g.World.Update(0);
        g.Rng = new Rng(4711);
        g.Pipeline.Fade = 1;
        g.Pipeline.ResetExposure = true;
        g.Get<IShipView>("shipView")?.Power(1);
    }

    private void CockpitInOrbit()
    {
        Begin("earth", OrbitDate);
        g.SetMode("flight");
        var flight = g.Get<Flight>("flight")!;
        flight.CancelAuto();
        flight.Cam = "cockpit";
        flight.ResetHead();
        g.Ship.Gear = g.Ship.GearTarget = 0;
        g.Ship.Lights = false;
        flight.Place(MathX.LatLonToDir(8, -166), 4.12e5);
        g.Ship.Pos = new DVec3(-6517465.050904759, 944011.1438121239, 1624986.5447423125);
        g.Ship.Quat = new DQuat(-0.5356302987360005, 0.5666410608883109, 0.5607966005382415, 0.27843358995657175).Normalized();
        flight.Locked = true;
    }

    /// <summary>The autopilot lands from 500 m and touches down shortly before the end.</summary>
    private void Landing()
    {
        Begin("moon", MoonDate);
        g.SetMode("flight");
        var flight = g.Get<Flight>("flight")!;
        flight.CancelAuto();
        flight.Locked = false;
        flight.Cam = "cockpit";
        flight.ResetHead();
        var target = g.Get<ISites>("sites")?.Site("daedalus")?.Anchor("landing") ?? OnMoon(0, -90);
        flight.Place(target.Normalized(), 500, 20 * MathX.Deg);
        g.Ship.Gear = g.Ship.GearTarget = 1;
        g.Ship.Lights = true;
        flight.StartAuto(target);
    }

    private void Walk(double east, double north, double heading, double toEast, double toNorth, bool run)
    {
        Begin("moon", MoonDate);
        g.Get<Flight>("flight")!.CancelAuto();
        var up = OnMoon(east, north).Normalized();
        g.Ship.Pos = up * -(g.World.Ref.R + 3e6);
        g.Ship.Vel = DVec3.Zero;
        g.SetMode("eva");
        var eva = g.Get<Eva>("eva")!;
        eva.Active = true;
        eva.View = "first";
        eva.LampAuto = eva.Lamp = false;
        eva.SetPose(OnMoon(east, north), heading * MathX.Deg);
        eva.Pitch = 0;
        _ = eva.GoTo(OnMoon(toEast, toNorth), run, run ? 1.2 : 1.2);
    }

    /// <summary>A point beside the Daedalus station, offsets in m.</summary>
    private DVec3 OnMoon(double east, double north)
    {
        var place = Places.Get("daedalus");
        var up = MathX.LatLonToDir(place.Lat, place.Lon);
        var (e, n) = MathX.EastNorth(up);
        var R = g.World.Ref.R;
        up = (up + e * (east / R) + n * (north / R)).Normalized();
        return up * (R + (g.Ground?.HeightAt(up) ?? 0));
    }

    // ---------- Measuring ----------

    /// <summary>Game time stands still until ground, rocks and models are there.</summary>
    private async Task Settle()
    {
        var steady = 0;
        for (var i = 0; i < 6000 && steady < 20; i++)
        {
            g.Step(1e-9);
            await session.ToSignal(session.GetTree(), SceneTree.SignalName.ProcessFrame);
            steady = session.Host.AllReady && (!g.World.Ref.Landable || (g.SurfaceReady && g.Terrain is { Pending: 0 })) ? steady + 1 : 0;
        }
        if (steady < 20) GD.Print("  not everything has loaded");
    }

    private sealed record Spread(double Median, double P95, double Mean, double Max);
    private sealed record Result(int Frames, Spread Frame, Spread Cpu, Spread Gpu, int Draws, int Triangles, int Width, int Height);

    private async Task<Result> Measure(double seconds, Rid viewport)
    {
        List<double> frames = new(20000), cpu = new(20000), gpu = new(20000);
        var clock = Stopwatch.StartNew();
        double last = 0;
        while (clock.Elapsed.TotalSeconds < seconds)
        {
            // Hidden frames for a while, then one that is shown, so that the system sees a living window.
            var until = clock.Elapsed.TotalSeconds + HiddenPart;
            var first = true;
            while (clock.Elapsed.TotalSeconds < until || first)
            {
                var now = clock.Elapsed.TotalSeconds;
                var dt = Math.Clamp(now - last, 0.0005, 0.1);
                last = now;
                g.Step(dt);
                cpu.Add((clock.Elapsed.TotalSeconds - now) * 1000);
                RenderingServer.ForceDraw(false, dt);
                var end = clock.Elapsed.TotalSeconds;
                if (!first) frames.Add((end - now) * 1000);
                first = false;
                gpu.Add(RenderingServer.ViewportGetMeasuredRenderTimeGpu(viewport));
            }
            await session.ToSignal(session.GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        var size = session.GetViewport().GetVisibleRect().Size;
        int Info(RenderingServer.RenderingInfo what) => (int)RenderingServer.GetRenderingInfo(what);
        return new Result(frames.Count, Of(frames), Of(cpu), Of(gpu), Info(RenderingServer.RenderingInfo.TotalDrawCallsInFrame),
            Info(RenderingServer.RenderingInfo.TotalPrimitivesInFrame), (int)size.X, (int)size.Y);
    }

    private static Spread Of(List<double> values)
    {
        if (values.Count == 0) return new Spread(0, 0, 0, 0);
        values.Sort();
        double At(double q) => values[Math.Min(values.Count - 1, (int)(q * values.Count))];
        return new Spread(At(0.5), At(0.95), values.Average(), values[^1]);
    }
}
