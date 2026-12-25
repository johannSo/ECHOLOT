using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Checks;

/// <summary>
/// Draws the rust veil in the light of a lamp, the rafts on the methane, and the sea in the storm, each once with and once
/// without: the driver takes the shaders, and each thing changes the picture. Small pictures, since only presence is tested.
/// ECHOLOT_OUT=folder saves them. Needs a graphics card.
/// </summary>
public sealed class RockSitesShow : Check
{
    private const int Width = 640, Height = 360;
    private const double LongestWait = 120;

    private readonly string _folder = OS.GetEnvironment("ECHOLOT_OUT");
    private GameCore g = null!;
    private RenderHost _host = null!;
    private DVec3 _at;
    private DQuat _towards;

    private sealed class Eye(RockSitesShow check) : IGameSystem
    {
        public string Name => "eye of the check";
        public void Update(double dt) => (check.g.View.Pos, check.g.View.Quat, check.g.View.Fov) = (check._at, check._towards, 60);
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
        var storm = g.Add(new Storm(g));
        _host.Add(g.Add(new Entities.Scenery.Sites(g, _host)));
        _ = g.Init();

        var candor = await Go("candor", 2480825.324168621);
        if (candor is not null) await Veil(candor);
        var ligeia = await Go("ligeia", 2480827.7183028907);
        if (ligeia is not null) await Sea(ligeia, storm);
        Root.RemoveChild(_host);
        _host.QueueFree();
        await NextFrame(3);
    }

    /// <summary>To a place at a moment by day, first to 20 km above it.</summary>
    private async Task<ISite?> Go(string id, double jd)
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

    private void LookAt(in DVec3 from, in DVec3 to, in DVec3 up)
    {
        (_at, _towards) = (from, MathX.LookQuat((to - from).Normalized(), up));
        g.World.Camera = from;
    }

    private async Task Veil(ISite site)
    {
        var film = site.Anchor("biofilm")!.Value;
        var up = film.Normalized();
        LookAt(film + new DVec3(0.6, 0.1, 2.6).Rotate(site.Quat), film, up);
        var lamp = g.Lamps[0];
        (lamp.Position, lamp.Target) = (new DVec3(0.1, 0.1, 0).Rotate(site.Quat), film - _at);
        (lamp.Color, lamp.Intensity, lamp.Angle, lamp.Penumbra) = (new DVec3(1, 0.95, 0.88), 400, 0.45, 0.6);
        await Compare("veil", "MarsMat");
        lamp.Intensity = 0;
    }

    private async Task Sea(ISite site, Storm storm)
    {
        DVec3 shore = site.Anchor("shore")!.Value, film = site.Anchor("film")!.Value;
        var up = shore.Normalized();
        LookAt(film + (shore - film).Normalized() * 8 + up * 1.7, film, up);
        await Compare("rafts", "TitanFilm");

        LookAt(shore + up * 1.7, film, up);
        await Compare("sea", "LigeiaMare");
        var calm = await Picture("sea at rest");
        storm.Begin(shore, 9);
        g.SetMode("eva");
        for (var after = 0.0; after < 13; after += 0.05) storm.Update(0.05);
        g.SetMode("cinematic");
        Differ("sea in the storm", await Picture("sea in the storm"), calm);
    }

    /// <summary>One picture with a node, one without. The rest of the scene stands still.</summary>
    private async Task Compare(string name, string node)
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

    private void Differ(string name, List<double> a, List<double> b)
    {
        var changed = a.Zip(b).Count(p => Math.Abs(p.First - p.Second) > 0.02);
        GD.Print($"info {name}: changes {100.0 * changed / Math.Max(1, a.Count):0.0} % of the picture");
        Expect(changed > a.Count / 100, $"nothing to be seen of: {name}");
    }

    /// <summary>Brightness of every ninth pixel once everything is there; empty after a failure.</summary>
    private async Task<List<double>> Picture(string name)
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
