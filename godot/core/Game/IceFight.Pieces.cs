using Echolot.Core.Maths;

namespace Echolot.Core.Game;

// The ice of a single player: how it comes, what the beam does to it, what a hit costs.
public sealed partial class IceFight
{
    // ---------- Pieces ----------

    internal void Spawn(bool big)
    {
        var ship = g.Ship;
        var p = Array.Find(_pieces, x => !x.Live);
        if (p is null) return;
        // Left and right of the nose in turn, above the console; better before the black sky than before the bright moon.
        _side = -_side;
        var ratio = g.World.Ref.R / ship.Pos.Length;
        var dip = -Math.Sqrt(Math.Max(0, 1 - ratio * ratio));
        var dir = DVec3.Zero;
        for (var i = 0; i < 4; i++)
        {
            var a = 0.08 + (IceRules.Cone - 0.08) * g.Rng.Next();
            var up = -0.12 + 0.87 * g.Rng.Next();
            dir = new DVec3(Math.Cos(up) * _side, Math.Sin(up), 0) * Math.Sin(a);
            dir.Z = -Math.Cos(a);
            dir = dir.Rotate(ship.Quat);
            if (dir.Dot(ship.Pos.Normalized()) > dip + 0.03) break;
        }
        p.Live = true;
        p.Big = big;
        p.Half = false;
        p.R = (big ? IceRules.BigRadius : IceRules.SmallRadius) * (0.9 + 0.2 * g.Rng.Next());
        p.Point.Radius = p.R;
        p.Seed = 1 + g.Rng.Next() * 50;
        p.Crack = p.Glow = p.Age = 0;
        p.Left = IceRules.Eta;
        p.Offset = dir * IceRules.Far;
        var end = HullReach(dir) + p.R * 0.6;
        var beside = Offsets() * 2.4;
        p.Vel = (dir * end + beside - p.Offset) / IceRules.Eta;
        p.Spin = Offsets().Normalized();
        p.Turn = (big ? 0.35 : 0.8) + 0.8 * g.Rng.Next();
        p.Quat = DQuat.FromAxisAngle(p.Spin, g.Rng.Next() * 6);
        Emit("spawn", p);
    }

    private DVec3 Offsets()
    {
        double x = g.Rng.Next() - 0.5, y = g.Rng.Next() - 0.5, z = g.Rng.Next() - 0.5;
        return new DVec3(x, y, z);
    }

    /// <summary>How far the hull reaches in this direction (ellipsoid).</summary>
    internal double HullReach(in DVec3 dir) => 1 / IceDebris.DivideByHull(dir.Normalized().Rotate(g.Ship.Quat.Inverse())).Length;

    private void Beam(IcePiece p, double dt)
    {
        if (!p.Live || State != "läuft") return;
        p.Glow = 1;
        if (g.Crew is { } crew)
        {
            crew.IceCrew.Shoot(this, p, dt);
            return;
        }
        p.Crack = Math.Min(1, p.Crack + dt / (p.Big ? IceRules.Big : IceRules.Small));
        if (!p.Half && p.Crack >= 0.5)
        {
            p.Half = true;
            Emit("crack", p);
        }
        if (p.Crack < 1) return;
        p.Live = false;
        Broken++;
        Debris?.Burst(p, false);
        Emit("break", p);
    }

    private void Hit(IcePiece p)
    {
        var ship = g.Ship;
        var calm = g.Settings.Resist == "ruhig";
        p.Live = false;
        Hits++;
        Debris?.Burst(p, true);
        if (calm) Flight?.AddShake(0.18);
        else
        {
            Lost = Math.Min(Sample, IceRules.Cost);
            Sample -= Lost;
            Loss = 1.8;
            Flight?.AddShake(p.Big ? 1.1 : 0.7);
            // A push that the attitude control evens out within half a second.
            var k = p.Big ? 0.16 : 0.09;
            var d = p.Offset.Normalized().Rotate(ship.Quat.Inverse());
            ship.Rate.X += k * (d.Y > 0 ? -1 : 1);
            ship.Rate.Z += k * (d.X > 0 ? 1 : -1);
        }
        Emit("hit", p, calm: calm);
    }

    // ---------- Every frame ----------

    private void Advance(double dt)
    {
        T += dt;
        Sample = Math.Min(1, Sample + dt / IceRules.Fill * (Tail ? IceRules.Rush : 1));
        while (NextLine < IceRules.Plan.Length && T >= IceRules.Plan[NextLine].T)
        {
            var i = NextLine;
            var wave = 0;
            foreach (var first in IceRules.Waves) if (first <= i) wave++;
            var enough = Over;
            NextLine++;
            if (enough) continue;
            if (wave > Wave) Emit("wave", n: Wave = wave);
            Spawn(IceRules.Plan[i].Big);
        }
        Urgent = Hot = null;
        foreach (var p in _pieces) if (p.Live) Move(p, dt);
        if (Hot is { Live: false }) Hot = null;
        TakeTarget();
        SetFight(true);
        Steer(dt);
        Frame(dt);
        if (Sample >= 1 || T >= IceRules.Cap) Finish();
    }

    /// <summary>The most urgent piece becomes the target.</summary>
    internal void TakeTarget()
    {
        _target = Urgent;
        if (_target is not null) PosOf(_target);
    }

    private void Move(IcePiece p, double dt)
    {
        p.Age += dt;
        p.Left -= dt;
        p.Offset = p.Offset.AddScaled(p.Vel, dt);
        p.Quat = DQuat.FromAxisAngle(p.Spin, p.Turn * dt) * p.Quat;
        if (p.Glow > 0.99) Hot = p;
        p.Glow = Math.Max(0, p.Glow - dt * 3.5);
        if (p.Offset.Length < HullReach(p.Offset) + p.R * 0.7 || p.Left < -0.5)
        {
            Hit(p);
            return;
        }
        if (Urgent is null || p.Left < Urgent.Left) Urgent = p;
    }
}
