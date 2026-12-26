using Echolot.Core.Creatures;
using Echolot.Core.Maths;
using static Echolot.Core.Game.DiveLayout;

namespace Echolot.Core.Game;

/// <summary>Where a dive stands.</summary>
public enum DivePhase { Off, Descent, Water, Ascent }

/// <summary>
/// Port of src/game/dive.ts: the dive under the ice of Europa. A world of its own; while it runs, the camera sees neither
/// terrain nor sky, and both stand unchanged when the player surfaces. Positions named "true" are local + (0, RY, 0), see
/// <see cref="DiveLayout"/>. This file holds way in and way out; Dive.Swim steers, Dive.Life moves animals and light.
/// </summary>
/// <remarks>
/// The picture (IDiveScene and whoever draws) reads the properties in Late. Without a picture the dive runs all the same.
/// </remarks>
public sealed partial class Dive : IDive
{
    private const double CapsuleR = 1.45, TopSpeed = 4.6, BoostSpeed = 7.5, FarSpeed = 14;

    private sealed class Tween(double duration, Action<double> each)
    {
        public double T;
        public double Duration { get; } = duration;
        public Action<double> Each { get; } = each;
        public GameTask Done { get; } = new();
    }

    private readonly record struct WayBack(string Mode, DVec3 Pos, double Yaw);
    private readonly record struct Knobs(double ExpMin, double ExpMax, double Vignette, double Saturation, double BloomK, double Bias, double Rate);

    private readonly GameCore g;
    private readonly Func<GameTask<IceUnderside>> _loadIce;
    private readonly List<Tween> _tweens = [];
    private GameTask? _built;
    private WayBack _back;
    private Knobs? _saved;
    private double _sayT = -1, _sayLength = 9;
    private bool _aborting;

    public string Name => "dive";
    /// <summary>The picture, set by whoever draws, before Init.</summary>
    public IDiveScene? Scene { get; set; }

    /// <summary>The parts below exist.</summary>
    public bool Ready { get; private set; }
    public IceUnderside Ice { get; private set; } = null!;
    public Singers Singers { get; private set; } = null!;
    public NereusWreck Wreck { get; private set; } = null!;
    public DiveBubbles Bubbles { get; private set; } = null!;
    /// <summary>The flock on the ice, in the axes of a place at (Graze.X, GrazeY, Graze.Z).</summary>
    public EuropaGrazers Grazers { get; private set; } = null!;
    public DiveWater Water { get; } = new();
    /// <summary>Height of the ice above the grazers (local y); their flock is counted from (Graze.X, GrazeY, Graze.Z).</summary>
    public double GrazeY { get; private set; }

    public bool Active { get; private set; }
    public DivePhase Phase { get; private set; }
    /// <summary>Middle of the capsule: true position, and in local axes.</summary>
    public DVec3 Pos { get; private set; } = new(0, RY, 0);
    public DVec3 Local => _p;
    public DVec3 Vel => _v;
    public DQuat Quat { get; private set; } = DQuat.Identity;
    /// <summary>The player has switched the headlights on.</summary>
    public bool Lamp { get; set; } = true;
    /// <summary>"inside" or "chase".</summary>
    public string View { get; private set; } = "inside";
    /// <summary>Depth below the surface of the ice, thickness of the ice, depth of the lake bed (m).</summary>
    public double Depth { get; private set; }
    public double IceDepth => DiveLayout.Ice;
    public double FloorDepth { get; private set; } = DiveLayout.Ice + 126;
    /// <summary>Load of the motors, 0…1 (sound).</summary>
    public double Thrust { get; private set; }
    /// <summary>Distance of the capsule to ice and lake bed (m).</summary>
    public double CeilingDistance { get; private set; } = 99;
    public double FloorDistance { get; private set; } = 99;
    /// <summary>The capsule steers itself (way up).</summary>
    public bool Locked { get; internal set; }

    /// <summary>How the wall of the shaft has moved (m, uScroll of its material is the negative), its speed, and the depth of the daylight (uDay).</summary>
    public double ShaftScroll { get; private set; }
    public double ShaftSpeed { get; private set; }
    public double ShaftDay { get; private set; }

    /// <param name="g">The game.</param>
    /// <param name="loadIce">Makes the heights of the ice out of its two models; may work on another thread.</param>
    public Dive(GameCore g, Func<GameTask<IceUnderside>> loadIce)
    {
        this.g = g;
        _loadIce = loadIce;
    }

    public GameTask Init()
    {
        var e = g.Events;
        e.On("touchdown", _ => PreloadOnEuropa());
        e.On("eva:exit", _ => PreloadOnEuropa());
        e.On<ModeChange>("mode", m =>
        {
            if (m.From == "dive" && Phase != DivePhase.Off && !_aborting) LeaveWater();
        });
        e.On<SayStart>("say", s =>
        {
            if (s?.Id != "m5_04") return;
            _sayT = 0;
            _sayLength = MathX.Clamp(s.Duration == 0 ? 9 : s.Duration, 7, 20);
        });
        e.On<RefChange>("ref", r =>
        {
            if (r.To != "europa" && Phase == DivePhase.Off) Unload();
        });
        e.On<IdEvent>("cue", c =>
        {
            if (!Active) return;
            if (c?.Id == "m5_reveal") _lampCue = 0.34;
            else if (c?.Id == "m5_johanna") _lampCue = 0.16;
            else if (c?.Id == "m5_answer") _lampCue = 0.1;
        });
        return GameTask.Completed;
    }

    // ---------- Loading ----------

    private void PreloadOnEuropa()
    {
        if (g.World.Ref.Id == "europa") _ = PreloadQuietly();
    }

    private async GameTask PreloadQuietly()
    {
        try
        {
            await Preload();
        }
        catch (Exception e)
        {
            g.Warn("Dive", e);
        }
    }

    /// <summary>Loads the scene; begun already when the ship lands on Europa. After a failure the next call tries again.</summary>
    public GameTask Preload() => _built is null or { IsFailed: true } ? _built = Build() : _built;

    private async GameTask Build()
    {
        Ice = await _loadIce();
        Singers = new Singers();
        Wreck = new NereusWreck(Ice);
        Bubbles = new DiveBubbles(g);
        ChoirTime = 0;
        SnowDrift = DVec3.Zero;
        Water.Nereus = Wreck.Middle;
        var ice = Ice;
        var above = GrazeY = ice.HeightAt(Graze.X, Graze.Z);
        Grazers = new EuropaGrazers(g.Settings.Quality == "niedrig" ? 9 : 14, 21, 3.9, 0.7, 1.5, (x, z) => ice.HeightAt(Graze.X + x, Graze.Z + z) - above + 0.02);
        if (Scene is { } scene) await scene.Load();
        Ready = true;
        if (g.World.Ref.Id != "europa" && Phase == DivePhase.Off) Unload(); // has flown on in the meantime
    }

    /// <summary>Frees the memory as soon as Europa has been left.</summary>
    public void Unload()
    {
        if (!Ready) return;
        Ready = false;
        _built = null;
        Scene?.Unload();
        Ice = null!;
        Singers = null!;
        Wreck = null!;
        Bubbles = null!;
        Grazers = null!;
    }

    // ---------- Switching the world ----------

    private void EnterWater()
    {
        var p = g.Pipeline;
        _saved = new Knobs(p.ExpMin, p.ExpMax, p.Vignette, p.Saturation, p.BloomK, p.ExposureBias, p.AdaptRate);
        p.ExpMin = 0.42;
        p.ExpMax = 1.35;
        p.Vignette = 0.5;
        p.Saturation = 1.06;
        p.BloomK = 0.07;
        p.ExposureBias = 1;
        p.AdaptRate = 0.8;
        p.ResetExposure = true;
        foreach (var l in g.Lamps)
        {
            l.Color = new DVec3(0.93, 0.98, 1);
            l.Angle = 0.72;
            l.Penumbra = 1;
        }
        Active = true;
        _revealT = -1;
        Water.Awake = 0;
        _lampCue = 1;
        Lamp = true;
        _v = DVec3.Zero;
        Array.Clear(Water.ShellColor);
        _pingT = 0;
        Locked = false;
        View = "inside";
        _fov = 66;
        _stage = 0;
        Scene?.Show(true);
    }

    private void LeaveWater()
    {
        if (Phase == DivePhase.Off) return;
        Phase = DivePhase.Off;
        Active = false;
        Scene?.Show(false);
        if (_saved is { } s)
        {
            var p = g.Pipeline;
            (p.ExpMin, p.ExpMax, p.Vignette, p.Saturation, p.BloomK) = (s.ExpMin, s.ExpMax, s.Vignette, s.Saturation, s.BloomK);
            p.ExposureBias = s.Bias;
            p.AdaptRate = s.Rate;
            p.ResetExposure = true;
            _saved = null;
        }
        foreach (var l in g.Lamps)
        {
            l.Intensity = 0;
            l.Color = DVec3.One;
        }
        var running = _tweens.ToArray();
        _tweens.Clear();
        foreach (var t in running) t.Done.Resolve();
        g.Ui?.Prompt("dive", null);
        if (g.World.Ref.Id != "europa") Unload();
    }

    private GameTask Fade(double to, double seconds)
    {
        if (g.Ui is { } ui) return ui.Fade(to, seconds);
        var from = g.Pipeline.Fade;
        return Over(seconds, k => g.Pipeline.Fade = from + (to - from) * k);
    }

    /// <summary>Calls each with 0…1 for so many seconds of game time.</summary>
    private GameTask Over(double seconds, Action<double> each)
    {
        var tween = new Tween(seconds, each);
        _tweens.Add(tween);
        return tween.Done;
    }

    private void RunTweens(double dt)
    {
        for (var i = 0; i < _tweens.Count; i++)
        {
            var t = _tweens[i];
            t.T += dt;
            var k = t.Duration > 0 ? Math.Min(1, t.T / t.Duration) : 1;
            t.Each(k);
            if (k < 1) continue;
            _tweens.RemoveAt(i--);
            t.Done.Resolve();
        }
    }

    // ---------- Way in and way out ----------

    /// <summary>Getting in, melting down, breakthrough. Completes when the capsule can be steered.</summary>
    public GameTask Begin() => Begin(null);

    /// <param name="from">Where one stands after coming up, if not where one is now (the crew names the place).</param>
    public async GameTask Begin(DVec3? from)
    {
        if (Phase != DivePhase.Off) return;
        var eva = g.Get<Eva>("eva");
        _back = new WayBack(g.Mode, from ?? eva?.Pos ?? DVec3.Zero, eva?.Yaw ?? 0);
        _sayT = -1;
        _sayLength = 9;
        if (eva is not null && g.Mode == "eva") eva.Locked = true;
        var load = Preload();
        await Fade(0, 0.9);
        try
        {
            await load;
        }
        catch
        {
            _ = Fade(1, 0.5);
            throw;
        }
        finally
        {
            if (eva is not null) eva.Locked = false;
        }

        Phase = DivePhase.Descent;
        g.SetMode("dive");
        EnterWater();
        Singers.State = SingState.Patrol;
        Wreck.On = false;
        _p = new DVec3(0, 22, 0);
        ShaftScroll = 0;
        Depth = 2;
        _guided = 1;
        _yaw = _capsuleYaw = Math.Atan2(30, 95);
        _pitch = _capsulePitch = -0.42;
        Bubbles.Clear();
        ShaftDay = 27;
        g.Events.Emit("dive:begin");
        // The picture is black: the time to prepare the shaders.
        Update(0);
        Late(0);
        if (Scene is { } scene) await scene.Warm();
        if (Phase != DivePhase.Descent) return;
        _ = Fade(1, 1.4);
        await MeltDown();
        if (Phase != DivePhase.Descent) return;
        await BreakThrough();
        if (Phase != DivePhase.Descent) return;
        Phase = DivePhase.Water;
        _v = new DVec3(0, -0.5, 0);
        g.Events.Emit("dive:water");
        g.Ui?.Notify(Loc.L("E  Sonar   ·   V  Außensicht", "E  sonar   ·   V  outside view"), "info");
    }

    /// <summary>Share of the announcement and depth in m: "Depth one hundred metres. Five hundred. Two thousand. Breakthrough in three, two, one."</summary>
    private static readonly (double At, double Depth)[] Schedule = [(0, 2), (0.2, 16), (0.48, 100), (0.61, 500), (0.74, 2000), (0.9, 2690), (1, DiveLayout.Ice - 22)];

    private GameTask MeltDown()
    {
        // Catches up with the time spent on loading, so that "three, two, one" fits.
        var start = _sayT >= 0 ? Math.Min(_sayT, _sayLength * 0.45) : 0;
        var length = _sayLength;
        return Over(length - start, k =>
        {
            var q = (start + (length - start) * k) / length;
            var i = 1;
            while (i < Schedule.Length - 1 && q > Schedule[i].At) i++;
            var (a, x) = Schedule[i - 1];
            var (b, y) = Schedule[i];
            Depth = Math.Exp(MathX.Lerp(Math.Log(x + 8), Math.Log(y + 8), MathX.Saturate((q - a) / (b - a)))) - 8;
            ShaftSpeed = 1.2 + 8.6 * MathX.Smoothstep(0.08, 0.6, q);
        });
    }

    private GameTask BreakThrough()
    {
        var burst = false;
        g.Events.Emit("dive:breakthrough");
        _shake = 0.5;
        return Over(6.6, k =>
        {
            _p.Y = MathX.Lerp(22, -12.5, 1 - Math.Pow(1 - k, 1.95));
            ShaftSpeed = 0;
            _guided = 1 - MathX.Smoothstep(0.62, 1, k);
            Depth = DiveLayout.Ice - _p.Y;
            if (burst || _p.Y >= 1.5) return;
            burst = true;
            _shake = 0.9;
            for (var i = 0; i < 90; i++) Bubbles.Emit(0, -1.5, 0, 0.022, 3.2, 0.5);
        });
    }

    /// <summary>Way up through the shaft; afterwards the player stands beside the capsule on the ice again.</summary>
    public async GameTask End()
    {
        if (Phase != DivePhase.Water) return;
        Locked = true;
        g.Events.Emit("dive:end");
        await Fade(0, 2.2);
        if (Phase != DivePhase.Water) return;
        Phase = DivePhase.Ascent;
        _p = new DVec3(0, 22, 0);
        _v = DVec3.Zero;
        View = "inside";
        _lampCue = 1;
        _revealT = -1;
        Array.Clear(Water.ShellColor);
        _guided = 1;
        _pitch = _capsulePitch = 0.12;
        _capsuleRoll = 0;
        ShaftScroll = -64;
        ShaftSpeed = -8.6;
        Bubbles.Clear();
        g.Pipeline.ResetExposure = true;
        var fade = Fade(1, 1);
        await Over(7.4, k =>
        {
            Depth = Math.Exp(MathX.Lerp(Math.Log(900), Math.Log(9), k));
            ShaftSpeed = -8.6 * (1 - 0.35 * k);
        });
        await fade;
        if (Phase != DivePhase.Ascent) return;
        await Fade(0, 0.9);
        if (Phase != DivePhase.Ascent) return;
        _aborting = true;
        var back = _back;
        LeaveWater();
        if (back.Mode == "eva") g.Get<Eva>("eva")?.SetPose(back.Pos, back.Yaw + Math.PI);
        g.SetMode(back.Mode is "dive" or "menu" ? "eva" : back.Mode);
        _aborting = false;
        g.Events.Emit("dive:surface");
        await Fade(1, 1.8);
    }

    // ---------- For story, guide and sound ----------

    public DVec3? Anchor(string name)
    {
        if (!Ready) return null;
        switch (name)
        {
            case "graze": return new DVec3(Graze.X, GrazeY - 0.35 + RY, Graze.Z);
            case "singer": return ToTrue(Singers.State == SingState.Patrol ? Singer : Singers.Lead);
            case "nereus":
                // The view sinks to the choir.
                var at = ToTrue(Wreck.Middle);
                at.Y -= _revealT >= 0 ? 3.3 * MathX.Smoothstep(0.5, 5.5, _revealT) : 0;
                return at;
            case "shaft": return new DVec3(0, RY - 3, 0);
            default: return null;
        }
    }

    public bool Descends => Phase == DivePhase.Descent;
    public DVec3? SingerAt(int i) => Ready ? ToTrue(Singers.Middle(i)) : null;

    public void Answer(double delay)
    {
        if (Ready) Singers.Ping(delay);
    }

    private static DVec3 ToTrue(DVec3 local)
    {
        local.Y += RY;
        return local;
    }

    /// <summary>Next goal of the way in local axes (instrument, sound).</summary>
    public DVec3? Next
    {
        get
        {
            if (g.Get<IStoryGoal>("story")?.Goal.Pos?.Invoke() is not { } p) return null;
            p.Y -= RY;
            return p;
        }
    }

    public object? Call(string api, params object?[] args)
    {
        if (!Ready) return null;
        switch (api)
        {
            // The first singer comes out of the dark, passes by and circles the capsule.
            case "approach":
                Singers.Approach(_p, Forward);
                g.Events.Emit("dive:approach");
                break;
            // All move to the wreck, always a bit ahead.
            case "procession":
                Singers.Procession(NearRoute(_p.X, _p.Z).S);
                g.Events.Emit("dive:procession");
                break;
            // Turning point: the pulse runs from the wreck through the water and wakes the whole lake.
            case "reveal":
                if (_revealT >= 0) break;
                if (Singers.State != SingState.Gather) Singers.Jump();
                _revealT = 0;
                _lastBeat = Math.Floor(Rhythm.BeatCount(g.Time));
                Singers.Reveal();
                Wreck.On = true;
                break;
            case "lightNereus":
                var on = args.Length == 0 || args[0] is not false;
                Wreck.On = on;
                if (on && Singers.State == SingState.Procession && _p.DistanceTo(Wreck.Middle) < 34) Singers.Gather();
                g.Events.Emit("dive:beacon", on);
                break;
        }
        return null;
    }

    /// <summary>Moves the capsule, which then stands still.</summary>
    /// <param name="at">True position.</param>
    /// <param name="yaw">rad</param>
    /// <param name="pitch">For reference views: up or down in rad.</param>
    public void Put(in DVec3 at, double yaw, double pitch = 0)
    {
        _p = at;
        _p.Y -= RY;
        Pos = at;
        _v = DVec3.Zero;
        _yaw = _capsuleYaw = yaw;
        _pitch = _capsulePitch = pitch;
    }

    /// <summary>Co-op: another capsule pushes this one away, m/s.</summary>
    internal void Push(in DVec3 speed) => _v += speed;

    /// <summary>Co-op: own place at the wreck instead of the stage, local.</summary>
    public DVec3? Berth;

    /// <summary>Free way from a true position to ice, lake bed, wreck or chimneys, at most max.</summary>
    public double Clear(in DVec3 from, in DVec3 dir, double max)
    {
        if (!Ready) return max;
        for (var t = 0.5; t < max; t += t < 10 ? 0.7 : 1.6)
        {
            double x = from.X + dir.X * t, y = from.Y + dir.Y * t - RY, z = from.Z + dir.Z * t;
            if (y > Ice.HeightAt(x, z) || y < FloorY(x, z) || (MathX.Hypot(x - Nereus.X, z - Nereus.Z) < 1.6 && y > Wreck.Pos.Y - 2.8)) return t;
            foreach (var s in Spires) if (MathX.Hypot(x - s.X, z - s.Z) < SpireR(s, y)) return t;
        }
        return max;
    }
}
