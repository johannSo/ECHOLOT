using Echolot.Core.Maths;

namespace Echolot.Core.Game;

/// <summary>
/// Port of src/entities/ship/chase.ts: camera behind the ship. The ship runs a little ahead of it when turning and
/// accelerating, there is room in the direction of view, and the ground is avoided. Everything that lags is kept in ship
/// axes and therefore survives a new reference body and jumps. Runs after <see cref="Flight"/> and replaces its simple view.
/// </summary>
public sealed class ChaseCam(GameCore g)
{
    private static readonly double[] SightLine = [0.35, 0.65, 1];

    private DVec3 _turn, _offset;
    private double _lift, _near = -1;
    private int _lastFrame;

    /// <param name="sink">How far the ship is drawn below its position, in m (suspension).</param>
    public void Update(double dt, Flight flight, double sink)
    {
        var s = g.Ship;
        var v = g.View;
        var up = s.Pos.Normalized();
        if (g.FrameNo - _lastFrame > 2)
        {
            _turn = _offset = DVec3.Zero;
            _lift = 0;
            _near = -1;
        }
        _lastFrame = g.FrameNo;

        _turn = _turn.Lerp(s.Rate * 0.3, 1 - Math.Exp(-3.2 * dt));
        var ahead = g.Mode == "cruise" ? new DVec3(0, 0, -2.6 * s.ThrMain) : flight.Accel.ClampLength(0, 26) * 0.13;
        _offset = _offset.Lerp(ahead, 1 - Math.Exp(-2 * dt));

        var ground = MathX.Saturate(1 - s.Alt / 4000) * (g.World.Ref.Landable ? 1 : 0);
        _near = _near < 0 ? ground : MathX.Damp(_near, ground, 2.5, dt);

        // In space it follows the attitude of the ship, near the ground the horizon is level.
        var q = s.Quat * DQuat.FromAxisAngle(DVec3.UnitY, -_turn.Y) * DQuat.FromAxisAngle(DVec3.UnitX, -_turn.X) * DQuat.FromAxisAngle(DVec3.UnitZ, -_turn.Z * 1.4);
        if (_near > 0.01)
        {
            var level = new DVec3(0, 0, -1).Rotate(q);
            level = level.AddScaled(up, -level.Dot(up));
            if (level.LengthSq > 1e-3) q = q.Slerp(MathX.LookQuat(level.Normalized(), up), _near);
        }
        var chase = flight.Chase;
        var ship = s.Pos.AddScaled(DVec3.UnitY.Rotate(s.Quat), -sink);
        q = q * DQuat.FromAxisAngle(DVec3.UnitY, chase.Yaw) * DQuat.FromAxisAngle(DVec3.UnitX, -chase.Pitch);
        v.Pos = (ship + new DVec3(0, 0, chase.Dist).Rotate(q) - _offset.Rotate(s.Quat)).AddScaled(flight.ShakeOff.Rotate(s.Quat), 5);
        AvoidGround(dt, ship, up);

        // Looks slightly above the ship and ahead of it: the ship stands in the lower third.
        var side = 1 - MathX.Smoothstep(0.9, 1, Math.Abs(Math.Cos(chase.Yaw)));
        var look = ship.AddScaled(DVec3.UnitY.Rotate(q), chase.Dist * 0.085)
            .AddScaled(new DVec3(0, 0, -1).Rotate(s.Quat), chase.Dist * 0.10 * side + (s.Landed ? 0 : 1.2));
        v.Quat = MathX.LookQuat((look - v.Pos).Normalized(), DVec3.UnitY.Rotate(q));
        v.Near = 0.3;
        v.Fov = g.Settings.Fov * (1 + 0.05 * MathX.Clamp(s.ThrMain, 0, 1)) * 0.9;
        v.Focus = ship;
        v.FocusOn = true;
    }

    /// <summary>Keeps camera and line of sight clear: rises fast, comes down slowly.</summary>
    private void AvoidGround(double dt, in DVec3 ship, in DVec3 up)
    {
        var v = g.View;
        double need = 0;
        if (g.Ground is { } terrain && g.Ship.Alt < 3000)
        {
            foreach (var t in SightLine)
            {
                var c = (t == 1 ? 1.5 : 0.4) - terrain.Altitude(ship.Lerp(v.Pos, t));
                if (c > 0) need = Math.Max(need, c / t);
            }
        }
        _lift = dt > 0 ? MathX.Damp(_lift, need, need > _lift ? 9 : 1.4, dt) : need;
        v.Pos = v.Pos.AddScaled(up, Math.Max(_lift, 0));
        if (need > _lift + 1.2) v.Pos = v.Pos.AddScaled(up, need - _lift - 1.2);
    }
}
