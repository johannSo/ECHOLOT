using Echolot.Core.Maths;
using static Echolot.Core.Game.DiveLayout;

namespace Echolot.Core.Game;

/// <summary>Looking around, steering, current, collisions and camera of the diving capsule.</summary>
public sealed partial class Dive
{
    /// <summary>The eye in the axes of the capsule.</summary>
    public static readonly DVec3 Eye = new(0, 0.16, -0.02);
    /// <summary>Lamps on their booms, in the axes of the capsule.</summary>
    public static readonly DVec3[] LampSpots = [new(-0.98, -0.42, -1.12), new(0.98, -0.42, -1.12)];

    private static readonly (double X, double Z)[] Probe = [(0, 0), (1, 0), (-1, 0), (0, 1), (0, -1)];
    /// <summary>Length of the boom of the outside view (m).</summary>
    private const double Boom = 5.6;

    private DVec3 _p, _v, _current;
    private double _yaw, _pitch, _capsuleYaw, _capsulePitch, _capsuleRoll, _yawRate, _pendX, _pendY;
    private double _shake, _fov = 66, _lean, _stage, _driftWarn, _bumpT;
    /// <summary>1 = the capsule looks where the way through the ice goes, 0 = the player alone decides.</summary>
    private double _guided;
    private DQuat _boomTurn = DQuat.Identity;

    /// <summary>Direction the player looks in.</summary>
    public DVec3 Forward
    {
        get
        {
            var c = Math.Cos(_pitch);
            return new DVec3(Math.Sin(_yaw) * c, Math.Sin(_pitch), -Math.Cos(_yaw) * c);
        }
    }

    /// <summary>The current that carries the capsule and the snow (m/s).</summary>
    public DVec3 Current => _current;
    /// <summary>How much the capsule stirs up the water, 0…1: sparks light up around it.</summary>
    public double Stir { get; private set; }

    public void Update(double dt)
    {
        RunTweens(dt);
        if (_sayT >= 0) _sayT += dt;
        if (!Active || g.Mode != "dive" || !Ready) return;
        var free = Phase == DivePhase.Water && !Locked && g.Ui?.MenuOpen != true && dt > 0;
        if (free) Switches();
        Look(dt);
        if (Phase == DivePhase.Water) Swim(dt, free);
        else Shaft(dt);
        Live(dt);
        Camera(dt);
    }

    private void Switches()
    {
        var input = g.Input;
        if (input.Pressed("view"))
        {
            View = View == "inside" ? "chase" : "inside";
            _boomTurn = g.View.Quat;
            g.Events.Emit("camera", View);
        }
        if (input.Pressed("lights"))
        {
            Lamp = !Lamp;
            g.Events.Emit("lights", Lamp);
        }
        if (input.Pressed("rollRight")) Ping();
    }

    /// <summary>On the way through the ice: the wall passes, air rises from the melting ice.</summary>
    private void Shaft(double dt)
    {
        ShaftScroll += ShaftSpeed * dt;
        Thrust = 0.5;
        if (dt <= 0) return;
        var rate = ShaftSpeed > 0 ? 1.4 : 0.7;
        if (g.Rng.Next() < rate * dt * 9 && _p.Y > 3)
        {
            var a = g.Rng.Next() * 6.283;
            var y = _p.Y - 2.5 + g.Rng.Next() * 3;
            Bubbles.Emit(Math.Sin(a) * 1.55, y, Math.Cos(a) * 1.55, 0.008, 0.2, 0.3);
        }
        if (_p.Y < 3)
        {
            // A veil at the breakthrough
            for (var k = g.Rng.Next() < dt * 70 ? 2 : 0; k > 0; k--)
            {
                var f = Forward;
                var a = (g.Rng.Next() - 0.5) * 4.4;
                var y = _p.Y - 3.2 - g.Rng.Next();
                var r = g.Rng.Next();
                Bubbles.Emit(_p.X + f.X * 3 + f.Z * a, y, _p.Z + f.Z * 3 - f.X * a, 0.011 + 0.02 * (r * r * r), 0.5, 0.4);
            }
        }
        _shake = Math.Max(_shake, 0.10 + 0.012 * Math.Abs(ShaftSpeed));
    }

    private void Look(double dt)
    {
        var (lookX, lookY) = g.Input.Look();
        if (dt > 0)
        {
            _pendX += lookX;
            _pendY += lookY;
        }
        var share = 1 - Math.Exp(-dt * 20);
        double ax = _pendX * share, ay = _pendY * share;
        _pendX -= ax;
        _pendY -= ay;
        _yaw += ax;
        _pitch = MathX.Clamp(_pitch - ay, -1.3, 1.3);

        if (g.Get<Guide>("guide") is { Auto: true } guide && Phase == DivePhase.Water && dt > 0)
        {
            _pendX = _pendY = 0;
            TurnTo(guide.Pos, dt, 1.3, 0.9, 0.6);
        }
        // View of the script: the capsule turns too, so that the window stays in front of the motif.
        if (dt > 0 && Phase == DivePhase.Water && Story is { Cine: true, LookAt: { } motif }) TurnTo(motif, dt, 0.75, 0.6, 0.45);
        if (_guided > 0 && dt > 0)
        {
            var want = Phase == DivePhase.Ascent ? 0.12 : MathX.Lerp(0.06, -0.42, MathX.Smoothstep(-6, 6, _p.Y));
            _pitch = MathX.Damp(_pitch, want, 0.9 * _guided, dt);
        }

        // The capsule follows the head.
        var before = _capsuleYaw;
        _capsuleYaw += MathX.Clamp(MathX.WrapPi(_yaw - _capsuleYaw) * (1 - Math.Exp(-dt * 2.6)), -1.6 * dt, 1.6 * dt);
        var off = MathX.WrapPi(_yaw - _capsuleYaw);
        if (Math.Abs(off) > 0.55) _capsuleYaw = _yaw - MathX.Sign(off) * 0.55;
        _capsulePitch = MathX.Damp(_capsulePitch, MathX.Clamp(_pitch * 0.9, -1, 1), 2.2, dt);
        if (dt > 0) _yawRate = MathX.Damp(_yawRate, MathX.WrapPi(_capsuleYaw - before) / dt, 3, dt);
        double t = g.Time, sway = Phase == DivePhase.Water ? 1 : 0.4;
        _capsuleRoll = MathX.Damp(_capsuleRoll, MathX.Clamp(_yawRate * 0.16, -0.16, 0.16), 1.6, dt);
        Quat = DQuat.FromEuler(_capsulePitch + sway * 0.012 * Math.Sin(t * 0.43), -_capsuleYaw + sway * 0.008 * Math.Sin(t * 0.31),
            -_capsuleRoll + sway * 0.016 * Math.Sin(t * 0.37 + 1), EulerOrder.YXZ);
    }

    private IStoryGoal? Story => g.Get<IStoryGoal>("story");

    /// <summary>Turns the head gently towards a true point, with a limit for both speeds (rad/s).</summary>
    private void TurnTo(in DVec3 at, double dt, double rate, double side, double height)
    {
        var d = at - g.View.Pos;
        double yaw = Math.Atan2(d.X, -d.Z), pitch = Math.Atan2(d.Y, MathX.Hypot(d.X, d.Z)), share = 1 - Math.Exp(-dt * rate);
        _yaw += MathX.Clamp(MathX.WrapPi(yaw - _yaw) * share, -side * dt, side * dt);
        _pitch += MathX.Clamp((MathX.Clamp(pitch, -1, 1) - _pitch) * share, -height * dt, height * dt);
    }

    private void Swim(double dt, bool free)
    {
        if (dt <= 0) return;
        var input = g.Input;
        var guide = g.Get<Guide>("guide");
        var forward = Forward;
        var right = new DVec3(Math.Cos(_yaw), 0, Math.Sin(_yaw));
        var cine = Story?.Cine == true;
        var ahead = free ? input.Axis("back", "forward") : 0;
        var aside = free ? input.Axis("left", "right") : 0;
        var up = free ? input.Axis("down", "up") : 0;
        var way = (forward * ahead).AddScaled(right, aside * 0.8);
        way.Y += up * 0.75;
        if (Locked) way = new DVec3(0, 0.8, 0);
        if (free && guide is { Auto: true }) way = forward * (MathX.Clamp(guide.Dist / 22, 0.35, 1) * MathX.Smoothstep(0.2, 0.8, guide.Toward(forward)));
        if (free && guide is { Has: true } && up == 0 && way.LengthSq > 0.09)
        {
            // On the way stay below the keels of the ice instead of scraping along them.
            way.Y -= 0.55 * MathX.Smoothstep(9, 4, CeilingDistance) * MathX.Smoothstep(34, 70, guide.Dist) * guide.Toward(forward);
        }
        var m = way.Length;
        if (m > 1) way /= m;
        var boost = free && input.Held("boost") > 0.3;
        var brake = free && input.Held("brake") > 0.3;

        // Long ways: the screws run up while the bow points to the goal, and slow down by themselves before it.
        var far = Math.Max(TopSpeed, Math.Min(FarSpeed, guide is { Has: true } ? guide.Dist * 0.15 * guide.Toward(forward) : 0));
        var top = boost ? Math.Max(BoostSpeed, Math.Min(FarSpeed * 1.15, far * 1.45)) : far;

        // Stage at the wreck: in wide pictures LOT pulls the capsule gently in front of the readable side of the probe.
        var toWreck = _p.DistanceTo(Wreck.Middle);
        // With company everybody has a berth of their own.
        _stage = MathX.Damp(_stage, (cine || Berth is not null) && toWreck < 45 && Singers.State != SingState.Approach ? 1 : 0, Berth is null ? 0.7 : 1.6, dt);
        if (_stage > 0.02 && m < 0.1)
        {
            var back = _revealT >= 0 ? MathX.Smoothstep(0, 9, _revealT) : 0;
            var to = (Berth ?? Stage).AddScaled(new DVec3(-2.2, -1.5, 4.6), back) - _p;
            var d = to.Length;
            to *= Math.Min(Berth is not null && !cine ? 3.4 : 1.5, d * (Berth is null ? 0.32 : 0.45)) * _stage / Math.Max(d, 0.01);
            _v = _v.Lerp(to, 1 - Math.Exp(-dt * 0.9));
            Thrust = MathX.Damp(Thrust, 0.12, 2, dt);
        }
        else if (m > 0.05)
        {
            _v = _v.Lerp(way * (Locked ? TopSpeed : top), 1 - Math.Exp(-dt * 0.62));
            Thrust = MathX.Damp(Thrust, Math.Min(1, m) * (boost ? 1 : 0.65), 3, dt);
        }
        else
        {
            _v *= Math.Exp(-dt * (0.42 + 0.3 * _v.Length + (brake ? 2.2 : 0)));
            Thrust = MathX.Damp(Thrust, brake && _v.Length > 0.2 ? 0.5 : 0, 2.5, dt);
        }

        Drift(dt);
        var n = Math.Max(1, (int)Math.Ceiling(dt / 0.03));
        var h = dt / n;
        for (var k = 0; k < n; k++)
        {
            _p = _p.AddScaled(_v, h).AddScaled(_current, h);
            Collide();
        }
        Depth = DiveLayout.Ice - _p.Y;
        FloorDepth = DiveLayout.Ice - FloorY(_p.X, _p.Z);
        Stir = MathX.Damp(Stir, MathX.Saturate((_v.Length - 0.3) / 2.5), 2, dt);
        _bumpT -= dt;
        if (Thrust > 0.3 && g.Rng.Next() < dt * 5 * Thrust)
        {
            var at = new DVec3((g.Rng.Next() - 0.5) * 1.6, -0.9, 1.1).Rotate(Quat) + _p;
            Bubbles.Emit(at.X, at.Y, at.Z, 0.006, 0.15);
        }
    }

    /// <summary>Current: almost still at the way; further out it carries the capsule gently back.</summary>
    private void Drift(double dt)
    {
        var near = NearRoute(_p.X, _p.Z);
        var outside = MathX.Smoothstep(75, 150, near.D);
        var t = g.Time;
        _current = new DVec3(0.035 * Math.Sin(t * 0.05), 0.012 * Math.Sin(t * 0.11), 0.035 * Math.Cos(t * 0.043));
        if (outside <= 0) return;
        _current.X += (near.X - _p.X) / near.D * outside * 6;
        _current.Z += (near.Z - _p.Z) / near.D * outside * 6;
        if (outside <= 0.25 || (_driftWarn -= dt) >= 0) return;
        _driftWarn = 25;
        g.Ui?.Notify(Loc.L("Strömung trägt die Kapsel zurück zum Weg.", "The current is carrying the capsule back on course."), "info");
    }

    /// <summary>Pushes the capsule out of something solid along the normal.</summary>
    private void Hit(in DVec3 normal, double depth)
    {
        _p = _p.AddScaled(normal, depth);
        var into = _v.Dot(normal);
        if (into >= 0) return;
        _v = _v.AddScaled(normal, -into * 1.35) * 0.96;
        if (into >= -0.35 || _bumpT > 0) return;
        _bumpT = 0.6;
        _shake = Math.Max(_shake, MathX.Clamp(-into * 0.45, 0.1, 1));
        g.Events.Emit("dive:bump", new SpeedEvent(-into));
    }

    private void Collide()
    {
        var ceiling = 1e9;
        foreach (var (x, z) in Probe) ceiling = Math.Min(ceiling, Ice.HeightAt(_p.X + x, _p.Z + z));
        CeilingDistance = ceiling - _p.Y;
        if (_p.Y > ceiling - CapsuleR)
        {
            const double e = 1.1;
            var hx = (Ice.HeightAt(_p.X + e, _p.Z) - Ice.HeightAt(_p.X - e, _p.Z)) / (2 * e);
            var hz = (Ice.HeightAt(_p.X, _p.Z + e) - Ice.HeightAt(_p.X, _p.Z - e)) / (2 * e);
            var l = MathX.Hypot(hx, 1, hz);
            Hit(new DVec3(hx / l, -1 / l, hz / l), (_p.Y - ceiling + CapsuleR) / l);
        }

        var floor = FloorY(_p.X, _p.Z);
        FloorDistance = _p.Y - floor;
        if (_p.Y < floor + CapsuleR)
        {
            const double e = 1.5;
            var hx = (FloorY(_p.X + e, _p.Z) - FloorY(_p.X - e, _p.Z)) / (2 * e);
            var hz = (FloorY(_p.X, _p.Z + e) - FloorY(_p.X, _p.Z - e)) / (2 * e);
            var l = MathX.Hypot(hx, 1, hz);
            Hit(new DVec3(-hx / l, 1 / l, -hz / l), (floor + CapsuleR - _p.Y) / l);
        }

        foreach (var s in Spires)
        {
            double dx = _p.X - s.X, dz = _p.Z - s.Z, d = MathX.Hypot(dx, dz);
            if (d > 12) continue;
            var r = SpireR(s, _p.Y);
            if (r > 0 && d < r + CapsuleR) Hit(new DVec3(dx / d, 0, dz / d), r + CapsuleR - d);
        }

        var from = new DVec3(_p.X - Wreck.Pos.X, _p.Y - Wreck.Pos.Y + 1, _p.Z - Wreck.Pos.Z);
        var away = from.Length;
        if (away >= 4.6) return;
        from = from.Normalized();
        from.Y = Math.Min(0, from.Y);
        Hit(from, 4.6 - away);
    }

    private void Camera(double dt)
    {
        var v = g.View;
        var t = g.Time;
        Pos = ToTrue(_p);
        _shake = MathX.Damp(_shake, 0, 2.4, dt);
        var s = _shake;
        v.Quat = DQuat.FromEuler(_pitch + s * 0.006 * Math.Sin(t * 37), -_yaw + s * 0.005 * Math.Sin(t * 41 + 1),
            -_capsuleRoll * 0.7 + 0.010 * Math.Sin(t * 0.37 + 1) + s * 0.006 * Math.Sin(t * 33 + 2), EulerOrder.YXZ);
        var cine = Story?.Cine == true;
        var wide = _revealT >= 0 ? MathX.Smoothstep(0.5, 8, _revealT) : 0;
        _fov = MathX.Damp(_fov, 66 + (cine ? 22 : 6) * wide, 1.2, dt);
        v.Fov = _fov;
        v.Near = 0.05;
        v.FocusOn = false;
        DVec3 eye;
        if (View == "inside")
        {
            // Leans forward to the glass
            _lean = MathX.Damp(_lean, cine || _revealT >= 0 ? 1 : 0, 0.7, dt);
            eye = new DVec3(Eye.X, Eye.Y - 0.03 * _lean, Eye.Z - 0.34 * _lean).Rotate(Quat) + _p;
            eye += new DVec3(s * 0.008 * Math.Sin(t * 29), s * 0.01 * Math.Sin(t * 31 + 1), 0).Rotate(Quat);
        }
        else
        {
            _boomTurn = _boomTurn.Slerp(v.Quat, 1 - Math.Exp(-dt * 3.2));
            eye = _p + new DVec3(0.9, 1.5, Boom).Rotate(_boomTurn);
            double ceiling = Ice.HeightAt(eye.X, eye.Z) - 0.7, floor = FloorY(eye.X, eye.Z) + 0.7;
            eye.Y = MathX.Clamp(eye.Y, floor, Math.Max(floor, ceiling));
        }
        v.Pos = ToTrue(eye);
        v.Focus = Pos;
    }
}
