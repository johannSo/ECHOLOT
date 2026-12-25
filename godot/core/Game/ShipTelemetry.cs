using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Core.World;

namespace Echolot.Core.Game;

/// <summary>Direction seen from the nose of the ship in rad: Az to the right, El upwards.</summary>
public readonly record struct Bearing(double Az, double El);

/// <summary>
/// Port of telemetry() and target() in src/entities/ship/cockpit.ts: all values the cockpit displays show. Not a system of
/// its own, the cockpit updates it while somebody can see it.
/// </summary>
public sealed class ShipTelemetry(GameCore g, ShipSystems systems)
{
    private const double LightSpeed = 299792458;

    public double Speed, VSpeed, HSpeed, Altitude, Fuel = 1, Throttle, Heading, Pitch, Roll, Gravity, Pressure, OutsideTemp = 3, Gear, GLoad, HullTemp = 300;
    /// <summary>What the altitude is measured from.</summary>
    public string AltitudeRef = "";
    /// <summary>Null = no echo.</summary>
    public double? RadarAlt, Slope;
    public string Mode = "";
    public BodyDef Body = g.World.Ref;
    public string? TargetName;
    public double? TargetDistance, TargetEta;
    public Bearing? TargetDir, VelocityDir, SignalBearing;
    public bool Lights, Cruise;
    public double TimeWarp = 1;
    public string MissionDate = "";
    public int MissionDay = 1;
    /// <summary>One way to Earth, in s.</summary>
    public double LightDelay;
    public double HeartRate = 62, O2 = 1;
    /// <summary>What the Listener draws, or null.</summary>
    public float[]? Signal;
    public double SignalStrength;
    public List<string> Warnings = g.Ship.Warnings;
    public ShipSystems Sys => systems;

    private double _slow = 9;
    private int _slopeAge = 9;
    private DVec3 _slopeNormal = DVec3.UnitY;
    private TravelTarget? _nav;
    private double _dateOf = double.NaN;
    private Lang _dateLang;

    /// <param name="felt">Acceleration the pilot feels, m/s².</param>
    public void Update(double dt, double felt)
    {
        var s = g.Ship;
        var w = g.World;
        var b = w.Ref;
        var cruise = g.Mode == "cruise" ? g.Get<Cruise>("cruise") : null;
        Cruise = g.Mode == "cruise";
        var r = s.Pos.Length;
        var up = s.Pos / r;
        Body = b;
        Speed = Cruise ? cruise?.Speed ?? 0 : s.Speed;
        VSpeed = Cruise ? 0 : s.VSpeed;
        HSpeed = Cruise ? 0 : s.HSpeed;
        Altitude = s.Alt;
        AltitudeRef = b.Landable ? Loc.L("über Grund", "alt ground")
            : b.Kind == "star" ? Loc.L("über Photosph.", "photosph.")
            : b.Kind == "gas" ? Loc.L("über 1 bar", "alt 1 bar")
            : Loc.L("über Normalnull", "alt datum");
        RadarAlt = b.Landable && s.Alt < 6000 && !Cruise ? s.RadarAlt : null;
        Fuel = s.Fuel;
        Throttle = systems.Thrust[1];
        Attitude(up);
        Mode = ModeName(s);
        TimeWarp = Cruise ? cruise?.Warp ?? 1 : s.Warp;
        Gravity = b.Mu / (r * r);
        Pressure = s.Pressure;
        OutsideTemp = s.OutsideTemp;
        Gear = s.Gear;
        Lights = s.Lights;
        GLoad = felt / 9.81;
        HullTemp = systems.HullT;
        Slope = RadarAlt is not null && (s.Landed || s.RadarAlt < 300) ? GroundSlope(up) : null;
        VelocityDir = !Cruise && s.Speed > 0.3 ? BearingOf(s.Vel) : null;

        var listener = g.Get<Receiver>("receiver");
        Signal = listener?.Wave;
        SignalStrength = listener is { On: true } ? listener.Level : 0;
        var source = listener is { On: true } ? (listener.Source ?? listener.Ambient)?.Pos() : null;
        SignalBearing = source is { } q ? BearingOf(q - s.Pos) : null;
        O2 = g.Get<Eva>("eva")?.O2 ?? 1;

        // Pulse of the pilot: 62 at rest, rises with load, warnings and closeness to the ground, falls slowly.
        var stress = 62 + 9 * Math.Min(4, Math.Max(0, GLoad - 1)) + (s.Warnings.Count > 0 ? 14 : 0)
                     + (!s.Landed && RadarAlt is { } h and < 200 ? 16 * (1 - h / 200) : 0) + 20 * s.HullHeat;
        HeartRate += (stress - HeartRate) * (1 - Math.Exp(-dt / (stress > HeartRate ? 5 : 16)));

        _slow += dt;
        if (_slow > 0.4 || Cruise)
        {
            _slow = 0;
            Date(w.Jd);
            LightDelay = (b.Id == "earth" ? r : (w.BodyPos("earth") - s.Pos).Length) / LightSpeed;
            Target(cruise);
        }
        if (TargetDir is not null && TargetPos() is { } goal) TargetDir = BearingOf(goal - s.Pos);
    }

    private void Attitude(in DVec3 up)
    {
        var (east, north) = MathX.EastNorth(up);
        var forward = new DVec3(0, 0, -1).Rotate(g.Ship.Quat);
        var right = DVec3.UnitX.Rotate(g.Ship.Quat);
        Heading = Math.Atan2(forward.Dot(east), forward.Dot(north));
        Pitch = Math.Asin(MathX.Clamp(forward.Dot(up), -1, 1));
        var level = forward.Cross(up);
        if (level.LengthSq <= 1e-6) return;
        level = level.Normalized();
        Roll = Math.Atan2(-right.Dot(level.Cross(forward)), right.Dot(level));
    }

    private string ModeName(ShipState s)
    {
        if (Cruise) return Loc.L("Reiseflug", "Cruise");
        if (s.Landed) return Loc.L("Gelandet", "Landed");
        if (g.Get<Flight>("flight")?.Auto is not null) return Loc.L("Landeautomatik", "Autoland");
        if (s.Decoupled) return Loc.L("Entkoppelt", "Decoupled");
        if (s.GearTarget > 0.5) return Loc.L("Landeanflug", "Landing approach");
        return s.Warp > 1.5 ? Loc.L("Zeitraffer", "Time-lapse") : Loc.L("Flugregelung", "Flight control");
    }

    private Bearing BearingOf(in DVec3 direction)
    {
        var d = direction.Rotate(g.Ship.Quat.Inverse()).Normalized();
        return new Bearing(Math.Atan2(d.X, -d.Z), Math.Asin(MathX.Clamp(d.Y, -1, 1)));
    }

    private double? GroundSlope(in DVec3 up)
    {
        if (g.Ground is not { } terrain) return null;
        if (++_slopeAge > 12)
        {
            _slopeAge = 0;
            _slopeNormal = terrain.NormalAt(g.Ship.Pos, 5);
        }
        return Math.Acos(Math.Min(1, _slopeNormal.Dot(up)));
    }

    /// <summary>True position of what the target fields describe, or null.</summary>
    private DVec3? TargetPos()
    {
        if (g.Get<StorySystem>("story")?.LandTarget?.Invoke() is { } pad) return pad;
        if (_nav is null) return null;
        if (_nav.Place is { } id && _nav.Body == g.World.Ref.Id && Places.Find(id) is { } place) return MathX.LatLonToDir(place.Lat, place.Lon) * g.World.Ref.R;
        return g.World.BodyPos(_nav.Body);
    }

    private void Target(Cruise? cruise)
    {
        var s = g.Ship;
        var story = g.Get<StorySystem>("story");
        _nav = cruise is not null ? cruise.Target : story?.Nav;
        TargetName = null;
        TargetDistance = TargetEta = null;
        TargetDir = null;
        var place = _nav?.Place is { } id ? Places.Find(id) : null;
        if (story?.LandTarget?.Invoke() is not null)
        {
            TargetName = place?.Name ?? Loc.L("Landeplatz", "Landing site");
        }
        else
        {
            if (_nav is null || Bodies.Find(_nav.Body) is not { } body) return;
            TargetName = place is not null && _nav.Body == g.World.Ref.Id ? place.Name : body.Name;
        }
        if (TargetPos() is not { } goal) return;
        var d = goal - s.Pos;
        var l = d.Length;
        var distance = cruise is not null && double.IsFinite(cruise.Remaining) ? cruise.Remaining : l;
        TargetDistance = distance;
        TargetDir = BearingOf(d);
        var closing = d.Dot(s.Vel) / l;
        TargetEta = cruise is not null ? (cruise.Speed > 1 ? distance / cruise.Speed : null) : closing > 1 ? l / closing : null;
    }

    /// <summary>Day of the calendar and of the mission, which starts with day 1. Port of date() and day() in src/ui/fmt.ts.</summary>
    private void Date(double jd)
    {
        const double start = 2480824.5, unixEpoch = 2440587.5;
        MissionDay = (int)Math.Max(1, Math.Floor(jd - start) + 1);
        var today = Math.Floor(jd - unixEpoch);
        if (today == _dateOf && _dateLang == Loc.Lang) return;
        _dateOf = today;
        _dateLang = Loc.Lang;
        var t = DateTime.UnixEpoch.AddDays(today);
        MissionDate = Loc.L($"{t.Day}. {MonthsDe[t.Month - 1]} {t.Year}", $"{t.Day} {MonthsEn[t.Month - 1]} {t.Year}");
    }

    private static readonly string[] MonthsDe = ["Januar", "Februar", "März", "April", "Mai", "Juni", "Juli", "August", "September", "Oktober", "November", "Dezember"];
    private static readonly string[] MonthsEn = ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"];
}
