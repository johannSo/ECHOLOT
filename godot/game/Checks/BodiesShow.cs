using System.Text.Json;
using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Checks;

/// <summary>
/// Draws every world of clouds, rings from far and near, the Earth with its polar light and
/// the dust ring of the prospectors: nothing may cause an error of the
/// engine (the check ShadersCompile only reads the language of Godot, not what the driver makes of it), and what is in view must
/// be there. Small pictures, since only presence is tested; the look is compared with --shot. ECHOLOT_OUT=folder saves them.
/// </summary>
public sealed class BodiesShow : Check
{
    private const int Width = 480, Height = 270;
    private const double LongestWait = 90;

    private readonly string _folder = OS.GetEnvironment("ECHOLOT_OUT");
    private GameCore g = null!;
    private RenderHost _host = null!;
    private DVec3 _at;
    private DQuat _towards;
    private double _fov;
    private DustRingView? _dust;

    private sealed class Eye(BodiesShow check) : IGameSystem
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
        g.Settings.Quality = "niedrig";
        g.Settings.DynamicRes = false;
        _host = Main.BuildPicture(Root, g);
        g.Add(new Eye(this));
        g.Add(new BodyWarmUp(_host));
        _ = g.Init();

        var views = JsonDocument.Parse(File.ReadAllBytes(ProjectSettings.GlobalizePath("res://") + "../goldens/views.json")).RootElement.GetProperty("views");
        foreach (var name in (string[])["orbit_jupiter", "orbit_saturn", "orbit_earth_day", "orbit_earth_limb"])
        {
            var view = views.GetProperty(name);
            var camera = view.GetProperty("camera");
            JsonElement p = camera.GetProperty("pos"), q = camera.GetProperty("quat");
            _host.Seconds = view.GetProperty("uniforms").GetProperty("uTime").GetDouble();
            await Picture(name, view.GetProperty("body").GetString()!, view.GetProperty("jd").GetDouble(), new DVec3(p[0].GetDouble(), p[1].GetDouble(), p[2].GetDouble()),
                new DQuat(q[0].GetDouble(), q[1].GetDouble(), q[2].GetDouble(), q[3].GetDouble()), camera.GetProperty("fov").GetDouble());
        }
        const double Jd = 2480825.26;
        foreach (var id in (string[])["venus", "uranus", "neptune", "saturn"]) await Sunny(id, Jd, 3.2, 40);
        await Sunny("jupiter", Jd, 1.05, 60);   // the volume of the clouds would begin about here
        await OverRings(Jd);
        await PolarLight(Jd);
        await DustOnTheMoon(Jd);
        Root.RemoveChild(_host);
        _host.QueueFree();
        await NextFrame(3);
    }

    private static DQuat Look(in DVec3 from, in DVec3 to, in DVec3 up) => MathX.LookQuat((to - from).Normalized(), up);

    /// <summary>From the lit side, a little aside.</summary>
    private async Task Sunny(string id, double jd, double radii, double fov)
    {
        Go(id, jd);
        var sun = (g.World.BodyPos("sun") - g.World.BodyPos(id)).Normalized();
        var aside = sun.Cross(DVec3.UnitY).Normalized();
        var at = (sun + aside * 0.5 + DVec3.UnitY * 0.25).Normalized() * (Bodies.Get(id).R * radii);
        await Picture($"{id} {radii}", id, jd, at, Look(at, radii < 1.5 ? at + aside * at.Length : DVec3.Zero, DVec3.UnitY), fov);
    }

    /// <summary>Forty kilometres above the dense B ring, on the side of the sun, looking along it.</summary>
    private async Task OverRings(double jd)
    {
        Go("saturn", jd);
        var sun = (g.World.BodyPos("sun") - g.World.BodyPos("saturn")).Normalized();
        var axis = DVec3.UnitY.Rotate(g.World.BodyQuat("saturn"));
        var side = axis.Dot(sun) > 0 ? axis : axis * -1;
        var outwards = side.Cross(sun).Normalized();
        var at = outwards * 105e6 + side * 40e3;
        await Picture("over the B ring", "saturn", jd, at, Look(at, outwards * 105.15e6, side), 62);
    }

    private async Task PolarLight(double jd)
    {
        Go("earth", jd);
        var night = ((g.World.BodyPos("earth") - g.World.BodyPos("sun")).Normalized());
        var turn = g.World.BodyQuat("earth");
        var pole = AuroraOval.Both.Select(o => o.Pole.Rotate(turn)).MaxBy(p => p.Dot(night));
        var aside = (night - pole * night.Dot(pole)).Normalized();
        var below = (pole * Math.Cos(0.375) + aside * Math.Sin(0.375)).Normalized();
        var at = below * (Bodies.Get("earth").R + 900e3);
        await Picture("polar light", "earth", jd, at, Look(at, DVec3.Zero, pole), 80);
    }

    /// <summary>The dust ring under the hammer of a prospector, half a second after the last blow, against the same place without it.</summary>
    private async Task DustOnTheMoon(double jd)
    {
        Go("moon", jd);
        var toSun = (g.World.BodyPos("sun") - g.World.BodyPos("moon")).Normalized();
        var up = (toSun + DVec3.UnitY.Cross(toSun).Normalized() * 1.2).Normalized();
        var north = MathX.EastNorth(up).North;
        await Picture("above the moon", "moon", jd, up * (Bodies.Get("moon").R + 3e4), MathX.LookQuat(north, up), 60);
        if (g.Ground is not { } ground)
        {
            Fail("the Moon has no ground");
            return;
        }
        var middle = up * (Bodies.Get("moon").R + ground.HeightAt(up));
        var eye = (middle - north * 15).Normalized();
        eye *= Bodies.Get("moon").R + ground.HeightAt(eye) + 4;
        var towards = Look(eye, middle, up);
        var before = await Picture("ground", "moon", jd, eye, towards, 60);

        var ring = new DustRing(g);
        var view = new DustRingView(_host, ring);
        ring.Prepare(middle);
        for (var i = 0; i < 30; i++) ring.Late(1 / 60.0, 1.62);
        ring.Launch(middle);
        ring.Blow(middle, 4);
        for (var i = 0; i < 30; i++) ring.Late(1 / 60.0, 1.62);
        Expect(ring is { WallVisible: true, GrainsVisible: true }, "the dust does not fly");
        _dust = view;
        var after = await Picture("dust ring", "moon", jd, eye, towards, 60);
        _dust = null;
        var changed = before.Zip(after).Count(p => Math.Abs(p.First - p.Second) > 0.03);
        GD.Print($"info dust ring: changes {100.0 * changed / before.Count:0.0} % of the picture");
        Expect(changed > before.Count / 200, "nothing to be seen of the dust ring");
    }

    private void Go(string id, double jd)
    {
        g.SetRef(id);
        g.World.Jd = jd;
        g.World.Update(0);
    }

    /// <summary>Brightness of every ninth pixel once everything is there; empty after a failure.</summary>
    private async Task<List<double>> Picture(string name, string id, double jd, DVec3 at, DQuat towards, double fov)
    {
        Go(id, jd);
        g.SetMode("cinematic");
        (_at, _towards, _fov) = (at, towards, fov);
        g.World.Camera = at;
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
            _dust?.Update();
            await NextFrame();
            ready = _host.AllReady ? ready + 1 : 0;
        }
        using var picture = Root.GetViewport().GetTexture().GetImage();
        if (_folder.Length > 0) picture.SavePng($"{_folder}/{name.Replace(' ', '-')}.png");
        double sum = 0;
        var lit = 0;
        var values = new List<double>();
        for (var y = 1; y < picture.GetHeight(); y += 3)
        {
            for (var x = 1; x < picture.GetWidth(); x += 3)
            {
                double v = picture.GetPixel(x, y).Luminance;
                values.Add(v);
                sum += v;
                if (v > 0.03) lit++;
            }
        }
        var n = values.Count;
        GD.Print($"info {name}: mean {sum / n:0.000}, {100.0 * lit / n:0} % lit, exposure {g.Pipeline.Exposure:0.0000}, {frames} frames, {(Time.GetTicksMsec() - start) / 1000.0:0.0} s");
        Expect(lit > n / 50, $"{name}: hardly anything to be seen");
        Expect(double.IsFinite(g.Pipeline.Exposure) && g.Pipeline.Exposure > 0, $"{name}: exposure {g.Pipeline.Exposure}");
        return values;
    }
}
