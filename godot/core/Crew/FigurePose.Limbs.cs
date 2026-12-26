using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Crew;

/// <summary>Feet on the ground, arms with scanner and cargo, lying, and sitting in the cabin.</summary>
public sealed partial class FigurePose
{
    /// <summary>How much the clip wants foot i on the ground at this moment, 0…1.</summary>
    private double Contact(int i, in CrewGait gait, bool back)
    {
        var both = Math.Min(1, _rig.W[_walk] + _rig.W[_lope]);
        if (both < 0.05) return 1;
        var phase = back ? 1 - gait.Phase : gait.Phase;
        double a = FigureRig.Warp(phase, gait.Right, 0.5), l = FigureRig.Warp(phase, gait.Right, K.LopeRightDown);
        var walk = i == 1 ? Within(a, 0.5, 0.5 + K.WalkOn) : Within(a, 0, K.WalkOn);
        var lope = i == 1 ? Within(l, K.LopeRightDown, K.LopeRightUp) : Within(l, 0, K.LopeLeftUp);
        return 1 - both + both * (walk + (lope - walk) * gait.Lope);

        static double Within(double p, double from, double to) => p >= from - 0.004 && p <= to ? 1 : 0;
    }

    /// <summary>As with the own figure; from 45 m on only the height, from 120 m on nothing at all.</summary>
    private void Feet(CrewBody b, double dt, ITerrain? terrain, bool grounded, bool mesh, bool back)
    {
        var gait = b.Gait;
        var hopPhase = (gait.Phase - HopDown + 1) % 1;
        var hop = (hopPhase < HopLength ? hopPhase / HopLength - 0.5 : 0.5 - MathX.Smoothstep(0, 1, (hopPhase - HopLength) / (1 - HopLength)))
            * Math.Min(0.62, gait.Speed * HopTime) * _rig.W[_hop] * (back ? -1 : 1);
        var near = Far < Near;
        _rig.ModelPos = new DVec3(0, _pelvis, 0);
        _rig.RefreshAll();
        var ground = grounded && b.State != EvaState.Ladder && Far < FarFeet ? terrain : null;
        double low = 0, need = 0;
        var toFigure = Quat.Inverse();
        var ratio = 1 + (MathX.Clamp(gait.Stride / (K.WalkStride + (K.LopeStride - K.WalkStride) * gait.Lope), 0.55, 1.45) - 1) * Math.Min(1, _rig.W[_walk] + _rig.W[_lope]) * _move;
        for (var i = 0; i < 2; i++)
        {
            var l = _legs[i];
            DVec3 a = _rig.World[l.Ankle].P, toe = _rig.World[l.Toe].P;
            var lift = Math.Min(a.Y - RestAnkle, toe.Y - RestToe) - _pelvis;
            var p = ground is not null ? (1 - MathX.Smoothstep(0.03, 0.085, lift)) * Contact(i, gait, back) : 0;
            l.Plant = MathX.Damp(l.Plant, p, p > l.Plant ? 45 : 22, dt);
            if (ground is null)
            {
                l.Locked = false;
                l.Off = MathX.Damp(l.Off, 0, 12, dt);
                l.Dx = MathX.Damp(l.Dx, 0, 12, dt);
                l.Dz = MathX.Damp(l.Dz, 0, 12, dt);
                a.X += l.Dx;
                a.Z += l.Dz + hop;
                l.Pos = a;
                continue;
            }
            double tx = toe.X - a.X, tz = toe.Z - a.Z;
            a.Z = a.Z * ratio + hop;
            // Otherwise the clip leads the foot.
            if (p > 0.6 && near && _clip is null && Lie <= 0) Hold(l, a, tx, tz, toFigure);
            else l.Locked = false;
            if (!l.Locked)
            {
                l.Dx = MathX.Damp(l.Dx, 0, 9, dt);
                l.Dz = MathX.Damp(l.Dz, 0, 9, dt);
            }
            a.X += l.Dx;
            a.Z += l.Dz;

            var under = True(new DVec3(a.X + tx * 0.5, 0, a.Z + tz * 0.5));
            var d = mesh ? 0 : MathX.Clamp(-ground.Altitude(under), -0.45, 0.45);
            l.Off = _fresh ? d : MathX.Damp(l.Off, d, 24, dt);
            if (mesh) l.Normal = DVec3.UnitY;
            else if (near) l.Normal = l.Normal.Lerp(ground.NormalAt(under, 0.16).Rotate(toFigure), 1 - Math.Exp(-16 * dt)).Normalized();
            a.Y += l.Off * Math.Max(l.Plant, 0.35) - _pelvis;
            a.Y = Math.Max(a.Y, l.Off + RestAnkle - 0.012);
            l.Pos = a;
            low = Math.Min(low, l.Off * Math.Max(l.Plant, _move < 0.2 ? 1 : 0));
            var hip = _rig.World[l.Thigh].P;
            double hx = a.X - hip.X, hz = a.Z - hip.Z;
            need = Math.Max(need, (hip.Y - _pelvis - a.Y - Math.Sqrt(Math.Max(0.09, LegLength * LegLength - hx * hx - hz * hz))) * MathX.Smoothstep(0.3, 0.8, l.Plant));
        }
        _pelvis = MathX.Damp(_pelvis, ground is not null ? Math.Max(-0.34, Math.Min(low, -need)) : 0, 14, dt);
        if (ground is null && (b.State == EvaState.Ladder || _clip is not null || Lie > 0 || Far >= FarFeet) && Rests(_legs[0]) && Rests(_legs[1])) return;

        foreach (var l in _legs)
        {
            var foot = _rig.World[l.Ankle].Quat;
            if (_rig.World[l.Ankle].P.DistanceToSq(l.Pos) > 1e-7)
            {
                _rig.Solve(l.Thigh, l.Shin, l.Ankle, l.Pos, new DVec3(0, 0, -1));
                _rig.SetWorldQuat(l.Ankle, foot);
            }
            if (l.Plant > 0.02 && near) _rig.SetWorldQuat(l.Ankle, DQuat.Identity.Slerp(DQuat.FromUnitVectors(Y, l.Normal), l.Plant * 0.9) * foot);
        }

        static bool Rests(Leg l) => Math.Abs(l.Dx) + Math.Abs(l.Dz) + Math.Abs(l.Off) < 0.01;
    }

    /// <summary>The ball of the foot stays where it is until it is too far away.</summary>
    private void Hold(Leg l, in DVec3 a, double tx, double tz, in DQuat toFigure)
    {
        if (!l.Locked)
        {
            l.Locked = true;
            l.Lock = True(new DVec3(a.X + tx + l.Dx, 0, a.Z + tz + l.Dz));
        }
        var q = (l.Lock - Pos).Rotate(toFigure);
        double dx = q.X - a.X - tx, dz = q.Z - a.Z - tz;
        if (MathX.Hypot(dx, dz) > 0.3) l.Locked = false;
        else (l.Dx, l.Dz) = (dx, dz);
    }

    /// <summary>The right arm lifts the scanner to the view or to the target, the left one carries like a suitcase.</summary>
    private void Arms(CrewBody b, double dt)
    {
        var on = (Scanning || Aim is not null) && _clip is null && b.State != EvaState.Ladder && HasScanner;
        _armW = MathX.Damp(_armW, on ? 1 : 0, on ? 7 : 5, dt);
        ScannerVisible = HasScanner && (_armW > 0.05 || _clip?.StartsWith("kneel_scan", StringComparison.Ordinal) == true);
        if (_armW > 0.02 && _tool >= 0) LiftScanner(b, _armW);

        _loadW = MathX.Damp(_loadW, Cargo is not null && _clip is null && b.State != EvaState.Ladder ? 1 : 0, 8, dt);
        CargoVisible = Cargo is not null && b.State != EvaState.Ladder;
        if (Cargo is null) return;
        var swing = Math.Sin((b.Gait.Phase + 0.25) * 6.283) * _move;
        if (_loadW > 0.02)
        {
            var hand = _rig.World[_handL];
            var hold = new DVec3(-0.2 - Cargo.HalfWidth, 0.88 + _pelvis - 0.012 * Math.Abs(swing), -0.1 - 0.05 * swing);
            _rig.Solve(_armL, _forearmL, _handL, hand.P.Lerp(hold, _loadW), new DVec3(-0.35, -0.2, 0.9));
            _rig.SetWorldQuat(_handL, hand.Quat.Slerp(DQuat.FromAxisAngle(X, 0.12 * _loadW) * hand.Quat, _loadW));
        }
        CargoPos = _rig.World[_handL].P - new DVec3(0, 0.085, 0);
        CargoQuat = DQuat.FromAxisAngle(X, MathX.Clamp(_swingX * 0.3, -0.2, 0.2)) * DQuat.FromAxisAngle(Z, MathX.Clamp(_swingZ * 0.3 - 0.03, -0.15, 0.15));
    }

    private void LiftScanner(CrewBody b, double w)
    {
        var pitch = _pitch;
        if (Aim is { } aim)
        {
            var q = (aim - b.Pos).Rotate(Quat.Inverse());
            pitch = MathX.Clamp(Math.Atan2(q.Y - 1.35, MathX.Hypot(q.X, q.Z)), -0.8, 0.9);
        }
        var hand = _rig.World[_handR];
        var hold = new DVec3(0.13, 1.3 + _pelvis + 0.32 * pitch, -0.47 + 0.1 * Math.Abs(pitch)).RotateAxisAngle(Y, _yaw * 0.7);
        _rig.Solve(_armR, _forearmR, _handR, hand.P.Lerp(hold, w), new DVec3(0.55, -0.8, 0.25));
        var turn = DQuat.FromAxisAngle(Y, _yaw * 0.8) * DQuat.FromAxisAngle(X, pitch * 0.8 + 0.12) * _rig.NodeQuat[_tool].Inverse();
        _rig.SetWorldQuat(_handR, hand.Quat.Slerp(turn, w));
    }

    /// <summary>On the back: ground below backpack and shoulders, so that the body lies on the slope instead of floating above it.</summary>
    private void Lay(ITerrain? terrain)
    {
        var e = Lie * Lie * (3 - 2 * Lie);
        ScannerVisible = false;
        if (terrain is not null)
        {
            var f = new DVec3(0, 0, -1).Rotate(Quat);
            var r = f.Cross(Up);
            var slope = Math.Min(Height(0, 1), Math.Min(Height(0.2, 1.35) / 1.35, Height(-0.2, 1.35) / 1.35));
            var n = Up.AddScaled(f, MathX.Clamp(-slope, -0.5, 0.5) * e).AddScaled(r, MathX.Clamp((Height(0.35, 1) - Height(-0.35, 1)) / 0.7, -0.4, 0.4) * e).Normalized();
            Quat = MathX.LookQuat(f.AddScaled(n, -f.Dot(n)), n);

            double Height(double x, double z) => terrain.Altitude(Pos.AddScaled(f, -z).AddScaled(r, x));
        }
        AstronautPose.LayDown(_rig.NodeQuat, new LieBones(_head, _legs[0].Thigh, _legs[0].Shin, _legs[1].Thigh, _legs[1].Shin, _armL, _armR), e, ref _rig.ModelPos, ref _rig.ModelQuat);
        _rig.RefreshAll();
    }

    // ---------- In the cabin ----------

    /// <summary>Eye point of the sitting figure in its own axes.</summary>
    public DVec3 SeatedEyes()
    {
        Array.Clear(_rig.Use);
        _rig.Use[_sit] = 1;
        _rig.SetTime(_sit, 0);
        _rig.Blend();
        (_rig.ModelPos, _rig.ModelQuat) = (DVec3.Zero, DQuat.Identity);
        _rig.RefreshAll();
        return _eyes >= 0 ? _rig.World[_eyes].P : new DVec3(0, 1.24, -0.08);
    }

    /// <summary>
    /// Sits: the head follows yaw and pitch against the direction of the seat, the upper body gives way to the acceleration (axes of the
    /// ship). hold: hands on stick and thrust lever, in the axes of the figure.
    /// </summary>
    public void Sit(double yaw, double pitch, in DVec3 felt, double dt, (DVec3 Left, DVec3 Right)? hold)
    {
        Array.Clear(_rig.Want);
        _rig.Want[_sit] = 1;
        _tIdle += dt;
        _breath += dt * 0.24;
        _rig.SetTime(_sit, _tIdle);
        _rig.Fade(_fresh ? 1 : 1 - Math.Exp(-9 * dt), _idle);
        _rig.Blend();
        _yaw = MathX.Damp(_yaw, MathX.Clamp(yaw, -1.25, 1.25), 5, dt);
        _pitch = MathX.Damp(_pitch, MathX.Clamp(pitch, -0.7, 0.6), 5, dt);
        // The belt holds.
        _leanX = MathX.Damp(_leanX, MathX.Clamp(-felt.Z * 0.012, -0.05, 0.12), 3, dt);
        _leanZ = MathX.Damp(_leanZ, MathX.Clamp(felt.X * 0.014, -0.09, 0.09), 3, dt);
        _rig.Rot(_spine, X, -_leanX);
        _rig.Rot(_spine, Z, _leanZ);
        _rig.Rot(_chest, Y, _yaw * 0.14);
        _rig.Rot(_chest, X, -0.008 * Math.Sin(_breath * 6.283));
        _rig.Rot(_neck, Y, _yaw * 0.36);
        _rig.Rot(_neck, X, _pitch * 0.35);
        _rig.Rot(_head, Y, _yaw * 0.42);
        _rig.Rot(_head, X, _pitch * 0.5);
        _rig.Rot(_head, Z, -_leanZ * 0.8);
        (_rig.ModelPos, _rig.ModelQuat) = (DVec3.Zero, DQuat.Identity);
        _rig.RefreshAll();
        if (hold is { } levers)
        {
            Grip(_armL, _forearmL, _handL, levers.Left, -1);
            Grip(_armR, _forearmR, _handR, levers.Right, 1);
        }
        Eyes(MathX.Clamp(yaw - _yaw * 0.92, -0.35, 0.35), _pitch * 0.15, 0.24, 0, dt);
        _fresh = false;
    }

    private void Grip(int arm, int forearm, int hand, in DVec3 at, double side)
    {
        var was = _rig.World[hand].Quat;
        _rig.Solve(arm, forearm, hand, at, new DVec3(0.6 * side, -0.75, 0.3));
        _rig.SetWorldQuat(hand, was.Slerp(DQuat.FromEuler(0.35, 0.12 * side, 0.25 * side), 0.75));
    }
}
