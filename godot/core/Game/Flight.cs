using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Core.Game;

// Port of src/game/flight.ts

/// <summary>Direction of the head in the cockpit, rad.</summary>
public sealed class HeadView
{
    public double Yaw, Pitch;
}

/// <summary>Camera behind the ship: angles in rad, distance in m.</summary>
public sealed class ChaseView
{
    public double Yaw = 0.6, Pitch = 0.22, Dist = 34;
}

/// <summary>State of the landing autopilot. Without a target it looks for level ground below the ship.</summary>
public sealed class AutoLanding
{
    public DVec3? Target;
    /// <summary>The search for level ground has been made.</summary>
    public bool Searched;
    /// <summary>Co-op: only shows what the autopilot of the pilot does.</summary>
    public bool Remote;
}

/// <summary>
/// Flight model. The computer (fly-by-wire) holds a wanted velocity relative to the reference body; the top speed grows
/// with the height. Speed beyond what a real drive could give is shown as time lapse (ship.Warp). Decoupled, plain
/// Newton applies.
/// </summary>
/// <remarks>
/// Writes ship and view in the modes flight and cruise. The Godot side sets Eye from ship.glb and ShipState.Feet/FootY,
/// draws the ship at ShipState.Pos/Quat with ThrMain, ThrLift, Rcs, RcsRot, Gear and Lights, and uses Cam to choose
/// between cockpit and outside view.
/// </remarks>
public sealed partial class Flight : IGameSystem
{
    private const string LowFuel = "TREIBSTOFF", SinkRate = "SINKRATE", GearUp = "FAHRWERK";
    private static readonly DVec3 Ahead = new(0, 0, -1);

    /// <summary>Mean molar mass relative to the air of the earth, for the heating.</summary>
    private static readonly Dictionary<string, double> Molar = new()
    {
        ["mars"] = 1.5, ["venus"] = 1.5, ["jupiter"] = 0.077, ["saturn"] = 0.073, ["uranus"] = 0.09, ["neptune"] = 0.09,
    };

    /// <summary>Radius of the sphere of influence of every body.</summary>
    private static readonly Dictionary<string, double> Influence = Bodies.All.ToDictionary(b => b.Id, b =>
        b.Id == "sun" ? 1e14 : Math.Max(b.R * 6, b.Orbit!.A * Math.Pow(b.Mu / Bodies.Get(b.Parent!).Mu, 0.4)));

    private readonly GameCore g;

    public string Name => "flight";
    /// <summary>"cockpit" or "chase".</summary>
    public string Cam = "cockpit";
    public HeadView Head { get; } = new();
    public bool FreeLook;
    public ChaseView Chase { get; } = new();
    /// <summary>Eye point in ship axes (from ship.glb).</summary>
    public DVec3 Eye = new(0, 0.95, -5.6);
    /// <summary>The landing autopilot, null = off.</summary>
    public AutoLanding? Auto { get; private set; }
    /// <summary>The mission blocks the controls.</summary>
    public bool Locked;
    /// <summary>Top speed in m/s that a running fight imposes; boost lifts it.</summary>
    public double Cap = double.PositiveInfinity;
    /// <summary>Wanted movement in ship axes, −1…1.</summary>
    public DVec3 Cmd;
    public double Shake;
    public DVec3 ShakeOff { get; internal set; }
    /// <summary>Acceleration in ship axes.</summary>
    public DVec3 Accel { get; private set; }

    private double _setSpeed;
    /// <summary>Key H: the nose goes to the horizon.</summary>
    private bool _leveling;
    private DVec3 _sway, _lastVel;

    public Flight(GameCore game)
    {
        g = game;
        g.Events.On("cruiseStart", _ =>
        {
            _setSpeed = 0;
            _leveling = false;
            if (g.Ship.Decoupled) SetDecoupled(false);
        });
    }

    /// <summary>Lowest height allowed: solid worlds without landing, cloud layers; gas giants at most two bar.</summary>
    public static double FloorAlt(BodyDef b) => b.Id switch
    {
        "venus" => 47000,
        "earth" => 160000,
        _ when b.Kind == "gas" => Math.Max(-28000, -0.69 * (b.Atmo?.HR ?? 27000)),
        "sun" => 7e9,
        _ => 8000,
    };

    public void OnRef(string from, string to)
    {
        if (Auto?.Target is { } target) Auto.Target = g.World.Converted(target, to).Pos;
    }

    public void AddShake(double a) => Shake = Math.Min(1.6, Shake + a);

    public void Update(double dt)
    {
        if (g.Crew is { } crew && Crewed(crew, dt)) return;
        if (g.Mode is not ("flight" or "cruise")) return;
        if (g.Input.Pressed("view"))
        {
            Cam = Cam == "cockpit" ? "chase" : "cockpit";
            g.Events.Emit("camera", Cam);
            g.Pipeline.ResetExposure = false;
        }
        if (g.Mode == "flight" && dt > 0)
        {
            var n = Math.Max(1, (int)Math.Ceiling(dt / 0.02));
            var h = dt / n;
            Controls(dt);
            for (var i = 0; i < n; i++) Integrate(h);
            AutoRef();
            Telemetry(dt);
        }
        Camera(dt);
    }

    // ---------- Controls ----------

    private void SetGear(double target)
    {
        g.Ship.GearTarget = target;
        g.Events.Emit("gear", target);
    }

    private void SetDecoupled(bool on)
    {
        g.Ship.Decoupled = on;
        g.Events.Emit("decouple", on);
    }

    private void Controls(double dt)
    {
        var s = g.Ship;
        var i = g.Input;
        var guide = g.Get<Guide>("guide");
        if (i.Pressed("gear") && !s.Landed) SetGear(s.GearTarget > 0.5 ? 0 : 1);
        if (i.Pressed("lights"))
        {
            s.Lights = !s.Lights;
            g.Events.Emit("lights", s.Lights);
        }
        if (i.Pressed("decouple")) SetDecoupled(!s.Decoupled);
        s.Gear = MathX.Clamp(s.Gear + MathX.Sign(s.GearTarget - s.Gear) * dt / 3.4, Math.Min(s.Gear, s.GearTarget), Math.Max(s.Gear, s.GearTarget));
        if (Math.Abs(s.Gear - s.GearTarget) < 1e-3) s.Gear = s.GearTarget;
        if (i.Pressed("autoland"))
        {
            if (Auto is not null) CancelAuto();
            else StartAuto(null);
        }

        var (lookX, lookY) = i.Look();
        // The help calls it the right mouse button; the browser version tests the bit of the middle one by mistake.
        if (i.RightMouse || FreeLook || guide?.Auto == true)
        {
            LookAround(lookX, lookY);
            lookX = lookY = 0;
        }
        else if (Cam == "cockpit")
        {
            Head.Yaw = MathX.Damp(Head.Yaw, 0, 3, dt);
            Head.Pitch = MathX.Damp(Head.Pitch, 0, 3, dt);
        }
        if (Cam == "chase") Chase.Dist = MathX.Clamp(Chase.Dist * (1 + i.Wheel * 0.1), 18, 120);
        else if (i.Wheel != 0) _setSpeed = MathX.Clamp(_setSpeed - i.Wheel * 0.1, 0, 1);

        // Turning rates: path of the mouse to rate, damped.
        var locked = Locked || s.Landed;
        double steer = locked ? 0 : 1, k = dt > 0 ? 1 / Math.Max(dt, 1.0 / 500) : 0;
        var mx = MathX.Clamp(lookX * k * 0.42, -1.1, 1.1);
        var my = MathX.Clamp(lookY * k * 0.42, -1.1, 1.1);
        var roll = i.Axis("rollRight", "rollLeft") * 0.7;
        var want = new DVec3((-my + i.Virtual.GetValueOrDefault("pitch")) * steer, (-mx + i.Virtual.GetValueOrDefault("yaw")) * steer, roll * steer);
        var jets = (want - s.Rate) * 2.2;
        s.RcsRot = new DVec3(MathX.Clamp(jets.X, -1, 1), MathX.Clamp(jets.Y, -1, 1), MathX.Clamp(jets.Z, -1, 1));
        s.Rate = MathX.Damp(s.Rate, want, want.LengthSq > s.Rate.LengthSq ? 5 : 3.4, dt);

        if (i.Held("brake") != 0)
        {
            _setSpeed = 0;
            CancelAuto();
            if (s.Decoupled) SetDecoupled(false);
        }
        if (i.Pressed("horizon") && !locked) _leveling = !_leveling;
        if (_leveling && (locked || Auto is not null || MathX.Hypot(lookX, lookY) > 0.004 || roll != 0)) _leveling = false;

        var forward = Math.Max(i.Held("forward"), _setSpeed);
        Cmd = new DVec3(i.Axis("left", "right"), i.Axis("down", "up"), -(forward - i.Held("back"))) * (locked ? 0 : 1);
        s.Throttle = locked ? 0 : forward;
        if (guide?.Auto == true && !locked) Guided(guide, dt);

        if (Auto is not null && Cmd.LengthSq > 0.05 && i.Virtual.GetValueOrDefault("auto") == 0) CancelAuto();
        if (s.Landed && !Locked && i.Held("up") > 0.1) LiftOff();
    }

    private void LookAround(double x, double y)
    {
        if (Cam == "cockpit")
        {
            Head.Yaw = MathX.Clamp(Head.Yaw - x * 0.9, -2.7, 2.7);
            Head.Pitch = MathX.Clamp(Head.Pitch - y * 0.9, -1.2, 1.1);
        }
        else
        {
            Chase.Yaw -= x;
            Chase.Pitch = MathX.Clamp(Chase.Pitch + y, -1.3, 1.4);
        }
    }

    /// <summary>The guide steers.</summary>
    private void Guided(Guide guide, double dt)
    {
        var s = g.Ship;
        var o = guide.Steer(Vlim(false));
        s.Rate = MathX.Damp(s.Rate, new DVec3(o.X, o.Y, 0), 5, dt);
        // Close to the ground straight up first.
        var low = guide.Kind == "alt" && g.World.Ref.Landable && s.RadarAlt < 1500 && s.Alt < (g.Get<IStoryGoal>("story")?.Goal.Min ?? 0);
        Cmd = new DVec3(0, low ? 1 : 0, low ? 0 : -o.Z);
        s.Throttle = low ? 0 : o.Z;
        _leveling = false;
        if (s.GearTarget > 0.5 && s.RadarAlt > 200) SetGear(0);
    }

    public void LiftOff()
    {
        var s = g.Ship;
        if (!s.Landed) return;
        s.Landed = false;
        var up = s.Pos.Normalized();
        s.Pos = s.Pos.AddScaled(up, 0.12);
        s.Vel = up * 0.8;
        AddShake(0.4);
        g.Events.Emit("liftoff");
    }

    /// <summary>Starts the landing autopilot, to a true position or (null) wherever it is level.</summary>
    public bool StartAuto(DVec3? target)
    {
        if (g.Ship.Landed || !g.World.Ref.Landable || g.Terrain is null) return false;
        Auto = new AutoLanding { Target = target ?? g.Crew?.Mark.Landing()?.Invoke() };
        _setSpeed = 0;
        g.Events.Emit("autoland", true);
        return true;
    }

    public void CancelAuto()
    {
        if (Auto is null) return;
        Auto = null;
        g.Events.Emit("autoland", false);
    }

    /// <summary>The pilot was lost in flight: stop, and land if the ground is close.</summary>
    public void Hold()
    {
        var s = g.Ship;
        _setSpeed = 0;
        _leveling = false;
        if (s.Decoupled) SetDecoupled(false);
        Auto = null;
        if (!s.Landed && g.World.Ref.Landable && s.RadarAlt < 400) StartAuto(null);
    }

    // ---------- Speed limits ----------

    /// <summary>In cloud worlds the distance to the cloud tops counts: below them a gentle 190 m/s or so, to see something.</summary>
    public double EffAlt(double alt)
    {
        var b = g.World.Ref;
        if (b.Landable || b.Kind == "star") return alt;
        return Math.Max(0, alt - (b.Id == "venus" ? 62000 : b.Kind == "gas" ? 14000 : 0)) + 380;
    }

    /// <summary>Top speed for a height.</summary>
    public static double Vmax(double alt, bool boost) => MathX.Clamp(Math.Max(0, alt) * 0.42 + 28, 28, 3e6) * (boost ? 2.4 : 1);

    /// <summary>
    /// Speed that a far goal ahead allows: a sixth of the remaining way per second, above solid ground only with enough
    /// air below. So no approach takes minutes, and close to the goal everything is calm again.
    /// </summary>
    private double GoalV(double clear, in DVec3 dir)
    {
        if (g.Get<Guide>("guide") is not { } guide) return 0;
        var kind = guide.Kind;
        var landable = g.World.Ref.Landable;
        if (kind == "alt" && !landable)
        {
            // Descent in cloud worlds.
            double climb = guide.Climb, v = dir.Dot(g.Ship.Pos.Normalized());
            return climb * v > 0 ? Math.Min(Math.Abs(climb) * 0.13, 1100) * MathX.Smoothstep(0.1, 0.5, Math.Abs(v)) : 0;
        }
        if (!guide.Has || kind is not ("fly" or "scan" or "land")) return 0;
        var land = kind == "land";
        return guide.Toward(dir, land) * Math.Min((land ? guide.Flat : guide.Dist) * 0.17, landable ? clear * 2.6 + 24 : 2600);
    }

    /// <summary>Top speed in the direction of view, the goal included.</summary>
    public double Vlim(bool boost) => Vlim(Clearance(), boost);

    private double Vlim(double clear, bool boost) =>
        Math.Max(Vmax(EffAlt(clear), boost), GoalV(clear, Ahead.Rotate(g.Ship.Quat)) * (boost ? 1.6 : 1));

    /// <summary>Far from the landing place, the computer lifts the ship in forward flight to a height at which it arrives fast and safely.</summary>
    private void Lift(double clear, ref DVec3 want, in DVec3 up)
    {
        if (g.Terrain is not { } terrain || g.Get<Guide>("guide") is not { Kind: "land", Has: true } guide) return;
        var distance = guide.Flat;
        if (distance < 350) return;
        var vh = MathX.Hypot(want.X, want.Y, want.Z);
        if (vh < 4) return;
        var s = g.Ship;
        var height = MathX.Clamp(distance * 0.12, 60, 1500);
        var lowest = Math.Min(clear, terrain.Altitude(s.Vel * 1.2 + s.Pos));
        lowest = Math.Min(lowest, terrain.Altitude(s.Vel * 2.6 + s.Pos));
        if (lowest >= height) return;
        double vn = want.Dot(up), v = Math.Min((height - lowest) * 0.6, vh * 0.5 + 10);
        if (vn < v) want = want.AddScaled(up, v - vn);
    }

    // ---------- Physics ----------

    private void Integrate(double dt)
    {
        var s = g.Ship;
        var b = g.World.Ref;
        var r = s.Pos.Length;
        var up = s.Pos / r;
        var grav = b.Mu / (r * r);
        s.Alt = g.Altitude(s.Pos);
        var boost = g.Input.Held("boost") > 0;
        if (s.Landed)
        {
            s.Vel = s.Rate = s.Rcs = s.RcsRot = DVec3.Zero;
            s.ThrLift = MathX.Damp(s.ThrLift, 0, 2.5, dt);
            s.ThrMain = MathX.Damp(s.ThrMain, 0, 3, dt);
            return;
        }
        var clear = Clearance();
        var density = LocalAir is { } air ? RelativeDensity(air, s.Alt) : 0;

        s.Quat = (s.Quat * DQuat.FromAxisAngle(DVec3.UnitX, s.Rate.X * dt) * DQuat.FromAxisAngle(DVec3.UnitY, s.Rate.Y * dt)
                  * DQuat.FromAxisAngle(DVec3.UnitZ, s.Rate.Z * dt)).Normalized();
        var landing = clear < 900 && b.Landable;
        Balance(landing, clear, density, up, dt);
        if (_leveling) Level(up, dt);

        // Wanted velocity.
        var free = EffAlt(clear);
        var vm = s.Decoupled ? Vmax(Math.Max(free, 0), boost) : Vlim(clear, boost);
        var accMax = Math.Max(Math.Max(9, vm * 0.62), s.Vel.Length * 0.62);
        // Power given away: more speed, but not more thrust.
        if (g.Crew is { } crew) vm *= crew.Heads.Boost("speed");
        var want = DVec3.Zero;
        if (Auto is not null) accMax = Autoland(ref want, clear, up, accMax);
        else if (!s.Decoupled) want = Wanted(landing, clear, free, vm, boost, up);

        DVec3 a;
        if (s.Fuel <= 0.001) accMax = Math.Min(accMax, grav + 3);
        if (s.Decoupled && Auto is null)
        {
            a = (Cmd * (boost ? 30 : 12)).Rotate(s.Quat);
            s.Vel = s.Vel.AddScaled(a, dt).AddScaled(up, -grav * dt);
        }
        else
        {
            a = (want - s.Vel) * 2.4;
            var l = a.Length;
            if (l > accMax) a *= accMax / l;
            s.Vel = s.Vel.AddScaled(a, dt);
        }
        if (density > 0.0005)
        {
            var v = s.Vel.Length;
            s.Vel *= 1 - Math.Min(0.9, density * v * 0.0006 * dt) * (v > 200 ? 0.15 : 0.02);
        }
        s.Pos = s.Pos.AddScaled(s.Vel, dt);
        Engines(a, accMax, grav, clear, up, dt);
        Contact(up);
    }

    /// <summary>The atmosphere, if it belongs to the reference body.</summary>
    private Atmosphere? LocalAir => g.Atmos is { } air && air.Body.Id == g.World.Ref.Id ? air : null;

    /// <summary>Density relative to the air on the ground of the earth.</summary>
    private static double RelativeDensity(Atmosphere air, double alt) => air.Density(alt) * (air.Params.P0 / air.Params.T0) / 352;

    /// <summary>Holds the ship level near the ground and gently in thick air.</summary>
    private void Balance(bool landing, double clear, double density, in DVec3 up, double dt)
    {
        var s = g.Ship;
        var upright = s.GearTarget > 0.5 || Auto is not null;
        var strength = landing ? MathX.Smoothstep(900, 120, clear) * (upright ? 1 : 0.35) : density > 0.02 ? 0.12 : 0;
        if (strength <= 0) return;
        var fwd = Ahead.Rotate(s.Quat);
        var flat = fwd.AddScaled(up, -fwd.Dot(up));
        if (flat.LengthSq <= 0.02) return;
        flat = flat.Normalized().AddScaled(up, upright ? 0 : fwd.Dot(up));
        s.Quat = s.Quat.Slerp(MathX.LookQuat(flat, up), 1 - Math.Exp(-strength * 1.6 * dt));
    }

    /// <summary>Turns the nose to the horizon until it is there.</summary>
    private void Level(in DVec3 up, double dt)
    {
        var s = g.Ship;
        var fwd = Ahead.Rotate(s.Quat);
        var flat = fwd.AddScaled(up, -fwd.Dot(up));
        if (flat.LengthSq < 0.02)
        {
            flat = DVec3.UnitY.Rotate(s.Quat) * (fwd.Dot(up) > 0 ? -1 : 1);
            flat = flat.AddScaled(up, -flat.Dot(up));
        }
        var level = MathX.LookQuat(flat.Normalized(), up);
        var off = s.Quat.AngleTo(level);
        s.Quat = s.Quat.Slerp(level, Math.Min(1, Math.Max(1 - Math.Exp(-1.7 * dt), 0.06 * dt / Math.Max(off, 1e-4))));
        s.Rate *= Math.Exp(-6 * dt);
        if (off < 0.004) _leveling = false;
    }

    /// <summary>Velocity the pilot asks for, within what the computer allows.</summary>
    private DVec3 Wanted(bool landing, double clear, double free, double vm, bool boost, in DVec3 up)
    {
        var s = g.Ship;
        var landable = g.World.Ref.Landable;
        DVec3 want;
        if (landing && s.GearTarget > 0.5)
        {
            var fwd = Ahead.Rotate(s.Quat);
            fwd = fwd.AddScaled(up, -fwd.Dot(up)).Normalized();
            var right = fwd.Cross(up);
            var h = MathX.Clamp(Math.Max(clear * 0.5 + 6, GoalV(clear, fwd)), 6, vm);
            want = DVec3.Zero.AddScaled(fwd, -Cmd.Z * h).AddScaled(right, Cmd.X * h)
                .AddScaled(up, Cmd.Y > 0 ? Cmd.Y * (clear * 0.42 + 9) : Cmd.Y * (clear * 0.34 + 1.5));
        }
        else
        {
            var side = MathX.Clamp(free * 0.2 + 7, 7, 6e4) * (boost ? 2 : 1);
            // Climbing may be brisker than sinking.
            var rise = Cmd.Y > 0 && landable ? 2 : 1;
            want = new DVec3(Cmd.X * side, Cmd.Y * side * rise, Cmd.Z * vm).Rotate(s.Quat);
        }
        if (landable && Cmd.Z < -0.2 && Cmd.Y > -0.1) Lift(clear, ref want, up);
        // Ground protection of the computer; boost overrides it.
        if (landable && !boost)
        {
            double vn = want.Dot(up), limit = -(clear * 0.55 + 1.9);
            if (vn < limit) want = want.AddScaled(up, limit - vn);
        }
        if (!boost && want.LengthSq > Cap * Cap) want = want.WithLength(Cap);
        return want;
    }

    /// <summary>Engines show the real need of thrust, gravity included, in ship axes.</summary>
    private void Engines(in DVec3 a, double accMax, double grav, double clear, in DVec3 up, double dt)
    {
        var s = g.Ship;
        var need = a * (1 / Math.Max(1, accMax / 14));
        // Higher up the orbital motion carries the ship.
        if (!s.Decoupled || Auto is not null)
            need = need.AddScaled(up, grav * (g.World.Ref.Landable || clear < 3e4 ? MathX.Smoothstep(6e4, 3e4, clear) : 0));
        need = need.Rotate(s.Quat.Inverse());
        s.ThrMain = MathX.Damp(s.ThrMain, MathX.Saturate(-need.Z / 13), 7, dt);
        s.ThrLift = MathX.Damp(s.ThrLift, MathX.Saturate(need.Y / 13), 7, dt);
        s.Rcs = new DVec3(MathX.Clamp(need.X / 6, -1, 1), MathX.Clamp(-need.Y / 6, 0, 1), MathX.Clamp(need.Z / 8, 0, 1));
        s.Fuel = Math.Max(0, s.Fuel - (s.ThrMain * 0.00042 + s.ThrLift * 0.00036 + s.Rcs.Length * 0.00006) * dt);
        s.GLoad = need.Length / 9.81;
    }

    /// <summary>Smallest distance of the feet (or the hull) to the ground.</summary>
    public double Clearance()
    {
        var s = g.Ship;
        if (g.Ground is not { } terrain || s.Alt > 3000) return s.Alt + s.FootY;
        var least = 1e9;
        foreach (var foot in s.Feet)
        {
            var p = foot;
            if (s.Gear < 0.5) p.Y = s.FootY * 0.55;
            least = Math.Min(least, terrain.Altitude(p.Rotate(s.Quat) + s.Pos));
        }
        return least;
    }

    private void Contact(in DVec3 up)
    {
        var s = g.Ship;
        if (!g.World.Ref.Landable)
        {
            SoftFloor(up);
            return;
        }
        if (s.Alt > 200 || g.Ground is not { } terrain)
        {
            if (s.Alt < 30) s.Pos = s.Pos.AddScaled(up, 30 - s.Alt);
            return;
        }
        var clear = Clearance();
        if (clear > 0) return;
        var vn = -s.Vel.Dot(up);
        var vh = s.Vel.AddScaled(up, vn).Length;
        var slope = Math.Acos(MathX.Clamp(terrain.NormalAt(s.Pos, 3).Dot(up), -1, 1));
        s.Slope = slope;
        // The browser version left a crashed ship up to a few metres deep in the ground for one frame.
        s.Pos = s.Pos.AddScaled(up, -clear + 0.01);
        if (vn > 14 || vh > 32)
        {
            g.Events.Emit("crash", new SpeedEvent(vn));
            s.Vel = DVec3.Zero;
            return;
        }
        if (s.Gear < 0.95 || slope > 0.36)
        {
            s.Vel = s.Vel.AddScaled(up, vn + Math.Min(3, vn * 0.3 + 0.8)) * 0.8;
            AddShake(0.5);
            g.Events.Emit("bump", new Bump(s.Gear < 0.95 ? "gear" : "slope", vn));
            return;
        }
        Settle();
        g.Events.Emit("touchdown", new Touchdown(vn, vn > 4.5));
        AddShake(MathX.Clamp(vn * 0.25, 0.15, 1.2));
    }

    /// <summary>Stands the ship on its four legs.</summary>
    public void Settle()
    {
        var s = g.Ship;
        var terrain = g.Terrain!;
        var up = s.Pos.Normalized();
        var feet = s.Feet;
        for (var k = 0; k < 3; k++)
        {
            DVec3 h0 = OnGround(feet[0]), h1 = OnGround(feet[1]), h2 = OnGround(feet[2]), h3 = OnGround(feet[3]);
            var x = h1 - h0 + (h3 - h2);
            var z = h2 - h0 + (h3 - h1);
            var n = z.Cross(x).Normalized();
            if (n.Dot(up) < 0) n = -n;
            var center = (h0 + h1 + h2 + h3) * 0.25;
            var fwd = -z;
            s.Quat = MathX.LookQuat(fwd.AddScaled(n, -fwd.Dot(n)).Normalized(), n);
            var footCenter = (feet[0] + feet[1] + feet[2] + feet[3]) * 0.25;
            s.Pos = center - footCenter.Rotate(s.Quat);
        }
        s.Landed = true;
        s.Vel = s.Rate = DVec3.Zero;
        CancelAuto();
        _setSpeed = 0;

        DVec3 OnGround(in DVec3 foot)
        {
            var p = foot.Rotate(s.Quat) + s.Pos;
            return p * (1 - terrain.Altitude(p) / p.Length);
        }
    }

    private void SoftFloor(in DVec3 up)
    {
        var s = g.Ship;
        var b = g.World.Ref;
        double d = s.Alt - FloorAlt(b), vn = s.Vel.Dot(up), zone = Math.Max(400, -vn * 2);
        if (d < zone && vn < 0)
        {
            s.Vel = s.Vel.AddScaled(up, -vn * MathX.Saturate(1 - d / zone));
            g.Events.Emit("floor", b.Id);
        }
        if (d < 0) s.Pos = s.Pos.AddScaled(up, -d);
    }

    // ---------- Landing autopilot ----------

    /// <summary>Adds the wanted velocity and returns the acceleration allowed.</summary>
    private double Autoland(ref DVec3 want, double clear, in DVec3 up, double accMax)
    {
        var s = g.Ship;
        var auto = Auto!;
        if (s.GearTarget < 1 && clear < 2500) SetGear(1);
        if (auto.Target is null && !auto.Searched && clear < 700)
        {
            auto.Searched = true;
            auto.Target = LevelSpot(up);
        }
        double lateral = 0;
        if (auto.Target is { } target)
        {
            var t = target.Normalized();
            var d = t.AddScaled(up, -t.Dot(up));
            lateral = Math.Atan2(d.Length, t.Dot(up)) * g.World.Ref.R;
            if (d.LengthSq > 1e-18) d = d.Normalized();
            want = want.AddScaled(d, Math.Min(Math.Max(Vmax(clear, true) * 1.2, clear * 2.6 + 24), lateral * 0.5));
            if (lateral > 350)
            {
                want = want.AddScaled(up, -want.Dot(up));
                Lift(clear, ref want, up);
                if (want.Dot(up) > 0.5) return Brakes();
            }
        }
        // Funnel: sinks only when close enough to the side.
        var allowed = clear - Math.Min(clear, Math.Max(0, lateral - 6) * 0.45 + (lateral > 12 ? 14 : 0));
        want = want.AddScaled(up, -MathX.Clamp(allowed * 0.42 + (lateral < 12 ? 1.0 : 0), 0, 4e5));
        if (clear < 25 && lateral > 14) want = want.AddScaled(up, 4);
        return Brakes();

        // Enough to brake for sinking and sideways flight at once.
        double Brakes() => Math.Max(Math.Max(accMax, 12), s.Vel.Length * 1.1);
    }

    /// <summary>Free landing: the most level spot within 160 m, or null if it is good enough right below.</summary>
    private DVec3? LevelSpot(in DVec3 up)
    {
        var s = g.Ship;
        var terrain = g.Terrain!;
        var feet = s.Feet;
        var center = up;
        var fwd = Ahead.Rotate(s.Quat);
        fwd = fwd.AddScaled(up, -fwd.Dot(up)).Normalized();
        var right = fwd.Cross(up);
        var radius = s.Pos.Length;
        double width = Math.Abs(feet[1].X - feet[0].X), length = Math.Abs(feet[2].Z - feet[0].Z);
        if (width == 0) width = 6;
        if (length == 0) length = 9;

        var here = Score(0, 0);
        if (here < 0.25) return null;
        double best = here, bestX = 0, bestZ = 0;
        for (var i = 1; i <= 220; i++)
        {
            double r = 160 * Math.Sqrt(i / 220.0), a = i * 2.399963, x = Math.Cos(a) * r, z = Math.Sin(a) * r;
            var score = Score(x, z) + r * 0.0012;
            if (score >= best) continue;
            best = score;
            bestX = x;
            bestZ = z;
        }
        return bestX != 0 || bestZ != 0 ? Spot(bestX, bestZ) : null;

        DVec3 Spot(double x, double z) => (center * radius).AddScaled(right, x).AddScaled(fwd, z);

        double Ground(in DVec3 spot, double x, double z)
        {
            var p = spot.AddScaled(right, x).AddScaled(fwd, -z);
            return p.Length - terrain.Altitude(p);
        }

        // What the fourth leg lacks, the tilt, and how far the ground rises below the hull.
        double Score(double x, double z)
        {
            var spot = Spot(x, z);
            double h0 = Ground(spot, feet[0].X, feet[0].Z), h1 = Ground(spot, feet[1].X, feet[1].Z);
            double h2 = Ground(spot, feet[2].X, feet[2].Z), h3 = Ground(spot, feet[3].X, feet[3].Z);
            var mean = (h0 + h1 + h2 + h3) / 4;
            var tilt = MathX.Hypot((h1 + h3 - h0 - h2) / 2 / width, (h2 + h3 - h0 - h1) / 2 / length);
            var twist = Math.Abs(h0 - h1 - h2 + h3) / 4;
            var hull = Math.Max(Math.Max(0, Ground(spot, 0, 0) - mean), Math.Max(Ground(spot, 0, length / 2) - mean, Ground(spot, 0, -length / 2) - mean));
            return twist * 3 + tilt * 2.2 + hull * 0.8;
        }
    }

    // ---------- Surroundings ----------

    /// <summary>
    /// The reference body is the innermost sphere of influence: first out to the parent, then in to its children.
    /// Otherwise the planet would always win against its moons.
    /// </summary>
    private void AutoRef()
    {
        var w = g.World;
        var s = g.Ship;
        var r = w.Ref;
        if (r.Id != "sun" && r.Parent is not null && s.Pos.Length > Influence[r.Id] * 1.15)
        {
            g.SetRef(r.Parent);
            return;
        }
        for (var i = 0; i < Bodies.All.Count; i++)
        {
            var b = Bodies.All[i];
            if (b.Parent != r.Id || (w.BodyPos(b.Id) - s.Pos).Length >= Influence[b.Id] * 0.95) continue;
            g.SetRef(b.Id);
            return;
        }
    }

    private void Telemetry(double dt)
    {
        var s = g.Ship;
        var b = g.World.Ref;
        var up = s.Pos.Normalized();
        s.Speed = s.Vel.Length;
        s.VSpeed = s.Vel.Dot(up);
        s.HSpeed = Math.Sqrt(Math.Max(0, s.Speed * s.Speed - s.VSpeed * s.VSpeed));
        s.RadarAlt = s.Landed ? 0 : Math.Max(0, Clearance());
        var vref = Math.Max(180, 1.3 * Math.Sqrt(b.Mu / s.Pos.Length));
        s.Warp = Math.Max(1, s.Speed / vref);
        var air = LocalAir;
        if (air is not null)
        {
            s.Pressure = air.Pressure(s.Alt);
            s.OutsideTemp = air.Params.T0 * Math.Pow(Math.Max(0.35, Math.Min(1.6, s.Pressure / air.Params.P0)), 0.19);
        }
        else
        {
            s.Pressure = 0;
            s.OutsideTemp = b.TempK;
        }
        s.Warnings.Clear();
        if (s.Fuel < 0.2) s.Warnings.Add(LowFuel);
        if (b.Landable && s.RadarAlt < 400 && s.VSpeed < -(s.RadarAlt * 0.6 + 6)) s.Warnings.Add(SinkRate);
        if (b.Landable && s.RadarAlt < 120 && s.Gear < 0.9 && !s.Landed && s.VSpeed < -0.5) s.Warnings.Add(GearUp);

        Accel = ((s.Vel - _lastVel) * (dt > 0 ? 1 / dt / Math.Max(1, s.Warp) : 0)).Rotate(s.Quat.Inverse());
        _lastVel = s.Vel;
        if (air is not null && !s.Landed)
        {
            s.HeatFlux = Heating(b.Id, RelativeDensity(air, s.Alt), air.Params.HR, s.Speed, vref);
            var rattle = air.Density(s.Alt) * Math.Min(1, s.Speed / 1500);
            if (rattle > 0.02) Shake = Math.Max(Shake, Math.Min(1.1, rattle * 0.55));
        }
        else
        {
            s.HeatFlux = 0;
        }
        // 0…1 for a wall temperature of 650…1800 K.
        var wall = MathX.Saturate((Math.Pow(s.HeatFlux / 4.8e-8, 0.25) - 650) / 1150);
        var rate = 1.5;
        if (g.Crew?.Heads.Boost("cool") is > 1 and var cool)
        {
            wall *= 0.8;
            if (wall < s.HullHeat) rate *= cool;
        }
        s.HullHeat = MathX.Damp(s.HullHeat, wall, rate, dt);
        if (s.ThrMain + s.ThrLift > 0.05) Shake = Math.Max(Shake, 0.05 + 0.09 * Math.Max(s.ThrMain, s.ThrLift));
    }

    /// <summary>
    /// Heat flux at the stagnation point in W/m² after Sutton and Graves: q = k·√ρ·v³ (nose radius 1 m). v is the speed
    /// without time lapse, limited by the ballistic braking after Allen and Eggers (β = 500 kg/m², entry angle 17°).
    /// </summary>
    public static double Heating(string id, double density, double scaleHeight, double speed, double vref)
    {
        var rho = 1.225 * density * Molar.GetValueOrDefault(id, 1);
        var v = Math.Min(speed, vref * Math.Exp(-rho * scaleHeight / 300));
        return 1.8e-4 * Math.Sqrt(rho) * v * v * v;
    }

    // ---------- Camera ----------

    private void Camera(double dt)
    {
        var s = g.Ship;
        var v = g.View;
        var t = g.Time;
        Shake = MathX.Damp(Shake, 0, 3.2, dt);
        var k = g.Crew?.Heads.Boost("cool") > 1 ? Shake * 0.6 : Shake;
        ShakeOff = new DVec3(
            Math.Sin(t * 43.1) + Math.Sin(t * 71.7 + 1),
            Math.Sin(t * 51.3 + 2) + Math.Sin(t * 83.9),
            Math.Sin(t * 47.7 + 4)) * (k * 0.006);
        _sway = MathX.Damp(_sway, (Accel * -0.0016).ClampLength(0, 0.035), 4, dt);
        v.Fov = g.Settings.Fov;
        if (Cam == "cockpit")
        {
            v.Near = 0.05;
            v.Pos = (Eye + ShakeOff + _sway).Rotate(s.Quat) + s.Pos;
            v.Quat = s.Quat * DQuat.FromAxisAngle(DVec3.UnitY, Head.Yaw) * DQuat.FromAxisAngle(DVec3.UnitX, Head.Pitch)
                     * DQuat.FromAxisAngle(DVec3.UnitZ, k * 0.0025 * Math.Sin(t * 37));
            v.FocusOn = false;
            return;
        }
        v.Near = 0.3;
        var up = s.Pos.Normalized();
        // Near the ground the camera stays upright.
        var upright = MathX.Saturate(1 - s.Alt / 4000) * (g.World.Ref.Landable ? 1 : 0);
        var quat = s.Quat;
        if (upright > 0.01)
        {
            var fwd = Ahead.Rotate(s.Quat);
            fwd = fwd.AddScaled(up, -fwd.Dot(up));
            if (fwd.LengthSq > 1e-3) quat = quat.Slerp(MathX.LookQuat(fwd.Normalized(), up), upright);
        }
        quat = quat * DQuat.FromAxisAngle(DVec3.UnitY, Chase.Yaw) * DQuat.FromAxisAngle(DVec3.UnitX, -Chase.Pitch);
        v.Pos = s.Pos + new DVec3(0, 0, Chase.Dist).Rotate(quat) + ShakeOff * 12;
        if (g.Ground is { } terrain && s.Alt < 3000)
        {
            var h = terrain.Altitude(v.Pos);
            if (h < 1.6) v.Pos = v.Pos.AddScaled(up, 1.6 - h);
        }
        v.Quat = MathX.LookQuat((s.Pos - v.Pos).AddScaled(up, upright * 1.5).Normalized(), DVec3.UnitY.Rotate(quat));
        v.Focus = s.Pos;
        v.FocusOn = true;
    }

    public void ResetHead() => Head.Yaw = Head.Pitch = 0;

    /// <summary>Puts the ship above a place (missions, tests). Heading in rad: 0 = north, clockwise.</summary>
    public void Place(in DVec3 dir, double alt, double heading = 0)
    {
        var s = g.Ship;
        var up = dir.Normalized();
        var (east, north) = MathX.EastNorth(up);
        var h = g.Ground?.HeightAt(up) ?? 0;
        s.Pos = up * (g.World.Ref.R + h + alt);
        s.Vel = s.Rate = DVec3.Zero;
        s.Landed = s.Decoupled = false;
        _setSpeed = 0;
        s.Quat = MathX.LookQuat((north * Math.Cos(heading)).AddScaled(east, Math.Sin(heading)), up);
        s.Alt = alt;
    }
}
