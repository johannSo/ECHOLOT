using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Game.Entities.Lake;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Checks;

/// <summary>
/// Two dives under the ice of Europa on each of two quality levels: down through the shaft, along singers and grazers, to the
/// wreck and its choir, back to the surface. Everything is there when it is needed, a frame allocates nothing, and after
/// leaving Europa no node and no resource is left. Works with --headless.
/// </summary>
public sealed class DiveLoads : Check
{
    private const double Dt = 1 / 30.0;

    private GameCore g = null!;
    private RenderHost _host = null!;
    private Dive _dive = null!;

    protected override async Task Run()
    {
        g = new GameCore(new MemoryStorage(), 1) { Warn = (text, error) => Fail($"{text}: {error}") };
        g.Settings.DynamicRes = false;
        _host = new RenderHost();
        Root.AddChild(_host);
        _host.Setup(g);
        TaskQueue.Current = g.Tasks;
        _host.Add(_host.Sky = new EnvSky(g, _host.Environment));
        g.Add(new Eva(g));
        _dive = GameSession.AddDive(g, _host);
        g.SetRef("europa");
        g.SetMode("eva");
        g.View.Pos = new DVec3(0, g.World.Ref.R + 2, 0);
        var init = g.Init();
        await Until(() => init.IsDone, "start");

        var nodes = _host.GetChildCount();
        double resources = 0;
        foreach (var quality in (string[])["niedrig", "hoch"])
        {
            g.Settings.Quality = quality;
            for (var round = 1; round <= 2; round++)
            {
                await Once(quality, round);
                // Leaving Europa frees everything.
                g.SetRef("ganymede");
                await Wait(20);
                Expect(!_dive.Ready, "the lake is still loaded");
                // The displays of the cabin stay for the whole session.
                if (resources == 0) nodes = _host.GetChildCount();
                Expect(_host.GetChildCount() == nodes, $"{quality}, dive {round}: {_host.GetChildCount() - nodes} nodes are left");
                GC.Collect();
                GC.WaitForPendingFinalizers();
                await Wait(3);
                var left = Performance.GetMonitor(Performance.Monitor.ObjectResourceCount);
                GD.Print($"     {quality}, dive {round}: {left} resources afterwards");
                if (resources > 0) Expect(left <= resources + 5, $"{quality}, dive {round}: {left - resources} resources more than after the dive before");
                resources = left;
                g.SetRef("europa");
                g.SetMode("eva");
                await Wait(3);
            }
        }
        _host.QueueFree();
        await NextFrame(2);
    }

    private async Task Wait(int frames, double dt = 1e-9)
    {
        for (var i = 0; i < frames; i++)
        {
            g.Step(dt);
            await NextFrame();
        }
    }

    private async Task Until(Func<bool> done, string what, double dt = 1e-9, double seconds = 90)
    {
        var end = Time.GetTicksMsec() + seconds * 1000;
        while (!done())
        {
            if (Time.GetTicksMsec() > end) throw new TimeoutException(what);
            await Wait(1, dt);
        }
    }

    private async Task Once(string quality, int round)
    {
        var start = Time.GetTicksMsec();
        var load = _dive.Preload();
        await Until(() => load.IsDone, "loading");
        if (load.IsFailed) throw new InvalidOperationException("the lake does not load");
        GD.Print($"     {quality}, dive {round}: loaded in {Time.GetTicksMsec() - start} ms");
        var mask = _host.Camera.CullMask;
        var begin = _dive.Begin();
        await Until(() => _dive.Phase == DivePhase.Descent, "on the way", Dt);
        await Wait(30, Dt);
        Expect(_host.Camera.CullMask == LakeKit.Layer && _host.Post.Only is not null, "the surface is still drawn");
        Expect(Shown("shaft") && Shown("cabin") && Shown("booms") && !Shown("capsule") && !Shown("bed"), "not in the shaft");
        Expect(_host.FindChildren("ground_*", nameof(MeshInstance3D), true, false).Count > 0, "the ground was not drawn while the picture was black");
        TilesLieOnce("in the shaft");
        Expect(_host.FindChildren("blocks_*", nameof(MeshInstance3D), true, false).All(n => n.GetChildCount() == 0), "the blocks cast shadows");
        await Until(() => _dive.Phase == DivePhase.Water, "in the water", Dt);
        Expect(begin.IsDone && !begin.IsFailed, "the way down did not end");
        await Wait(120, Dt);
        foreach (var part in (string[])["ceiling", "low", "singers", "snow_*", "bubbles"]) Expect(Shown(part), $"the lake lacks {part}");
        Expect(!Shown("choir") && !Shown("grazers") && !Shown("nereus"), "something far away is drawn");
        Expect(((DiveScene)_dive.Scene!).Screens!.Layouts > 20, "the displays stand still");

        await At("graze", new DVec3(0.5, -2, 1.5), 0);
        Expect(Shown("grazers") && Shown("near") && Shown("far"), "no grazers");
        AllocatesNothing("at the grazers");

        _dive.Put(_dive.Singers.Middle(0) + new DVec3(4, DiveLayout.RY + 1, 2), 0);
        await Wait(20, Dt);
        Expect(_host.FindChildren("soft", nameof(MeshInstance3D), true, false).Any(n => ((MeshInstance3D)n).IsVisibleInTree()), "no singer is close");
        AllocatesNothing("at the singers");

        _dive.Call("lightNereus");
        await At("nereus", new DVec3(-4.4, -4.4, 7.4), -0.4);
        _dive.Call("reveal");
        await Wait(150, Dt);
        Expect(Shown("nereus") && Shown("reef_colony") && Shown("choir") && Shown("ground_*"), "no wreck, reef, choir or ground");
        AllocatesNothing("at the wreck");

        g.Input.Press("view");
        await Wait(5, Dt);
        Expect(_dive.View != "inside" && Shown("capsule") && !Shown("cabin") && !Shown("booms"), "not seen from outside");
        AllocatesNothing("outside");

        var end = _dive.End();
        await Until(() => end.IsDone, "the way up", Dt);
        Expect(!end.IsFailed && _dive.Phase == DivePhase.Off && g.Mode == "eva", "not back on the ice");
        Expect(_host.Camera.CullMask == mask && _host.Post.Only is null, "the surface is not drawn again");
        Expect(!Shown("cabin") && !Shown("capsule") && !Shown("snow_*") && !Shown("ceiling"), "something of the lake is still drawn");
    }

    private async Task At(string anchor, DVec3 off, double yaw)
    {
        _dive.Put(_dive.Anchor(anchor)!.Value + off, yaw);
        await Wait(40, Dt);
    }

    /// <summary>Is at least one node of this name drawn?</summary>
    private bool Shown(string node) => _host.FindChildren(node, nameof(Node3D), true, false).Any(n => ((Node3D)n).IsVisibleInTree());

    /// <summary>No tile of the ceiling is drawn both finely and coarsely, or before it has a place.</summary>
    private void TilesLieOnce(string where)
    {
        var places = new HashSet<Vector3>();
        foreach (var node in _host.FindChildren("tile_*", nameof(Node3D), true, false))
        {
            var tile = (Node3D)node;
            if (tile.IsVisibleInTree()) Expect(places.Add(tile.Position), $"{where}: two tiles of the ceiling at {tile.Position}");
        }
        Expect(places.Count > 0, where + ": no ceiling");
    }

    private void AllocatesNothing(string where)
    {
        long Bytes(Action frame)
        {
            for (var i = 0; i < 40; i++) frame();
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 60; i++) frame();
            return (GC.GetAllocatedBytesForCurrentThread() - before) / 60;
        }
        var scene = (IRenderPart)_dive.Scene!;
        var bytes = Bytes(() =>
        {
            _dive.Update(Dt);
            _dive.Late(Dt);
            scene.FrameDone(0);
        });
        Expect(bytes == 0, $"{where}: {bytes} bytes per frame");
    }
}
