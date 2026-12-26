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
/// Draws the plumes of the three moons, ice, lightning, sparks, tracks and the gust front, each once with and once without:
/// nothing may cause an error of the engine (ShadersCompile only reads the language of Godot, not what the driver makes of
/// it), and each has to change the picture. Small pictures, since only presence is tested. ECHOLOT_OUT=folder saves them.
/// ECHOLOT_ONLY=plumes,ice,lightning,machine,front draws a part of them. Needs a graphics card.
/// </summary>
public sealed class WeatherShows : Check
{
    private const int Width = 480, Height = 270;
    private const double LongestWait = 90, Jd = 2480825.26;

    private readonly string _folder = OS.GetEnvironment("ECHOLOT_OUT"), _only = OS.GetEnvironment("ECHOLOT_ONLY");
    private GameCore g = null!;
    private RenderHost _host = null!;
    private MachineSparks _machines = null!;
    private DVec3 _at;
    private DQuat _towards;
    private double _fov = 60;

    private sealed class Eye(WeatherShows check) : IGameSystem
    {
        public string Name => "eye of the check";
        public void Update(double dt) => (check.g.View.Pos, check.g.View.Quat, check.g.View.Fov) = (check._at, check._towards, check._fov);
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
        _machines = g.Add(new MachineSparks(g));
        _host.Add(new MachineSparksView(_host, _machines, null));
        g.World.Jd = Jd;
        _ = g.Init();
        if (Wanted("plumes"))
        {
            await Plume("enceladus", 60e3, 260e3);
            await Plume("io", 200e3, 1500e3);
            g.World.Jd = Noon("triton");
            _fov = 40; // Triton's are only drawn while the moon fills more than 500 pixels.
            await Plume("triton", 5e3, 45e3);
            _fov = 60;
            g.World.Jd = Jd;
        }
        if (Wanted("ice")) await Ice();
        if (Wanted("lightning")) await Lightning();
        if (Wanted("machine")) await Machine();
        if (Wanted("front")) await Front();
        Root.RemoveChild(_host);
        _host.QueueFree();
        await NextFrame(3);
    }

    private bool Wanted(string part) => _only.Length == 0 || _only.Split(',').Contains(part);

    private void Go(string id, string mode = "cinematic")
    {
        g.SetRef(id);
        g.World.Update(0);
        g.SetMode(mode);
    }

    /// <summary>When the sun stands highest above the first plume, within the longest day of the three moons.</summary>
    private double Noon(string id)
    {
        var (best, highest) = (Jd, -2.0);
        for (var day = 0.0; day < 6; day += 0.1)
        {
            g.World.Jd = Jd + day;
            Go(id);
            var height = PlumeSources.Of(id)[0].Dir.Rotate(g.World.BodyQuat(id)).Dot(ToSun);
            if (height > highest) (best, highest) = (g.World.Jd, height);
        }
        GD.Print($"info {id}: sun {Math.Asin(highest) * 180 / Math.PI:0} degrees high");
        return best;
    }

    private DVec3 ToSun => (g.World.BodyPos("sun") - g.World.BodyPos(g.World.Ref.Id)).Normalized();

    private void LookAt(in DVec3 from, in DVec3 to, in DVec3 up)
    {
        (_at, _towards) = (from, MathX.LookQuat((to - from).Normalized(), up));
        g.World.Camera = from;
    }

    /// <summary>Against the light from the side, where the fine particles shine brightest.</summary>
    private async Task Plume(string id, double height, double distance)
    {
        Go(id);
        var source = PlumeSources.Of(id).Count > 0 ? PlumeSources.Of(id)[0].Dir : -DVec3.UnitY;
        var up = source.Rotate(g.World.BodyQuat(id));
        var level = ToSun.AddScaled(up, -ToSun.Dot(up)).Normalized();
        var middle = up * (Bodies.Get(id).R + height);
        LookAt(middle - level * distance, middle, up);
        await Compare(id + " plume", () => { }, () => _host.Post.Without = null, () => _host.Post.Without = PlumeStage.Order);
    }

    private async Task Ice()
    {
        Go("enceladus");
        var up = ToSun;
        g.Ship.Pos = up * (Bodies.Get("enceladus").R + 400e3);
        var fight = g.Add(new IceFight(g));
        fight.Begin(() => g.Ship.Pos);
        g.SetMode("flight");
        for (var i = 0; i < 1200 && !fight.Pieces.Any(p => p.Live && p.Offset.Length < 90); i++) fight.Update(0.05);
        if (fight.Pieces.FirstOrDefault(p => p.Live && p.Offset.Length < 90) is not { } piece)
        {
            Fail("no ice comes");
            return;
        }
        var towards = piece.Offset.Normalized();
        var aside = towards.Cross(up).Normalized();
        LookAt(g.Ship.Pos + piece.Offset - towards * 14 + aside * 3, g.Ship.Pos + piece.Offset, up);
        g.SetMode("cinematic");
        await Compare("ice", () =>
        {
            (piece.Crack, piece.Glow) = (0.7, 0.8);
            fight.Debris!.Burst(new IceChunk { Live = true, Offset = piece.Offset + aside * 9 + towards * 12, R = 3, Seed = 5.5 }, false);
            for (var i = 0; i < 12; i++) fight.Debris.Update(0.03, []);
            fight.Debris.Late(piece, 1);
        }, () => { }, () =>
        {
            fight.End();
            for (var i = 0; i < 400; i++) fight.Update(0.1);
        });
    }

    private async Task Lightning()
    {
        Go("jupiter", "flight");
        var up = (ToSun + DVec3.UnitY * 0.3).Normalized();
        g.Ship.Pos = up * (Bodies.Get("jupiter").R + 40e3);
        var level = MathX.EastNorth(up).East;
        LookAt(g.Ship.Pos, g.Ship.Pos + level * 100 + up * 20, up);
        g.View.Quat = _towards;
        var jolts = g.Add(new Jolts(g));
        await Compare("lightning", () =>
        {
            jolts.Arm();
            g.Pipeline.Fade = 1;
            for (var i = 0; i < 400 && jolts.Bolt is null; i++) jolts.Update(0.02);
            jolts.Update(0.04);
        }, () => { }, jolts.Disarm);
    }

    private async Task Machine()
    {
        Go("moon");
        var up = (ToSun + DVec3.UnitY.Cross(ToSun).Normalized() * 1.2).Normalized();
        var north = MathX.EastNorth(up).North;
        LookAt(up * (Bodies.Get("moon").R + 3e4), up * Bodies.Get("moon").R + north * 1e5, up);
        await Picture("above the moon");
        if (g.Ground is not { } ground)
        {
            Fail("the Moon has no ground");
            return;
        }
        DVec3 On(in DVec3 p, double height) => p.Normalized() * (Bodies.Get("moon").R + ground.HeightAt(p) + height);
        var middle = On(up * Bodies.Get("moon").R, 0);
        LookAt(On(middle - north * 5, 1.7), middle, up);
        var side = north.Cross(up);
        await Compare("tracks", () =>
        {
            for (var i = -40; i < 40; i++)
                foreach (var wheel in (double[])[-0.4, 0.4]) _machines.Tracks.Add(middle + (north + side * 0.5).Normalized() * (i * Tracks.Step) + side * wheel, (north + side * 0.5).Normalized(), i * Tracks.Step, 1);
        }, _machines.Tracks.Late, () =>
        {
            g.World.Camera = default; // too far away to see them
            _machines.Tracks.Late();
        });
        var from = On(middle - north * 4, 1.3) + side * 0.6;
        var horn = On(middle, 0.8);
        await Compare("sparks", () => { }, () =>
        {
            var s = _machines.Sparks;
            s.Clear();
            if (s.Age(0) > 5) s.Burst(horn);
            s.Glow(0, horn, new DVec3(1, 0.5, 0.2), 1.5, 0.5);
            s.Late(s.Age(0) < 0.15 ? 0.05 : 0, up, 1.62, true, from - g.World.Camera, horn, 0.6);
        }, () =>
        {
            _machines.Sparks.Clear();
            _machines.Sparks.Late(20, up, 1.62, false, default, horn, 0);
        });
    }

    private async Task Front()
    {
        Go("titan");
        var up = MathX.LatLonToDir(Places.Get("ligeia").Lat, Places.Get("ligeia").Lon);
        LookAt(up * (Bodies.Get("titan").R + 3e3), up * Bodies.Get("titan").R + MathX.EastNorth(up).North * 1e4, up);
        await Picture("above Titan");
        if (g.Ground is not { } ground)
        {
            Fail("Titan has no ground");
            return;
        }
        var mast = up * (Bodies.Get("titan").R + ground.HeightAt(up));
        var storm = g.Add(new Storm(g));
        storm.Begin(mast, 9);
        LookAt(mast + up * 3, mast + up * 25 - storm.Dir * 100, up);
        var after = 0.0;
        void To(double seconds)
        {
            g.SetMode("eva");
            for (; after < seconds; after += 0.05) storm.Update(0.05);
            g.SetMode("cinematic");
        }
        await Compare("front", () => To(15), () => { }, () => storm.OnRef("", ""));
        storm.Begin(mast, 30);
        after = 0;
        await Compare("front before", () => To(22), () => { }, () => storm.OnRef("", ""));
    }

    /// <summary>One picture with, one without. The rest of the scene stands still, so what differs is the thing itself.</summary>
    private async Task Compare(string name, Action begin, Action everyFrame, Action end)
    {
        begin();
        var with = await Picture(name, everyFrame);
        await Steady(name, everyFrame);
        end();
        _host.Post.FixedExposure = g.Pipeline.Exposure;
        var without = await Picture(name + " without");
        _host.Post.FixedExposure = 0;
        var changed = with.Zip(without).Count(p => Math.Abs(p.First - p.Second) > 0.02);
        GD.Print($"info {name}: changes {100.0 * changed / Math.Max(1, with.Count):0.0} % of the picture");
        Expect(changed > with.Count / 500, $"nothing to be seen of: {name}");
    }

    /// <summary>A picture in which nothing new appears must not make new objects on the graphics card.</summary>
    private async Task Steady(string name, Action everyFrame)
    {
        const int pictures = 4;
        long before = 0;
        for (var i = -pictures; i < pictures; i++)
        {
            if (i == 0) before = GpuPass.SetsMade;
            everyFrame();
            g.Step(1 / 60.0);
            await NextFrame();
        }
        Expect(GpuPass.SetsMade == before, $"{name}: {GpuPass.SetsMade - before} uniform sets made in {pictures} steady pictures");
    }

    /// <summary>Brightness of every ninth pixel once everything is there; empty after a failure.</summary>
    private async Task<List<double>> Picture(string name, Action? everyFrame = null)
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
