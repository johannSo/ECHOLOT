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
/// For checks of places: a session with nothing but what they need. Every place comes and goes twice: built from 25 km, with
/// obstacles and anchors, looked at up close, and nothing is left once the camera is far away. Times of frames are only
/// printed: they mean something on a quiet computer.
/// </summary>
public abstract class SitesCheck : Check
{
    protected const double Dt = 1 / 60.0;

    protected GameCore g = null!;
    protected RenderHost _host = null!;
    private DVec3 _up;
    private double _longest;
    /// <summary>What was drawn behind the loading screen, see <see cref="Kinds"/>.</summary>
    private readonly HashSet<string> _warmed = [];

    protected Eva Eva => g.Get<Eva>("eva")!;
    protected ISites Sites => g.Get<ISites>("sites")!;

    /// <param name="first">Where the camera is while everything starts.</param>
    protected async Task Start(string first)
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
        _host.Camera.ChildEnteredTree += thing => Callable.From(() => _warmed.UnionWith(AllKinds(thing))).CallDeferred();
        _host.Add(g.Add(new Entities.Scenery.Sites(g, _host)));
        g.SetMode("cinematic");
        Aim(first);
        var init = g.Init();
        await Until(() => init.IsDone, "start", 60);
    }

    /// <summary>
    /// What the engine compiles for a thing: shader, layout of the points, single or many. A kind that is only met on the
    /// way to the place stops the picture there.
    /// </summary>
    private static IEnumerable<string> Kinds(GeometryInstance3D node)
    {
        var many = node is MultiMeshInstance3D;
        if ((many ? ((MultiMeshInstance3D)node).Multimesh?.Mesh : (node as MeshInstance3D)?.Mesh) is not ArrayMesh mesh) yield break;
        for (var i = 0; i < mesh.GetSurfaceCount(); i++)
        {
            var material = node.MaterialOverride ?? (node as MeshInstance3D)?.GetSurfaceOverrideMaterial(i) ?? mesh.SurfaceGetMaterial(i);
            var shader = (material as ShaderMaterial)?.Shader.ResourcePath.GetFile() ?? material?.GetType().Name;
            // The lowest 13 bits say what the points carry; the kinds of the custom numbers follow.
            var layout = (long)mesh.SurfaceGetFormat(i) & 0x1FFFFFF;
            yield return $"{shader} {mesh.SurfaceGetPrimitiveType(i)} {layout:x}{(many ? " many" : "")}";
            if (node.CastShadow != GeometryInstance3D.ShadowCastingSetting.Off) yield return $"{shader} {mesh.SurfaceGetPrimitiveType(i)} {layout:x}{(many ? " many" : "")} casts";
        }
    }

    private static IEnumerable<string> AllKinds(Node root) => root.FindChildren("*", nameof(GeometryInstance3D), true, false).Cast<GeometryInstance3D>().SelectMany(Kinds);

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

    protected async Task Frame(double dt)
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

    /// <param name="id">The place.</param>
    /// <param name="anchors">Points it must have.</param>
    /// <param name="look">What to look at up close.</param>
    /// <param name="reach">All anchors are nearer to the origin than this, in m.</param>
    /// <param name="away">What the story does while the place is taken down between the two visits.</param>
    /// <param name="back">What has to be seen of that as soon as it stands again.</param>
    protected async Task Twice(string id, string[] anchors, Func<ISite, Task> look, double reach = 200, Action<ISite>? away = null, Action? back = null)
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
            var ready = Sites.WhenReady(id);
            Expect(!ready.IsDone, $"{id}, round {round}: ready before it is there");
            View(25000);
            await Until(() => Sites.Site(id) is not null, id);
            Expect(ready.IsDone && ready.Value == Sites.Site(id), $"{id}, round {round}: whoever waited for it does not get it");
            var site = Sites.Site(id)!;
            first ??= site;
            Expect(site == first, id + ": another object after loading again");
            root = (Node3D)_host.FindChild("Site_" + id, true, false);
            var meshes = root.FindChildren("*", nameof(GeometryInstance3D), true, false).Count;
            GD.Print($"     {id}, round {round}: {meshes} meshes, {Eva.Colliders.Count} obstacles, longest frame {_longest:0.0} ms");
            Expect(Eva.Colliders.Count > 0, id + " has no obstacles");
            if (round == 1) foreach (var kind in AllKinds(root).Distinct().Where(k => !_warmed.Contains(k))) Fail($"{id}: not drawn behind the loading screen: {kind}");
            foreach (var name in anchors) Expect(site.Anchor(name) is { } at && at.DistanceTo(site.Origin) < reach, $"{id}: anchor {name}");
            if (round == 2) back?.Invoke();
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
            if (round == 1) away?.Invoke(site);
        }
    }

    /// <summary>Camera 1.7 m above an anchor, moved in the axes of the place.</summary>
    protected void Stand(ISite site, string anchor, DVec3 off, string towards)
    {
        g.View.Pos = site.Anchor(anchor)!.Value + (off + DVec3.UnitY * 1.7).Rotate(site.Quat);
        g.View.Quat = MathX.LookQuat((site.Anchor(towards)!.Value - g.View.Pos).Normalized(), _up);
    }

    protected bool Shown(string node) => _host.FindChild(node, true, false) is Node3D { Visible: true };

    protected void AllocatesNothing(string id)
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
