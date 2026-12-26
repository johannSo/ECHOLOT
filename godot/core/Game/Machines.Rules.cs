using Echolot.Core.Maths;
using Echolot.Core.Story;

namespace Echolot.Core.Game;

// The rules of a round: phases, beam, ring of dust and the right moment to jump.
public sealed partial class Machines
{
    /// <summary>The measuring beam is on the horn (called by the scan system every frame).</summary>
    internal void Beam(Prospector x, double dt)
    {
        var brawl = g.Crew?.Brawl;
        if (brawl is null) x.Beamed = 2;
        if (x.Phase == MachinePhase.Hammer)
        {
            x.Over += dt;
            if (x.Over <= MachineRules.Jam) return;
            x.Over = 0;
            Scan?.Jam();
            Emit(x, "jam");
            return;
        }
        if (!x.Open) return;
        if (brawl is not null)
        {
            // Several beams.
            brawl.Shoot(x, dt);
            return;
        }
        x.Fill = Math.Min(1, x.Fill + dt / MachineRules.Beam);
        if (x.Fill >= 1) Hit(x);
    }

    internal void Shut(Prospector x)
    {
        x.Off = true;
        x.Awake = false;
        x.Dead = 0;
        x.Ring = -1;
        x.V = x.Turn = 0;
        x.Enter(MachinePhase.Off);
        Emit(x, "off", x.Hits);
    }

    internal void Hit(Prospector x)
    {
        x.Hits++;
        x.Fill = 0;
        x.Open = false;
        Emit(x, "hit", x.Hits);
        if (x.Hits >= x.Need) Shut(x);
        else
        {
            x.Enter(MachinePhase.Drive, -MachineRules.Stun);
            Emit(x, "close");
        }
        Save(x, true);
    }

    /// <summary>The ring of dust reaches the figure on the ground.</summary>
    private void Strike(Prospector x, Eva eva)
    {
        if (g.Settings.Resist == "ruhig") return;
        var d = eva.Pos - x.RingAt;
        d = d.AddScaled(eva.Up, -d.Dot(eva.Up));
        if (d.LengthSq < 0.01) d = x.Fwd;
        d = (d.Normalized() * MachineRules.Knock).AddScaled(eva.Up, MachineRules.KnockUp);
        if (!eva.Knock(d)) return;
        x.Struck++;
        eva.O2 = Math.Max(0, eva.O2 - MachineRules.Oxygen);
        g.Pipeline.Hurt = Math.Min(1, g.Pipeline.Hurt + 0.55);
        if (Scan is { Active: true } scan) scan.Jam();
        x.Fill = 0;
        g.Crew?.Brawl.Spill();
        Emit(x, "struck", x.Struck);
        Save(x);
    }

    /// <summary>Blows that are due by now; the last one sets off the ring.</summary>
    internal void Blows(Prospector x, Eva eva)
    {
        var d = x.Pos.DistanceTo(eva.Pos);
        var blows = MachineRules.Blows;
        while (x.Blow < blows.Length && x.T >= blows[x.Blow])
        {
            x.Blow++;
            Emit(x, "blow", x.Blow);
            if (d < 14 && eva.Grounded) eva.Dip -= 0.012 * (1 - d / 14) * x.Blow;
            if (x.Blow != blows.Length) continue;
            x.Ring = Math.Max(0, x.T - blows[x.Blow - 1]);
            x.Passed = false;
            x.RingAt = x.Pos.AddScaled(x.Fwd, 0.275);
            Emit(x, "ring");
        }
    }

    /// <param name="aim">Whom it hunts (with a crew <see cref="Crew.Brawl"/> says that); null = nobody.</param>
    internal void Advance(Prospector x, double dt, Eva eva, DVec3? aim)
    {
        x.Mute = x.Phase == MachinePhase.Drive && x.T < 0 && x.Order.Wait?.Invoke() == true;
        if (!x.Mute) x.T += dt;
        if (x.Phase == MachinePhase.Drive)
        {
            if (x.T >= 0) Steer(x, dt, aim);
            Move(x, dt, x.T > 0 && x.T < MachineRules.Drive - 0.35);
            if (x.T >= MachineRules.Drive)
            {
                x.V = x.Turn = 0;
                x.Enter(MachinePhase.Anchor, x.T - MachineRules.Drive);
                Emit(x, "anchor");
            }
        }
        else if (x.Phase == MachinePhase.Anchor)
        {
            Move(x, dt, false);
            if (x.T >= MachineRules.Anchor) x.Enter(MachinePhase.Hammer, x.T - MachineRules.Anchor);
        }
        if (x.Phase == MachinePhase.Hammer)
        {
            Blows(x, eva);
            if (x.T >= MachineRules.Hammer)
            {
                x.Enter(MachinePhase.Listen, x.T - MachineRules.Hammer);
                Emit(x, "listen");
            }
        }
        else if (x.Phase == MachinePhase.Listen)
        {
            var more = x.Fill > 0.5 && x.Beamed > 0 ? MachineRules.Grace : 0;
            if (x.T >= x.ListenTime + more)
            {
                x.Enter(MachinePhase.Drive);
                Emit(x, "close");
                Save(x);
            }
        }
        if (x.Phase != MachinePhase.Hammer && aim is { } hunted) TurnHorn(x, dt, hunted);
        if (x.Phase == MachinePhase.Listen && x.Beamed == 0) x.Fill = Math.Max(0, x.Fill - MachineRules.Fall * dt);
    }

    /// <summary>The horn follows the player; while hammering it stands still, while listening it searches slowly.</summary>
    private static void TurnHorn(Prospector x, double dt, in DVec3 aim)
    {
        var d = aim - x.Pos;
        var right = x.Fwd.Cross(x.Up);
        var angle = Math.Atan2(d.Dot(right), d.Dot(x.Fwd));
        var step = (x.Phase == MachinePhase.Listen ? MachineRules.HornListen : MachineRules.Horn) * dt;
        x.HornYaw = MathX.WrapPi(x.HornYaw + MathX.Clamp(MathX.WrapPi(angle - x.HornYaw), -step, step));
    }

    private void RollRing(Prospector x, double dt, Eva eva)
    {
        if (x.Ring < 0) return;
        x.Ring += dt;
        var r = x.Ring * MachineRules.RingSpeed;
        if (!x.Passed)
        {
            var d = Flat(eva.Pos, x.RingAt, eva.Up);
            if (d > MachineRules.RingReach && r >= MachineRules.RingReach) x.Passed = x.Missed = true;
            else if (r >= d) Reach(x, eva);
        }
        if (r > MachineRules.RingReach) x.Ring = -1;
    }

    private void Reach(Prospector x, Eva eva)
    {
        x.Passed = true;
        // Something to stand on above the ground protects.
        var perch = eva.Grounded && g.Terrain!.Altitude(eva.Pos) > 0.6;
        if (eva.FootH < MachineRules.RingHeight && !perch) Strike(x, eva);
        else if (eva.State == EvaState.Air) Flags["ring_ok"] = Math.Min(9, (Flags["ring_ok"].Number() ?? 0) + 1);
    }

    private static double Flat(in DVec3 a, in DVec3 b, in DVec3 up)
    {
        var d = a - b;
        return d.AddScaled(up, -d.Dot(up)).Length;
    }

    /// <summary>
    /// Seconds until the front is at the figure, already before the last blow; takes into account where it is walking. −1 = it
    /// does not arrive.
    /// </summary>
    private static double Arrival(Prospector x, Eva eva)
    {
        var blows = MachineRules.Blows;
        var last = blows[^1];
        double start;
        if (x.Ring >= 0)
        {
            if (x.Passed) return -1;
            start = -x.Ring;
        }
        else if (x.Phase == MachinePhase.Hammer && x.Blow < blows.Length) start = last - x.T;
        else if (x.Phase == MachinePhase.Anchor) start = MachineRules.Anchor - x.T + last;
        else return -1;
        var center = x.Ring >= 0 ? x.RingAt : x.Pos.AddScaled(x.Fwd, 0.275);
        var d = eva.Pos - center;
        d = d.AddScaled(eva.Up, -d.Dot(eva.Up));
        var l = d.Length;
        var towards = l > 0.05 ? -eva.Vel.Dot(d) / l : 0;
        var when = Math.Max(start, (l + MachineRules.RingSpeed * start) / (MachineRules.RingSpeed + towards));
        return MachineRules.RingSpeed * (when - start) > MachineRules.RingReach + (x.Cue != 0 ? 0.5 : 0) ? -1 : when;
    }

    /// <summary>
    /// Jump: 0.2 s of windup, then the soles are above the ring from t1 to t2. First "get ready", then "now"; whoever presses at
    /// "now" at once or up to a good half second later gets over the ring. The hint never jumps back.
    /// </summary>
    private void FindCue(Prospector x, Eva eva)
    {
        if (x.Phase != MachinePhase.Hammer && !x.Rolling) x.Cue = 0;
        double when = Arrival(x, eva), gravity = eva.Grav, v = Eva.JumpV(gravity);
        var q = v * v - 2 * gravity * (MachineRules.RingHeight + 0.02);
        if (when <= 0 || q <= 0)
        {
            x.Cue = 0;
            return;
        }
        double s = Math.Sqrt(q), t1 = Eva.JumpWindup + (v - s) / gravity, t2 = Eva.JumpWindup + (v + s) / gravity;
        if (eva.Grounded && when >= t1 + 0.07 && when <= t1 + (t2 - t1) * 0.62) Dodge = true;
        if (!eva.Grounded || eva.JumpT >= 0)
        {
            if (x.Cue == 2) x.Cue = 0;
            return;
        }
        if (x.Phase == MachinePhase.Anchor) return;
        var open = Math.Min(t2, t1 + MachineRules.Late - MachineRules.Lead) + MachineRules.Lead;
        if (when <= t1) x.Cue = 0;
        else if (when <= open) x.Cue = 2;
        else if (x.Cue < 2)
        {
            if (x.Cue == 0) x.Span = when - open;
            x.Cue = 1;
        }
        x.Ready = when - open;
    }
}
