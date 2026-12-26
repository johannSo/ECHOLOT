using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Checks;

/// <summary>
/// For checks that draw places. Everything stands still, so what differs between two pictures is what was changed between
/// them. Small pictures, since only presence is tested. ECHOLOT_OUT=folder saves them. Needs a graphics card.
/// </summary>
public abstract class SitesShow : Check
{
    private const int Width = 640, Height = 360;
    private const double LongestWait = 120;

    private readonly string _folder = OS.GetEnvironment("ECHOLOT_OUT");
    protected GameCore g = null!;
    protected RenderHost _host = null!;
    protected DVec3 _at;
    private DQuat _towards;

    private sealed class Eye(SitesShow check) : IGameSystem
    {
        public string Name => "eye of the check";
        public void Update(double dt) => (check.g.View.Pos, check.g.View.Quat, check.g.View.Fov) = (check._at, check._towards, 60);
    }

    protected abstract Task Show();

    protected sealed override async Task Run()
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
        g.Add(new Storm(g));
        _host.Add(g.Add(new Entities.Scenery.Sites(g, _host)));
        _ = g.Init();

        await Show();
        Root.RemoveChild(_host);
        _host.QueueFree();
        await NextFrame(3);
    }

    /// <summary>To a place at a moment by day, first to 20 km above it.</summary>
    protected async Task<ISite?> Go(string id, double jd)
    {
        var place = Places.Get(id);
        g.World.Jd = jd;
        g.SetRef(place.Body);
        g.World.Update(0);
        g.SetMode("cinematic");
        var up = MathX.LatLonToDir(place.Lat, place.Lon);
        var foot = up * g.World.Ref.R;
        LookAt(foot + up * 20e3, foot + MathX.EastNorth(up).North * 3e3, up);
        await Picture("above " + id);
        var site = g.Get<ISites>("sites")!.Site(id);
        Expect(site is not null, id + " is not there");
        return site;
    }

    protected void LookAt(in DVec3 from, in DVec3 to, in DVec3 up)
    {
        (_at, _towards) = (from, MathX.LookQuat((to - from).Normalized(), up));
        g.World.Camera = from;
    }

    /// <summary>One picture with a node, one without. The rest of the scene stands still.</summary>
    protected async Task Compare(string name, string node)
    {
        var with = await Picture(name);
        // The place sets the visibility of its creatures itself, so what is below them is hidden.
        var thing = (Node3D)_host.FindChild(node, true, false);
        List<Node3D> parts = thing is MeshInstance3D ? [thing] : [.. thing.GetChildren().Cast<Node3D>()];
        foreach (var part in parts) part.Visible = false;
        _host.Post.FixedExposure = g.Pipeline.Exposure;
        var without = await Picture(name + " without");
        _host.Post.FixedExposure = 0;
        foreach (var part in parts) part.Visible = true;
        Differ(name, with, without);
    }

    protected void Differ(string name, List<double> a, List<double> b)
    {
        var changed = a.Zip(b).Count(p => Math.Abs(p.First - p.Second) > 0.02);
        GD.Print($"info {name}: changes {100.0 * changed / Math.Max(1, a.Count):0.0} % of the picture");
        Expect(changed > a.Count / 100, $"nothing to be seen of: {name}");
    }

    /// <summary>Brightness of every ninth pixel once everything is there; empty after a failure.</summary>
    protected async Task<List<double>> Picture(string name)
    {
        var start = Time.GetTicksMsec();
        int ready = 0, frames = 0;
        for (; ready < 6; frames++)
        {
            if (Time.GetTicksMsec() - start > LongestWait * 1000)
            {
                Fail(name + " does not get ready");
                return [];
            }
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
