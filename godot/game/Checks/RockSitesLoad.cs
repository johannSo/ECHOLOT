using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Echolot.Core.World.Sites;
using Echolot.Game.Render;
using Godot;
using Surface = Echolot.Game.Render.Surface;

namespace Echolot.Game.Checks;

/// <summary>
/// Candor Chasma and Ligeia Mare come and go twice: built from 25 km, with obstacles, anchors and the hooks of the story;
/// the cave darkens the surroundings, veil and rafts are there up close, a frame there allocates nothing, and nothing is
/// left once the camera is far away. Times of frames are only printed: they mean something on a quiet computer.
/// </summary>
public sealed class RockSitesLoad : Check
{
    private const double Dt = 1 / 60.0;

    private GameCore g = null!;
    private RenderHost _host = null!;
    private DVec3 _up;
    private double _longest;

    private Eva Eva => g.Get<Eva>("eva")!;
    private ISites Sites => g.Get<ISites>("sites")!;

    protected override async Task Run()
    {
        g = new GameCore(new MemoryStorage(), 1) { Warn = (text, error) => Fail($"{text}: {error}") };
        g.Settings.DynamicRes = false;
        // Only what the places need: the stages after the picture want a graphics card.
        _host = new RenderHost();
        Root.AddChild(_host);
        _host.Setup(g);
        TaskQueue.Current = g.Tasks;
        var shadows = new SunShadows(g, _host);
        _host.Add(shadows);
        var surface = new Surface(g, _host, shadows);
        _host.Add(surface);
        _host.Add(g.Add(new Rocks(g, _host, surface, shadows)));
        _host.Add(_host.Sky = new EnvSky(g, _host.Environment));
        g.Add(new Eva(g));
        g.Add(new Storm(g));
        _host.Add(g.Add(new Entities.Scenery.Sites(g, _host)));
        g.SetMode("cinematic");
        Aim("candor");
        var init = g.Init();
        await Until(() => init.IsDone, "start", 60);

        await Twice("candor", ["landing", "overhang", "biofilm"], Cave);
        await Twice("ligeia", ["landing", "shore", "film"], Shore);
    }

    private void Aim(string id)
    {
        var place = Places.Get(id);
        g.SetRef(place.Body);
        _up = MathX.LatLonToDir(place.Lat, place.Lon);
        View(70000);
    }

    private void View(double height)
    {
        g.View.Pos = _up * (g.World.Ref.R + height);
        g.View.Quat = MathX.LookQuat(-_up, MathX.EastNorth(_up).North);
    }

    private async Task Frame(double dt)
    {
        var start = Time.GetTicksUsec();
        g.Step(dt);
        await NextFrame();
        _longest = Math.Max(_longest, (Time.GetTicksUsec() - start) / 1000.0);
    }

    private async Task Until(Func<bool> done, string what, double seconds = 40)
    {
        var end = Time.GetTicksMsec() + seconds * 1000;
        while (!done())
        {
            if (Time.GetTicksMsec() > end) throw new TimeoutException(what);
            await Frame(1e-9);
        }
        for (var i = 0; i < 20; i++) await Frame(1e-9);
    }

    private async Task Twice(string id, string[] anchors, Func<ISite, Task> look)
    {
        Aim(id);
        await Until(() => g.SurfaceReady, "ground of " + g.World.Ref.Id, 60);
        var root = _host.FindChild("Site_" + id, true, false) as Node3D;
        Expect(root is null || root.GetChildCount() == 0, id + " is there from 70 km");
        ISite? first = null;
        double resources = 0;
        for (var round = 1; round <= 2; round++)
        {
            _longest = 0;
            View(25000);
            await Until(() => Sites.Site(id) is not null, id);
            var site = Sites.Site(id)!;
            first ??= site;
            Expect(site == first, id + ": another object after loading again");
            root = (Node3D)_host.FindChild("Site_" + id, true, false);
            var meshes = root.FindChildren("*", nameof(GeometryInstance3D), true, false).Count;
            GD.Print($"     {id}, round {round}: {meshes} meshes, {Eva.Colliders.Count} obstacles, longest frame {_longest:0.0} ms");
            Expect(Eva.Colliders.Count > 0, id + " has no obstacles");
            foreach (var name in anchors) Expect(site.Anchor(name) is { } at && at.DistanceTo(site.Origin) < 200, $"{id}: anchor {name}");
            await look(site);

            View(70000);
            await Until(() => Sites.Site(id) is null, id + " gone");
            Expect(root.GetChildCount() == 0, $"{id}: {root.GetChildCount()} nodes are left");
            Expect(Eva.Colliders.Count == 0, $"{id}: {Eva.Colliders.Count} obstacles are left");
            Expect(site.Anchor(anchors[0]) is null, "an anchor of an unloaded place");
            Expect(Sites.OpenSky == 1, id + ": the sky stays closed");
            GC.Collect();
            GC.WaitForPendingFinalizers();
            await Frame(1e-9);
            var left = Performance.GetMonitor(Performance.Monitor.ObjectResourceCount);
            GD.Print($"     {id}, round {round}: {left} resources afterwards");
            if (round == 2) Expect(left <= resources + 5, $"{id}: {left - resources} resources more than after the first time");
            resources = left;
        }
    }

    /// <summary>Camera 1.7 m above an anchor, moved in the axes of the place.</summary>
    private void Stand(ISite site, string anchor, DVec3 off, string towards)
    {
        g.View.Pos = site.Anchor(anchor)!.Value + (off + DVec3.UnitY * 1.7).Rotate(site.Quat);
        g.View.Quat = MathX.LookQuat((site.Anchor(towards)!.Value - g.View.Pos).Normalized(), _up);
    }

    private async Task Cave(ISite site)
    {
        Stand(site, "biofilm", new DVec3(0, -1.7, 3), "biofilm");
        for (var i = 0; i < 120; i++) await Frame(Dt);
        var sky = _host.Sky.Intensity;
        GD.Print($"     in the cave: sky {Sites.OpenSky:0.000}, light from the surroundings {sky:0.000}");
        Expect(Sites.OpenSky < 0.5 && Math.Abs(sky - Sites.OpenSky) < 0.02, "it is not dark in the cave");
        Expect(Shown("MarsMat"), "no veil");
        site.Call("light", true);
        site.Call("react");
        for (var i = 0; i < 60; i++) await Frame(Dt);
        AllocatesNothing("candor");
        Stand(site, "landing", default, "overhang");
        for (var i = 0; i < 240; i++) await Frame(Dt);
        Expect(!Shown("MarsMat"), "the veil is drawn from the landing place");
    }

    private async Task Shore(ISite site)
    {
        Stand(site, "shore", default, "film");
        for (var i = 0; i < 30; i++) await Frame(Dt);
        Expect(Shown("TitanFilm"), "no rafts");
        Expect(site.Call("free", site.Anchor("shore")!.Value, 0.45) is bool, "free gives no answer");
        site.Call("measure", true);
        for (var i = 0; i < 60; i++) await Frame(Dt);
        AllocatesNothing("ligeia");
        site.Call("measure", false);
    }

    private bool Shown(string node) => _host.FindChild(node, true, false) is Node3D { Visible: true };

    private void AllocatesNothing(string id)
    {
        Sites.Update(Dt);
        Sites.Late(Dt);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 50; i++)
        {
            Sites.Update(Dt);
            Sites.Late(Dt);
        }
        var bytes = (GC.GetAllocatedBytesForCurrentThread() - before) / 50;
        Expect(bytes == 0, $"{id} allocates {bytes} bytes per frame");
    }
}
