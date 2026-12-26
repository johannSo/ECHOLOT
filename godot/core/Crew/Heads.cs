using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Core.Crew;

/// <summary>Payload of the event "head": I have taken a seat at this one.</summary>
public sealed record HeadEvent(Head Head);

/// <summary>
/// Port of src/crew/heads.ts: the sensor heads mast, belly and stern with picture, view, beam and power given away (CREW.md 5.1
/// to 5.3). The view is fixed in space: in the axes of the reference body, on a cruise in inertial axes. The display of a head
/// (src/crew/ui/head.ts) only reads the properties here. Has to run directly after the ship has been placed for the picture.
/// </summary>
public sealed partial class Heads(GameCore g) : IHeads
{
    /// <summary>The narrowest picture, degrees.</summary>
    public const double Closest = 18;
    private const double Steep = 88 * MathX.Deg;
    /// <summary>So close to the middle (rad) a target is kept there by the head.</summary>
    private const double Catch = 0.14;

    private readonly GameCore g = g;
    private DVec3 _dir = new(0, 0, -1), _up = DVec3.UnitY;
    /// <summary>The view is held in inertial axes.</summary>
    private bool _inert;
    private Head? _was;
    /// <summary>Rest of the eighth of a turn from Q or E, rad.</summary>
    private double _turn;
    /// <summary>In the last frame I saw the picture of a head.</summary>
    private bool _camWas;
    /// <summary>What the head follows, and in which direction it was.</summary>
    private object? _trailKey;
    private DVec3 _trailAt;
    private readonly DVec3?[] _aims = new DVec3?[3];

    public string Name => "heads";
    public bool Locked { get; set; }
    public DVec3? Chase { get; set; }
    public bool Cabin { get; private set; }

    /// <summary>Angle of view now, degrees.</summary>
    public double Fov { get; private set; } = 62;
    /// <summary>Angle of view it is going to, degrees.</summary>
    public double Zoom { get; private set; } = 62;
    /// <summary>Lid 1…0 after a switch.</summary>
    public double Shutter { get; private set; }
    /// <summary>Seconds since the last switch.</summary>
    public double Since { get; private set; }
    /// <summary>The hull covers the middle of the picture.</summary>
    public bool Blocked { get; private set; }

    private ICrew Crew => g.Crew!;
    private IStoryGoal? Story => g.Get<IStoryGoal>("story");
    private Flight? Flight => g.Get<Flight>("flight");
    private bool MenuOpen => g.Ui?.MenuOpen == true;
    private bool Flying => g.Mode is "flight" or "cruise";

    public GameTask Init()
    {
        Crew.OnEvent((from, kind, v) =>
        {
            if (kind == EventKind.Power) Gift(from, v);
            else if (kind == EventKind.Sight) Wants(from, v);
        });
        g.Events.On("story", _ => _mine = null);
        g.Events.On("mode", _ => Hold = _held = 0);
        return GameTask.Completed;
    }

    public Head? Head => Flying && !Crew.Pilot && Crew.My is { Body: null } my ? CrewTables.HeadOf(my.Station) : null;
    public bool On => !Cabin && Head is not null;

    /// <summary>On board and not at the controls.</summary>
    private bool Aboard => Flying && Crew.My.Body is null && !Crew.Pilot && Story?.Recovering != true;

    /// <summary>From the picture of the head to the own seat in the cabin and back (key V, last picture).</summary>
    public void Seat(bool on)
    {
        if (Head is null || on == Cabin) return;
        Cabin = on;
        Cut();
        if (Flight is { } flight)
        {
            flight.Cam = on ? "cockpit" : "chase";
            if (on) flight.ResetHead();
        }
        g.Events.Emit("camera", on ? "cockpit" : "chase");
    }

    /// <summary>
    /// Takes the seat at a head. The view stays on what one is looking at if this head sees it, too; close above land the belly
    /// looks for the ground.
    /// </summary>
    public void Go(Head head)
    {
        if (Crew.Pilot || Crew.My.Body is not null) return;
        var land = head == Core.Crew.Head.Belly && g.Mode == "flight" && g.World.Ref.Landable && g.Ship.Alt < 4000;
        var keep = On && !land && Clear(head, _dir.Rotate(ToShip()));
        Crew.My.Station = CrewTables.StationOf(head);
        Cabin = false;
        _was = head;
        if (!keep) Gaze(head);
        Cut();
        g.Events.Emit("head", new HeadEvent(head));
    }

    public void Cut()
    {
        Shutter = 1;
        Since = 0;
        _turn = 0;
        g.Pipeline.ResetExposure = true;
    }

    // ---------- Axes ----------

    /// <summary>Axes of the reference body to those the view is fixed in.</summary>
    private DQuat Frame() => _inert ? g.World.InertialQuat(g.World.Ref.Id) : DQuat.Identity;

    /// <summary>From the axes the view is fixed in to those of the ship.</summary>
    private DQuat ToShip() => (Frame() * g.Ship.Quat).Inverse();

    /// <summary>First view of a head.</summary>
    private void Gaze(Head head)
    {
        var port = HeadPorts.Of(head);
        var q = ToShip().Inverse();
        _dir = HeadPorts.DirOf(port.StartYaw * MathX.Deg, port.StartPitch * MathX.Deg).Rotate(q);
        _up = Vertical(q);
        Fov = Zoom = g.Settings.Fov;
    }

    /// <summary>Up: close to a body its vertical, far out the upside of the ship when one sat down.</summary>
    private DVec3 Vertical(in DQuat q) => Near ? g.Ship.Pos.Normalized().Rotate(Frame()) : DVec3.UnitY.Rotate(q);

    private bool Near => g.Mode == "flight" && g.Ship.Alt < g.World.Ref.R * 1.5 && g.World.Ref.Id != "sun";

    public void OnRef(string from, string to)
    {
        if (_inert) return;
        var q = g.World.InertialQuat(to).Inverse() * g.World.InertialQuat(from);
        _dir = _dir.Rotate(q);
        _up = _up.Rotate(q);
    }

    // ---------- Frame ----------

    public void Update(double dt)
    {
        Shutter = Math.Max(0, Shutter - dt / 0.3);
        if (_inert != (g.Mode == "cruise"))
        {
            var q = g.World.InertialQuat(g.World.Ref.Id);
            if (_inert) q = q.Inverse();
            _dir = _dir.Rotate(q);
            _up = _up.Rotate(q);
            _inert = !_inert;
        }
        Expire();
        Tell(dt);
        if (dt > 0 && Aboard) Keys();
        var flight = Flight;
        var on = On;
        if (Head != _was)
        {
            _was = Head;
            if (_was is { } fresh)
            {
                Gaze(fresh);
                Cut();
            }
            Cabin = false;
        }
        if (flight is not null)
        {
            if (on) flight.Cam = "chase";
            else if (_camWas && flight.Cam == "chase" && !Crew.Pilot) flight.Cam = "cockpit";
        }
        _camWas = on;
        if (!on || Head is not { } head)
        {
            Hold = _held = 0;
            return;
        }

        Since += dt;
        if (dt > 0 && !MenuOpen)
        {
            Follow(head);
            Look(dt);
        }
        Limit(head);
        if (dt > 0) Give(dt);
        Show(head, flight);
    }

    private void Show(Head head, Flight? flight)
    {
        var s = g.Ship;
        var v = g.View;
        var q = Frame().Inverse();
        v.Pos = Place(head);
        if (flight is not null) v.Pos = v.Pos.AddScaled(flight.ShakeOff.Rotate(s.Quat), 0.6);
        v.Quat = MathX.LookQuat(_dir.Rotate(q), _up.Rotate(q));
        v.Fov = Fov;
        v.Near = 0.12;
        v.Focus = s.Pos;
        v.FocusOn = true;
    }

    /// <summary>The heads on the hull show where their player looks. If several sit at the same one, the first counts.</summary>
    public void Late(double dt)
    {
        Array.Clear(_aims);
        if (g.Mode == "dive") return;
        for (var i = 0; i < Crew.Members.Count; i++)
        {
            var m = Crew.Members[i];
            if (m.Lost || m.Body is not null || CrewTables.HeadOf(m.Station) is not { } head) continue;
            _aims[(int)head] ??= HeadPorts.DirOf(m.AimYaw, m.AimPitch);
        }
    }

    /// <summary>For the hull: where this head looks, in the axes of the ship; null = nobody sits there, it rests.</summary>
    public DVec3? Aim(Head head) => _aims[(int)head];

    /// <summary>For the hull: the head whose picture I see, it must not stand in its own way.</summary>
    public Head? Eye => On ? Head : null;

    /// <summary>
    /// Seats: 2 mast, 3 belly, 4 stern; with two players 2 switches between mast and belly. In flight everybody sits down by
    /// themselves, on the ground one stays where one is.
    /// </summary>
    private void Keys()
    {
        if (Locked || MenuOpen) return;
        var input = g.Input;
        var now = CrewTables.HeadOf(Crew.My.Station);
        if (now is null && (g.Mode == "cruise" || !g.Ship.Landed))
        {
            Go((Head)(Rank() % 3));
            return;
        }
        var wish = input.Pressed("seat2") ? 0 : input.Pressed("seat3") ? 1 : input.Pressed("seat4") ? 2 : -1;
        if (wish >= 0)
        {
            var other = wish == 0 && now == Core.Crew.Head.Mast && !Cabin && Crew.N == 2;
            Go(other ? Core.Crew.Head.Belly : (Head)wish);
            return;
        }
        if (now is not { } mine) return;
        if (input.PadTap("autoland") && g.Get<IIce>("ice")?.State != "läuft")
        {
            Go((Head)(((int)mine + 1) % 3));
            return;
        }
        if (input.Pressed("view")) Seat(!Cabin);
    }

    /// <summary>My rank among those who are on board and do not fly.</summary>
    private int Rank()
    {
        var rank = 0;
        for (var i = 0; i < Crew.Active.Count; i++)
        {
            var m = Crew.Active[i];
            if (m.Slot < Crew.Me && m.Station != Station.Pilot && m.Body is null) rank++;
        }
        return rank;
    }

    /// <summary>Turns the head: mouse about the vertical and across, Q and E an eighth of a turn, wheel or W and S closer.</summary>
    private void Look(double dt)
    {
        var input = g.Input;
        var (x, y) = input.Look();
        var k = 0.9 * Fov / 62;
        Zoom = MathX.Clamp(Zoom * Math.Exp(input.Wheel * 0.14 - (input.Held("forward") - input.Held("back")) * 1.1 * dt), Closest, g.Settings.Fov);
        Fov += (Zoom - Fov) * (1 - Math.Exp(-12 * dt));
        if (input.Pressed("rollLeft")) _turn += Math.PI / 4;
        if (input.Pressed("rollRight")) _turn -= Math.PI / 4;
        var step = MathX.Clamp(_turn, -3.4 * dt, 3.4 * dt);
        _turn -= step;

        // The vertical moves along; the view stays, only the picture straightens up.
        var want = Near ? Vertical(DQuat.Identity) : _up;
        if (_up.Dot(want) < -0.98) _up = _up.AddScaled(new DVec3(_up.Y, _up.Z, _up.X), 0.1).Normalized();
        _up = _up.Lerp(want, 1 - Math.Exp(-1.6 * dt)).Normalized();

        var height = Math.Asin(MathX.Clamp(_dir.Dot(_up), -1, 1));
        var to = MathX.Clamp(height - y * k, -Steep, Steep);
        var flat = _dir.AddScaled(_up, -_dir.Dot(_up));
        if (flat.LengthSq < 1e-8) flat = _up.Cross(Math.Abs(_up.X) < 0.8 ? DVec3.UnitX : DVec3.UnitZ);
        flat = flat.Normalized().RotateAxisAngle(_up, step - x * k);
        _dir = (flat * Math.Cos(to)).AddScaled(_up, Math.Sin(to)).Normalized();
        if (Chase is not { } chase) return;
        var way = (chase - g.View.Pos).Normalized().Rotate(Frame());
        var angle = _dir.AngleTo(way);
        if (angle > 1e-4) _dir = _dir.Lerp(way, Math.Min(1, Math.Min(1.7, angle * 4) * dt / angle)).Normalized();
    }

    /// <summary>
    /// The head keeps up: what is almost in the middle (a wished target or one to measure) stays there, even if it moves across
    /// the sky. Ice and machines have to be held by hand.
    /// </summary>
    private void Follow(Head head)
    {
        var frame = Frame();
        object? key = null;
        DVec3 at = default;
        if (_mine is { } mine && mine.Pos() is { } wished && Toward(head, wished, frame) is var way && way.AngleTo(_dir) < Catch)
        {
            key = mine;
            at = way;
        }
        else if (g.Get<Scan>("scan")?.Current is { } c && (c.Beam is null || c.Id.StartsWith("find_", StringComparison.Ordinal)))
        {
            if (c.Pos() is { } point && Toward(head, point, frame) is var there && there.AngleTo(_dir) < Catch)
            {
                key = c.Id;
                at = there;
            }
        }
        if (key is not null && Equals(key, _trailKey) && _trailAt.AngleTo(at) < 0.06)
        {
            _dir = _dir.Rotate(DQuat.FromUnitVectors(_trailAt, at)).Normalized();
        }
        _trailKey = key;
        if (key is not null) _trailAt = at;
    }

    private DVec3 Toward(Head head, in DVec3 p, in DQuat frame) => (p - Place(head)).Normalized().Rotate(frame);

    /// <summary>The limits of the head glide with the ship: if it turns far enough, it takes the view along.</summary>
    private void Limit(Head head)
    {
        var port = HeadPorts.Of(head);
        var q = ToShip();
        var a = _dir.Rotate(q);
        double yaw = Math.Atan2(-a.X, -a.Z), pitch = Math.Asin(MathX.Clamp(a.Y, -1, 1));
        var p = MathX.Clamp(pitch, port.Low * MathX.Deg, port.High * MathX.Deg);
        var off = MathX.WrapPi(yaw - port.Middle * MathX.Deg);
        var y = port.Half >= 180 ? yaw : MathX.WrapPi(port.Middle * MathX.Deg + MathX.Clamp(off, -port.Half * MathX.Deg, port.Half * MathX.Deg));
        if (Math.Abs(p - pitch) > 1e-6 || Math.Abs(MathX.WrapPi(y - yaw)) > 1e-6)
        {
            a = HeadPorts.DirOf(y, p);
            _dir = a.Rotate(q.Inverse()).Normalized();
        }
        Crew.My.AimYaw = y;
        Crew.My.AimPitch = p;
        Blocked = !Clear(head, a);
    }
}
