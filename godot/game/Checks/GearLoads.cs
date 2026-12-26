using System.Text.Json.Nodes;
using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Core.World;
using Echolot.Game.Entities;
using Echolot.Game.Entities.Gear;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Checks;

/// <summary>
/// Prospectors, listening posts, their preview, cables, ropes and anchors of a mast, as far as they go without a picture:
/// they appear with the state of the game, their parts are where the core says, and nothing is left behind. Works with
/// --headless.
/// </summary>
public sealed class GearLoads : Check
{
    private const double Dt = 1 / 30.0;

    /// <summary>A smooth sphere as ground.</summary>
    private sealed class Ball(double r) : ITerrain
    {
        public double HeightAt(in DVec3 dir) => 0;
        public double Altitude(in DVec3 pos) => pos.Length - r;
        public DVec3 NormalAt(in DVec3 pos, double eps = 1) => pos.Normalized();
        public int Pending => 0;
        public int Drawn => 1;
        public bool NearReady => true;
        public double? SeaLevel => null;
    }

    private GameCore g = null!;
    private RenderHost _host = null!;
    private StorySystem _story = null!;
    private Things _things = null!;
    private ProspectorsView _prospectors = null!;
    private DVec3 _up, _east, _foot;

    protected override async Task Run()
    {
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

    private async Task Round()
    {
        g = new GameCore(new MemoryStorage(), 7) { Warn = (text, error) => Fail($"{text}: {error?.Message}") };
        _host = new RenderHost();
        Root.AddChild(_host);
        _host.Setup(g);
        TaskQueue.Current = g.Tasks;
        var pose = new AstronautPose(g);
        g.Add(new Eva(g));
        g.Add(new Machines(g));
        g.Add(new Posts(g));
        g.Add(new Storm(g));
        _story = g.Add(new StorySystem(g));
        var astronaut = new Astronaut(g, _host, pose);
        _host.Add(astronaut);
        _things = new Things(g, _host, astronaut, pose);
        _host.Add(_things);
        _prospectors = new ProspectorsView(g, _host, g.Add(new MachineSparks(g)));
        _host.Add(_prospectors);
        await WarmUp();
        Go("moon");
        await Machine();
        await Post();
        await Preview();
        await Cable();
        Go("titan");
        await Rig();
        Root.RemoveChild(_host);
        _host.Free();
    }

    private void Go(string id)
    {
        g.SetRef(id);
        (g.Terrain, g.SurfaceId, g.SurfaceReady) = (new Ball(g.World.Ref.R), id, true);
        _up = new DVec3(0.3, 0.6, 0.5).Normalized();
        _east = MathX.EastNorth(_up).East;
        _foot = _up * g.World.Ref.R;
        g.View.Pos = _foot + _up * 1.7;
        g.World.Camera = g.View.Pos;
    }

    private async Task WarmUp()
    {
        var init = new GearWarmUp(_host, _things, _prospectors).Init();
        // The figure loads at the same time and warms up at the same camera. So wait until all is quiet, and not only the gear.
        var quiet = 0;
        for (var i = 0; i < 1500 && quiet < 10; i++)
        {
            await NextFrame();
            g.Tasks.Run();
            quiet = init.IsDone && Assets.Idle && _host.Camera.GetChildCount() == 0 ? quiet + 1 : 0;
        }
        Expect(init.IsDone, "the warm-up does not end");
        Expect(_host.Camera.GetChildCount() == 0, "samples are left over");
    }

    /// <summary>The systems of the core and then the picture, as in a frame of the game.</summary>
    private async Task Frames(int n)
    {
        for (var i = 0; i < n; i++)
        {
            g.Tasks.Run();
            g.Step(Dt);
            foreach (var part in (IRenderPart[])[_things, _prospectors]) part.FrameDone(Dt);
        }
        await NextFrame();
    }

    /// <summary>Nothing on the heap per frame. The smallest of many frames counts, because the runtime itself allocates now and then.</summary>
    private void Allocations(string what, IRenderPart part)
    {
        var least = long.MaxValue;
        for (var i = 0; i < 40; i++)
        {
            g.Step(Dt);
            var before = GC.GetAllocatedBytesForCurrentThread();
            part.FrameDone(Dt);
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        GD.Print($"info {what}: {least} bytes per frame");
        Expect(least == 0, $"{what}: {least} bytes per frame");
    }

    private double Far(Node3D node, in DVec3 place)
    {
        using var probe = new Node3D();
        _host.Place(probe, place);
        var far = node.Position.DistanceTo(probe.Position);
        probe.Free();
        return far;
    }

    private async Task Machine()
    {
        var machines = g.Get<Machines>("machines")!;
        var at = Ground(6);
        var x = machines.Spawn(new MachineOrder("check", "moon", 3, true, At: () => at));
        await Frames(3);
        if (_prospectors.Models.Count != 1)
        {
            Fail("no prospector to be seen");
            return;
        }
        var model = _prospectors.Models[0];
        Expect(model.Root.Visible && Far(model.Root, x.Pos) < 1e-3, "the prospector is not where the core has it");
        var foot = (Node3D)model.Root.FindChild("fuss_1", true, false);
        Expect(foot.GetParent().Name == "rumpf", "the feet do not hang on the hull");
        Expect(((Node3D)model.Root.FindChild("batterie", true, false)).Visible == x.Battery, "wrong battery");
        Allocations("prospector", _prospectors);
        machines.Remove("check");
        await Frames(2);
        Expect(_prospectors.Models.Count == 0, "the prospector does not go");
    }

    private DVec3 Ground(double east) => (_foot + _east * east).Normalized() * g.World.Ref.R;

    private void Record(string id, string kind, double east)
    {
        var (lat, lon) = MathX.DirToLatLon(Ground(east));
        if (_story.Flags["posts"] is not JsonObject posts) _story.Flags["posts"] = posts = [];
        posts[id] = new JsonObject { ["body"] = g.World.Ref.Id, ["k"] = kind, ["lat"] = lat, ["lon"] = lon, ["h"] = 0.7 };
    }

    private async Task Post()
    {
        foreach (var kind in (string[])["antenne", "posten", "mast"])
        {
            Record("check", kind, 5);
            await Frames(20);
            if (_things.Posts.Models.Count != 1)
            {
                Fail($"{kind}: {_things.Posts.Models.Count} posts to be seen");
                return;
            }
            var model = _things.Posts.Models[0];
            var led = (MeshInstance3D)model.Root.FindChild("led", true, false);
            Expect(led is { Visible: true } && led.MaterialOverride is not null, kind + ": no lamp");
            var hull = PostModel.Meshes(model.Root).First(m => m != led);
            Expect(hull.MaterialOverride is null, kind + " is folded though it stands");
            Allocations(kind, _things);
            g.Get<Posts>("posts")!.Take("check");
            await Frames(8);
            Expect(hull.MaterialOverride is ShaderMaterial bending && bending.Shader == ModelMaterials.Shader("post_bend"), kind + " is not folded when it is taken down");
            if (kind == "mast") Allocations("mast that is taken down", _things);
            await Frames(80);
            Expect(_things.Posts.Models.Count == 0, kind + " does not go");
        }
    }

    private async Task Preview()
    {
        g.SetMode("eva");
        var eva = g.Get<Eva>("eva")!;
        (eva.Active, eva.Pos, eva.Up, eva.Fwd) = (true, _foot, _up, _east);
        g.Ship.Pos = Ground(-200);
        var session = g.Get<Posts>("posts")!.Place(new PostOrder("check", "moon", "posten", () => Ground(40), new PostSound(5)));
        await Frames(4);
        var node = _things.Posts.Preview.Node;
        Expect(node is { Visible: true } && Far(node, session.Pos) < 1e-3, "no preview");
        Allocations("preview", _things);
        session.Cancel();
        await Frames(1);
        Expect(node is { Visible: false }, "the preview does not go");
        eva.Active = false;
        g.SetMode("cinematic");
    }

    private async Task Cable()
    {
        Record("check", "posten", 12);
        _story.Carry.Stand("source", "quelle", Ground(4), Ground(12), "check");
        await Frames(30);
        Expect(_things.Cables.Count == 1, "no cable to the post");
        Allocations("cable", _things);
        g.Get<Posts>("posts")!.Take("check");
        await Frames(2);
        Expect(_things.Cables.Count == 0, "the cable stays without its post");
        _story.Carry.Remove("source");
        await Frames(2);
    }

    private async Task Rig()
    {
        Record("titan", "mast", 9);
        var storm = g.Get<Storm>("storm")!;
        storm.Begin(Ground(9), 0.5);
        await Frames(4);
        var view = _things.Posts.Rig;
        if (storm.Rig is null || view.Root is null)
        {
            Fail("no ropes at the mast");
            return;
        }
        Expect(view.Root.GetChildCount() == 4 && view.Root.GetChildren().All(c => c.Name != "Node3D"), "ropes or anchors are missing");
        Expect(Far(view.Root, storm.Mast) < 1e-3, "the ropes are not at the mast");
        // The clock of the storm only runs outside.
        g.SetMode("eva");
        g.Get<Eva>("eva")!.SetPose(_foot, 0);
        await Frames(60);
        if (storm.Rig is null)
        {
            Fail("the ropes are gone in the storm");
            return;
        }
        var version = storm.Rig.Version;
        Allocations("ropes in the wind", _things);
        Expect(storm.Rig.Version >= version + 30, "the ropes hang still");
        g.SetMode("cinematic");
        g.SetRef("moon");
        await Frames(1);
        Expect(view.Root is null, "the ropes do not go");
    }
}
