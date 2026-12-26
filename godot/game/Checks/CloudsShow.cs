using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Echolot.Game.Render;
using Echolot.Game.Render.Creatures;
using Echolot.Game.Render.Post;
using Godot;

namespace Echolot.Game.Checks;

/// <summary>
/// Draws the clouds of Jupiter, Neptune and Venus from inside and from above, the herd of floaters, a flash of lightning and
/// the threads of Venus, each once with and once without: nothing may cause an error of the engine, and each has to change
/// the picture. Between the decks the globe is hidden; shown all the same, it cuts through the clouds. Small pictures, since only
/// presence is tested. ECHOLOT_OUT=folder saves them, ECHOLOT_ONLY=clouds,herd,flash,threads draws a part. Needs a graphics card.
/// </summary>
public sealed class CloudsShow : Check
{
    private const int Width = 480, Height = 270;
    private const double LongestWait = 120, Jd = 2480825.26;

    private readonly string _folder = OS.GetEnvironment("ECHOLOT_OUT"), _only = OS.GetEnvironment("ECHOLOT_ONLY");
    private readonly Overrule _overrule = new();
    private GameCore g = null!;
    private RenderHost _host = null!;
    private Clouds _clouds = null!;
    private CloudLife _life = null!;
    private DVec3 _at;
    private DQuat _towards;

    private sealed class Eye(CloudsShow check) : IGameSystem
    {
        public string Name => "eye of the check";
        public void Update(double dt) => (check.g.View.Pos, check.g.View.Quat, check.g.View.Fov) = (check._at, check._towards, 60);
    }

    /// <summary>The last part of the picture: shows or hides a node against the will of its owner.</summary>
    private sealed class Overrule : IRenderPart
    {
        public Node3D? Node;
        public bool Visible;

        public void FrameDone(double real)
        {
            if (Node is not null) Node.Visible = Visible;
        }
    }

    protected override async Task Run()
    {
        var window = Root.GetWindow();
        window.Borderless = true;
        window.Size = new Vector2I(Width, Height);
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        g = new GameCore(new MemoryStorage(), 1) { Warn = (text, error) => Fail($"{text}: {error?.Message}"), Paused = true };
        g.Settings.Quality = OS.GetEnvironment("ECHOLOT_QUALITY") is { Length: > 0 } quality ? quality : "niedrig";
        g.Settings.DynamicRes = false;
        _host = Main.BuildPicture(Root, g);
        g.Add(new Eye(this));
        _clouds = g.Get<Clouds>("clouds")!;
        var view = new CloudLifeView(g, _host);
        _life = g.Add(view.Life);
        _host.Add(view);
        _host.Add(_overrule);
        g.World.Jd = Jd;
        _ = g.Init();
        if (Wanted("clouds"))
        {
            await Volume("jupiter", 15e3);
            await Volume("neptune", 8e3);
            await Volume("venus", 72e3);
            await Volume("jupiter", 80e3);
            // With several samples per pixel other shaders lay the clouds over the scene.
            var before = g.Settings.Quality;
            g.Settings.Quality = "hoch";
            await Volume("jupiter", 80e3);
            g.Settings.Quality = before;
        }
        if (Wanted("herd")) await Herd();
        if (Wanted("flash")) await Flash();
        if (Wanted("threads")) await Threads();
        Root.RemoveChild(_host);
        _host.QueueFree();
        await NextFrame(3);
    }

    private bool Wanted(string part) => _only.Length == 0 || _only.Split(',').Contains(part);

    private DVec3 ToSun => (g.World.BodyPos("sun") - g.World.BodyPos(g.World.Ref.Id)).Normalized();

    private void Go(string id)
    {
        g.SetRef(id);
        g.World.Update(0);
        g.SetMode("cinematic");
    }

    /// <summary>A place at this height; how high the sun stands there: 1 = above, −1 = below.</summary>
    private DVec3 Place(double height, double sun)
    {
        var side = ToSun.Cross(DVec3.UnitY).Normalized();
        var up = (ToSun * sun + side * Math.Sqrt(1 - sun * sun)).Normalized();
        return up * (g.EllipsoidRadius(up) + height);
    }

    private void Look(in DVec3 from, in DVec3 to)
    {
        (_at, _towards) = (from, MathX.LookQuat((to - from).Normalized(), from.Normalized()));
        g.World.Camera = from;
    }

    /// <summary>Along the horizon and a little down, the sun at the side.</summary>
    private void LookAhead(in DVec3 from, double down)
    {
        var up = from.Normalized();
        Look(from, from + (MathX.EastNorth(up).North - up * down) * 1000);
    }

    private async Task Volume(string id, double height)
    {
        Go(id);
        LookAhead(Place(height, 0.6), 0.25);
        var name = $"{id} {height / 1000:0} km";
        var with = await Picture(name);
        var above = _clouds.AboveAll;
        g.Pipeline.ResetExposure = false;
        _host.Post.FixedExposure = g.Pipeline.Exposure;
        if (!above)
        {
            var globe = (Node3D)_host.FindChild("globe_" + id, true, false);
            Expect(!globe.Visible, "the globe is not hidden inside the clouds of " + id);
            // Its surface would cut through the towers: that it is hidden has to matter.
            (_overrule.Node, _overrule.Visible) = (globe, true);
            Expect(Changed(with, await Picture(name + " with globe")) > 0.01, $"the clouds of {id} look the same with the globe in them");
            _overrule.Node = null;
        }
        _host.Post.Without = CloudStage.Order;
        Expect(Changed(with, await Picture(name + " without")) > 0.1, "nothing to be seen of the clouds of " + id);
        _host.Post.Without = null;
        _host.Post.FixedExposure = 0;
        await Steady(name);
    }

    /// <summary>The sum changes places with the last one in every picture; that must not make new objects each time.</summary>
    private async Task Steady(string name)
    {
        const int pictures = 6;
        long before = 0;
        for (var i = -pictures; i < pictures; i++)
        {
            if (i == 0) before = GpuPass.SetsMade;
            g.Step(1 / 60.0);
            await NextFrame();
        }
        Expect(GpuPass.SetsMade == before, $"{name}: {GpuPass.SetsMade - before} uniform sets made in {pictures} steady pictures");
    }

    /// <summary>
    /// The lead animal from 420 m and the whole herd from 3 km: in clear air, and in the middle of a cloud, where the animals
    /// have to stand out all the same, because they are drawn after the clouds.
    /// </summary>
    private async Task Herd()
    {
        Go("jupiter");
        var middle = Place(6000, 0.6);
        var herd = _life.Jupiter;
        LookAhead(middle + middle.Normalized() * 400, 0);
        await Picture("before the herd", () => herd.Update(1e-9));
        for (var i = 0; i < 300 && !herd.Ready; i++) await NextFrame();
        Expect(herd.Ready, "the herd does not load");
        if (!herd.Ready) return;
        foreach (var (name, distance, clear) in ((string, double, double)[])[("floater near", 420, 11000), ("floaters", 3000, 11000), ("floater in a cloud", 420, 0)])
        {
            var viewer = middle + MathX.EastNorth(middle.Normalized()).North * distance;
            herd.Put(middle, viewer);
            _clouds.Field.ClearingR = clear;
            _clouds.Fresh = true;
            Look(viewer, middle);
            var node = (Node3D)_host.FindChild("floaters", true, false);
            await Compare(name, node, distance > 1000 ? 0.0005 : 0.03);
        }
    }

    /// <summary>At night, in the middle of the picture, 60 km away.</summary>
    private async Task Flash()
    {
        Go("jupiter");
        var from = Place(12e3, -0.5);
        LookAhead(from, 0.1);
        await Picture("night", () => _life.Jupiter.Leave());
        _host.Post.FixedExposure = g.Pipeline.Exposure;
        var flash = _clouds.Flashes[0];
        var dark = await Picture("night without flash");
        flash.Pos = from + new DVec3(0, 0, -60e3).Rotate(_towards) - from.Normalized() * 8e3;
        (flash.T, flash.Seed, flash.Amp) = (0.01, 0.5, g.Light.SunRaw.X * 0.15);
        _clouds.Fresh = true;
        var lit = await Picture("night with flash");
        Expect(Changed(dark, lit) > 0.02, "nothing to be seen of the lightning");
        flash.T = 9;
        _host.Post.FixedExposure = 0;
    }

    /// <summary>In a dark streak of Venus.</summary>
    private async Task Threads()
    {
        Go("venus");
        var at = _clouds.Field.Streaks.Nearest(Place(53200, 0.6), 1)[0];
        LookAhead(at, 0);
        await Picture("before the threads", () => _life.Update(1e-9));
        for (var i = 0; i < 3000 && _life.ThreadsHere < 0.9; i++)
        {
            _life.Update(0.02);
            if (_life.Threads is null) await NextFrame();
        }
        Expect(_life.ThreadsHere >= 0.9, "no threads in the streak");
        if (_host.FindChild("threads", true, false) is Node3D node) await Compare("threads", node, 0.002);
        else Fail("threads are not loaded");
    }

    /// <summary>One picture with a thing, one without. The rest of the scene stands still.</summary>
    private async Task Compare(string name, Node3D node, double least)
    {
        var with = await Picture(name);
        _host.Post.FixedExposure = g.Pipeline.Exposure;
        (_overrule.Node, _overrule.Visible) = (node, false);
        var without = await Picture(name + " without");
        _overrule.Node = null;
        _host.Post.FixedExposure = 0;
        var changed = Changed(with, without);
        GD.Print($"info {name}: changes {100 * changed:0.00} % of the picture");
        Expect(changed > least, $"nothing to be seen of: {name}");
    }

    /// <summary>Share of the pixels that differ by more than 2 % of white.</summary>
    private static double Changed(List<double> a, List<double> b)
    {
        var share = a.Zip(b).Count(p => Math.Abs(p.First - p.Second) > 0.02) / (double)Math.Max(1, a.Count);
        GD.Print($"info {100 * share:0.00} % differ");
        return share;
    }

    /// <summary>Brightness of every ninth pixel once everything is there; empty after a failure.</summary>
    private async Task<List<double>> Picture(string name, Action? everyFrame = null)
    {
        var start = Time.GetTicksMsec();
        int ready = 0, frames = 0;
        _clouds.Fresh = true;
        for (; ready < 6 || frames < 12; frames++)
        {
            if (Time.GetTicksMsec() - start > LongestWait * 1000)
            {
                Fail(name + " does not get ready");
                return [];
            }
            everyFrame?.Invoke();
            g.Pipeline.ResetExposure = true;
            g.Step(1 / 60.0);
            await NextFrame();
            ready = _host.AllReady ? ready + 1 : 0;
        }
        using var picture = Root.GetViewport().GetTexture().GetImage();
        if (_folder.Length > 0) picture.SavePng($"{_folder}/{name.Replace(' ', '-')}.png");
        var values = new List<double>();
        for (var y = 1; y < picture.GetHeight(); y += 3)
            for (var x = 1; x < picture.GetWidth(); x += 3) values.Add(picture.GetPixel(x, y).Luminance);
        GD.Print($"info {name}: mean {values.Average():0.000}, exposure {g.Pipeline.Exposure:0.0000}, {frames} frames, {(Time.GetTicksMsec() - start) / 1000.0:0.0} s");
        return values;
    }
}
