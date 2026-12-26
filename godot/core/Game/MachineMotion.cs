using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Core.Game;

/// <summary>
/// Port of the springs and joints of a prospector in src/entities/schuerfer.ts (animate and hammer of the class MachineFx):
/// what only the eye needs to know of how its parts stand. All values are relative to the model at rest.
/// </summary>
/// <remarks>
/// Whoever draws the machine turns and moves its nodes: the hull by <see cref="Rise"/>, <see cref="Pitch"/> and
/// <see cref="Roll"/>; wheels, feet and hammer up and down; the horn around its foot; every leaf around its hinge.
/// </remarks>
public sealed class MachineMotion
{
    public const int Wheels = 6, Leaves = 6;
    /// <summary>Radius of a wheel, half the gauge, both in m.</summary>
    public const double WheelRadius = 0.2, Gauge = 0.505;
    /// <summary>Place of the hammer ahead of the middle, in m.</summary>
    public const double StrikeAhead = 0.275;
    /// <summary>How far the horn of a dead machine hangs, in rad.</summary>
    private const double Sag = -0.62;
    private const double LeafAngle = 70 * Math.PI / 180;

    /// <summary>Wheels from front to back, first the left ones: rad_L1 … rad_R3.</summary>
    private static readonly double[] WheelZ = [-0.58, 0.03, 0.62];
    /// <summary>How far the leaves of a dead machine are open.</summary>
    private static readonly double[] Limp = [0.18, 0.5, 0.72, 0.85, 0.42, 0.26];

    private readonly Prospector x;
    /// <summary>Height of the ground below each wheel, against the wheel at rest.</summary>
    private readonly double[] _ground = new double[Wheels];
    /// <summary>Rise, pitch and roll of the hull and their speeds.</summary>
    private readonly double[] _spring = new double[6];
    private readonly double[] _goal = new double[3];
    private readonly double[] _open = new double[Leaves];
    private double _sag, _sagSpeed, _speed;
    private DVec3 _at = new(1e99, 0, 0);

    public MachineMotion(Prospector machine)
    {
        x = machine;
        Foot = x.Phase == MachinePhase.Listen ? 1 : 0;
        if (!x.Off || x.Dead <= 5) return;
        _sag = Sag;
        Limp.CopyTo(_open, 0);
        Foot = 1;
    }

    /// <summary>Hull: up in m, turn around X and Z in rad.</summary>
    public double Rise { get; private set; }
    public double Pitch { get; private set; }
    public double Roll { get; private set; }
    /// <summary>0 = feet up … 1 = standing on them; also darkens the ground below them.</summary>
    public double Foot { get; private set; }
    /// <summary>Feet and hammer against the hull, in m.</summary>
    public double FeetY { get; private set; }
    public double HammerY { get; private set; }
    /// <summary>Turn of the horn around Y, then around X.</summary>
    public double HornYaw { get; private set; }
    public double HornPitch { get; private set; }
    /// <summary>Up in m and turn around X in rad.</summary>
    public double[] WheelY { get; } = new double[Wheels];
    public double[] WheelTurn { get; } = new double[Wheels];
    /// <summary>Turn around the hinge, in rad.</summary>
    public double[] LeafTurn { get; } = new double[Leaves];

    /// <summary>Blow n (1 to 3) of the hammer throws the hull up.</summary>
    public void Blow(int n)
    {
        _spring[3] += n == 3 ? 0.55 : 0.3;
        _spring[4] += (n == 3 ? 0.5 : 0.25) * ((n & 1) != 0 ? 1 : -0.6);
    }

    /// <summary>The beam has hit: the hull ducks.</summary>
    public void Hit() => _spring[4] -= 0.5;

    /// <param name="dt">Game time since the last frame.</param>
    /// <param name="time">Clock of everything that trembles, in s.</param>
    /// <param name="ground">Terrain below the machine.</param>
    /// <param name="radius">Reference radius of the body.</param>
    public void Step(double dt, double time, ITerrain ground, double radius)
    {
        // Seconds since the end, or -1.
        var dead = x.Off ? x.Dead : -1;
        var step = Math.Min(dt, 0.05);
        Drive(dt, time, ground, radius);
        Hull(dt, step, time, dead);
        Horn(dt, step, time, dead);
    }

    /// <summary>Way divided by the radius; every wheel follows its own piece of ground.</summary>
    private void Drive(double dt, double time, ITerrain ground, double radius)
    {
        if (_at.DistanceToSq(x.Pos) > 6e-4 || x.Turn != 0)
        {
            _at = x.Pos;
            for (var i = 0; i < Wheels; i++)
            {
                var p = new DVec3(i < 3 ? -Gauge : Gauge, 0, WheelZ[i % 3]).Rotate(x.Quat) + x.Pos;
                _ground[i] = MathX.Clamp(radius + ground.HeightAt(p) - p.Length, -0.1, 0.1);
            }
        }
        var jerk = x.Order.Fixed && x is { Phase: MachinePhase.Drive, Awake: true, T: > 0.3 and < 1.9 } ? Math.Max(0, Math.Sin(x.T * 9)) * 0.05 : 0;
        for (var i = 0; i < Wheels; i++)
        {
            WheelY[i] = MathX.Damp(WheelY[i], _ground[i], 14, dt);
            WheelTurn[i] = -((i < 3 ? x.WayLeft : x.WayRight) / WheelRadius) - (i == 4 ? jerk * 3 * Math.Sin(time * 7) : 0);
        }
    }

    /// <summary>Sprung against blows, starting and braking; on its feet it stands a little higher.</summary>
    private void Hull(double dt, double step, double time, double dead)
    {
        var s = _spring;
        var o = _ground;
        var down = x.Phase is MachinePhase.Anchor or MachinePhase.Hammer || (x.Phase == MachinePhase.Listen && x.T < x.ListenTime - 0.35) || x.Off;
        var was = Foot;
        Foot = MathX.Clamp(Foot + (down ? 1 : -1) * dt / 0.5, 0, 1);
        if (was < 0.8 && Foot >= 0.8) s[3] += 0.12;
        var slump = dead >= 0 ? MathX.Smoothstep(0.7, 1.3, dead) : 0;
        var average = (o[0] + o[1] + o[2] + o[3] + o[4] + o[5]) / 6;
        var pull = dt > 0 ? (x.V - _speed) / Math.Max(dt, 0.008) : 0;
        _speed = x.V;
        _goal[0] = average + 0.022 * MathX.Smoothstep(0.75, 1, Foot) - 0.045 * slump;
        _goal[1] = (o[0] + o[3] - o[2] - o[5]) * 0.25 + MathX.Clamp(pull, -2, 2) * 0.014 - 0.03 * slump;
        _goal[2] = (o[3] + o[4] + o[5] - o[0] - o[1] - o[2]) * 0.18 + 0.045 * slump;
        for (var i = 0; i < 3; i++)
        {
            s[i + 3] += ((_goal[i] - s[i]) * 260 - s[i + 3] * 17) * step;
            s[i] = MathX.Clamp(s[i] + s[i + 3] * step, -0.12, 0.12);
        }
        double buzz = 0;
        // Somebody holds it from behind: it tugs.
        if (x is { Plus: > 0, Phase: MachinePhase.Listen }) buzz = 0.004 + 0.004 * Math.Sin(time * 7);
        else if (x.Lit) buzz = 0.0035 * x.Fill;
        else if (dead is >= 0 and < 1) buzz = 0.005 * (1 - dead);
        Rise = s[0] + buzz * Math.Sin(time * 211);
        Pitch = s[1];
        Roll = s[2] + buzz * Math.Sin(time * 173);
        FeetY = -0.18 * MathX.Smoothstep(0, 1, Foot) - s[0];
        HammerY = -Stroke() - (x.Phase == MachinePhase.Hammer ? s[0] : 0);
    }

    /// <summary>Open while it listens; the leaves flutter in the beam, and in the end it hangs.</summary>
    private void Horn(double dt, double step, double time, double dead)
    {
        var listens = x.Phase == MachinePhase.Listen;
        if (dead >= 0)
        {
            _sagSpeed += ((Sag - _sag) * 46 - _sagSpeed * 5.5) * step * MathX.Smoothstep(0.25, 0.6, dead);
            _sag += _sagSpeed * step;
        }
        HornYaw = -x.HornYaw;
        HornPitch = _sag + (listens ? 0.05 * Math.Sin(time * 1.7) : 0);
        var flutter = x.Lit ? 0.02 + 0.09 * x.Fill : dead is >= 0 and < 4 ? 0.12 * Math.Max(0, 1 - dead * 1.3) : 0;
        for (var i = 0; i < Leaves; i++)
        {
            var to = x.Off ? Limp[i] : listens && x.T > 0.045 * i ? 1 : 0;
            _open[i] = x.Off ? MathX.Damp(_open[i], to, 2.6, dt) : MathX.Clamp(_open[i] + (to > _open[i] ? dt / 0.3 : -dt / 0.14), 0, 1);
            var k = _open[i];
            var e = x.Off ? k : k * k * (3 - 2 * k) + 0.1 * Math.Sin(k * Math.PI) * (listens ? 1 : 0);
            LeafTurn[i] = LeafAngle * e + flutter * Math.Sin(time * (61 + 7 * i) + i);
        }
    }

    /// <summary>Stroke of the hammer, downwards in m: it draws up, falls and bounces back.</summary>
    private double Stroke()
    {
        if (x.Phase != MachinePhase.Hammer) return x.Phase == MachinePhase.Listen ? -0.02 * (1 - MathX.Saturate(x.T / 0.3)) : 0;
        const double fall = 0.075, bounce = 0.12, draw = 0.14;
        var blows = MachineRules.Blows;
        double y = 0;
        for (var i = 0; i < blows.Length; i++)
        {
            var last = i == blows.Length - 1;
            double u = x.T - blows[i], deep = last ? 0.35 : 0.33, up = last ? 0.045 : 0.03;
            if (u < -fall) return -up * MathX.Saturate((u + fall + draw) / draw);
            if (u < 0)
            {
                var k = 1 + u / fall;
                return -up + (deep + up) * k * k;
            }
            if (u >= bounce) continue;
            var back = 1 - u / bounce;
            y = deep * back * back;
            if (last || x.T < blows[i + 1] - fall) return y;
        }
        return y;
    }
}
