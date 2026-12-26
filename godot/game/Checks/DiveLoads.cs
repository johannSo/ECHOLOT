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
/// leaving Europa no node and no resource is left. The same holds for a dive that is cut off at any moment, by a loaded
/// save or by the way to the main menu. Works with --headless.
/// </summary>
public sealed class DiveLoads : Check
{
    private const double Dt = 1 / 30.0;

    private GameCore g = null!;
    private RenderHost _host = null!;
    private Dive _dive = null!;

    protected override async Task Run()
    {
        await Start();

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
        g.Settings.Quality = "niedrig";
        await CutOff();
        await Close();
        await Sessions();
    }

    /// <summary>A session that stands on Europa.</summary>
    private async Task Start()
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
    }

    /// <summary>The session ends, as on the way to the main menu.</summary>
    private async Task Close()
    {
        Root.RemoveChild(_host);
        _host.QueueFree();
        for (var i = 0; i < 600 && !Assets.Idle; i++) await NextFrame();
        await NextFrame(3);
    }

    /// <summary>A save is loaded in the middle of a dive: everything the dive has changed is as before, and the next dive is whole.</summary>
    private async Task CutOff()
    {
        var p = g.Pipeline;
        (uint, double, double, double, double, double, double, double, bool) Now() =>
            (_host.Camera.CullMask, p.ExpMin, p.ExpMax, p.Vignette, p.Saturation, p.BloomK, p.ExposureBias, p.AdaptRate, _host.Post.Only is null);
        var before = Now();
        foreach (var (phase, frames) in ((DivePhase, int)[])[(DivePhase.Descent, 0), (DivePhase.Descent, 2), (DivePhase.Descent, 40), (DivePhase.Water, 30), (DivePhase.Ascent, 10)])
        {
            var where = $"cut off {frames} frames into {phase}";
            g.SetRef("europa");
            g.SetMode("eva");
            var begin = _dive.Begin();
            await Until(() => _dive.Phase == (phase == DivePhase.Ascent ? DivePhase.Water : phase), where, Dt);
            if (phase == DivePhase.Ascent)
            {
                _ = _dive.End();
                await Until(() => _dive.Phase == phase, where, Dt);
            }
            await Wait(frames, Dt);
            if (phase == DivePhase.Water)
            {
                // Settings changed on the way take effect or wait, but break nothing.
                foreach (var quality in (string[])["hoch", "mittel", "niedrig"])
                {
                    g.Settings.Quality = quality;
                    await Wait(3, Dt);
                }
                var language = Loc.Lang;
                Loc.Lang = Loc.En ? Lang.De : Lang.En;
                await Wait(3, Dt);
                Loc.Lang = language;
            }
            // A save may also have been made elsewhere: it changes the body first (StorySystem.ContinueGame).
            if (frames == 30) g.SetRef("moon");
            g.SetMode("eva");
            Expect(_dive.Ready == (frames != 30), $"{where}: the lake is {(_dive.Ready ? "still" : "no longer")} loaded");
            Expect(Now() == before, $"{where}: {Now()} instead of {before}");
            Expect(!Shown("lake") && !Shown("lake_at_camera") && !Shown("cabin") && !Shown("capsule"), where + ": something of the lake is still drawn");
            Expect(g.Lamps.All(l => l.Intensity == 0 && l.Color == DVec3.One), where + ": the headlights are still on");
            await Wait(3, Dt);
            Expect(begin.IsDone && !begin.IsFailed, where + ": the way down did not end");
            Expect(_host.Camera.CullMask == before.Item1 && !Shown("lake"), where + ": the lake comes back");
        }
        await Once("after five cut off", 1);
    }

    /// <summary>To the main menu while the lake is loading, being prepared or being visited: the next session starts from nothing.</summary>
    private async Task Sessions()
    {
        double resources = 0;
        foreach (var (diving, frames) in ((bool, int)[])[(false, 0), (false, 0), (false, 1), (false, 3), (false, 8), (false, 20), (true, 0), (true, 2), (true, 60)])
        {
            var where = $"menu {frames} frames after the start of {(diving ? "the dive" : "loading")}";
            await Start();
            var load = _dive.Preload();
            if (diving) _ = _dive.Begin();
            if (diving) await Until(() => _dive.Phase == DivePhase.Descent, where, Dt);
            else if (frames == 0 && resources == 0) await Until(() => load.IsDone, where);
            await Wait(frames, Dt);
            await Close();
            for (var i = 0; i < 3; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                await NextFrame(3);
            }
            var left = Performance.GetMonitor(Performance.Monitor.ObjectResourceCount);
            GD.Print($"     {where}: {left} resources, {Performance.GetMonitor(Performance.Monitor.ObjectOrphanNodeCount)} nodes without a parent afterwards");
            if (resources > 0) Expect(left <= resources + 5, $"{where}: {left - resources} resources more than after a whole load");
            else resources = left;
        }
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
