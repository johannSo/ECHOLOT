using Echolot.Core.Maths;

namespace Echolot.Core.Game;

/// <summary>
/// Port of the landing gear part of src/entities/shipView.ts: how deep the ship sinks into its legs, and how far each leg
/// is pressed in so that every plate lies on the ground. The ship is drawn <see cref="Sink"/> below ShipState.Pos.
/// </summary>
public sealed class Suspension(GameCore g)
{
    private const double LowestPress = -0.24, HighestPress = 0.42, SteepestPlate = 0.24;

    /// <summary>Sinking of the hull in m.</summary>
    public double Sink { get; private set; }
    /// <summary>Per leg: pressed in by so many m, and turn of the plate in ship axes.</summary>
    public readonly double[] Press = new double[4];
    public readonly DQuat[] Tilt = [DQuat.Identity, DQuat.Identity, DQuat.Identity, DQuat.Identity];

    private readonly double[] _rest = new double[4];
    private readonly DQuat[] _restTilt = [DQuat.Identity, DQuat.Identity, DQuat.Identity, DQuat.Identity];
    private readonly double[] _gap = new double[4];
    private double _restSink, _bounce, _bounceV, _legs;
    private bool _planted;
    private string _plantRef = "";
    private DVec3 _plantPos;

    /// <summary>The ship has touched down with this vertical speed in m/s.</summary>
    public void Hit(double speed) => _bounceV = Math.Max(_bounceV, Math.Min(3, speed));

    public void LiftOff() => _planted = false;

    /// <summary>True in the frame in which the feet found their place on the ground.</summary>
    /// <param name="give">How much the ground gives way under the plates, 0…1.</param>
    public bool Update(double dt, double give)
    {
        var s = g.Ship;
        // The story may have moved the ship.
        if (_planted && (_plantRef != g.World.Ref.Id || _plantPos.DistanceToSq(s.Pos) > 0.25)) _planted = false;
        var planted = s.Landed && !_planted && Plant(give);
        if (!s.Landed) _planted = false;
        if (dt > 0)
        {
            var n = Math.Max(1, (int)Math.Ceiling(dt / 0.01));
            var h = dt / n;
            for (var i = 0; i < n; i++)
            {
                _bounceV += (-64 * _bounce - 9.5 * _bounceV) * h;
                _bounce = MathX.Clamp(_bounce + _bounceV * h, -0.05, 0.3 - MathX.Clamp(_restSink, 0, 0.25) * 0.5);
            }
            _legs = MathX.Damp(_legs, s.Landed ? 1 : 0, s.Landed ? 9 : 4, dt);
        }
        if (g.Mode == "menu") _legs = _bounce = _bounceV = 0;
        Sink = _legs * _restSink + _legs * _bounce;
        var down = s.Gear > 0.98 ? _legs : 0;
        for (var i = 0; i < 4; i++)
        {
            Press[i] = down * (_rest[i] + _bounce);
            Tilt[i] = DQuat.Identity.Slerp(_restTilt[i], down);
        }
        return planted;
    }

    /// <summary>Once when touching down: spring travel and turn of the plates from the ground below every foot.</summary>
    private bool Plant(double give)
    {
        if (g.Ground is not { } terrain) return false;
        var s = g.Ship;
        var toShip = s.Quat.Inverse();
        double highest = -9, lowest = 9;
        for (var i = 0; i < 4; i++)
        {
            _gap[i] = terrain.Altitude(Foot(i));
            highest = Math.Max(highest, _gap[i]);
            lowest = Math.Min(lowest, _gap[i]);
        }
        // All four plates stay within their travel: first deep enough for the highest foot, but not deeper than the leg on the highest ground can give.
        double from = highest + LowestPress, to = 0.40 + lowest;
        _restSink = MathX.Clamp(from > to ? (from + to) / 2 : MathX.Clamp(0.05 + Math.Max(0, highest), from, to), -0.2, 0.34);
        for (var i = 0; i < 4; i++)
        {
            _rest[i] = MathX.Clamp(_restSink - _gap[i] - 0.035 * give, LowestPress, HighestPress);
            var normal = terrain.NormalAt(Foot(i), 0.4).Rotate(toShip);
            var tilt = DQuat.FromUnitVectors(DVec3.UnitY, normal);
            var angle = 2 * Math.Acos(Math.Min(1, Math.Abs(tilt.W)));
            _restTilt[i] = angle > SteepestPlate ? tilt.Slerp(DQuat.Identity, 1 - SteepestPlate / angle) : tilt;
        }
        _plantRef = g.World.Ref.Id;
        _plantPos = s.Pos;
        return _planted = true;
    }

    /// <summary>True position of a foot of the unloaded gear.</summary>
    public DVec3 Foot(int i) => g.Ship.Feet[i].Rotate(g.Ship.Quat) + g.Ship.Pos;
}
