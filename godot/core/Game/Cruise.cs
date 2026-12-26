using System.Diagnostics;
using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Core.Game;

// Port of src/game/cruise.ts

/// <summary>
/// Cruise with time lapse: the way between two moving bodies while the date runs along. On arrival the planets stand
/// where they really stand.
/// </summary>
/// <remarks>Nothing to draw here; map and display read Progress, Days, Speed, Warp and Remaining.</remarks>
public sealed partial class Cruise(GameCore g) : IGameSystem
{
    /// <summary>Longest wait for the ground of the target, in ms of real time.</summary>
    private const double LongestWait = 8000;

    public string Name => "cruise";

    public TravelTarget? Target { get; private set; }
    public bool Active { get; private set; }
    /// <summary>0…1.</summary>
    public double Progress { get; private set; }
    /// <summary>Length of the journey in days.</summary>
    public double Days { get; private set; }
    /// <summary>Length of the flight in s of game time.</summary>
    public double Duration { get; private set; } = 34;
    /// <summary>Speed in m/s without time lapse.</summary>
    public double Speed { get; private set; }
    public double Warp { get; private set; } = 1;
    public double Distance { get; private set; }
    public double Remaining { get; private set; }
    /// <summary>Angle around the path by which the pilot has rolled the hull, rad. Only with a crew.</summary>
    public double Roll { get; private set; }

    /// <summary>Real time in ms, like performance.now(). Tests replace it.</summary>
    public Func<double> Now { get; set; } = () => Stopwatch.GetElapsedTime(0).TotalMilliseconds;

    private string _from = "earth", _to = "moon";
    private double _t, _jd0;
    /// <summary>Since when the end waits for the ground, null = not yet.</summary>
    private double? _held;
    private bool _swapped;
    /// <summary>Start relative to the first body and arrival relative to the second one, in inertial axes.</summary>
    private DVec3 _startOffset, _endOffset;
    private DQuat _startQuat = DQuat.Identity, _endQuat = DQuat.Identity, _pathQuat = DQuat.Identity;
    private DVec3 _pos, _lastRel, _tangent = new(0, 0, -1);

    /// <summary>Days and distance to a body: fusion drive under constant thrust, grows with the root of the distance.</summary>
    public (double Days, double Dist) Estimate(string id)
    {
        var w = g.World;
        var d = w.InertialPos(id).DistanceTo(w.InertialPos(w.Ref.Id));
        var au = d / 1.496e11;
        return (Math.Max(0.35, 2.4 + 28.4 * Math.Sqrt(Math.Max(0, au)) - Math.Max(0, 2.4 - au * 700)), d);
    }

    /// <summary>Days including the wait for the right light at the place (for the map).</summary>
    public double DaysTo(string id, string? place = null)
    {
        var w = g.World;
        var jd = w.Jd + (w.Ref.Id == id ? 0.02 : Estimate(id).Days);
        return Math.Max(0.02, (place is not null ? ArrivalTime(jd, place) : Lit(jd, id)) - w.Jd);
    }

    /// <summary>Not to arrive at a moon in the middle of an eclipse by its planet: waits until it and the ship are out of the shadow.</summary>
    private double Lit(double jd, string id)
    {
        var w = g.World;
        var parent = Bodies.Get(id).Parent;
        if (parent is null or "sun") return jd;
        var save = w.Jd;
        var shadow = Bodies.Get(parent).R * 1.12 + Bodies.Get(id).R * 3;
        var t = jd;
        for (var i = 0; i < 200; i++, t += 0.03)
        {
            w.Jd = t;
            w.Update(0);
            var planet = w.InertialPos(parent);
            var sun = (w.InertialPos("sun") - planet).Normalized();
            var moon = w.InertialPos(id) - planet;
            var along = moon.Dot(sun);
            if (along > 0 || moon.AddScaled(sun, -along).Length > shadow) break;
        }
        w.Jd = save;
        w.Update(0);
        return t;
    }

    /// <summary>Next time with the wanted height of the sun at the place.</summary>
    private double ArrivalTime(double jd, string placeId)
    {
        if (Places.Find(placeId) is not { SunEl: { } wanted } place) return jd;
        const int steps = 240;
        var w = g.World;
        var save = w.Jd;
        var dir = MathX.LatLonToDir(place.Lat, place.Lon);
        var b = Bodies.Get(place.Body);
        var period = b.Locked ? 360 / b.Orbit!.N : 360 / Math.Abs(b.Wd);
        double best = jd, bestError = 1e9;
        for (var i = 0; i <= steps; i++)
        {
            w.Jd = jd + period * i / steps;
            w.Update(0);
            var sun = (w.InertialPos("sun") - w.InertialPos(place.Body)).Normalized().Rotate(w.InertialQuat(place.Body).Inverse());
            var elevation = Math.Asin(sun.Dot(dir)) / MathX.Deg;
            var wrongSide = place.SunSide != 0 && (sun.X * dir.Z - sun.Z * dir.X) * place.SunSide < 0;
            var error = Math.Abs(elevation - wanted) + (wrongSide ? 200 : 0);
            if (error < bestError - 0.05)
            {
                bestError = error;
                best = w.Jd;
            }
            if (bestError < 1.5 && error > bestError) break;
        }
        w.Jd = save;
        w.Update(0);
        return best;
    }

    /// <summary>Starts the journey; false if that is not possible now.</summary>
    public bool Start(TravelTarget target, double? seconds = null)
    {
        var w = g.World;
        var s = g.Ship;
        if (Active || s.Landed || g.Mode != "flight") return false;
        // Only the pilot starts, and sends the flight to the others.
        if (g.Crew is { Pilot: false } && _net is null) return false;
        var (pos, quat, fuel) = (s.Pos, s.Quat, s.Fuel);
        var (days, dist) = Estimate(target.Body);
        Target = target;
        _from = w.Ref.Id;
        _to = target.Body;
        var same = _from == _to;
        if (same && target.Place is null) return false;
        _jd0 = w.Jd;
        var earliest = w.Jd + (same ? 0.02 : days);
        var jd1 = target.Place is not null ? ArrivalTime(earliest, target.Place) : Lit(earliest, target.Body);
        Days = jd1 - _jd0;
        Duration = seconds ?? (same ? 9 : dist < 3e9 ? 22 : 36);

        var fromQuat = w.InertialQuat(_from);
        _startOffset = s.Pos.Rotate(fromQuat);
        _startQuat = fromQuat * s.Quat;

        w.Jd = jd1;
        w.Update(0);
        AimAt(target.Place is not null ? Places.Find(target.Place) : null);

        w.Jd = _jd0;
        w.Update(0);
        var way = w.InertialPos(_to) + _endOffset - w.InertialPos(_from) - _startOffset;
        Distance = way.Length;
        _pathQuat = MathX.LookQuat(way.Normalized(), DVec3.UnitY.Rotate(_startQuat));

        _t = 0;
        _held = null;
        Progress = 0;
        Remaining = Distance;
        _swapped = same;
        Active = true;
        Roll = _rollV = 0;
        s.Vel = DVec3.Zero;
        s.Rate = DVec3.Zero;
        g.Get<Flight>("flight")?.CancelAuto();
        s.GearTarget = 0;
        s.Fuel = Math.Max(0.3, s.Fuel - (same ? 0.01 : 0.05));
        if (g.Crew is { Pilot: true } crew) Send(crew, target, pos, quat, fuel);
        g.SetMode("cruise");
        g.Events.Emit("cruiseStart", new CruiseStart(target.Body, target.Place, Days, Distance));
        return true;
    }

    /// <summary>Point and orientation of the arrival; the world stands at the time of arrival.</summary>
    private void AimAt(Place? place)
    {
        var w = g.World;
        var center = w.InertialPos(_to);
        var quat = w.InertialQuat(_to);
        var b = Bodies.Get(_to);
        var sun = (w.InertialPos("sun") - center).Normalized();
        DVec3 dir;
        double alt;
        if (place is not null)
        {
            // Above the place, moved a little towards the sun.
            dir = MathX.LatLonToDir(place.Lat, place.Lon).Rotate(quat);
            alt = b.R * (b.R < 6e5 ? 1.5 : 0.75);
            // Against the light: the fountains stand bright in front of black.
            if (place.Id == "damascus") dir = dir.AddScaled(sun, -3).Normalized();
            else if (place.SunEl is not null) dir = dir.AddScaled(sun, 0.12).Normalized();
        }
        else
        {
            var pole = DVec3.UnitY.Rotate(quat);
            if (b.Id == "sun")
            {
                var from = (_from == _to ? _startOffset : w.InertialPos(_from) - center).Normalized();
                dir = from.AddScaled(pole, 0.28).Normalized();
                alt = 3.2e10;
            }
            else
            {
                // Three-quarter view: sun from the right, phase angle about 50°, the terminator lies left below the name.
                dir = (sun.Cross(DVec3.UnitY).Normalized() * 0.8).AddScaled(sun, 0.62).AddScaled(pole, 0.24).Normalized();
                alt = b.Id == "saturn" ? b.R * 3.4 : b.Kind == "gas" ? b.R * 1.35 : b.R * 1.15;
            }
        }
        _endOffset = dir * (b.R + alt);
        if (place?.Id == "damascus")
        {
            // South pole up and the nose slightly above it: the jets rise into the window.
            _endQuat = MathX.LookQuat(-dir, -DVec3.UnitY) * DQuat.FromAxisAngle(DVec3.UnitX, 0.26);
        }
        else
        {
            _endQuat = MathX.LookQuat(-dir, Math.Abs(dir.Y) < 0.9 ? DVec3.UnitY : DVec3.UnitX);
        }
        if (place is null && b.Id != "sun") _endQuat *= DQuat.FromAxisAngle(DVec3.UnitY, 0.15);
    }

    public void Skip()
    {
        if (Active) _t = Math.Max(_t, Duration * 0.93);
    }

    /// <summary>The last stretch before a ground that is not there yet.</summary>
    private bool Waits() =>
        _t > 0.9 * Duration && Bodies.Get(_to).Landable && !(g.Crew is { Pilot: false } && !_deaf) && !(g.SurfaceReady && g.SurfaceId == _to)
        && !(_held is { } since && Now() - since >= LongestWait);

    public void Update(double dt)
    {
        if (g.Crew is { } mates && dt > 0) Crewed(mates, dt);
        if (!Active || dt <= 0) return;
        var w = g.World;
        var s = g.Ship;
        // Stretches the end until the ground is there, at most 8 s of real time because loading runs in real time:
        // nobody arrives in front of a blurred ball, and nothing gets stuck.
        var step = g.Crew is { Pilot: false } && _early ? dt * _pace : dt;
        if (Waits())
        {
            _held ??= Now();
            step = dt * 0.15;
        }
        _t += step;
        var align = Math.Min(3.2, Duration * 0.2);
        var u = MathX.Saturate((_t - align) / (Duration - align));
        Progress = u;

        // Exponentially away from the start, exponentially towards the target.
        var k = Math.Log(Math.Max(10, Distance / Math.Max(1e5, Bodies.Get(_from).R * 0.15)));
        var way = u < 0.5 ? Share(k, u) : 1 - Share(k, 1 - u);
        var before = Remaining;
        w.Jd = _jd0 + Days * MathX.Smoothstep(0.16, 0.84, u);
        w.Update(0);
        if (!_swapped && u >= 0.5)
        {
            _swapped = true;
            g.SetRef(_to);
        }
        var a = w.InertialPos(_from) + _startOffset;
        var b = w.InertialPos(_to) + _endOffset;
        _pos = way < 0.5 ? (b - a) * way + a : (a - b) * (1 - way) + b;
        Remaining = _pos.DistanceTo(b);
        var turn = Bend(way, a, b);

        var quat = Orientation(u, MathX.Smoothstep(0, align, _t), turn);
        var toRef = w.InertialQuat(w.Ref.Id).Inverse();
        s.Pos = (_pos - w.InertialPos(w.Ref.Id)).Rotate(toRef);
        s.Quat = toRef * quat;
        if (g.Crew is { } crew) Rolled(crew, dt, 1 - MathX.Smoothstep(0.9, 1, u));
        s.Alt = g.Altitude(s.Pos);
        s.ThrMain = u > 0 && u < 0.995 ? 0.9 * MathX.Smoothstep(0, 0.03, u) : 0;
        s.ThrLift = 0;

        var effective = Math.Abs(before - Remaining) / dt;
        Speed = Distance / Math.Max(1, Days * 86400) * Math.Min(2, 4 * Math.Min(u, 1 - u) + 0.02);
        Warp = Math.Max(1, effective / Math.Max(1, Speed));
        s.Speed = Speed;
        s.Warp = Warp;
        if (_t < Duration) return;
        Active = false;
        s.ThrMain = 0;
        s.Vel = DVec3.Zero;
        Progress = 1;
        if (g.Crew is not null) s.RcsRot = DVec3.Zero;
        g.SetMode("flight");
        g.Events.Emit("cruiseEnd", Target);
    }

    private static double Share(double k, double x) => (Math.Exp(k * 2 * x) - 1) / (Math.Exp(k) - 1) / 2;

    /// <summary>From the start orientation along the path to the target, and at the end into the orientation of the arrival.</summary>
    private DQuat Orientation(double u, double aligned, double turn)
    {
        var quat = _startQuat.Slerp(_pathQuat, aligned);
        if (turn > 0.01)
        {
            var along = MathX.LookQuat(_tangent.Normalized(), DVec3.UnitY.Rotate(_startQuat));
            quat = quat.Slerp(_startQuat.Slerp(along, aligned), turn);
        }
        if (u > 0.3)
        {
            var ahead = MathX.LookQuat((g.World.InertialPos(_to) - _pos).Normalized(), DVec3.UnitY.Rotate(quat));
            quat = quat.Slerp(ahead, MathX.Smoothstep(0.3, 0.45, u));
        }
        return u > 0.9 ? quat.Slerp(_endQuat, MathX.Smoothstep(0.9, 1, u)) : quat;
    }

    /// <summary>
    /// Bends the path around the first and the last body, so that it never leads through a planet. Returns how much the
    /// nose follows the tangent of the path.
    /// </summary>
    private double Bend(double way, in DVec3 a, in DVec3 b)
    {
        var w = g.World;
        var near = way < 0.5;
        var id = near ? _from : _to;
        // Coming home together swings to the day side far out, so that the earth never stands there as a black disc.
        var radius = Bodies.Get(id).R * (g.Crew is not null && !near && id == "earth" && Distance > 1e12 ? 8 : 1);
        var center = w.InertialPos(id);
        var end = near ? _startOffset : _endOffset;
        var rel = _pos - center;
        var r0 = end.Length;
        if (_from == _to)
        {
            var x = MathX.Smoothstep(0, 1, way);
            rel = Arc(_startOffset.Normalized(), _endOffset.Normalized(), x) * (_startOffset.Length + (_endOffset.Length - _startOffset.Length) * x);
            _pos = center + rel;
            Remaining = _pos.DistanceTo(b);
            return 0;
        }
        double follow = 0;
        var up = end / r0;
        var line = near ? b - a : a - b;
        var d = near ? way * line.Length : Remaining;
        line = line.Normalized();
        if (up.Dot(line) < 0.25 && d < 14 * radius)
        {
            var straight = rel.Length;
            line = line.Lerp(rel / straight, MathX.Smoothstep(5 * radius, 14 * radius, d)).Normalized();
            var height = r0 + 0.35 * d + (straight - r0 - 0.35 * d) * MathX.Smoothstep(2 * radius, 14 * radius, d);
            rel = Arc(up, line, MathX.Smoothstep(0, 5 * radius, d)) * height;
            _pos = center + rel;
            if (near) follow = 1 - MathX.Smoothstep(5 * radius, 13 * radius, d);
        }
        if (near)
        {
            var moved = rel - _lastRel;
            if (moved.LengthSq > 1 && Progress > 0) _tangent = moved;
            else if (Progress == 0) _tangent = new DVec3(0, 0, -1).Rotate(_startQuat);
            _lastRel = rel;
        }
        return follow;
    }

    /// <summary>Turns u towards v by a share of the great circle.</summary>
    private static DVec3 Arc(in DVec3 u, in DVec3 v, double share)
    {
        var angle = Math.Acos(Math.Max(-1, Math.Min(1, u.Dot(v))));
        var axis = u.Cross(v);
        if (axis.LengthSq < 1e-8) axis = u.Cross(Math.Abs(u.Y) < 0.9 ? DVec3.UnitY : DVec3.UnitX);
        return u.RotateAxisAngle(axis.Normalized(), angle * share);
    }
}
