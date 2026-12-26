using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Core.Game;

/// <summary>
/// Port of the class DustRing in src/render/ring.ts: the dust under the hammer of a prospector, three blows and the flat ring
/// that runs over the ground. Everything in the picture follows from the time and the heights sampled here; the machines
/// (src/entities/schuerfer.ts) call Prepare, Blow and Launch, and Late once per frame. speed: of the front in m/s.
/// </summary>
public sealed class DustRing(GameCore g, double speed = 9)
{
    /// <summary>Grid of heights below the ring: directions, radii, reach in m.</summary>
    public const int Around = 48, Out = 14;
    public const double Reach = 11.5;
    /// <summary>Way of the front in m.</summary>
    public const double End = 10;
    /// <summary>Points sampled per frame while there is time (the phase in which the machine digs in).</summary>
    private const int PerFrame = 70;
    private const double Never = -100;

    private readonly double[] _blows = [Never, Never, Never, Never, Never];
    private double _ring = Never, _last = Never;
    private string _body = "";

    /// <summary>Share of the sunlight that reaches a true position past the mountains; null = ask the terrain.</summary>
    public Func<DVec3, double>? SunLit { get; set; }

    public double Speed => speed;
    /// <summary>Middle of the ring, true position; its axes: x east, y up, z south.</summary>
    public DVec3 At { get; private set; } = new(1e99, 0, 0);
    public DQuat Turn { get; private set; } = DQuat.Identity;
    /// <summary>Height of the ground relative to the level through At, in m; one row per radius.</summary>
    public float[] Heights { get; } = new float[Around * Out];
    /// <summary>How many of the heights are up to date.</summary>
    public int Sampled { get; private set; } = Around * Out;
    /// <summary>Grows whenever the heights are complete again.</summary>
    public int Version { get; private set; }

    public bool WallVisible { get; private set; }
    public bool GrainsVisible { get; private set; }
    /// <summary>Clock of the grains in s, and when the ring (0) and the blows (1 to 4) began.</summary>
    public double Time { get; private set; } = 100;
    public ReadOnlySpan<double> Blows => _blows;
    /// <summary>Radius of the front in m, how upright the wall still is, density.</summary>
    public double Front { get; private set; }
    public double Fall { get; private set; } = 1;
    public double Density { get; private set; } = 1;
    public DVec3 Color { get; private set; }
    public double Lit { get; private set; } = 1;
    public double Gravity { get; private set; } = 1.6;
    /// <summary>There is air that carries fine dust.</summary>
    public bool Air { get; private set; }

    /// <summary>Samples the ground at this place, spread over the next frames.</summary>
    public void Prepare(in DVec3 at)
    {
        if (At.DistanceToSq(at) < 1e-4 && _body == g.World.Ref.Id) return;
        At = at;
        _body = g.World.Ref.Id;
        Sampled = 0;
        Array.Fill(_blows, Never);
        _ring = _last = Never;
    }

    /// <summary>Blow n of the hammer (1 to 3); 4 = the hull sinks down.</summary>
    public void Blow(in DVec3 at, int n)
    {
        Prepare(at);
        _blows[n] = _last = Time;
    }

    public void Launch(in DVec3 at)
    {
        Prepare(at);
        _ring = _blows[0] = _last = Time;
    }

    public void Late(double dt, double gravity)
    {
        Time += dt;
        var body = g.World.Ref;
        var terrain = g.Ground;
        var on = Time - _last < 2.6 && _body == body.Id && terrain is not null;
        if (Sampled < Heights.Length && terrain is not null) Sample(terrain, on ? int.MaxValue : PerFrame);
        if (!on)
        {
            WallVisible = GrainsVisible = false;
            return;
        }
        if (At.LengthSq < 1e30)
        {
            var up = At.Normalized();
            Turn = MathX.LookQuat(MathX.EastNorth(up).North, up);
        }
        var tint = Looks.Get(body.Style).Tint;
        Color = new DVec3(tint[0], tint[1], tint[2]) * (tint[0] < 0.2 ? 4.6 : tint[0] < 0.4 ? 2.4 : 1.5);
        Lit = SunLit?.Invoke(At) ?? terrain?.SunLit(At) ?? 1;
        Gravity = gravity;
        Air = body.Atmo is { P0: > 50 };
        var r = (Time - _ring) * speed;
        var end = Math.Max(0, r - End) / speed;
        WallVisible = _ring > -50 && end < 0.4;
        Front = Math.Min(r, End + 0.25);
        Fall = Math.Max(0, 1 - end * end * 9);
        Density = Math.Min(1, r / 0.6) * (1 - Math.Min(1, end / 0.35)) * (1.05 - 0.03 * Math.Min(r, End));
        GrainsVisible = true;
    }

    private void Sample(ITerrain terrain, int points)
    {
        var up = At / At.Length;
        var (east, north) = MathX.EastNorth(up);
        for (; points > 0 && Sampled < Heights.Length; points--, Sampled++)
        {
            int i = Sampled % Around, j = Sampled / Around;
            double a = (double)i / Around * 6.283185307, r = (double)j / (Out - 1) * Reach;
            var p = At.AddScaled(east, Math.Cos(a) * r).AddScaled(north, Math.Sin(a) * r);
            p = p.WithLength(g.World.Ref.R + terrain.HeightAt(p));
            Heights[Sampled] = (float)(p - At).Dot(up);
        }
        if (Sampled == Heights.Length) Version++;
    }
}
