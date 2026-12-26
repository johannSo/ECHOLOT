using Echolot.Core.Maths;

namespace Echolot.Core.Game;

// Port of src/game/eva.ts: state, getting in and out, supplies, camera. Walking itself is in Eva.Motion.cs.

public enum StepKind { Walk, Lope, Jump, Land, Hop, Ladder, Scuff }

public enum Foot { L, R }

public enum EvaState { Ground, Air, Slide, Ladder }

/// <summary>Payload of "step". Always the same object: valid only while the event runs.</summary>
public sealed class StepEvent
{
    public StepKind Kind;
    public Foot Foot = Foot.R;
    public Surface Surface;
    /// <summary>0…1</summary>
    public double Power;
    public DVec3 Pos, Dir, Normal, Vel;
}

/// <summary>Gait, set by the controller and shared by camera and figure.</summary>
public sealed class Gait
{
    /// <summary>0…1 over one cycle as in clips.json: at 0 the left foot touches down, at Right the right one.</summary>
    public double Phase, Right = 0.5;
    /// <summary>Cycles per second.</summary>
    public double Rate;
    /// <summary>0 walking … 1 springy run (left, right, flight, as in the Apollo films).</summary>
    public double Lope;
    /// <summary>Share of movement, 0…1.</summary>
    public double Move;
    public double Speed;
    /// <summary>Way per cycle and height of the flight while running, m.</summary>
    public double Stride = 1.6, Rise;
}

/// <summary>
/// Walking: a figure on true spherical terrain with true gravity. Led kinematically on the ground, pure ballistics plus
/// cold gas jets in the air.
/// </summary>
/// <remarks>
/// Writes the view in the mode eva and the two lamps. The Godot side draws the figure from <see cref="AstronautPose"/>
/// (system "astronaut") and the helmet from VisorOn, VisorFog, VisorGold, HeadLag and Pitch (src/entities/visor.ts),
/// hands over the exact hull with SetShipBody, and adds what stands around to Colliders.
/// </remarks>
public sealed partial class Eva : IEva
{
    private const double JumpWind = 0.2, HopContact = 0.45, EyeHeight = 1.69, Height = 1.9, BodyRadius = 0.36, StepUp = 0.36, O2Seconds = 1500, Micro = 0.3;

    /// <summary>Share of the running cycle on the ground (clip lope_moon: lifts off at 0.62 of 1.467 s), and the step of the right foot.</summary>
    public const double LopeUp = 0.423, LopeRight = 0.136;
    /// <summary>Time to wind up before a jump.</summary>
    public const double JumpWindup = JumpWind;

    private static readonly PromptOpts KeyF = new("F");

    private readonly GameCore g;
    private readonly List<Tween> _tweens = [];
    private readonly StepEvent _step = new();

    public string Name => "eva";
    public bool Active { get; set; }
    public bool Busy => _busy;

    private DVec3 _pos;
    /// <summary>Soles of the figure, true position.</summary>
    public DVec3 Pos { get => _pos; set => _pos = value; }
    public DVec3 Vel;
    /// <summary>Orientation of the body, −Z is the direction the figure walks in.</summary>
    public DQuat Quat = DQuat.Identity;
    public DVec3 Up = DVec3.UnitY;
    /// <summary>Direction of view (tangential) and of the body.</summary>
    public DVec3 Fwd = new(0, 0, -1), Face = new(0, 0, -1);
    public double Pitch;
    /// <summary>"first" or "third".</summary>
    public string View = "first";

    /// <summary>Oxygen and gas of the jets, 0…1.</summary>
    public double O2 = 1, Gas = 1;
    /// <summary>Knocked over; co-op reads and clears it.</summary>
    public bool Knocked;
    /// <summary>Co-op: 0…1 lying on the back.</summary>
    public double Lie;
    /// <summary>Helmet lamp.</summary>
    public bool Lamp { get; set; }
    /// <summary>Golden visor.</summary>
    public bool Visor;
    /// <summary>The controls are blocked by a sequence.</summary>
    public bool Locked { get; set; }
    public double Exertion;
    public EvaState State = EvaState.Ground;
    public bool Grounded => State is EvaState.Ground or EvaState.Slide;
    public Gait Gait { get; } = new();
    /// <summary>How far the figure leans from the vertical (ladder), rad.</summary>
    public double Tilt;
    /// <summary>Everything that stands around, each once.</summary>
    public readonly List<Collider> Colliders = [];
    /// <summary>Normal of the ground below.</summary>
    public DVec3 Normal = DVec3.UnitY;
    /// <summary>Local gravity, m/s².</summary>
    public double Grav = 1.62;
    public double AirTime;
    /// <summary>Thrust of the jets, m/s², for effects and sound.</summary>
    public DVec3 Jet;
    /// <summary>What the figure stands on, and the open ground of this body.</summary>
    public Surface FloorSurface = Surface.Regolith, Surface = Surface.Regolith;
    /// <summary>The head follows later: moves the rim of the helmet, rad.</summary>
    public double HeadLagX, HeadLagY;
    /// <summary>Clip that is playing once, or null.</summary>
    public string? Clip { get; internal set; }
    /// <summary>Springy sinking of the camera after landings, and offset in height that smooths steps, m.</summary>
    public double Dip, VisOff;
    /// <summary>Turning rate of the body, rad/s.</summary>
    public double Turn;
    public DVec3 Accel;
    public WalkGoal? Goal { get; set; }
    /// <summary>Ladder in ship axes (from ship.glb: LB, eva_spawn).</summary>
    public DVec3 HatchTop = new(-2.8, -0.36, -3.26), HatchBottom = new(-3.34, -2.95, -3.26), HatchOut = new(-1, 0, 0);
    public DVec3 Eye { get; private set; }
    /// <summary>Winding up for a jump while ≥ 0, s left.</summary>
    public double JumpT { get; private set; } = -1;
    /// <summary>Momentum on the way to a far goal, 0…1.</summary>
    public double Drive { get; private set; }
    /// <summary>Walks backwards, the body keeps facing forward.</summary>
    public bool Backward { get; private set; }
    /// <summary>The lamp switches itself in the dark; a key press takes over until the next exit.</summary>
    public bool LampAuto { get; set; } = true;
    /// <summary>The view through the helmet is on; mist on the pane and position of the golden visor, 0…1.</summary>
    public bool VisorOn { get; private set; }
    public double VisorFog { get; private set; }
    public double VisorGold { get; private set; }
    /// <summary>One breath, 0…1 (mist and sound).</summary>
    public double BreathPhase => _breath % 1;
    public double Speed => Gait.Speed;

    private double _dipV, _pendX, _pendY, _breath, _lampFlick, _boom = 3.1, _boomNow = 3.1;
    private double _darkT, _lampCheck;
    private DVec3 _camPos;
    private bool _camInit, _busy, _toldRecall, _dark;
    private int _warned;
    private string? _prompting;
    private Collider _ship = new(MeshParts.Ship(), DVec3.Zero, DQuat.Identity);

    private sealed record Tween(double Duration, Action<double>? Each, GameTask Done)
    {
        public double T;
    }

    public Eva(GameCore game) => g = game;

    private IStoryGoal? Story => g.Get<IStoryGoal>("story");
    private AstronautPose? Figure => g.Get<AstronautPose>("astronaut") is { Ready: true } figure ? figure : null;

    public GameTask Init()
    {
        g.Events.On("surface", _ => Surface = SurfaceOf(g.World.Ref.Style));
        g.Events.On<ModeChange>("mode", e =>
        {
            if (e.From == "eva") Leave();
            if (e.To == "eva" && !Active) Arrive();
        });
        RegisterInteract();
        return GameTask.Completed;
    }

    private static Surface SurfaceOf(string? style) => style switch
    {
        "mars" => Surface.Sand,
        "io" or "enceladus" or "triton" => Surface.Snow,
        "europa" or "ice" or null => Surface.Ice,
        "titan" => Surface.Gravel,
        _ => Surface.Regolith,
    };

    public void OnRef(string from, string to)
    {
        (_pos, var turn) = g.World.Converted(_pos, to);
        Quat = turn * Quat;
        Vel = Vel.Rotate(turn);
        Fwd = Fwd.Rotate(turn);
        Face = Face.Rotate(turn);
        Up = Up.Rotate(turn);
        Normal = Normal.Rotate(turn);
        g.World.Convert(ref _camPos, to);
        if (Goal is { } goal) g.World.Convert(ref goal.Pos, to);
    }

    /// <summary>Heading in rad: 0 = north, π/2 = east. Setting it turns the body too.</summary>
    public double Yaw
    {
        get
        {
            var (east, north) = MathX.EastNorth(Up);
            return Math.Atan2(Fwd.Dot(east), Fwd.Dot(north));
        }
        set
        {
            var (east, north) = MathX.EastNorth(Up);
            Fwd = (north * Math.Cos(value)).AddScaled(east, Math.Sin(value)).Normalized();
            Face = Fwd;
        }
    }

    // ---------- Getting in and out ----------

    private void RegisterInteract()
    {
        if (g.Get<IInteract>("interact") is not { } it) return;
        _prompting = "interact";
        it.Add(new Interactable("ship_hatch", () => HatchPos(), 3, () => Loc.L("Einsteigen", "Climb aboard"), () => _ = Enter())
        {
            Anywhere = true, Enabled = () => Active && !Locked && !_busy && g.Ship.Landed,
        });
        // A point at the edge of the reach: every real target nearby wins.
        it.Add(new Interactable("ship_recall", () => _pos.AddScaled(Up, 50), 60, () => Loc.L("Von LOT zurückholen lassen", "Let LOT bring you back"), () => _ = Rescue(true))
        {
            Anywhere = true, Hold = 1.5, Enabled = () => Active && !Locked && !_busy && Stranded() && Story?.Cine != true,
        });
        it.Add(new Interactable("ship_exit", () => g.View.Pos, 60, () => Loc.L("Aussteigen", "Step outside"), () => _ = Exit())
        {
            Modes = ["flight"], Enabled = CanExit,
        });
    }

    /// <summary>Far away or deep below the ship: LOT may steer the suit back on request (Miranda: a cliff of five kilometres).</summary>
    private bool Stranded()
    {
        var s = g.Ship;
        return s.Landed && (_pos.DistanceTo(s.Pos) > 700 || _pos.Length < s.Pos.Length - 100);
    }

    public bool CanExit() => Story?.Recovering != true && g.Mode == "flight" && g.Ship.Landed && !_busy && g.Terrain is not null && g.SurfaceReady && g.World.Ref.Landable;

    private DVec3 ShipPoint(in DVec3 local) => local.Rotate(g.Ship.Quat) + g.Ship.Pos;

    public DVec3 HatchPos()
    {
        var p = HatchBottom.AddScaled(HatchOut, 0.35);
        p.Y = HatchBottom.Y + 1.2;
        return ShipPoint(p);
    }

    private GameTask Fade(double to, double seconds)
    {
        if (g.Ui is { } ui) return ui.Fade(to, seconds);
        var from = g.Pipeline.Fade;
        return Run(seconds, k => g.Pipeline.Fade = from + (to - from) * k);
    }

    /// <summary>A sequence in game time; each gets the progress 0…1.</summary>
    public GameTask Run(double duration, Action<double>? each = null)
    {
        var done = new GameTask();
        _tweens.Add(new Tween(duration, each, done));
        return done;
    }

    public async GameTask Exit()
    {
        var s = g.Ship;
        if (_busy || Active || !s.Landed) return;
        _busy = Locked = true;
        var flight = g.Get<Flight>("flight");
        var wasLocked = flight?.Locked == true;
        if (flight is not null) flight.Locked = true;
        s.HatchTarget = 1;
        g.Events.Emit("hatch", true);
        try
        {
            await Fade(0, 0.9);
            await Run(0.6);
            Vel = DVec3.Zero;
            Gas = 1;
            Dip = _dipV = VisOff = 0;
            Pitch = -0.12;
            LadderPose(1);
            Active = true;
            State = EvaState.Ladder;
            // On Triton the darkness belongs to the scene.
            LampAuto = Story?.Step != "m9";
            g.SetMode("eva");
            if (s.Hatch < 1) s.Hatch = 1;
            g.Pipeline.ResetExposure = true;
            var fade = Fade(1, 1.3);
            var rung = 0.0;
            await Run(3.8, k =>
            {
                var q = k * k * (3 - 2 * k);
                LadderPose(1 - q);
                var r = Math.Floor(q * 6);
                if (r <= rung) return;
                rung = r;
                EmitStep(StepKind.Ladder, (int)r % 2 == 1 ? Foot.L : Foot.R, 0.35, Surface.Metal);
            });
            await fade;
            State = EvaState.Ground;
            Tilt = 0;
            _pos = ShipPoint(HatchBottom.AddScaled(HatchOut, 0.62));
            Snap();
            EmitStep(StepKind.Land, Foot.L, 0.45);
            _dipV = -0.5;
            g.Events.Emit("eva:exit");
            await Run(0.35);
        }
        finally
        {
            Locked = _busy = false;
            if (flight is not null && !wasLocked) flight.Locked = false;
        }
    }

    /// <summary>k = 1 at the top, 0 = last rung above the ground, facing the hull.</summary>
    private void LadderPose(double k)
    {
        var d = (HatchTop - HatchBottom).Normalized();
        var height = 0.28 + k * 1.25;
        _pos = ShipPoint(HatchBottom.AddScaled(d, height).AddScaled(HatchOut, 0.42));
        Up = _pos.Normalized();
        Fwd = Tangent((-HatchOut).Rotate(g.Ship.Quat));
        Face = Fwd;
        Gait.Phase = height / 0.3 % 1;
        Tilt = 0.2;
        Quat = MathX.LookQuat(Face, Up);
    }

    public async GameTask Enter()
    {
        if (_busy || !Active) return;
        _busy = Locked = true;
        try
        {
            await Fade(0, 0.8);
            Active = false;
            g.Ship.HatchTarget = 0;
            g.Events.Emit("hatch", false);
            g.SetMode("flight");
            O2 = Gas = 1;
            _warned = 0;
            g.Events.Emit("eva:enter");
            g.Pipeline.ResetExposure = true;
            await Run(0.5);
            await Fade(1, 1.1);
        }
        finally
        {
            Locked = _busy = false;
        }
    }

    /// <summary>Out of oxygen, or asked for: LOT brings the suit back by remote control.</summary>
    public async GameTask Rescue(bool asked = false)
    {
        if (_busy) return;
        g.Events.Emit("eva:rescue");
        Locked = true;
        await Fade(0, 2.2);
        Locked = false;
        if (g.Ship.Landed)
        {
            O2 = 0.1;
            await Enter();
            g.Ui?.Notify(Loc.L("LOT hat den Anzug zurück zum Schiff gesteuert. Sauerstoff aufgefüllt.", "LOT steered the suit back to the ship. Oxygen refilled."), asked ? "info" : "warn");
            return;
        }
        // The ship no longer stands on the ground: straight on board.
        Active = false;
        g.Ship.HatchTarget = 0;
        O2 = Gas = 1;
        _warned = 0;
        g.SetMode("flight");
        g.Pipeline.ResetExposure = true;
        await Fade(1, 1);
    }

    /// <summary>Cut to the ladder: the way back is known, nobody has to walk it twice.</summary>
    public async GameTask ToLadder()
    {
        if (_busy || Locked || !Active || !g.Ship.Landed) return;
        _busy = Locked = true;
        try
        {
            await Fade(0, 0.6);
            GiveUpGoal();
            _pos = ShipPoint(HatchBottom.AddScaled(HatchOut, 2.1));
            Vel = DVec3.Zero;
            Drive = 0;
            State = EvaState.Ground;
            Pitch = 0;
            _pendX = _pendY = 0;
            Up = _pos.Normalized();
            Fwd = Tangent((-HatchOut).Rotate(g.Ship.Quat));
            Face = Fwd;
            Snap();
            _camInit = false;
            g.Pipeline.ResetExposure = true;
            g.Events.Emit("eva:ladder");
            await Run(0.35);
            await Fade(1, 0.8);
        }
        finally
        {
            Locked = _busy = false;
        }
    }

    /// <summary>Takes over the exact hull, in ship axes.</summary>
    public void SetShipBody(TriBvh mesh) => _ship = new Collider(mesh, DVec3.Zero, DQuat.Identity);

    private void GiveUpGoal()
    {
        Goal?.Done.Resolve(false);
        Goal = null;
    }

    private void Leave()
    {
        Active = false;
        foreach (var lamp in g.Lamps) lamp.Intensity = 0;
        VisorOn = false;
        GiveUpGoal();
        if (_prompting == "own") g.Ui?.Prompt("eva", null);
    }

    /// <summary>The mode was set from outside (story, tests): stand beside the ship if there is no pose yet.</summary>
    private void Arrive()
    {
        Active = true;
        if (_pos.DistanceTo(g.Ship.Pos) > 5e4)
        {
            _pos = ShipPoint(HatchBottom.AddScaled(HatchOut, 0.9));
            Fwd = HatchOut.Rotate(g.Ship.Quat);
            Snap();
        }
        _camInit = false;
    }

    /// <summary>Puts the figure down. Heading: 0 = north, clockwise; null = as before.</summary>
    public void SetPose(in DVec3 pos, double? heading = null)
    {
        var yaw = heading ?? Yaw;
        _pos = pos;
        Up = pos.Normalized();
        Yaw = yaw;
        Vel = DVec3.Zero;
        State = EvaState.Ground;
        Snap();
        _camInit = false;
        VisOff = Dip = _dipV = 0;
    }

    /// <summary>Plays a clip once and blocks the controls; completes when it is over.</summary>
    public async GameTask PlayClip(string name)
    {
        var duration = g.Get<AstronautPose>("astronaut")?.Duration(name) ?? name switch
        {
            "interact" => 1.8, "kneel_scan" => 4, "look_down" => 2.5, "look_up" or "climb_ladder" => 3, "idle" => 2, _ => 1.5,
        };
        var locked = Locked;
        Locked = true;
        Clip = name;
        await Run(duration);
        Clip = null;
        Locked = locked;
    }

    public GameTask<bool> GoTo(in DVec3 pos, bool run = false, double stop = 1.2)
    {
        Goal?.Done.Resolve(false);
        Goal = new WalkGoal { Pos = pos, Run = run, Stop = stop };
        return Goal.Done;
    }

    // ---------- Frame ----------

    public void Update(double dt)
    {
        for (var i = 0; i < _tweens.Count; i++)
        {
            var t = _tweens[i];
            t.T += dt;
            var k = t.Duration > 0 ? Math.Min(1, t.T / t.Duration) : 1;
            t.Each?.Invoke(k);
            if (k < 1) continue;
            _tweens.RemoveAt(i--);
            t.Done.Resolve();
        }
        if (g.Get<IGameSystem>("shipView") is null)
        {
            var d = g.Ship.HatchTarget - g.Ship.Hatch;
            g.Ship.Hatch += MathX.Sign(d) * Math.Min(Math.Abs(d), dt / 4);
        }
        if (_prompting != "interact") OwnPrompt();
        if (g.Mode != "eva")
        {
            VisorOn = false;
            return;
        }

        Grav = g.World.Ref.Mu / _pos.LengthSq;
        var control = !Locked && !_busy && dt > 0;
        Switches(dt);
        Look(dt);
        if (dt > 0 && State != EvaState.Ladder)
        {
            CollectColliders();
            var n = Math.Max(1, (int)Math.Ceiling(dt / 0.0125));
            Steer(control, dt);
            for (var i = 0; i < n; i++) Integrate(dt / n);
            After(dt);
        }
        Life(dt);
        var figure = Figure;
        if (figure is not null && dt > 0)
        {
            figure.Animate(this, dt);
            figure.Arms(this, dt);
        }
        Camera(dt, figure);
    }

    private void Switches(double dt)
    {
        if (g.Input.Pressed("view"))
        {
            View = View == "first" ? "third" : "first";
            _camInit = false;
            g.Events.Emit("camera", View);
        }
        if (g.Input.Pressed("lights"))
        {
            Lamp = !Lamp;
            LampAuto = false;
            g.Events.Emit("lights", Lamp);
        }
        AutoLamp(dt);
        if (g.Input.Pressed("visor"))
        {
            Visor = !Visor;
            g.Events.Emit("visor", Visor);
        }
    }

    /// <summary>The lamp goes on in the hard shadows of airless worlds, at night and in caves.</summary>
    private void AutoLamp(double dt)
    {
        if (!LampAuto || dt <= 0) return;
        if ((_lampCheck -= dt) < 0)
        {
            _lampCheck = 0.25;
            var light = g.Light;
            double raw = Math.Max(1e-9, light.SunRaw.Y), open = Math.Min(1, g.Get<ISites>("sites")?.OpenSky ?? 1);
            var sun = light.Sun.Y > raw * 1e-4 && ClearRay(Eye, g.World.SunDir, 60) > 59 ? light.Sun.Y : 0;
            _dark = (sun + light.AmbientSky.Y * open) / raw < 0.0025;
        }
        _darkT = MathX.Clamp(_darkT + (_dark ? dt : -dt * 0.6), 0, 1.2);
        if (_dark && _darkT > 0.7 && !Lamp) SetLamp(true);
        else if (_darkT <= 0 && Lamp) SetLamp(false);
    }

    private void SetLamp(bool on)
    {
        Lamp = on;
        g.Events.Emit("lights", on);
    }

    private void Look(double dt)
    {
        if (dt > 0 && Goal is null)
        {
            var (x, y) = g.Input.Look();
            _pendX += x;
            _pendY += y;
        }
        var k = 1 - Math.Exp(-dt * 24);
        double ax = _pendX * k, ay = _pendY * k;
        _pendX -= ax;
        _pendY -= ay;
        Up = _pos.Normalized();
        Fwd = Tangent(Fwd).RotateAxisAngle(Up, -ax);
        Pitch = MathX.Clamp(Pitch - ay, -1.35, 1.35);
        if (Goal is not null && dt > 0)
        {
            // Whoever is led looks ahead.
            _pendX = _pendY = 0;
            Pitch = MathX.Damp(Pitch, -0.04, 1.6, dt);
        }
        HeadLagX = MathX.Clamp(MathX.Damp(HeadLagX + ax * 0.55, 0, 6.5, dt), -0.16, 0.16);
        HeadLagY = MathX.Clamp(MathX.Damp(HeadLagY + ay * 0.55, 0, 6.5, dt), -0.12, 0.12);
    }

    // ---------- Supplies ----------

    private void Life(double dt)
    {
        var effort = MathX.Saturate(Gait.Speed / 3.2) * (Grounded ? 1 : 0.3);
        Exertion = MathX.Damp(Exertion, effort, effort > Exertion ? 0.12 : 0.06, dt);
        _breath += dt * (0.23 + 0.32 * Exertion);
        g.Pipeline.Hurt = MathX.Damp(g.Pipeline.Hurt, 0, 0.9, dt);
        if (!Stranded()) _toldRecall = false;
        else if (!_toldRecall && Grounded)
        {
            _toldRecall = true;
            g.Ui?.Notify(Loc.L("Kein Weg zurück? F  halten: LOT steuert den Anzug zum Schiff.", "No way back? F  hold: LOT steers the suit to the ship."));
        }

        if (g.Ship.Landed && _pos.DistanceTo(HatchPos()) < 3.2) O2 = Math.Min(1, O2 + dt / 12);
        else if (!Locked) O2 = Math.Max(0, O2 - dt / O2Seconds * (0.8 + 0.5 * Exertion));
        var level = O2 < 0.05 ? 3 : O2 < 0.12 ? 2 : O2 < 0.25 ? 1 : 0;
        if (level > _warned)
        {
            _warned = level;
            g.Events.Emit("eva:o2", new OxygenEvent(level, O2));
            g.Ui?.Notify(level switch
            {
                1 => Loc.L("Sauerstoff unter 25 %. Rückweg zum Schiff einplanen.", "Oxygen below 25%. Plan your way back to the ship."),
                2 => Loc.L("Sauerstoff 12 %. Zurück zum Schiff.", "Oxygen at 12%. Back to the ship."),
                _ when FriendsNear() => Loc.L("Die Luft ist fast leer. Die anderen können dir welche geben.", "Almost out of air. The others can give you some of theirs."),
                _ => Loc.L("Sauerstoff kritisch. LOT bereitet die Rückholung vor.", "Oxygen critical. LOT is preparing to bring you back."),
            }, "warn");
        }
        else if (level < _warned && O2 > 0.4) _warned = 0;
        // With a crew the figure falls and can be helped.
        if (O2 <= 0 && !_busy && !Locked && g.Crew?.Help.Fall() != true) _ = Rescue();
    }

    /// <summary>Somebody of the crew is on foot within 200 m.</summary>
    private bool FriendsNear()
    {
        if (g.Crew is not { } crew) return false;
        foreach (var m in crew.Members) if (m is { Me: false, Lost: false, Body: { Dive: false } body } && body.Pos.DistanceTo(_pos) < 200) return true;
        return false;
    }

    /// <summary>Hint and key without the system "interact".</summary>
    private void OwnPrompt()
    {
        RegisterInteract();
        if (_prompting == "interact") return;
        _prompting = "own";
        var exit = CanExit();
        var enter = g.Mode == "eva" && Active && !_busy && !Locked && g.Ship.Landed && _pos.DistanceTo(HatchPos()) < 2.6;
        g.Ui?.Prompt("eva", exit ? Loc.L("Aussteigen", "Step outside") : enter ? Loc.L("Einsteigen", "Climb aboard") : null, KeyF);
        if (!g.Input.Pressed("interact")) return;
        if (exit) _ = Exit();
        else if (enter) _ = Enter();
    }

    // ---------- Camera ----------

    /// <summary>Height of the head from the gait: springs while a foot is down, a true parabola in flight.</summary>
    public double BobY()
    {
        if (Grav < Micro) return 0;
        double q = Gait.Phase, walk = -0.02 * Math.Cos(q * 4 * Math.PI), f = (q - LopeUp) / (1 - LopeUp);
        var lope = q < LopeUp ? -(0.03 + 0.012 * Gait.Speed) * Math.Sin(Math.PI * q / LopeUp) : 4 * Gait.Rise * f * (1 - f);
        return Gait.Move * (walk + (lope - walk) * Gait.Lope);
    }

    private DVec3 Direction => (Fwd * Math.Cos(Pitch)).AddScaled(Up, Math.Sin(Pitch));

    private void Camera(double dt, AstronautPose? figure)
    {
        var v = g.View;
        v.Fov = g.Settings.Fov;
        var third = View == "third";
        var right = Fwd.Cross(Up).Normalized();
        var dir = Direction;
        var sway = figure is not null ? figure.HeadDelta.X / 0.022 : Math.Sin(Gait.Phase * 2 * Math.PI) * Gait.Move;
        var bob = BobY();
        double y = EyeHeight + VisOff + Dip * (figure is not null ? 0.35 : 1) + bob + Math.Sin(_breath * 2 * Math.PI) * 0.0035 + (JumpT >= 0 ? -0.05 : 0), ahead = 0;
        if (figure is not null)
        {
            // The path of the head in the animation replaces the calculated one.
            y += figure.HeadDelta.Y - bob * figure.GaitWeight;
            ahead = figure.HeadDelta.Z;
        }
        // The eye sits in front of the neck joint.
        Eye = _pos.AddScaled(Up, y - 0.1 + 0.1 * Math.Cos(Pitch) + 0.08 * Math.Sin(Pitch))
            .AddScaled(Fwd, 0.08 * Math.Cos(Pitch) - 0.1 * Math.Sin(Pitch) + 0.03 + ahead)
            .AddScaled(right, sway * 0.022);
        // Lying down, the head is behind the feet.
        if (Lie > 0) Eye = Eye.AddScaled(Up, -(figure is not null ? 0.42 : 1.2) * Lie).AddScaled(Face, -1.15 * Lie);
        VisorOn = !third;
        UpdateVisor(dt);
        if (third)
        {
            ThirdPerson(dt, dir, right);
            return;
        }
        v.Near = 0.05;
        v.Pos = Eye;
        var roll = MathX.Clamp(sway, -2, 2) * 0.004 + MathX.Clamp(Accel.Dot(right) * -0.0035, -0.02, 0.02);
        v.Quat = MathX.LookQuat(dir, Up.AddScaled(right, roll));
        v.FocusOn = false;
        _camInit = false;
    }

    private void ThirdPerson(double dt, in DVec3 dir, in DVec3 right)
    {
        var v = g.View;
        v.Near = 0.12;
        _boom = MathX.Clamp(_boom * (1 + g.Input.Wheel * 0.1), 1.5, 9);
        var target = _pos.AddScaled(Up, 1.92 + VisOff * 0.6 + Dip * 0.5);
        if (!_camInit || _camPos.DistanceToSq(target) > 100)
        {
            _camPos = target;
            _camInit = true;
            _boomNow = _boom;
        }
        else
        {
            // A spring follows the figure, softer in the vertical.
            var d = target - _camPos;
            var dv = d.Dot(Up);
            d = d.AddScaled(Up, -dv);
            var stiff = 9 + Vel.Length * 0.8;
            _camPos = _camPos.AddScaled(d, 1 - Math.Exp(-stiff * dt)).AddScaled(Up, dv * (1 - Math.Exp(-6 * dt)));
        }
        var from = _camPos.AddScaled(right, 0.6 * MathX.Smoothstep(8, 2.5, _boom));
        var back = -dir;
        var max = ClearRay(from, back, _boom + 0.3) - 0.3;
        var terrain = g.Terrain;
        if (terrain is not null)
        {
            for (var i = 1; i <= 4; i++)
            {
                var l = _boom * i / 4;
                if (l > max) break;
                if (terrain.Altitude(from.AddScaled(back, l)) >= 0.28) continue;
                var before = _boom * (i - 1) / 4;
                max = Math.Min(max, before + (l - before) * 0.4);
                break;
            }
        }
        max = Math.Max(0.7, max);
        _boomNow = MathX.Damp(_boomNow, max, max < _boomNow ? 18 : 3, dt);
        v.Pos = from.AddScaled(back, _boomNow);
        if (terrain is not null)
        {
            var h = terrain.Altitude(v.Pos);
            if (h < 0.3) v.Pos = v.Pos.AddScaled(Up, 0.3 - h);
        }
        v.Quat = MathX.LookQuat(from.AddScaled(dir, 6) - v.Pos, Up);
        v.Focus = _pos.AddScaled(Up, 0.8).AddScaled(dir, 2.2);
        v.FocusOn = true;
    }

    /// <summary>Breathing out mists the pane, the fan clears it (update() of src/entities/visor.ts).</summary>
    private void UpdateVisor(double dt)
    {
        var breath = Math.Max(0, Math.Sin((BreathPhase - 0.45) * Math.PI * 2));
        VisorFog = MathX.Damp(VisorFog, 0.05 + breath * (0.10 + 0.55 * Exertion) + (O2 < 0.12 ? 0.25 : 0), breath > 0.1 ? 1.4 : 0.55, dt);
        VisorGold = MathX.Damp(VisorGold, Visor ? 1 : 0, 4.5, dt);
        if (VisorGold < 0.004 && !Visor) VisorGold = 0;
    }

    /// <summary>The lamps beside the helmet; in third person the figure moves them to its own.</summary>
    public void Late(double dt)
    {
        if (g.Mode != "eva") return;
        _lampFlick = MathX.Damp(_lampFlick, Lamp ? 1 : 0, Lamp ? 14 : 22, dt);
        var intensity = 3.4 * Math.Pow(Math.Max(1e-6, g.Light.SunRaw.X) / 10, 0.72) * _lampFlick;
        DVec3 right = Fwd.Cross(Up).Normalized(), dir = Direction;
        for (var i = 0; i < 2; i++)
        {
            var lamp = g.Lamps[i];
            if (intensity < 1e-7)
            {
                lamp.Intensity = 0;
                continue;
            }
            var side = i == 1 ? 1 : -1;
            lamp.Color = new DVec3(1, 0.955, 0.88);
            lamp.Angle = 0.52;
            lamp.Penumbra = 0.75;
            lamp.Intensity = intensity;
            lamp.Position = Eye.AddScaled(right, side * 0.16).AddScaled(Up, 0.09).AddScaled(dir, 0.1) - g.World.Camera;
            lamp.Target = lamp.Position.AddScaled(dir, 5).AddScaled(right, side * 0.35).AddScaled(Up, -0.25);
        }
    }
}
