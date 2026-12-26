using Echolot.Core.Creatures;
using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Core.Game;

/// <summary>
/// Port of the class Herd in src/entities/cloudlife.ts: the herd of floaters on Jupiter at 1 bar. It settles in clear air in
/// front of the ship and stays there as long as somebody is near. For the story it is the place "jupiter_wolken" with the
/// calls begin, end and sync.
/// </summary>
public sealed class FloaterHerd : ISite
{
    public const string Id = "jupiter_wolken";
    /// <summary>Radius of the clearing in m: reaches beyond the approach from 7 km.</summary>
    private const double Clear = 11000;

    /// <summary>
    /// x across, y height, z towards the viewer, diameter (m). A lead animal with calves, a loose group, a giant in the cloud,
    /// distant animals as dots.
    /// </summary>
    private static readonly (DVec3 Position, double Diameter)[] Animals =
    [
        (new(0, 0, 0), 210), (new(-150, -95, 95), 26), (new(-172, -60, 60), 17), (new(128, 118, 70), 34),
        (new(165, 78, 20), 12), (new(112, -160, 90), 21), (new(370, 190, -520), 128), (new(-560, -170, -380), 92),
        (new(-330, 330, -1150), 150), (new(1250, -420, -1500), 640), (new(760, 520, -2600), 170), (new(-1500, 120, -2900), 240),
        (new(-1720, 300, -3300), 110), (new(2700, 640, -5200), 260), (new(-900, 1050, -4600), 190), (new(-3300, -260, -6400), 330),
    ];
    private static readonly double[] Heights = [7000, 5500, 4200, 3000, 1500, 0];

    private readonly GameCore g;
    private readonly Func<FloaterOptions, GameTask<Floaters>> _make;
    private readonly RetryPause _retry = new();
    private readonly CreatureContext _context = new();
    private readonly double[] _offset = new double[Animals.Length];
    private readonly DVec3[] _push = new DVec3[Animals.Length];
    private bool _want, _busy;
    private double _syncTo, _near, _wait;
    private DVec3 _pos;
    private DQuat _quat = DQuat.Identity, _inverse = DQuat.Identity;
    private double _yaw;
    private int _count;
    /// <summary>Place the pilot's herd has, still to be taken.</summary>
    private double[]? _given;

    public Place Place { get; } = new() { Id = Id, Body = "jupiter", Name = new LText("Jupiter, Wolken", "Jupiter, clouds"), Pads = [] };
    public DVec3 Origin => _pos;
    public DQuat Quat => _quat;

    /// <summary>The animals, or null.</summary>
    public Floaters? Animal { get; private set; }
    public bool Ready { get; private set; }
    /// <summary>The herd has a place and is drawn.</summary>
    public bool Placed { get; private set; }
    /// <summary>How much all of them breathe together, 0…1.</summary>
    public double Synced { get; private set; }
    /// <summary>Distance to the nearest animal in m.</summary>
    public double Distance => Placed ? _near : double.PositiveInfinity;

    internal IReadOnlyList<DVec3> Push => _push;
    internal CreatureContext Context => _context;

    public FloaterHerd(GameCore g, Func<FloaterOptions, GameTask<Floaters>> make)
    {
        this.g = g;
        _make = make;
    }

    private Clouds? Clouds => g.Get<Clouds>("clouds");
    /// <summary>The ship in flight, otherwise the camera.</summary>
    private DVec3 Visitor => g.Mode == "flight" ? g.Ship.Pos : g.View.Pos;

    /// <summary>
    /// For the crew: where the herd stands at the pilot's (null = nowhere yet), and "put" to bring it to the same place.
    /// V: latitude, longitude, distance from the middle, rotation. N: how many places it has had.
    /// </summary>
    public sealed record Whereabouts(double[] V, int N);

    public object? Call(string api, params object?[] args)
    {
        switch (api)
        {
            case "begin":
                _want = true;
                break;
            case "end":
                _want = false;
                _syncTo = 0;
                break;
            case "sync":
                _syncTo = args is [false, ..] ? 0 : 1;
                break;
            case "where":
                if (!Placed) return null;
                var (lat, lon) = MathX.DirToLatLon(_pos);
                return new Whereabouts([lat, lon, _pos.Length, _yaw], _count);
            case "put":
                if (args is [double[] { Length: >= 4 } v, ..]) _given = v;
                break;
        }
        return null;
    }

    /// <summary>
    /// "schweber" = middle of the nearest animal; "schweber_ziel" = 220 m below: who flies there has the animal above the
    /// console and sees its tentacles from below; two single animals for further recordings.
    /// </summary>
    public DVec3? Anchor(string name)
    {
        if (!Ready || !Placed) return null;
        switch (name)
        {
            case "schweber_2": return World(6);
            case "schweber_klein": return World(1);
            case "schweber": return World(Nearest());
            case "schweber_ziel":
                var o = World(Nearest());
                return o.AddScaled(o.Normalized(), -220);
            default: return null;
        }
    }

    private DVec3 World(int i) => Animal!.Herd[i].Position.Rotate(_quat) + _pos;

    /// <summary>The nearest animal that is no calf.</summary>
    private int Nearest()
    {
        var at = (Visitor - _pos).Rotate(_inverse);
        var herd = Animal!.Herd;
        var best = 0;
        var distance = 1e12;
        for (var i = 0; i < herd.Length; i++)
        {
            if (herd[i].Diameter < 90) continue;
            var d = herd[i].Position.DistanceTo(at);
            if (d >= distance) continue;
            distance = d;
            best = i;
        }
        _near = distance;
        return best;
    }

    /// <summary>The herd leaves.</summary>
    public void Leave()
    {
        if (Animal is not null)
        {
            if (Clouds is { } clouds) clouds.Field.ClearingR = 0;
            Animal.Dispose();
            Animal = null;
        }
        Ready = Placed = false;
        Synced = _syncTo = 0;
    }

    public void Update(double dt)
    {
        if (Clouds is not { } clouds) return;
        var alt = g.Altitude(g.View.Pos);
        if (Animal is null)
        {
            if (!_busy && _retry.Due && alt < (_want ? 3e5 : 9e4)) _ = Load();
            return;
        }
        if (alt > 6e5)
        {
            Leave();
            return;
        }
        if (!Ready) return;
        if (_given is { } given)
        {
            _given = null;
            _pos = MathX.LatLonToDir(given[0], given[1]) * given[2];
            Stand(clouds, given[3]);
        }
        var field = clouds.Field;
        if (Placed) field.ClearingR = Math.Min(Clear, field.ClearingR + dt * Clear / 8);
        Synced = MathX.Damp(Synced, _syncTo, 0.5, dt);
        var herd = Animal.Herd;
        for (var i = 0; i < herd.Length; i++) herd[i].Delay = 0.05 * (_offset[i] % 1) + (1 - Synced) * _offset[i];
        _wait -= dt;
        if (!Placed || (_wait <= 0 && Nearest() >= 0 && _near > 26e3))
        {
            if (_wait <= 0)
            {
                _wait = 0.5;
                // In a crew only the pilot looks for a place.
                if (clouds.Enabled && alt < 26e3 && g.Crew is not { Pilot: false }) Settle(clouds);
            }
            if (!Placed) return;
        }
        if (g.Mode == "flight") Touch(dt);
    }

    /// <summary>The skin gives way: ship and animal push each other apart gently.</summary>
    private void Touch(double dt)
    {
        var s = g.Ship;
        var at = (s.Pos - _pos).Rotate(_inverse);
        var herd = Animal!.Herd;
        for (var i = 0; i < herd.Length; i++)
        {
            var f = herd[i];
            var d = at - f.Position;
            var length = d.Length;
            var depth = f.Diameter * 0.5 + 9 - length;
            if (depth > 0 && length > 0.1)
            {
                d /= length;
                _push[i] = _push[i].AddScaled(d, -Math.Min(6, depth) * 0.35 * dt * (90 / f.Diameter + 0.2));
                d = d.Rotate(_quat);
                var into = s.Vel.Dot(d);
                if (into < 0) s.Vel = s.Vel.AddScaled(d, -into * (1 - Math.Exp(-dt * (2 + depth))));
                s.Vel = s.Vel.AddScaled(d, Math.Min(20, depth) * 1.5 * dt);
            }
            f.Position = f.Position.AddScaled(_push[i], dt);
            _push[i] *= Math.Exp(-dt * 0.35);
        }
    }

    private async GameTask Load()
    {
        _busy = true;
        try
        {
            var made = await _make(new FloaterOptions { Herd = Animals, Sinkers = g.Settings.Quality == "niedrig" ? 300 : 700, SinkerBox = 420, Seed = 9 });
            if (g.World.Ref.Id != "jupiter")
            {
                made.Dispose();
                return;
            }
            _retry.Ok();
            Animal = made;
            for (var i = 0; i < Animals.Length; i++) _offset[i] = (i * 0.618034 + 0.13) % 1;
            Array.Clear(_push);
            Ready = true;
        }
        catch (Exception e)
        {
            _retry.Fail();
            g.Warn("Schweber", e);
        }
        finally
        {
            _busy = false;
        }
    }

    /// <summary>
    /// Looks for free space ahead: little cloud at the place and on the way there, behind it rather a dark gap than a bright
    /// wall of cloud, the sun from the side.
    /// </summary>
    private void Settle(Clouds clouds)
    {
        clouds.Field.ClearingR = 0;   // the clouds as they really are
        var p = Visitor;
        var up = p.Normalized();
        var ahead = (-DVec3.UnitZ).Rotate(g.Mode == "flight" ? g.Ship.Quat : g.View.Quat);
        ahead = ahead.AddScaled(up, -ahead.Dot(up));
        if (ahead.LengthSq < 0.01) ahead = new DVec3(up.Z, 0, -up.X);
        ahead = ahead.Normalized();
        var right = ahead.Cross(up);
        var altitude = g.Altitude(p);
        var R = p.Length - altitude;
        var from = Math.Min(9000, altitude);
        var sun = g.Light.SunDir;
        var best = -1e9;
        for (var i = 0; i < 90; i++)
        {
            double angle = (i % 15 / 14.0 - 0.5) * 2.0, distance = 6400 + 900 * (i % 3), h = Heights[i / 15];
            var way = ahead * Math.Cos(angle) + right * Math.Sin(angle);
            // At eye level if possible: the ship comes from 6.5 km, and from above outline and tentacles would be missing.
            var q = -Math.Abs(angle) * 0.35 - (7000 - h) * 2e-4;
            q -= Cloud(distance, h) * 5 + Cloud(distance, h + 700) * 2 + Cloud(distance, h - 900) * 2 + Cloud(distance + 1100, h) * 1.5 + Cloud(distance - 1100, h) * 2;
            for (var k = 1; k < 5; k++) q -= Cloud(distance * k / 5, from + (h - from) * k / 5) * 1.6;
            q -= 0.5 * Math.Max(Cloud(distance + 7000, h - 1500), Cloud(distance + 12000, h - 500));
            q += 0.35 * (1 - Math.Abs(sun.Dot(ahead) * Math.Cos(angle) + sun.Dot(right) * Math.Sin(angle)));
            if (q <= best) continue;
            best = q;
            _pos = At(distance, h);

            DVec3 At(double d, double height) => p.AddScaled(way, d).WithLength(R + height);
            double Cloud(double d, double height) => clouds.Density(At(d, height));
        }
        Stand(clouds, p);
    }

    /// <summary>The herd stands across the line of sight of whoever is at this true position.</summary>
    private void Stand(Clouds clouds, in DVec3 viewer)
    {
        var towards = (viewer - _pos).Rotate(CloudFrame.At(_pos).Inverse());
        Stand(clouds, Math.Atan2(towards.X, towards.Z));
    }

    private void Stand(Clouds clouds, double yaw)
    {
        _yaw = yaw;
        _count++;
        _quat = CloudFrame.At(_pos) * DQuat.FromAxisAngle(DVec3.UnitY, yaw);
        _inverse = _quat.Inverse();
        var herd = Animal!.Herd;
        for (var i = 0; i < herd.Length; i++)
        {
            herd[i].Position = Animals[i].Position;
            _push[i] = DVec3.Zero;
        }
        Placed = true;
        clouds.Field.ClearingPos = _pos;
        Nearest();
    }

    /// <summary>For checks and recorded views: puts the herd at a true position, turned towards a viewer.</summary>
    public void Put(in DVec3 pos, in DVec3 viewer)
    {
        if (!Ready || Clouds is not { } clouds) return;
        _pos = pos;
        Stand(clouds, viewer);
    }

    public void Late(double dt)
    {
        if (Animal is not { } animals || !Placed || Clouds is not { } clouds) return;
        // The haze in front of them comes from the clouds alone (cloud_haze.gdshaderinc).
        if (dt > 0 || _near == 0) Nearest();
        clouds.OverlayZ = Math.Max(60, _near);
        _context.Fill(g, _pos - g.World.Camera, _quat);
        _context.Mood = Synced > 0.5 ? CreatureMood.Answer : CreatureMood.Calm;
        animals.Update(dt, _context);
    }
}
