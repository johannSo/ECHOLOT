using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Game.Render;
using Echolot.Game.Render.Post;
using Godot;

namespace Echolot.Game.Checks;

/// <summary>
/// Draws the lake at the grazers, at a singer, at the wreck and from outside the capsule. Each part once with and once without:
/// it has to change the picture, also the light in the water and the shadows of the lamps. Small pictures, since only presence
/// is tested. Counts triangles, too. ECHOLOT_OUT=folder saves them, ECHOLOT_QUALITY=hoch draws with several samples per pixel. Needs a graphics card.
/// </summary>
public sealed class DiveShows : Check
{
    private const int Width = 480, Height = 270;
    private const double Dt = 1 / 30.0;

    private readonly string _folder = OS.GetEnvironment("ECHOLOT_OUT");
    private readonly Hidden _hidden = new();
    private GameCore g = null!;
    private RenderHost _host = null!;
    private Dive _dive = null!;
    private MeshInstance3D _planet = null!;
    private bool _twoLamps;

    /// <summary>The last part of the picture: hides nodes against the will of their owner.</summary>
    private sealed class Hidden : IRenderPart
    {
        public readonly List<Node3D> Nodes = [];

        public void FrameDone(double real)
        {
            foreach (var node in Nodes) node.Visible = false;
        }
    }

    protected override async Task Run()
    {
        var window = Root.GetWindow();
        window.Borderless = true;
        window.Size = new Vector2I(Width, Height);
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        g = new GameCore(new MemoryStorage(), 1) { Warn = (text, error) => Fail($"{text}: {error}") };
        g.Settings.Quality = OS.GetEnvironment("ECHOLOT_QUALITY") is { Length: > 0 } quality ? quality : "niedrig";
        _twoLamps = g.Settings.Quality == "hoch"; // as the dive began, a change on the way comes with the next one
        g.Settings.DynamicRes = false;
        _host = new RenderHost();
        Root.AddChild(_host);
        _host.Setup(g);
        TaskQueue.Current = g.Tasks;
        _host.Add(_host.Sky = new EnvSky(g, _host.Environment));
        g.Add(new Eva(g));
        _dive = GameSession.AddDive(g, _host);
        _host.Add(_hidden);
        _host.AddChild(_planet = FarMesh.Create("planet", FarMesh.Ball(96, 64), new StandardMaterial3D()));
        (_planet.Position, _planet.Visible) = (new Vector3(0, 0, -5e4f), true);
        g.SetRef("europa");
        g.SetMode("eva");
        g.View.Pos = new DVec3(0, g.World.Ref.R + 2, 0);
        var init = g.Init();
        await Until(() => init.IsDone, 1e-9);
        var load = _dive.Preload();
        await Until(() => load.IsDone, 1e-9);
        var begin = _dive.Begin();
        await Until(() => _dive.Phase == DivePhase.Descent && ((IRenderPart)_dive.Scene!).Ready, Dt);
        _compiled = Compiled();
        // The exposure belongs to the shaft, not to the crowd that was drawn behind the black picture. Time stands still
        // meanwhile, so neither the headlights nor the eye change (only the shadows of the lamps are a frame late); the answer comes a frame or two later.
        await Until(Frames(6), 1e-9);
        var first = g.Pipeline.Exposure;
        await Until(Frames(6, () => g.Pipeline.ResetExposure = true), 1e-9);
        GD.Print($"info exposure at the start {first:0.000}, measured afresh {g.Pipeline.Exposure:0.000}");
        Expect(Math.Abs(first / g.Pipeline.Exposure - 1) < 0.06, "the way down begins with the wrong exposure");
        NothingCompiled("in the shaft");
        await Until(() => begin.IsDone, Dt);
        NothingCompiled("on the way down");
        Expect(!load.IsFailed && !begin.IsFailed, "the dive does not begin");

        await At(_dive.Anchor("graze")!.Value, new DVec3(1.5, -3.6, 6.5));
        await Compare("grazers", ("ceiling", 0.2), ("grazers", 0.002), ("cabin", 0.05));
        await At(_dive.Singers.Middle(0) + new DVec3(0, DiveLayout.RY, 0), new DVec3(5, 1, 3));
        await Compare("singer", ("singers", 0.005));
        _dive.Call("lightNereus");
        await At(_dive.Anchor("nereus")!.Value, new DVec3(-4.4, -4.4, 7.4));
        // The lamps dim when the wreck wakes, and their shadows with them.
        await Compare("reef", ("shadow", 0.001));
        _dive.Call("reveal");
        await Steps(400);
        var sets = GpuPass.SetsMade;
        await Steps(20);
        Expect(GpuPass.SetsMade == sets, $"{GpuPass.SetsMade - sets} uniform sets made in 20 steady pictures");
        await Compare("wreck", ("nereus", 0.01), ("reef_colony", 0.001), ("choir", 0.005));
        await LayersHold();
        g.Input.Press("view");
        await Steps(30);
        await Compare("outside", ("capsule", 0.01));
        // Another window and another quality in the middle of the dive.
        window.Size = new Vector2I(360, 300);
        g.Settings.Quality = g.Settings.Quality == "hoch" ? "niedrig" : "hoch";
        await Steps(5);
        _compiled = Compiled(); // several samples per pixel need pipelines of their own
        await Compare("other window", ("capsule", 0.01), ("ceiling", 0.05));
        window.Size = new Vector2I(Width, Height);
        g.Settings.Quality = "niedrig";
        await Steps(5);
        _compiled = Compiled(); // several samples per pixel need pipelines of their own
        await Compare("first window", ("capsule", 0.01), ("ceiling", 0.05));

        g.SetMode("eva");
        await Steps(20);
        var surface = Triangles;
        _planet.Visible = false;
        await Steps(20);
        Expect(Triangles < surface, "the planet does not come back after the dive");

        Root.RemoveChild(_host);
        _host.QueueFree();
        await NextFrame(3);
    }

    /// <summary>
    /// What the plan allows for the dive, shadow pictures included. On the highest level both lamps cast shadows; there the
    /// browser version draws 1.09 million at the wreck and 1.16 million from outside, and this one a bit less.
    /// </summary>
    private ulong MostTriangles => _twoLamps ? 1_100_000ul : 1_000_000ul;

    private static ulong Triangles => RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalPrimitivesInFrame);

    private long InLamps => _host.FindChildren("lamp_*", nameof(SubViewport), true, false).Cast<SubViewport>().Where(v => v.RenderTargetUpdateMode == SubViewport.UpdateMode.Always)
        .Sum(v => (long)v.GetRenderInfo(Viewport.RenderInfoType.Visible, Viewport.RenderInfo.PrimitivesInFrame));

    /// <summary>Things that are never culled appear in no layer but their own.</summary>
    private async Task LayersHold()
    {
        g.Paused = true;
        await Picture("layers");
        var (all, lamps) = (Triangles, InLamps);
        Expect(lamps > 0, "the lamps cast no shadows");
        _planet.Visible = false;
        await Picture("layers without planet");
        Expect(Triangles == all, $"a planet is drawn in the lake: {all - Triangles} triangles");
        _planet.Visible = true;
        foreach (var name in (string[])["choir", "snow_*", "bubbles"]) _hidden.Nodes.AddRange(_host.FindChildren(name, nameof(Node3D), true, false).Cast<Node3D>().Where(n => n.IsVisibleInTree()));
        Expect(_hidden.Nodes.Count > 2, "no choir, snow or bubbles");
        await Picture("layers without small things");
        Expect(InLamps == lamps, $"choir, snow or bubbles are drawn into the shadows of the lamps: {lamps - InLamps} triangles");
        foreach (var node in _hidden.Nodes) node.Visible = true;
        _hidden.Nodes.Clear();
        g.Paused = false;
    }

    /// <summary>Triangles of the last picture. The engine counts each mesh once per view, so the pass that only writes depth is not in it.</summary>
    private void CountTriangles(string where)
    {
        var all = Triangles;
        var main = Root.GetViewport().GetRenderInfo(Viewport.RenderInfoType.Visible, Viewport.RenderInfo.PrimitivesInFrame);
        GD.Print($"info {where}: {all} triangles ({main} in the picture, {InLamps} in the shadows of the lamps)");
        Expect(all > 0 && all <= MostTriangles, $"{where}: {all} triangles");
    }

    private ulong _compiled;

    private static ulong Compiled() => RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.PipelineCompilationsMesh)
        + RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.PipelineCompilationsSurface) + RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.PipelineCompilationsDraw);

    /// <summary>Everything was drawn once while the picture was black, so no frame waits for the driver later.</summary>
    private void NothingCompiled(string where)
    {
        var now = Compiled();
        GD.Print($"info {where}: {now - _compiled} pipelines compiled");
        Expect(now == _compiled, $"{where}: {now - _compiled} pipelines compiled during the dive");
        _compiled = now;
    }

    /// <summary>Brings the capsule beside a true point and turns it towards it.</summary>
    private async Task At(DVec3 to, DVec3 off)
    {
        var d = -off;
        _dive.Put(to + off, Math.Atan2(d.X, -d.Z), Math.Atan2(d.Y, MathX.Hypot(d.X, d.Z)));
        await Steps(40);
    }

    private async Task Steps(int count)
    {
        for (var i = 0; i < count; i++)
        {
            g.Step(Dt);
            // Tiles of the ceiling are built on other threads.
            if (i % 10 == 0) await NextFrame();
        }
    }

    /// <summary>True after so many frames.</summary>
    private static Func<bool> Frames(int count, Action? each = null) => () =>
    {
        each?.Invoke();
        return count-- <= 0;
    };

    private async Task Until(Func<bool> done, double dt)
    {
        var end = Time.GetTicksMsec() + 240e3;
        while (!done())
        {
            if (Time.GetTicksMsec() > end) throw new TimeoutException("the dive does not begin");
            g.Step(dt);
            await NextFrame();
        }
    }

    /// <summary>The picture here against one without each part, and one without the light in the water.</summary>
    private async Task Compare(string place, params (string Node, double Share)[] parts)
    {
        g.Paused = true;
        var with = await Picture(place);
        NothingCompiled(place);
        CountTriangles(place);
        // The brightness stays, or a part that is missing would change everything.
        _host.Post.FixedExposure = g.Pipeline.Exposure;
        with = await Picture(place);
        foreach (var (name, share) in parts)
        {
            _hidden.Nodes.AddRange(_host.FindChildren(name, nameof(Node3D), true, false).Cast<Node3D>().Where(n => n.IsVisibleInTree()));
            Expect(_hidden.Nodes.Count > 0, $"{place}: there is no {name}");
            var without = await Picture($"{place} without {name}");
            foreach (var node in _hidden.Nodes) node.Visible = true;
            _hidden.Nodes.Clear();
            Expect(Changed(with, without, name) >= share, $"{place}: nothing to be seen of {name}");
        }
        var post = _host.Post;
        post.Without = WaterStage.Order;
        Expect(Changed(with, await Picture(place + " without water"), "water") > 0.1, place + ": no light in the water");
        post.Without = null;
        post.FixedExposure = 0;
        g.Paused = false;
    }

    /// <summary>Share of the pixels that differ by more than 2 % of white.</summary>
    private static double Changed(List<double> a, List<double> b, string what)
    {
        var share = a.Zip(b).Count(p => Math.Abs(p.First - p.Second) > 0.02) / (double)Math.Max(1, a.Count);
        GD.Print($"info {what}: {100 * share:0.00} % differ");
        return share;
    }

    /// <summary>Brightness of every fourth pixel.</summary>
    private async Task<List<double>> Picture(string name)
    {
        for (var i = 0; i < 10; i++)
        {
            g.Step(Dt);
            await NextFrame();
        }
        await Root.ToSignal(RenderingServer.Singleton, RenderingServerInstance.SignalName.FramePostDraw);
        using var image = Root.GetViewport().GetTexture().GetImage();
        if (_folder.Length > 0) image.SavePng(Path.Combine(_folder, $"dive_{name.Replace(' ', '_')}.png"));
        var values = new List<double>();
        for (var y = 0; y < image.GetHeight(); y += 2)
            for (var x = 0; x < image.GetWidth(); x += 2) values.Add(image.GetPixel(x, y).Luminance);
        Expect(values.Max() > 0.02, name + " is black");
        return values;
    }
}
