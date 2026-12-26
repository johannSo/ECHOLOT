using System.Globalization;
using System.Text.Json;
using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Game.Checks;
using Echolot.Game.Entities;
using Echolot.Game.Render;
using Echolot.Game.Render.Post;
using Godot;

namespace Echolot.Game;

/// <summary>
/// Takes the reference views of goldens/views.json again:
///   --shot view out.png | --shot view,view folder | --shot all folder
///   --exposure recorded     uses the exposure of the browser version, to tell errors of the meter from errors of the shading
///   --quality niedrig       instead of the recorded level
///   --lang en               displays and labels in English
///   --times                 prints the GPU time of every stage
/// </summary>
public sealed class Shot(Node root, string[] args)
{
    private const int Width = 1280, Height = 720;
    private const double Dt = 1 / 60.0, SecondsToWait = 90;

    /// <summary>How much the exposure may change from picture to picture. Clouds and plumes are shaken samples that never stand still.</summary>
    private double Tolerance => g.Get<Clouds>("clouds") is { Enabled: true } ? 2e-3 : g.Get<Plumes>("plumes") is { Body: not null } ? 5e-4 : 1e-4;

    private readonly JsonElement _views = JsonDocument.Parse(File.ReadAllBytes(ProjectSettings.GlobalizePath("res://") + "../goldens/views.json")).RootElement.GetProperty("views");
    private readonly ErrorCounter _errors = new();
    private GameCore g = null!;
    private RenderHost _host = null!;
    private JsonElement? _camera;

    private bool Has(string option) => Array.IndexOf(args, option) >= 0;

    private string? Value(string option, int offset = 1)
    {
        var i = Array.IndexOf(args, option);
        return i >= 0 && i + offset < args.Length ? args[i + offset] : null;
    }

    /// <summary>Exit code: 0 = all pictures taken.</summary>
    public async Task<int> Run()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        string wanted = Value("--shot")!, target = Value("--shot", 2) ?? throw new ArgumentException("--shot needs a view and a target");
        var names = wanted == "all" ? _views.EnumerateObject().Select(v => v.Name).ToArray() : wanted.Split(',');
        var single = target.EndsWith(".png");
        DirAccess.MakeDirRecursiveAbsolute(single ? Path.GetDirectoryName(Path.GetFullPath(target)) : target);

        if (Value("--lang") is { } language) Loc.Lang = Loc.Parse(language, Lang.De);
        await Open();
        var failures = 0;
        foreach (var name in names)
        {
            if (!await Take(name, single ? target : $"{target}/{name}.png")) failures++;
            if (_errors.Count > 0) break;
        }
        OS.RemoveLogger(_errors);
        return failures == 0 ? 0 : 1;
    }

    internal GameCore Game => g;

    /// <summary>Window and picture, without a view.</summary>
    internal async Task Open()
    {
        var window = root.GetWindow();
        window.Borderless = true;
        window.Size = new Vector2I(Width, Height);
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        OS.AddLogger(_errors);
        g = new GameCore(new MemoryStorage(), 1) { Warn = (text, error) => GD.PushWarning($"{text}: {error}"), Paused = true };
        g.Add(new Flight(g) { Locked = true });
        _host = Main.BuildPicture(root, g);
        Main.AddPictureSystems(root, g, _host);
        GameSession.AddDive(g, _host);
        g.Add(new RecordedCamera(g, () => _camera));
        _ = g.Init();
        while (g.Get<ShipView>("shipView") is { Loaded: false })
        {
            g.Tasks.Run();
            await NextFrame();
        }
        await NextFrame();
    }

    /// <summary>Takes the picture down again, for the next check.</summary>
    internal void Close()
    {
        OS.RemoveLogger(_errors);
        root.RemoveChild(_host);
        _host.QueueFree();
    }

    /// <summary>One frame of the present view.</summary>
    internal async Task Step()
    {
        g.Step(Dt);
        await NextFrame();
    }

    /// <summary>Sets up a view and waits until it is complete. Returns our exposure and the recorded one.</summary>
    internal async Task<(double Ours, double Web)> Measure(string name)
    {
        if (!await Settle(name)) throw new InvalidOperationException(name + " does not get ready");
        return (g.Pipeline.Exposure, _views.GetProperty(name).GetProperty("exposure").GetProperty("value").GetDouble());
    }

    /// <summary>The camera of the recording has the last word, after flight and ship.</summary>
    private sealed class RecordedCamera(GameCore g, Func<JsonElement?> camera) : IGameSystem
    {
        public string Name => "recorded camera";

        public void Update(double dt)
        {
            if (camera() is not { } c) return;
            g.View.Pos = Vector(c.GetProperty("pos"));
            g.View.Quat = Quat(c.GetProperty("quat"));
            g.View.Fov = c.GetProperty("fov").GetDouble();
            g.View.Near = c.GetProperty("near").GetDouble();
            var focus = c.GetProperty("focus");
            g.View.FocusOn = focus.ValueKind != JsonValueKind.Null;
            if (g.View.FocusOn) g.View.Focus = Vector(focus);
        }
    }

    private async Task NextFrame() => await root.ToSignal(root.GetTree(), SceneTree.SignalName.ProcessFrame);

    private async Task<bool> Settle(string name)
    {
        var view = _views.GetProperty(name);
        if (ShotDive.Has(name))
        {
            _camera = null;
            await ShotDive.Go(g, name, view, Value("--quality") ?? view.GetProperty("settings").GetProperty("quality").GetString()!, NextFrame);
        }
        Apply(view);
        ApplyShip(view.GetProperty("ship"));
        ApplyClouds(view);
        var recorded = view.GetProperty("exposure");
        _host.Post.FixedExposure = Value("--exposure") == "recorded" ? recorded.GetProperty("value").GetDouble() : 0;
        var start = Time.GetTicksMsec();
        // The meter answers a frame or two later. Measured afresh in every frame, its value stands still once everything is there.
        int steady = 0, frames = 0, seen = _host.Post.Measured.Results;
        double last = 0;
        var settled = false;
        int results = 0, resultAt = 0, waited = 0;
        var waitedFor = "";
        while (steady < 8)
        {
            if (_errors.Count > 0)
            {
                GD.Print($"{name}: FAILED, {_errors.Count} errors of the engine, the first: {_errors.First}");
                return false;
            }
            if (Time.GetTicksMsec() - start > SecondsToWait * 1000)
            {
                GD.Print($"{name}: FAILED, not ready after {SecondsToWait} s and {frames} pictures, parts ready: {_host.AllReady}, exposure {last:0.00000}, then {g.Pipeline.Exposure:0.00000}, "
                    + $"{results} measured, the last in picture {resultAt}; last waited in picture {waited} for {waitedFor}");
                return false;
            }
            g.Pipeline.ResetExposure = true;
            await Step();
            frames++;
            var ready = MeetFloaters(view) && _host.AllReady;
            if (!ready) (waited, waitedFor) = (frames, _host.FirstNotReady ?? "the floaters");
            if (!settled && ready)
            {
                // Now that ground and air are there: legs on the ground, displays with height and slope.
                settled = true;
                steady = 0;
                SetOutside();
                g.Get<ShipView>("shipView")!.Settle();
                // Creatures and eyes at places adapt slowly: godot/tools/shots.mjs let 120 pictures of 1/30 s go by.
                if (g.Get<ISites>("sites") is { } sites)
                {
                    for (var i = 0; i < 120; i++) sites.Late(1 / 30.0);
                }
            }
            if (_host.Post.Measured.Results == seen) continue;
            seen = _host.Post.Measured.Results;
            results++;
            resultAt = frames;
            steady = ready && Math.Abs(g.Pipeline.Exposure - last) <= Tolerance * last ? steady + 1 : 0;
            last = g.Pipeline.Exposure;
        }
        return true;
    }

    private async Task<bool> Take(string name, string file)
    {
        var recorded = _views.GetProperty(name).GetProperty("exposure");
        var start = Time.GetTicksMsec();
        if (!await Settle(name)) return false;
        if (Has("--times")) await Times(name);
        g.Step(Dt);
        await root.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var picture = root.GetViewport().GetTexture().GetImage();
        if (picture.GetWidth() != Width || picture.GetHeight() != Height)
        {
            GD.Print($"{name}: FAILED, the picture has {picture.GetWidth()} x {picture.GetHeight()} pixels");
            return false;
        }
        picture.SavePng(file);
        var meter = _host.Post.Measured;
        double Of(string key) => recorded.GetProperty(key).GetDouble();
        GD.Print($"{name}: exposure {g.Pipeline.Exposure:0.0000} (web {Of("value"):0.0000}, {100 * (g.Pipeline.Exposure / Of("value") - 1):+0.0;-0.0} %), " +
            $"unprotected {meter.Unprotected:0.0000} ({Of("unprotected"):0.0000}), highlight {meter.Highlight:0.0000} ({Of("highlight"):0.0000}), {(Time.GetTicksMsec() - start) / 1000.0:0.0} s");
        if (g.Get<Clouds>("clouds") is { Enabled: true }) Light(name);
        return true;
    }

    /// <summary>The clouds change the light on everything in them.</summary>
    private void Light(string name)
    {
        var web = _views.GetProperty(name).GetProperty("uniforms");
        string Both(string what, DVec3 ours) => $"{what} {ours.X:0.00e+0} {ours.Y:0.00e+0} {ours.Z:0.00e+0} (web {Vector(web.GetProperty(what)).X:0.00e+0})";
        GD.Print($"{name}: {Both("uSunColor", g.Light.Sun)}, {Both("uAmbSky", g.Light.AmbientSky)}, {Both("uAmbGround", g.Light.AmbientGround)}");
    }

    private async Task Times(string name)
    {
        PostProfile.Clear();
        PostProfile.On = true;
        // The first pictures only wake the card up.
        for (var i = 0; i < 100; i++)
        {
            if (i == 40) PostProfile.Clear();
            await Step();
        }
        PostProfile.On = false;
        GD.Print($"{name}, {g.Settings.Quality}, {g.Pipeline.Width} x {g.Pipeline.Height}\n{PostProfile.Table()}");
    }

    private void Apply(JsonElement view)
    {
        var settings = view.GetProperty("settings");
        g.Settings.Quality = Value("--quality") ?? settings.GetProperty("quality").GetString()!;
        g.Settings.Resolution = settings.GetProperty("resolution").GetDouble();
        g.Settings.DynamicRes = false;
        g.Settings.Grain = settings.GetProperty("grain").GetBoolean();

        g.SetRef(view.GetProperty("body").GetString()!);
        g.SetMode(view.GetProperty("mode").GetString()!);
        g.World.Jd = view.GetProperty("jd").GetDouble();
        g.World.Update(0);
        var camera = view.GetProperty("camera");
        _camera = camera;
        g.World.Camera = Vector(camera.GetProperty("pos"));
        _host.Seconds = view.GetProperty("uniforms").GetProperty("uTime").GetDouble();
        g.Time = view.GetProperty("time").GetDouble();

        var p = view.GetProperty("pipeline");
        double Of(string key) => p.GetProperty(key).GetDouble();
        var state = g.Pipeline;
        (state.BloomK, state.Fade, state.FadeColor, state.Hurt) = (Of("bloomK"), Of("fade"), Vector(p.GetProperty("fadeColor")), Of("hurt"));
        (state.ExposureBias, state.AutoBias, state.SceneGain, state.Contrast) = (Of("exposureBias"), Of("autoBias"), Of("sceneGain"), Of("contrast"));
        (state.KeepGrain, state.Vignette, state.Saturation, state.Aberration) = (Of("keepGrain"), Of("vignette"), Of("saturation"), Of("aberration"));
        (state.Lift, state.Gain, state.AdaptRate) = (Vector(p.GetProperty("lift")), Vector(p.GetProperty("gain")), Of("adaptRate"));
        (state.ExpMin, state.ExpMax, state.FlareK) = (Of("expMin"), Of("expMax"), Of("flareK"));
        var protect = p.GetProperty("protect");
        state.Protect = protect.ValueKind == JsonValueKind.Null ? null : protect.GetDouble();

        var i = 0;
        foreach (var from in view.GetProperty("lamps").EnumerateArray())
        {
            var lamp = g.Lamps[i++];
            (lamp.Position, lamp.Target, lamp.Color) = (Vector(from.GetProperty("position")), Vector(from.GetProperty("target")), Vector(from.GetProperty("color")));
            (lamp.Intensity, lamp.Angle, lamp.Penumbra) = (from.GetProperty("intensity").GetDouble(), from.GetProperty("angle").GetDouble(), from.GetProperty("penumbra").GetDouble());
        }
    }

    private void ApplyShip(JsonElement from)
    {
        var s = g.Ship;
        double Of(string key) => from.GetProperty(key).GetDouble();
        (s.Pos, s.Quat, s.Vel, s.Rate) = (Vector(from.GetProperty("pos")), Quat(from.GetProperty("quat")), Vector(from.GetProperty("vel")), Vector(from.GetProperty("rate")));
        (s.Gear, s.GearTarget, s.Hatch, s.HatchTarget) = (Of("gear"), Of("gearTarget"), Of("hatch"), Of("hatchTarget"));
        (s.ThrMain, s.ThrLift, s.Throttle, s.Fuel) = (Of("thrMain"), Of("thrLift"), Of("throttle"), Of("fuel"));
        (s.Rcs, s.RcsRot) = (Vector(from.GetProperty("rcs")), Vector(from.GetProperty("rcsRot")));
        (s.Alt, s.RadarAlt, s.Speed, s.VSpeed, s.HSpeed) = (Of("alt"), Of("radarAlt"), Of("speed"), Of("vSpeed"), Of("hSpeed"));
        (s.Warp, s.Pressure, s.HullHeat, s.HeatFlux) = (Of("warp"), Of("pressure"), Of("hullHeat"), Of("heatFlux"));
        (s.Lights, s.Landed, s.Decoupled) = (from.GetProperty("lights").GetBoolean(), from.GetProperty("landed").GetBoolean(), from.GetProperty("decoupled").GetBoolean());
        g.Get<Flight>("flight")!.Cam = from.GetProperty("cam").GetString()!;
        g.Step(Dt);
    }

    /// <summary>The game stands still, so nothing of this changes again.</summary>
    private void ApplyClouds(JsonElement view)
    {
        if (!view.TryGetProperty("clouds", out var from) || from.ValueKind != JsonValueKind.Object) return;
        var clouds = g.Get<Clouds>("clouds")!;
        clouds.Fresh = true;
        clouds.Storm = from.GetProperty("storm").GetDouble();
        clouds.Field.Wind = from.GetProperty("wind").GetDouble();
        clouds.Field.ClearingPos = Vector(from.GetProperty("clearing").GetProperty("pos"));
        clouds.Field.ClearingR = from.GetProperty("clearing").GetProperty("r").GetDouble();
    }

    /// <summary>
    /// The herd stands in the middle of the recorded clearing, turned towards the place from which E.floaters() of
    /// tools/webscene.mjs looked for it. False until it is there.
    /// </summary>
    private bool MeetFloaters(JsonElement view)
    {
        if (view.GetProperty("body").GetString() != "jupiter" || g.Get<Clouds>("clouds") is not { Enabled: true, Field.ClearingR: > 0 } clouds) return true;
        var herd = g.Get<CloudLife>("cloudlife")!.Jupiter;
        if (herd.Placed) return true;
        if (!herd.Ready)
        {
            var (middle, r) = (clouds.Field.ClearingPos, clouds.Field.ClearingR);
            herd.Update(1e-9);
            (clouds.Field.ClearingPos, clouds.Field.ClearingR) = (middle, r);
            return false;
        }
        var from = MathX.LatLonToDir(7, 20);
        from *= g.EllipsoidRadius(from) + 7500;
        herd.Put(clouds.Field.ClearingPos, from);
        return false;
    }

    private void SetOutside()
    {
        var s = g.Ship;
        s.OutsideTemp = g.Atmos is { } air && air.Body.Id == g.World.Ref.Id
            ? air.Params.T0 * Math.Pow(Math.Clamp(s.Pressure / air.Params.P0, 0.35, 1.6), 0.19)
            : g.World.Ref.TempK;
    }

    private static DVec3 Vector(JsonElement e) => new(e[0].GetDouble(), e[1].GetDouble(), e[2].GetDouble());
    private static DQuat Quat(JsonElement e) => new(e[0].GetDouble(), e[1].GetDouble(), e[2].GetDouble(), e[3].GetDouble());
}
