using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Story;

/// <summary>What the bot shall do. Style: normal; auto = uses the autopilot (T) everywhere; eilig = that, and skips every conversation; ruhig = like somebody without the shift key, with the resistance set to "ruhig".</summary>
public sealed record BotOptions
{
    /// <summary>Mission and stage to start with instead of a new game.</summary>
    public string? From { get; init; }
    public string? Stage { get; init; }
    /// <summary>Plays up to this mission ("m2") or stage ("m3/hoehle"); null = to the end.</summary>
    public string? Until { get; init; }
    /// <summary>False: goes on with what is running.</summary>
    public bool Fresh { get; init; } = true;
    public string Style { get; init; } = "normal";
    /// <summary>Also fights machines one may pass by (Moon).</summary>
    public bool Brave { get; init; }
    /// <summary>"answer" or "listen", at the end of the story.</summary>
    public string Choice { get; init; } = "answer";
    /// <summary>Seconds of game time without progress until it gives up.</summary>
    public double Limit { get; init; } = 300;
}

public sealed record BotNote(double T, string Kind, string? What = null, string? More = null);

/// <summary>Result is "ok" or "FAIL …".</summary>
public sealed record BotResult(string Result, double T, IReadOnlyList<string> Errors, IReadOnlyList<BotNote> Log);

/// <summary>
/// Port of src/story/autoplay.ts: plays the story with the same input as a person (keys, mouse) and reads only the goal of
/// the story. No teleports.
/// </summary>
/// <remarks>For tests and measuring: its notes allocate. Runs as the first system.</remarks>
public sealed partial class Bot(GameCore g, StorySystem story) : IGameSystem
{
    private static readonly string[] Progress =
    [
        "touchdown", "crash", "bump", "cruiseStart", "cruiseEnd", "eva:exit", "eva:enter", "scanned", "interact", "choice", "cue", "eva:rescue", "say",
        "post", "ice", "storm", "jolt",
    ];

    private readonly List<BotNote> _log = [];
    private readonly GameTask<BotResult> _result = new();
    private BotOptions _options = new();
    private string _resist = "normal";
    private (string? Step, string? Stage, string Kind, string? Id) _last;
    private double _t, _idle, _best = double.PositiveInfinity, _lastKey, _grace;
    private double _stuck, _avoid, _duel;
    private bool _marked;
    private int _side = 1, _beat, _choices;
    private DVec3 _prev;

    public string Name => "bot";
    public bool Stopped { get; private set; }

    private bool Calm => _options.Style == "ruhig";
    private IEva? Eva => g.Get<IEva>("eva");
    private Dictionary<string, double> Keys => g.Input.Virtual;

    /// <summary>Starts a new game if necessary and plays. One bot plays once.</summary>
    public GameTask<BotResult> Run(BotOptions options)
    {
        _options = options;
        _resist = g.Settings.Resist;
        if (Calm) g.Settings.Resist = "ruhig";
        g.AddFirst(this);
        g.Input.Sensitivity = 1;
        g.Events.On<StoryStep>("story", p =>
        {
            Note("stage", $"{p.Step}/{p.Stage}", p.Title);
            if ((p.Step == "free" && options.Until != "free") || p.Step == options.Until || $"{p.Step}/{p.Stage}" == options.Until) End("ok");
        });
        foreach (var name in Progress)
        {
            g.Events.On(name, p =>
            {
                _idle = 0;
                Note(name, p?.ToString());
            });
        }
        g.Events.On<MachineEvent>("machine", p =>
        {
            if (p.Kind is not ("drive" or "anchor" or "blow" or "ring" or "listen" or "close")) _idle = 0;
            if (p.Kind is not ("blow" or "drive")) Note("machine", $"{p.Id} {p.Kind}", p.N?.ToString());
        });
        if (options.From is not null) _ = story.Go(options.From, options.Stage);
        else if (options.Fresh) story.NewGame();
        return _result;
    }

    private void Note(string kind, string? what = null, string? more = null)
    {
        if (!Stopped) _log.Add(new BotNote(Math.Round(_t, 1), kind, what, more));
    }

    public void End(string result)
    {
        if (Stopped) return;
        Note("end", result);
        Stopped = true;
        Keys.Clear();
        g.Settings.Resist = _resist;
        _result.Resolve(new BotResult(result, _t, story.Errors, _log));
    }

    private void Fail(string why)
    {
        var s = g.Ship;
        End($"FAIL {why}: goal {story.Goal.Kind} {story.Goal.Id}, {story.Step}/{story.Stage?.Id}, mode {g.Mode}, {g.World.Ref.Id}, alt {s.Alt:F1}, "
            + $"landed {s.Landed}, speed {s.Speed:F1}, eva {(Eva is { } e ? (e.Pos - s.Pos).Rotate(s.Quat.Inverse()) : null)}, dist {Dist():F1}");
    }

    private double Dist() => story.ActiveGoal.Pos?.Invoke() is { } p ? p.DistanceTo(g.Get<Interact>("interact")?.PlayerPos() ?? g.View.Pos) : double.NaN;

    /// <summary>Part of a period in which a key is held.</summary>
    private bool Pulse(double period, double on) => _t % period < on;

    // ---------- Loop ----------

    public void Update(double dt)
    {
        // The choice at the end stops the game.
        if (!Stopped && dt <= 0 && story.Goal.Kind == "choice") Choose();
        if (Stopped || dt <= 0) return;
        var goal = story.ActiveGoal;
        Keys.Clear();
        _t += dt;
        _grace = Math.Max(0, _grace - dt);
        if (story.Recovering || g.Mode == "menu") return;
        if (_options.Style == "eilig") Keys["skip"] = 1;
        var d = Dist();
        if (!Watch(goal, d, dt)) return;
        if (g.Crew is { } crew)
        {
            // The free pilot's seat is taken, "still there?" answered with yes; everything else may pass.
            if (crew.Ui.Asking is "seat" or "steuer" or "da" or "seat_swap") crew.Ui.Answer(true);
            if (Crewmate(crew, goal, dt))
            {
                _prev = Eva is { Active: true } outside ? outside.Pos : g.Ship.Pos;
                return;
            }
        }
        if (g.Mode == "cruise")
        {
            // At a sensor head there is tapping and pressing too.
            if (goal.Kind is "key" or "tap") Press(goal, dt);
            return;
        }
        var p = goal.Pos?.Invoke();
        var beat = (_beat = (_beat + 1) % 20) == 0;
        var fights = g.Mode == "eva" && Duel(goal, dt);
        if (!fights && goal.Kind == "scan" && g.Get<IIce>("ice") is { State: "läuft" } ice)
        {
            Defend(ice, dt);
            return;
        }
        if (!fights && !Autopilot(d, beat)) Act(goal, p, d, beat, dt);
        _prev = Eva is { Active: true } eva ? eva.Pos : g.Ship.Pos;
    }

    /// <summary>Watches the progress; false = given up.</summary>
    private bool Watch(Goal goal, double d, double dt)
    {
        (string? Step, string? Stage, string Kind, string? Id) key = (story.Step, story.Stage?.Id, goal.Kind, goal.Id);
        if (key != _last)
        {
            _last = key;
            _idle = 0;
            _best = double.PositiveInfinity;
            _stuck = 0;
            _lastKey = _t;
            Note("goal", $"{key.Step}/{key.Stage}/{key.Kind}/{key.Id}", double.IsFinite(d) ? $"{d:F0}" : null);
            _marked = false;
        }
        if (_t - _lastKey > 1 && !_marked)
        {
            _marked = true;
            Note("marke", MarkerAt(goal, d));
        }
        if (d < _best * 0.985 - 0.02)
        {
            _best = d;
            _idle = 0;
        }
        if (g.Mode == "cruise" || story.Radio.Busy) _idle = Math.Min(_idle, _options.Limit * 0.6);
        _idle += dt;
        if (_idle > _options.Limit) Fail($"kein Fortschritt seit {_options.Limit} s");
        else if (_t - _lastKey > _options.Limit * 5) Fail($"Ziel dauert über {_options.Limit * 5} s");
        return !Stopped;
    }

    /// <summary>Does a marker lead a person to the goal? "ja", "NEIN", "ohne Ort" or "nach Gehör".</summary>
    private string MarkerAt(Goal goal, double d)
    {
        if (goal.Pos?.Invoke() is not { } to || g.Mode == "cruise") return "ohne Ort";
        if (g.Get<IPosts>("posts")?.IsPlacing == true) return "nach Gehör";
        var near = Math.Max(400, 0.1 * d) * (g.Mode == "flight" ? 1 : 0.05);
        foreach (var m in g.Get<IUi>("ui")?.Markers ?? [])
        {
            if (m.AtEdge && m.Pos() is { } at && at.DistanceTo(to) < near) return "ja";
        }
        return "NEIN";
    }

    /// <summary>Styles auto and eilig: takes every offer of the autopilot. True = nothing else to do.</summary>
    private bool Autopilot(double d, bool beat)
    {
        if (_options.Style is not ("auto" or "eilig") || g.Get<Guide>("guide") is not { } guide) return false;
        if (guide.Auto) return true;
        if (guide.Offer is not { } offer || _t - _lastKey <= 0.8) return false;
        if (beat)
        {
            g.Input.Press("cruise");
            Note("T", offer, $"{d:F0}");
        }
        return true;
    }

    private void Act(Goal goal, DVec3? pos, double d, bool beat, double dt)
    {
        var i = g.Input;
        var ship = g.Ship;
        var onFoot = g.Mode == "eva";
        switch (goal.Kind)
        {
            case "travel":
                Travel(goal, beat, dt);
                break;
            case "liftoff":
                Keys["up"] = 1;
                break;
            case "land":
                if (ship.Landed || g.Get<Flight>("flight")?.Auto is not null || !beat || _grace > 0) break;
                i.Press("autoland");
                _grace = 3;
                break;
            case "exit":
                if (g.Mode == "flight" && ship.Landed && Pulse(2, 1)) Keys["interact"] = 1;
                break;
            case "enter":
                ToHatch(dt);
                break;
            case "walk":
                if (!onFoot || pos is not { } way) break;
                // Placing by ear: at the best spot hold F as soon as the preview is fine.
                if (g.Get<IPosts>("posts")?.Placing is { Word: null } && d < 4)
                {
                    if (Pulse(2.6, 1.9)) Keys["interact"] = 1;
                    break;
                }
                var next = Guide.Around(g, way);
                Walk(next, next.DistanceToSq(way) < 1 ? goal.R ?? 3 : 1, dt);
                break;
            case "use":
                if (onFoot && pos is { } thing && d > (goal.R ?? 2) * 0.75)
                {
                    Walk(thing, (goal.R ?? 2) * 0.7, dt);
                    break;
                }
                if (pos is { } near && g.Mode != "flight" && d > 0.3) Aim(near, dt);
                if (Pulse(2.6, 2.3)) Keys["interact"] = 1;
                break;
            case "scan":
                if (pos is { } target) ScanAt(goal, target, d, dt);
                break;
            case "align":
                if (pos is { } face) Aim(face, dt);
                break;
            case "thrust":
                Keys["forward"] = 1;
                if (ship.Speed > 4000) Keys["brake"] = 1;
                break;
            case "alt":
                Climb(goal, beat, dt);
                break;
            case "fly":
                if (pos is { } there) Fly(there, (goal.R ?? 100) * 0.7, dt);
                break;
            case "dive":
                if (pos is { } deep && g.Mode == "dive") Fly(deep, (goal.R ?? 10) * 0.8, dt);
                break;
            case "aim":
                if (pos is { } source) Aim(source, dt, 4);
                break;
            case "quiet":
                if (ship.Lights && beat) i.Press("lights");
                break;
            case "lampOff":
                if (Eva is { } eva && beat && eva.Lamp != (goal.Min is not (null or 0))) i.Press("lights");
                break;
            case "lookDown":
                AimDir((-g.View.Pos.Normalized()).AddScaled(new DVec3(0, 0, -1).Rotate(g.View.Quat), 0.6), dt);
                break;
            case "receiver":
                if (beat && g.Get<Receiver>("receiver")?.On != true) i.Press("receiver");
                break;
            case "choice":
                Choose();
                break;
            case "key" or "tap":
                Press(goal, dt);
                break;
            // wait and still: nothing to do.
        }
    }

    // ---------- Aiming ----------

    /// <summary>Leads view or nose to a point with the mouse; returns the angle that is left.</summary>
    internal double Aim(in DVec3 p, double dt, double gain = 6) => AimDir(p - g.View.Pos, g.View.Quat, dt, gain);

    private double AimDir(in DVec3 dir, double dt) => AimDir(dir, g.View.Quat, dt, 6);

    private double AimDir(in DVec3 dir, in DQuat q, double dt, double gain)
    {
        const double perPixel = 0.0021;
        var d = dir.Normalized();
        var angle = Math.Acos(MathX.Clamp(new DVec3(0, 0, -1).Rotate(q).Dot(d), -1, 1));
        d = d.Rotate(q.Inverse());
        var yaw = Math.Atan2(d.X, -d.Z);
        var pitch = Math.Abs(yaw) > 2.6 ? 0 : Math.Atan2(d.Y, MathX.Hypot(d.X, d.Z));
        // A sensor head turns as nimbly as the figure.
        var fly = g.Mode == "flight" && (g.Crew is null or { Pilot: true });
        var k = fly ? gain * 0.4 : gain;
        var x = MathX.Clamp(yaw * k, -2.6, 2.6) * dt / perPixel;
        var y = MathX.Clamp(pitch * k, -2, 2) * dt / perPixel;
        if (fly)
        {
            x /= 0.42;
            y /= 0.42;
        }
        g.Input.MouseDX += x;
        g.Input.MouseDY -= y;
        return angle;
    }

    private void ScanAt(Goal goal, in DVec3 p, double d, double dt)
    {
        var onFoot = g.Mode == "eva";
        var r = goal.R ?? 10;
        if (d > r * 0.85)
        {
            if (onFoot) Walk(p, r * 0.8, dt);
            else Fly(p, r * 0.7, dt);
            return;
        }
        if (Aim(p, dt) < 0.12) Keys["scan"] = 1;
        // Stands right on it: the view does not go straight down.
        else if (onFoot && d < 2.2) Keys["back"] = 1;
        if (g.Mode == "flight") Keys["brake"] = 1;
    }

    /// <summary>Tests only: does this in the fight with the ice instead of aiming.</summary>
    internal Action<IIce>? IceHand { get; set; }

    /// <summary>Fight with the ice: aims at the most urgent piece and keeps the beam on it.</summary>
    private void Defend(IIce ice, double dt)
    {
        if (IceHand is { } hand)
        {
            hand(ice);
            return;
        }
        Keys["brake"] = 1;
        if (ice.Target is not { } target) return;
        // From outside the nose aims, not the view; at a sensor head the view.
        var outside = g.Get<Flight>("flight")?.Cam == "chase" && g.Crew?.Heads.On != true;
        var from = outside ? g.Ship.Pos : g.View.Pos;
        if (AimDir(target - from, outside ? g.Ship.Quat : g.View.Quat, dt, 9) < 0.12) Keys["scan"] = 1;
    }

    /// <summary>Takes the choice at the end, also while the menu stops the game; not in every frame, like a person clicking.</summary>
    private void Choose()
    {
        if (++_choices % 60 == 0) g.Ui?.Pick(_options.Choice);
    }

    // ---------- Flying ----------

    private void Travel(Goal goal, bool beat, double dt)
    {
        var i = g.Input;
        var ship = g.Ship;
        if (g.Mode == "eva")
        {
            ToHatch(dt);
            return;
        }
        if (ship.Landed || !story.CanLaunch().Ok)
        {
            Keys["up"] = 1;
            if (!ship.Landed && ship.GearTarget > 0.5 && ship.Alt > 300 && beat) i.Press("gear");
            return;
        }
        // Without a course (arrived already, the name of the place is shown) T would open the map and stop the game.
        if (!beat || story.Nav is null || _t - _lastKey <= 1.5) return;
        if (goal.Body == "saturn") g.Events.Emit("travel", new TravelTarget("saturn"));
        else i.Press("cruise");
    }

    private void Climb(Goal goal, bool beat, double dt)
    {
        var ship = g.Ship;
        if (ship.Landed)
        {
            Keys["up"] = 1;
            return;
        }
        if (ship.GearTarget > 0.5 && ship.RadarAlt > 200 && beat) g.Input.Press("gear");
        double low = goal.Min ?? -1e9, high = goal.Max ?? 1e9;
        var far = ship.Alt - (high < 1e8 ? (low + high) / 2 : low + 1e3);
        var up = ship.Pos.Normalized();
        if (far < 0 && ship.RadarAlt < 1500 && g.World.Ref.Landable)
        {
            Keys["up"] = 1;
            return;
        }
        var f = new DVec3(0, 0, -1).Rotate(ship.Quat);
        f = f.AddScaled(up, -f.Dot(up));
        if (f.LengthSq < 0.01) f = new DVec3(up.Z, 0, -up.X);
        var pitch = MathX.Clamp(-far / 5000, -1.45, 1.45);
        var a = AimDir((f.Normalized() * Math.Cos(pitch)).AddScaled(up, Math.Sin(pitch)), dt);
        if (Math.Abs(far) < 300)
        {
            Keys["brake"] = 1;
        }
        else if (a < 0.5)
        {
            Keys["forward"] = MathX.Clamp(Math.Abs(far) / 3000, 0.2, 1);
            Keys["boost"] = far > 3e6 ? 1 : 0;
        }
    }

    /// <summary>Ship or capsule: nose to the target, thrust by distance.</summary>
    private void Fly(in DVec3 p, double r, double dt)
    {
        var dive = g.Mode == "dive" ? g.Get<IDive>("dive") : null;
        var from = dive?.Pos ?? g.Ship.Pos;
        var left = p.DistanceTo(from);
        var a = Aim(p, dt);
        if (dive is not null)
        {
            if (left <= r) return;
            if (a < 0.6) Keys["forward"] = MathX.Clamp(left / 25, 0.3, 1);
            var y = p.Y - from.Y;
            if (y > 2.5) Keys["up"] = 0.6;
            else if (y < -2.5) Keys["down"] = 0.6;
            return;
        }
        if (left <= r)
        {
            Keys["brake"] = 1;
            return;
        }
        var fastest = g.Get<Flight>("flight") is { } flight ? Flight.Vmax(flight.EffAlt(g.Ship.Alt), false) : 200;
        if (a < 0.45) Keys["forward"] = MathX.Clamp(left * 0.35 / fastest, 0.04, 1);
    }

    // ---------- Walking ----------

    private void ToHatch(double dt)
    {
        if (g.Mode != "eva" || Eva is not { } eva) return;
        var hatch = eva.HatchPos();
        if (hatch.DistanceTo(eva.Pos) > 2.35)
        {
            Walk(Guide.Around(g, hatch), 1, dt);
            return;
        }
        Aim(hatch, dt);
        if (Pulse(2, 1.6)) Keys["interact"] = 1;
    }

    /// <summary>Walking with simple evasion.</summary>
    private void Walk(in DVec3 p, double r, double dt)
    {
        if (Eva is not { Locked: false } eva) return;
        var up = eva.Pos.Normalized();
        var d = p - eva.Pos;
        d = d.AddScaled(up, -d.Dot(up));
        var left = d.Length;
        if (left < r * 0.6)
        {
            Aim(p, dt);
            return;
        }
        if (_avoid > 0)
        {
            _avoid -= dt;
            d = d.Normalized().AddScaled(d.Cross(up).Normalized() * _side, 1.6);
        }
        // Looks down a little.
        var a = AimDir(d.Normalized().AddScaled(up, -0.12), dt);
        if (a < 0.7)
        {
            Keys["forward"] = 1;
            if (left > 14 && g.World.Ref.G > 0.5 && !Calm) Keys["boost"] = 1;
        }
        var speed = _prev.DistanceTo(eva.Pos) / dt;
        _stuck = speed < 0.15 && a < 0.6 ? _stuck + dt : Math.Max(0, _stuck - dt * 2);
        if (_stuck <= 2.5) return;
        _stuck = 0;
        _avoid = 3.2;
        _side = -_side;
        g.Input.Press("up");
        Note("ausweichen", $"{left:F1}");
    }

    /// <summary>
    /// Fight with a prospector: jumping, keeping the distance, aiming into the open horn. True = the input is taken.
    /// Whoever only passes by just jumps.
    /// </summary>
    private bool Duel(Goal goal, double dt)
    {
        if (g.Get<IMachines>("machines") is not { Active: { Awake: true } m } machines || Eva is not { Locked: false } eva)
        {
            _duel = 0;
            return false;
        }
        var d = eva.Pos.DistanceTo(m.Pos);
        if (machines.Dodge && !Calm && eva.Grounded && eva.JumpT < 0)
        {
            g.Input.Press("up");
            Note("sprung", $"{d:F1}");
        }
        var wanted = goal.Id == m.Id && goal.Kind is ("walk" or "scan");
        if ((!wanted && !(_options.Brave && !m.Off && d < 30)) || d > 13) return false;
        if ((_duel += dt) > 240)
        {
            Fail($"Gefecht mit {m.Id} dauert über 240 s");
            return true;
        }
        if (g.Crew is { } crew && m is Prospector x && Part(crew, x, eva, d, dt)) return true;
        if (d > 6.2)
        {
            Walk(m.Pos, 9, dt);
            if (m.Open && d < 7.6 && Aim(m.Horn, dt) < 0.1) Keys["scan"] = 1;
            return true;
        }
        var a = Aim(m.Horn, dt, 8);
        if (d < 3.6) Keys["back"] = 1;
        if (g.Crew is { } others && FriendAhead(others, m, eva, d)) Keys[others.Me % 2 != 0 ? "left" : "right"] = 1;
        if (m.Open && a < 0.1) Keys["scan"] = 1;
        return true;
    }
}
