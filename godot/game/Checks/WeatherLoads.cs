using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Echolot.Game.Entities;
using Echolot.Game.Render;
using Echolot.Game.Render.Post;
using Godot;

namespace Echolot.Game.Checks;

/// <summary>
/// Particles, lightning, ice, sparks, tracks and the gust front, as far as they go without a picture: every view builds its
/// meshes, shows and hides itself with the state of the game, hands every number to its shader, and leaves nothing behind.
/// Works with --headless; with a graphics card it also counts the memory there.
/// </summary>
public sealed class WeatherLoads : Check
{
    /// <summary>Set by the engine's own object, not by a number: the rows.</summary>
    private const string Rows = "uRing";

    protected override async Task Run()
    {
        await Round();
        await Round();
        var before = await Objects();
        var memory = Memory();
        await Round();
        await Round();
        var after = await Objects();
        GD.Print($"info {before} objects of the engine after the second round, {after} after the fourth; {memory:0.0} and {Memory():0.0} MB on the graphics card");
        Expect(after <= before + 5, $"{after - before} objects are left over");
        Expect(Memory() <= memory + 1, $"{Memory() - memory:0.0} MB are left over on the graphics card");
    }

    /// <summary>In MB; 0 with --headless.</summary>
    private static double Memory() => RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.VideoMemUsed) / 1e6;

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
        var g = new GameCore(new MemoryStorage(), 7) { Warn = (text, error) => Fail($"{text}: {error?.Message}") };
        var host = new RenderHost();
        Root.AddChild(host);
        host.Setup(g);
        TaskQueue.Current = g.Tasks;
        g.World.SetRef("enceladus");
        g.Ship.Pos = new DVec3(0, -1, 0) * (g.World.Ref.R + 5000);
        g.World.Camera = g.Ship.Pos + new DVec3(0, 0, 20);
        g.World.Update(0);
        g.Light.SunDir = new DVec3(0.4, 0.5, 0.6).Normalized();
        await Particles(g, host);
        await Lightning(g, host);
        await Ice(g, host);
        await Machine(g, host);
        await Front(g, host);
        Root.RemoveChild(host);
        host.Free();
    }

    private static void Draw(RenderHost host, IRenderPart part)
    {
        if (!host.Parts.Contains(part)) host.Add(part);
        part.FrameDone(0.02);
    }

    /// <summary>Nothing may be allocated per frame: calculating the thing and handing it to the graphics card.</summary>
    private void Steady(string name, Action frame)
    {
        var least = long.MaxValue;
        for (var i = 0; i < 40; i++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            frame();
            if (i >= 20) least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Expect(least == 0, $"{name} allocates {least} bytes per frame");
    }

    /// <summary>Behind the loading screen, as in a session: the frames have to run on meanwhile.</summary>
    private async Task Warm(GameCore g, RenderHost host, params Node3D[] samples)
    {
        var done = false;
        async GameTask Do()
        {
            await WarmUp.Draw(host, samples);
            done = true;
        }
        _ = Do();
        for (var i = 0; i < 200 && !done; i++)
        {
            await NextFrame();
            g.Tasks.Run();
        }
        Expect(done, "the warm-up does not end");
        await NextFrame();
        Expect(host.Camera.GetChildCount() == 0, "samples are left over");
    }

    private static Node3D Find(RenderHost host, string name) => (Node3D)host.FindChild(name, true, false);

    /// <summary>Whatever the shader asks for has a value, or is a number that is zero until the first frame.</summary>
    private void Asked(RenderHost host, string node)
    {
        var material = (ShaderMaterial)((GeometryInstance3D)Find(host, node)).MaterialOverride;
        var names = material.Shader.GetShaderUniformList().Select(u => u.AsGodotDictionary()["name"].AsString()).ToArray();
        Expect(names.Length > 0, node + ": the shader has no uniforms, so it does not compile");
        if (names.Contains(Rows)) Expect(material.GetShaderParameter(Rows).VariantType != Variant.Type.Nil, node + " has no rows");
    }

    private async Task Particles(GameCore g, RenderHost host)
    {
        var flurry = new Flurry();
        var view = new FlurryView(host, flurry, 1100);
        Draw(host, view);
        var node = Find(host, "flurry");
        Expect(!node.Visible, "particles without a reason");
        Expect(((MeshInstance3D)node).Mesh.SurfaceGetArrays(0)[(int)Mesh.ArrayType.Vertex].AsVector3Array().Length == 2200, "wrong number of lines");
        flurry.Update(g, g.World.Camera, 0.5, 1, DVec3.UnitX, 0.02, DVec3.One);
        Draw(host, view);
        Expect(node.Visible, "no particles");
        Asked(host, "flurry");
        foreach (var id in (string[])["enceladus", "io", "triton"])
        {
            g.World.SetRef(id);
            g.World.Update(0);
            var foot = PlumeSources.Of(id)[0].Dir * (g.World.Ref.R + 500);
            var plumes = new Plumes(g);
            var stage = new FlurryView(host, plumes.Flurry, 100);
            Steady("plumes of " + id, () =>
            {
                g.World.Camera = foot;
                plumes.Late(0.02);
                Draw(host, stage);
            });
            Expect(plumes.Body == id && plumes.Here > 0.002, $"{id}: the camera is not in a plume");
        }
        g.World.SetRef("enceladus");
        g.World.Update(0);
        g.World.Camera = g.Ship.Pos + new DVec3(0, 0, 20);
        await Warm(g, host, view.Sample());
        flurry.Hide();
        Draw(host, view);
        Expect(!node.Visible, "particles do not go");
    }

    private async Task Lightning(GameCore g, RenderHost host)
    {
        var view = new BoltView(g, host);
        Draw(host, view);
        var node = (MeshInstance3D)Find(host, "bolt");
        Expect(!node.Visible, "lightning without a stroke");
        await Warm(g, host, view.Sample());
        var bolt = new BoltPath(g.Rng, g.Ship.Pos, DVec3.UnitY);
        using var mesh = BoltView.Build(bolt.Positions, bolt.Directions, bolt.Sides);
        Expect(mesh.SurfaceGetArrayLen(0) == bolt.Positions.Length / 3 && bolt.Positions.Length >= 120 * 18, "mesh of the lightning");
        Asked(host, "bolt");
    }

    private async Task Ice(GameCore g, RenderHost host)
    {
        var view = new IceView(g, host);
        Draw(host, view);
        Expect(!Find(host, "ice").Visible, "ice without a fight");
        var fight = g.Add(new IceFight(g));
        fight.Begin(() => null);
        Draw(host, view);
        Expect(Find(host, "ice").Visible, "no ice");
        fight.Debris!.Burst(new IceChunk { Live = true, Offset = new DVec3(0, 0, -60), R = 3 }, false);
        fight.Debris.Update(0.02, fight.Pieces);
        Draw(host, view);
        Expect(Find(host, "ice_splinters").Visible && Find(host, "ice_mist").Visible, "no splinters and no mist");
        Expect(!Find(host, "ice_ray").Visible, "a beam without a target");
        Steady("ice", () =>
        {
            fight.Debris.Update(0.001, fight.Pieces);
            fight.Debris.Late(fight.Pieces.Count > 0 ? fight.Pieces[0] : null, 0.001);
            Draw(host, view);
        });
        foreach (var name in (string[])["ice_pieces", "ice_splinters", "ice_mist", "ice_ray"]) Asked(host, name);
        Expect(host.FindChild("ice_ray_2", true, false) is null, "a beam of a friend, but nobody is there");
        ref var ray = ref fight.Debris.Others[2];
        (ray.From, ray.To, ray.Strength) = (new DVec3(0, 6, 4), new DVec3(0, 0, -60), 0.5);
        Draw(host, view);
        Expect(Find(host, "ice_ray_2").Visible, "no beam of the friend");
        var own = (ShaderMaterial)((MeshInstance3D)Find(host, "ice_ray")).MaterialOverride;
        var theirs = (ShaderMaterial)((MeshInstance3D)Find(host, "ice_ray_2")).MaterialOverride;
        Expect(own != theirs && own.Shader == theirs.Shader, "the beam of the friend needs its own values and the same shader");
        Steady("beam of a friend", () => Draw(host, view));
        fight.Debris.Others[2].Strength = 0.01;
        Draw(host, view);
        Expect(!Find(host, "ice_ray_2").Visible, "the beam of the friend stays");
        await Warm(g, host, view.Samples());
    }

    private async Task Machine(GameCore g, RenderHost host)
    {
        var machines = g.Add(new MachineSparks(g));
        var view = new MachineSparksView(host, machines, null);
        Draw(host, view);
        Expect(!Find(host, "sparks").Visible && !Find(host, "tracks").Visible, "sparks without a machine");
        machines.Sparks.Clear();
        machines.Sparks.Burst(g.Ship.Pos);
        machines.Sparks.Late(0.02, DVec3.UnitY, 1.6, false, default, default, 0);
        Draw(host, view);
        Expect(Find(host, "sparks").Visible, "no sparks");
        Asked(host, "sparks");
        Asked(host, "tracks");
        Steady("sparks", () =>
        {
            machines.Sparks.Late(0.001, DVec3.UnitY, 1.6, true, default, g.Ship.Pos, 0.5);
            Draw(host, view);
        });
        await Warm(g, host, view.Samples());
    }

    private async Task Front(GameCore g, RenderHost host)
    {
        var stage = new SquallStage(g);
        Draw(host, stage);
        var storm = g.Add(new Storm(g));
        Draw(host, stage);
        Expect(!storm.Look.Enabled, "a front without a storm");
        g.World.SetRef("titan");
        g.World.Update(0);
        var mast = MathX.LatLonToDir(Places.Get("ligeia").Lat, Places.Get("ligeia").Lon) * g.World.Ref.R;
        g.World.Camera = mast * 1.000001;
        storm.Begin(mast, 1);
        g.SetMode("eva");
        for (var i = 0; i < 100; i++) storm.Update(0.05);
        Steady("gust front", () =>
        {
            storm.Late(0.001);
            Draw(host, stage);
        });
        Expect(storm.Look.Enabled, "no front");
        storm.OnRef("", "");
        Draw(host, stage);
        var plumes = new PlumeStage(g, new Plumes(g));
        Expect(stage.Enabled && plumes.Enabled, "the first pictures are drawn without the stages");
        await NextFrame();
    }
}
