using System.IO.Compression;
using System.Text.Json;
using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Checks;

/// <summary>
/// Comes down to the Daedalus station as a ship does, goes away again and returns: the place is built below 40 km and taken
/// down above 60 km, no frame takes longer than 50 ms meanwhile, its anchors are where the browser version has them, its
/// obstacles and circles without rocks come and go, and walking there allocates nothing.
/// </summary>
public sealed class StationLoads : Check
{
    private const double LongestFrame = 50, Tolerance = 0.05, Dt = 1 / 60.0;

    private static readonly string[] Ours = ["sites", "Sites", "eva", "astronaut", "Astronaut", "footprints", "FootprintsView", "Things"];

    private GameCore g = null!;
    private RenderHost _host = null!;
    private DVec3 _up;
    private double _longest;
    private string _where = "";

    private Eva Eva => g.Get<Eva>("eva")!;
    private ISites Sites => g.Get<ISites>("sites")!;

    protected override async Task Run()
    {
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        g = new GameCore(new MemoryStorage(), 1) { Warn = (text, error) => Fail($"{text}: {error}") };
        g.Settings.DynamicRes = false;
        _host = Main.BuildPicture(Root, g);
        g.Add(new Eva(g));
        Main.AddPictureSystems(Root, g, _host);
        g.SetRef("moon");
        g.SetMode("cinematic");
        var place = Places.Get("daedalus");
        _up = MathX.LatLonToDir(place.Lat, place.Lon);
        View(90000);
        var init = g.Init();
        // On a new computer everything is compiled now, also the ship: that may take a while, but nobody flies yet.
        await Until(() => init.IsDone && g.SurfaceReady && _host.AllReady, "ground from 90 km", 60);
        // The figure loads at the start as well.
        for (var i = 0; i < 60; i++) await Frame(1e-9);
        Expect(Sites.Site("daedalus") is null, "the station is loaded from 90 km already");
        var ready = Sites.WhenReady("daedalus");
        var events = 0;
        g.Events.On("site", (IdEvent? e) => events += e?.Id == "daedalus" ? 1 : 0);

        // Down to 25 km in 100 frames, then stand there until the station has been drawn for a while.
        _longest = 0;
        await Fly(90000, 25000, 100);
        await Until(() => Sites.Site("daedalus") is not null, "station");
        await Fly(25000, 2000, 60);
        Report("first time");
        Expect(ready is { IsDone: true, IsFailed: false } && events == 1, $"WhenReady {ready.IsDone}, {events} events");
        var site = Sites.Site("daedalus")!;
        Anchors(site);
        var solid = Eva.Colliders.Count;
        Expect(solid == 3, $"{solid} obstacles instead of 3");

        site.Call("openRack");
        site.Call("takeCore");
        await Fly(2000, 70000, 100);
        Expect(Sites.Site("daedalus") is null, "the station is still there from 70 km");
        Expect(Eva.Colliders.Count == 0, $"{Eva.Colliders.Count} obstacles are left");
        Expect(site.Anchor("rack") is null, "an anchor of an unloaded place");
        _longest = 0;
        await Fly(70000, 25000, 60);
        await Until(() => Sites.Site("daedalus") is not null, "station again");
        await Fly(25000, 2000, 60);
        Report("second time");
        Expect(Sites.Site("daedalus") == site, "another object after loading again");
        Expect(Eva.Colliders.Count == solid, $"{Eva.Colliders.Count} obstacles after loading again");
        Expect(!((Node3D)_host.FindChild("core", true, false)).Visible, "the core is back after loading again");

        await Walk(site);
    }

    private void View(double height)
    {
        g.View.Pos = _up * (Bodies.Get("moon").R + height);
        g.View.Quat = MathX.LookQuat(-_up, MathX.EastNorth(_up).North);
    }

    private async Task Frame(double dt)
    {
        var start = Time.GetTicksUsec();
        var compiled = Compiled();
        g.Step(dt);
        var step = (Time.GetTicksUsec() - start) / 1000.0;
        await Root.ToSignal(Root.GetTree(), SceneTree.SignalName.ProcessFrame);
        var ms = (Time.GetTicksUsec() - start) / 1000.0;
        if (ms > 45) GD.Print($"     {ms:0.0} ms, {step:0.0} of them the step, {Compiled() - compiled} pipelines, {(g.View.Pos.Length - Bodies.Get("moon").R) / 1000:0.0} km");
        if (ms <= _longest) return;
        _longest = ms;
        _where = $"{(g.View.Pos.Length - Bodies.Get("moon").R) / 1000:0.0} km, station {(Sites.Site("daedalus") is null ? "not ready" : "ready")}";
    }

    private static ulong Compiled() => RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.PipelineCompilationsMesh)
        + RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.PipelineCompilationsSurface) + RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.PipelineCompilationsDraw);

    private async Task Fly(double from, double to, int frames)
    {
        for (var i = 1; i <= frames; i++)
        {
            View(from * Math.Pow(to / from, (double)i / frames));
            await Frame(Dt);
        }
    }

    private async Task Until(Func<bool> done, string what, double seconds = 20)
    {
        var end = Time.GetTicksMsec() + seconds * 1000;
        while (!done())
        {
            if (Time.GetTicksMsec() > end) throw new TimeoutException(what);
            await Frame(1e-9);
        }
        for (var i = 0; i < 20; i++) await Frame(1e-9);
    }

    private void Report(string when)
    {
        GD.Print($"     {when}: longest frame {_longest:0.0} ms ({_where})");
        Expect(_longest <= LongestFrame, $"{when}: a frame of {_longest:0.0} ms");
    }

    private void Anchors(ISite site)
    {
        using var zipped = new GZipStream(File.OpenRead(ProjectSettings.GlobalizePath("res://") + "../goldens/site-daedalus.json.gz"), CompressionMode.Decompress);
        foreach (var a in JsonDocument.Parse(zipped).RootElement.GetProperty("anchors").EnumerateObject())
        {
            var web = new DVec3(a.Value[0].GetDouble(), a.Value[1].GetDouble(), a.Value[2].GetDouble());
            var off = site.Anchor(a.Name)?.DistanceTo(web) ?? double.PositiveInfinity;
            Expect(off <= Tolerance, $"anchor {a.Name} is {off} m off");
        }
    }

    /// <summary>Ten seconds on foot past the station, with figure, prints and dust.</summary>
    private async Task Walk(ISite site)
    {
        _longest = 0;
        var start = new DVec3(8, 1, 8).Rotate(site.Quat) + site.Origin;
        Eva.SetPose(start, 0.5);
        g.SetMode("eva");
        Eva.SetPose(start, 0.5);
        await Until(() => _host.AllReady, "figure");
        Report("on foot");
        g.Input.Virtual["forward"] = 1;
        for (var i = 0; i < 120; i++) await Frame(Dt);
        var used = new List<long>();
        for (var i = 0; i < 480; i++)
        {
            if (i == 240) Eva.View = "third";
            var before = GC.GetAllocatedBytesForCurrentThread();
            g.Step(Dt);
            var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            await Root.ToSignal(Root.GetTree(), SceneTree.SignalName.ProcessFrame);
            if (i is < 240 or >= 260) used.Add(bytes);   // the change of the view may
        }
        GD.Print($"     walking: {used.Average():0} bytes per frame, median {used.Order().ElementAt(used.Count / 2)}");
        // Tiles and rocks that arrive on the way may allocate; what belongs to station and figure may not.
        foreach (var who in WhoAllocates()) Expect(!Ours.Any(who.StartsWith), who + " allocates in every frame");
        Expect(site.Origin.DistanceTo(Eva.Pos) < 60 && Eva.Grounded, "the figure got lost");
    }

    /// <summary>Calls every system and part of the picture on its own and names those that allocate.</summary>
    private List<string> WhoAllocates()
    {
        var found = new List<string>();
        // Until now the figure walked; the calls below repeat one moment.
        void Try(string who, Action call)
        {
            call();
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 20; i++) call();
            var bytes = (GC.GetAllocatedBytesForCurrentThread() - before) / 20;
            if (bytes == 0) return;
            GD.Print($"       {who}: {bytes} bytes");
            found.Add(who);
        }
        foreach (var s in g.Systems)
        {
            Try(s.Name + ".Update", () => s.Update(Dt));
            Try(s.Name + ".Late", () => s.Late(Dt));
        }
        foreach (var part in _host.Parts)
        {
            Try(part.GetType().Name + ".CameraFixed", () => part.CameraFixed(Dt));
            Try(part.GetType().Name + ".FrameDone", () => part.FrameDone(Dt));
        }
        Try("host.CameraFixed", () => ((IFrameHost)_host).CameraFixed(Dt));
        Try("host.FrameDone", () => ((IFrameHost)_host).FrameDone(Dt));
        Try("world", () => g.World.Update(Dt));
        Try("input", () =>
        {
            g.Input.BeginFrame(Dt);
            g.Input.EndFrame();
        });
        Try("tasks", () => g.Tasks.Run());
        Try("whole step", () => g.Step(Dt));
        return found;
    }
}
