using System.Text.Json.Nodes;
using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Core.World;
using Echolot.Game.Entities;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Checks;

/// <summary>
/// Draws prospector, posts, cable, preview, ropes of the mast, the glow of the entry, the dust of a landing in air and the
/// light cones in haze, each once with and once without: nothing may cause an error of the engine, and each has to change the
/// picture. Small pictures, since only presence is tested. ECHOLOT_OUT=folder saves them, ECHOLOT_ONLY=gear,rig,entry,landing,haze
/// draws a part of them. Needs a graphics card.
/// </summary>
public sealed class GearShows : Check
{
    private const double Dt = 1 / 30.0, LongestWait = 120, Jd = 2480825.26;

    private readonly string _folder = OS.GetEnvironment("ECHOLOT_OUT"), _only = OS.GetEnvironment("ECHOLOT_ONLY");
    private GameCore g = null!;
    private RenderHost _host = null!;
    private StorySystem _story = null!;
    private DVec3 _at, _up, _east, _north;
    private DQuat _towards;

    private sealed class Eye(GearShows check) : IGameSystem
    {
        public string Name => "eye of the check";
        public void Update(double dt) => (check.g.View.Pos, check.g.View.Quat, check.g.View.Fov) = (check._at, check._towards, 55);
    }

    protected override async Task Run()
    {
        var window = Root.GetWindow();
        window.Borderless = true;
        window.Size = new Vector2I(640, 360);
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        g = new GameCore(new MemoryStorage(), 1) { Warn = (text, error) => Fail($"{text}: {error?.Message}") };
        g.Settings.Quality = OS.GetEnvironment("ECHOLOT_QUALITY") is { Length: > 0 } quality ? quality : "niedrig";
        g.Settings.DynamicRes = false;
        _host = Main.BuildPicture(Root, g);
        g.Add(new Eva(g));
        g.Add(new Machines(g));
        g.Add(new Posts(g));
        g.Add(new Storm(g));
        _story = g.Add(new StorySystem(g));
        Main.AddPictureSystems(Root, g, _host);
        g.Add(new Eye(this));
        g.World.Jd = Jd;
        Go("moon");
        Look(_up * (g.World.Ref.R + 3e4), _up * g.World.Ref.R + _north * 1e5);
        var init = g.Init();
        await Until(() => init.IsDone, "start");
        if (Wanted("gear")) await Gear();
        if (Wanted("rig")) await Rig();
        if (Wanted("entry")) await Entry();
        if (Wanted("landing")) await Landing();
        if (Wanted("haze")) await Haze();
        Root.RemoveChild(_host);
        _host.QueueFree();
        await NextFrame(3);
    }

    private bool Wanted(string part) => _only.Length == 0 || _only.Split(',').Contains(part);

    /// <summary>To a place where the sun stands 40 degrees high.</summary>
    private void Go(string id, double height = 40)
    {
        g.SetRef(id);
        g.World.Update(0);
        g.SetMode("cinematic");
        var sun = (g.World.BodyPos("sun") - g.World.BodyPos(id)).Normalized();
        var aside = DVec3.UnitY.Cross(sun).Normalized();
        _up = sun.RotateAxisAngle(aside, (90 - height) * Math.PI / 180);
        (_east, _north) = MathX.EastNorth(_up);
    }

    private void Look(in DVec3 from, in DVec3 to)
    {
        (_at, _towards) = (from, MathX.LookQuat((to - from).Normalized(), _up));
        g.World.Camera = from;
    }

    private DVec3 Ground(double east, double north, double height = 0)
    {
        var dir = (_up * g.World.Ref.R + _east * east + _north * north).Normalized();
        return dir * (g.World.Ref.R + (g.Ground?.HeightAt(dir) ?? 0) + height);
    }

    private async Task Down(string id)
    {
        Go(id);
        g.Ship.Pos = _up * (g.World.Ref.R + 5e5);
        Look(_up * (g.World.Ref.R + 2e4), _up * g.World.Ref.R + _north * 1e5);
        await Until(() => g.Ground is not null && g.SurfaceReady && _host.AllReady, "ground of " + id);
    }

    private void Record(string id, string kind, double east, double north)
    {
        var (lat, lon) = MathX.DirToLatLon(Ground(east, north));
        if (_story.Flags["posts"] is not JsonObject posts) _story.Flags["posts"] = posts = [];
        posts[id] = new JsonObject { ["body"] = g.World.Ref.Id, ["k"] = kind, ["lat"] = lat, ["lon"] = lon, ["h"] = 0.7 };
    }

    private async Task Gear()
    {
        await Down("moon");
        Look(Ground(0, -5, 1.7), Ground(0, 1, 0.6));
        await Picture("ground");
        var at = Ground(-1.6, 0);
        g.Get<Machines>("machines")!.Spawn(new MachineOrder("check", "moon", 3, true, At: () => at));
        Record("a", "posten", 1.4, 0.5);
        Record("b", "antenne", 3, 2.5);
        _story.Carry.Stand("source", "quelle", Ground(0.3, -1.6), Ground(1.4, 0.5), "a");
        await Compare("gear", Steps(40), () =>
        {
            g.Get<Machines>("machines")!.Remove("check");
            _story.Carry.Remove("source");
            ((JsonObject)_story.Flags["posts"]!).Clear();
        });

        Record("a", "posten", 1.4, 0.5);
        Record("b", "antenne", 0, 0.5);
        Record("c", "mast", -1.4, 0.5);
        await Picture("posts", Steps(30));
        foreach (var id in (string[])["a", "b", "c"]) g.Get<Posts>("posts")!.Take(id);
        await Picture("posts folded", Steps(28));
        ((JsonObject)_story.Flags["posts"]!).Clear();
        await Picture("posts gone", Steps(90));

        var eva = g.Get<Eva>("eva")!;
        eva.SetPose(Ground(0, -4), 0);
        g.SetMode("eva");
        eva.SetPose(Ground(0, -4), 0);
        var session = g.Get<Posts>("posts")!.Place(new PostOrder("p", "moon", "posten", () => Ground(0, 30), new PostSound(5)));
        await Compare("preview", Steps(10), session.Cancel);
        g.SetMode("cinematic");
    }

    private async Task Rig()
    {
        await Down("titan");
        Record("titan", "mast", 0, 0);
        Look(Ground(-9, -13, 2), Ground(0, 0, 2));
        await Picture("mast", Steps(30));
        g.Get<Storm>("storm")!.Begin(Ground(0, 0), 60);
        await Picture("mast with ropes", Steps(20));
        ((JsonObject)_story.Flags["posts"]!).Clear();
    }

    private async Task Entry()
    {
        Go("mars");
        var s = g.Ship;
        s.Pos = _up * (g.World.Ref.R + 4.5e4);
        s.Vel = _north * 5200 - _up * 400;
        s.Quat = MathX.LookQuat(_north, _up) * DQuat.FromAxisAngle(DVec3.UnitX, 0.5);
        g.SetMode("flight");
        var ship = g.Get<ShipView>("shipView")!;
        Look(s.Pos + _north * 16 - _east * 22 - _up * 5, s.Pos - _north * 4);
        await Picture("entry cold");
        await Compare("entry", () =>
        {
            s.HeatFlux = Math.Pow(1900, 4) / 1.9e7;
            ship.Systems.HullT = 1800;
            g.Step(1e-4);
        }, () => s.HeatFlux = ship.Systems.HullT = 0);
    }

    /// <summary>The ship hovers with burning lift engines, landing lights on.</summary>
    private void Hover(double height)
    {
        var s = g.Ship;
        s.Pos = Ground(0, 0, height + 3);
        (s.Vel, s.Quat, s.Gear) = (default, MathX.LookQuat(_north, _up), 1);
        (s.Alt, s.RadarAlt) = (height, height);
        s.Pressure = g.World.Ref.Atmo!.P0;
        g.SetMode("flight");
    }

    private async Task Landing()
    {
        await Down("mars");
        Hover(5);
        Look(Ground(-26, 24, 5), Ground(0, 0, 3));
        await Picture("landing without dust");
        await Compare("landing", () =>
        {
            g.Ship.ThrLift = 0.8;
            Steps(150)();
        }, () =>
        {
            g.Ship.ThrLift = 0;
            Steps(2000)();
        });
    }

    private async Task Haze()
    {
        await Down("titan");
        Hover(9);
        Look(Ground(-30, 14, 5), Ground(0, 14, 5));
        await Compare("haze", () =>
        {
            g.Ship.Lights = true;
            Steps(30)();
        }, () =>
        {
            g.Ship.Lights = false;
            Steps(30)();
        });
    }

    private Action Steps(int n) => () =>
    {
        for (var i = 0; i < n; i++) g.Step(Dt);
    };

    private async Task Until(Func<bool> done, string what)
    {
        var start = Time.GetTicksMsec();
        while (!done())
        {
            if (Time.GetTicksMsec() - start > LongestWait * 1000) throw new TimeoutException(what);
            g.Step(1e-9);
            await NextFrame();
        }
    }

    private async Task Compare(string name, Action begin, Action end)
    {
        var with = await Picture(name, begin);
        _host.Post.FixedExposure = g.Pipeline.Exposure;
        end();
        var without = await Picture(name + " without");
        _host.Post.FixedExposure = 0;
        var changed = with.Zip(without).Count(p => Math.Abs(p.First - p.Second) > 0.02);
        GD.Print($"info {name}: changes {100.0 * changed / Math.Max(1, with.Count):0.0} % of the picture");
        Expect(changed > with.Count / 500, $"nothing to be seen of: {name}");
    }

    /// <summary>Brightness of every ninth pixel once everything is there.</summary>
    private async Task<List<double>> Picture(string name, Action? begin = null)
    {
        begin?.Invoke();
        var ready = 0;
        var start = Time.GetTicksMsec();
        while (ready < 5)
        {
            if (Time.GetTicksMsec() - start > LongestWait * 1000) throw new TimeoutException(name);
            g.Pipeline.ResetExposure = true;
            g.Step(1e-9);
            await NextFrame();
            ready = _host.AllReady ? ready + 1 : 0;
        }
        using var picture = Root.GetViewport().GetTexture().GetImage();
        if (_folder.Length > 0) picture.SavePng($"{_folder}/{name.Replace(' ', '-')}.png");
        var values = new List<double>();
        for (var y = 1; y < picture.GetHeight(); y += 3)
            for (var x = 1; x < picture.GetWidth(); x += 3) values.Add(picture.GetPixel(x, y).Luminance);
        GD.Print($"info {name}: mean {values.Average():0.000}, exposure {g.Pipeline.Exposure:0.0000}, {(Time.GetTicksMsec() - start) / 1000.0:0.0} s");
        return values;
    }
}
