using Echolot.Core.Maths;

namespace Echolot.Core.World;

/// <summary>
/// Port of src/world/world.ts: time, ephemerides and reference frame, all in doubles.
/// Named WorldModel because the namespace is already called World. Update allocates nothing.
/// </summary>
public sealed class WorldModel
{
    /// <summary>1 March 2080, 18:14 TT: morning over the central Pacific, where the story begins.</summary>
    public const double JdStart = 2480825.26;
    /// <summary>Illuminance of the sun at 1 AU in scene units.</summary>
    public const double SunE1 = 10;
    private const double Obliquity = 23.4392911 * MathX.Deg;
    private const double LightSpeed = 299792458;

    private struct State
    {
        public DVec3 InertialPos, RefPos;
        public DQuat InertialQuat, RefQuat;
    }

    private readonly State[] _states = new State[Bodies.All.Count];
    private readonly int[] _parents = new int[Bodies.All.Count];
    private readonly DQuat[] _poles = new DQuat[Bodies.All.Count];
    private static readonly Dictionary<string, int> Index = Bodies.All.Select((b, i) => (b.Id, i)).ToDictionary(x => x.Id, x => x.i);
    private static readonly int Sun = Index["sun"];

    public double Jd { get; set; } = JdStart;
    public BodyDef Ref { get; private set; } = Bodies.Get("earth");
    /// <summary>Position of the camera in reference axes, centre = reference body.</summary>
    public DVec3 Camera;
    /// <summary>Direction to the sun in reference axes, seen from the reference body.</summary>
    public DVec3 SunDir = DVec3.UnitX;
    public double SunDist { get; private set; } = Bodies.AU;
    /// <summary>Inertial axes to reference axes.</summary>
    public DQuat InertialToRef { get; private set; } = DQuat.Identity;

    public WorldModel()
    {
        for (var i = 0; i < _states.Length; i++)
        {
            var b = Bodies.All[i];
            _parents[i] = b.Parent is null ? -1 : Index[b.Parent];
            if (b.Pole is not null) _poles[i] = PoleQuat(b.Pole);
        }
        Update(0);
    }

    /// <summary>Equatorial J2000 (degrees) to the inertial axes of the engine (X = ecliptic x, Y = ecliptic north, Z = −ecliptic y).</summary>
    public static DVec3 RaDecToInertial(double ra, double dec)
    {
        double a = ra * MathX.Deg, d = dec * MathX.Deg;
        double x = Math.Cos(d) * Math.Cos(a), y = Math.Cos(d) * Math.Sin(a), z = Math.Sin(d);
        var yE = y * Math.Cos(Obliquity) + z * Math.Sin(Obliquity);
        var zE = -y * Math.Sin(Obliquity) + z * Math.Cos(Obliquity);
        return new DVec3(x, zE, -yE);
    }

    private static double Kepler(double m, double e)
    {
        var x = m + e * Math.Sin(m);
        for (var i = 0; i < 6; i++) x -= (x - e * Math.Sin(x) - m) / (1 - e * Math.Cos(x));
        return x;
    }

    /// <summary>Position in the inertial frame (sun = 0) at a given time.</summary>
    public DVec3 InertialPosAt(string id, double jd) => InertialPosAt(Index[id], jd);

    private DVec3 InertialPosAt(int i, double jd)
    {
        if (Bodies.All[i].Orbit is null) return DVec3.Zero;
        var pos = OrbitLocal(i, jd);
        return _parents[i] >= 0 && _parents[i] != Sun ? pos + InertialPosAt(_parents[i], jd) : pos;
    }

    private DVec3 OrbitLocal(int i, double jd)
    {
        var o = Bodies.All[i].Orbit!;
        double T = (jd - 2451545) / 36525, d = jd - 2451545;
        double a = o.A + o.Da * T, e = o.E + o.De * T;
        double inc = (o.I + o.Di * T) * MathX.Deg, node = (o.Node + o.Dnode * T) * MathX.Deg, peri = (o.Peri + o.Dperi * T) * MathX.Deg;
        double l = (o.L + o.N * d) % 360 * MathX.Deg, w = peri - node, mean = l - peri;
        var E = Kepler(Math.Atan2(Math.Sin(mean), Math.Cos(mean)), e);
        double x = a * (Math.Cos(E) - e), y = a * Math.Sqrt(1 - e * e) * Math.Sin(E);
        double cw = Math.Cos(w), sw = Math.Sin(w), cn = Math.Cos(node), sn = Math.Sin(node), ci = Math.Cos(inc), si = Math.Sin(inc);
        var X = (cw * cn - sw * sn * ci) * x + (-sw * cn - cw * sn * ci) * y;
        var Y = (cw * sn + sw * cn * ci) * x + (-sw * sn + cw * cn * ci) * y;
        var Z = sw * si * x + cw * si * y;
        var pos = new DVec3(X, Z, -Y);
        return o.Plane == "equator" && _parents[i] >= 0 ? pos.Rotate(_poles[_parents[i]]) : pos;
    }

    /// <summary>
    /// Turns +Y (north of the orbital plane) to the pole of the body; X = ascending node. For Venus and Uranus the IAU
    /// north pole is defined such that the rotation is retrograde (Wd &lt; 0), which stays correct here.
    /// </summary>
    private static DQuat PoleQuat(double[] pole)
    {
        var up = RaDecToInertial(pole[0], pole[1]);
        var x = RaDecToInertial(pole[0] + 90, 0);
        var z = x.Cross(up).Normalized();
        x = up.Cross(z).Normalized();
        return DQuat.FromBasis(x, up, z);
    }

    /// <summary>Body axes to inertial axes.</summary>
    private DQuat BodyQuatInertial(int i, double jd)
    {
        var b = Bodies.All[i];
        if (b.Locked && b.Parent is not null)
        {
            var toParent = (-OrbitLocal(i, jd)).Normalized();
            var ahead = OrbitLocal(i, jd + 0.001 * (360 / b.Orbit!.N)).Normalized();
            var north = (-toParent).Cross(ahead).Normalized();
            var z = toParent.Cross(north).Normalized();
            return DQuat.FromBasis(toParent, z.Cross(toParent), z);
        }
        var w = (b.W0 + b.Wd * (jd - 2451545)) % 360 * MathX.Deg;
        return _poles[i] * DQuat.FromAxisAngle(DVec3.UnitY, w);
    }

    public void Update(double dt)
    {
        Jd += dt / 86400;
        for (var i = 0; i < _states.Length; i++)
        {
            _states[i].InertialPos = InertialPosAt(i, Jd);
            _states[i].InertialQuat = BodyQuatInertial(i, Jd);
        }
        Refresh();
    }

    private void Refresh()
    {
        ref readonly var r = ref _states[Index[Ref.Id]];
        InertialToRef = r.InertialQuat.Inverse();
        var center = r.InertialPos;
        for (var i = 0; i < _states.Length; i++)
        {
            _states[i].RefPos = (_states[i].InertialPos - center).Rotate(InertialToRef);
            _states[i].RefQuat = InertialToRef * _states[i].InertialQuat;
        }
        var sun = _states[Sun].RefPos;
        SunDist = Math.Max(sun.Length, 1e9);
        SunDir = Ref.Id == "sun" ? (-Camera).Normalized() : sun.Normalized();
    }

    public void SetRef(string id)
    {
        Ref = Bodies.Get(id);
        Refresh();
    }

    /// <summary>Centre of a body in reference axes.</summary>
    public DVec3 BodyPos(string id) => _states[Index[id]].RefPos;
    /// <summary>Body axes to reference axes.</summary>
    public DQuat BodyQuat(string id) => _states[Index[id]].RefQuat;
    public DVec3 InertialPos(string id) => _states[Index[id]].InertialPos;
    public DQuat InertialQuat(string id) => _states[Index[id]].InertialQuat;

    /// <summary>Converts a position from the current reference body to another one; Turn converts orientations and directions.</summary>
    public (DVec3 Pos, DQuat Turn) Converted(in DVec3 pos, string toId)
    {
        ref readonly var from = ref _states[Index[Ref.Id]];
        ref readonly var to = ref _states[Index[toId]];
        var inverse = to.InertialQuat.Inverse();
        return ((pos.Rotate(from.InertialQuat) + from.InertialPos - to.InertialPos).Rotate(inverse), inverse * from.InertialQuat);
    }

    public void Convert(ref DVec3 pos, string toId) => pos = Converted(pos, toId).Pos;

    public void Convert(ref DVec3 pos, ref DQuat quat, string toId)
    {
        (pos, var turn) = Converted(pos, toId);
        quat = turn * quat;
    }

    public void Convert(ref DVec3 pos, ref DQuat quat, ref DVec3 direction, string toId)
    {
        (pos, var turn) = Converted(pos, toId);
        quat = turn * quat;
        direction = direction.Rotate(turn);
    }

    /// <summary>Illuminance of the sun without atmosphere, at the reference body.</summary>
    public double SunE() => SunEAt(SunDist);
    /// <summary>The same at a true position.</summary>
    public double SunE(in DVec3 at) => SunEAt((_states[Sun].RefPos - at).Length);

    private static double SunEAt(double distance)
    {
        var k = Bodies.AU / Math.Max(distance, 1e9);
        return SunE1 * k * k;
    }

    /// <summary>Date in UTC (jd ≈ TT).</summary>
    public DateTime Date => DateTime.UnixEpoch.AddMilliseconds((Jd - 2440587.5) * 86400000);

    /// <summary>Travel time of a radio signal to earth in seconds.</summary>
    public double LightDelayToEarth(in DVec3 at) => (BodyPos("earth") - at).Length / LightSpeed;
}
