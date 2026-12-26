using Echolot.Core.Crew;
using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Core.Game;

/// <summary>
/// The crew's part of src/game/cruise.ts: the pilot starts, and everybody computes the same flight from the packet `c`
/// (docs/CREW.md 3.8, 4).
/// </summary>
public sealed partial class Cruise
{
    /// <summary>The common flight that is running, or null.</summary>
    private CruisePacket? _net;
    private int _lastSeq;
    /// <summary>I am ahead of the pilot, who stretches the end, and how slowly I go meanwhile.</summary>
    private bool _early;
    private double _pace = 0.15;
    /// <summary>Nothing has been heard of the pilot for 3 s.</summary>
    private bool _deaf;
    private double _lone;
    private double _rollV;

    /// <summary>The pilot rolls the hull around the path so that the heads get a free view, rad. The others read it from the ship packet (Rate.Z).</summary>
    public double Roll { get; private set; }

    /// <summary>Tells the others about the flight that has just been set up.</summary>
    private void Send(ICrew crew, TravelTarget target, in DVec3 pos, in DQuat quat, double fuel)
    {
        var now = crew.Now();
        // Higher than every earlier number of the crew, even if this pilot does not know the earlier flights (reloaded, taken
        // in by another host): otherwise the others would take it for one they have had already.
        var seq = Math.Max(Math.Max(_lastSeq + 1, (crew.Feed(Feeds.Cruise)?.Seq ?? 0) + 1), (int)Math.Floor(now));
        _net = new CruisePacket(seq, _from, target.Body, target.Place, now, Duration, _jd0, fuel, pos, quat);
        _lastSeq = seq;
        crew.Put(Feeds.Cruise, _net);
    }

    /// <summary>The flight never happened: the ship stands where its pilot shows it.</summary>
    private void Drop(string reference)
    {
        var w = g.World;
        var s = g.Ship;
        Active = false;
        _net = null;
        Progress = 1;
        Warp = 1;
        Roll = 0;
        w.Jd = _jd0;
        w.Update(0);
        if (w.Ref.Id != reference) g.SetRef(reference);
        s.ThrMain = s.ThrLift = 0;
        s.Warp = 1;
        s.Vel = DVec3.Zero;
        s.RcsRot = DVec3.Zero;
        g.SetMode("flight");
    }

    private void Crewed(ICrew crew, double dt)
    {
        var c = crew.Feed(Feeds.Cruise);
        var now = crew.Now();
        if (!crew.Pilot && !Active && c is not null && g.Mode == "flight" && Joins(crew, c, now)) Follow(c);

        // Flown off alone (no radio), and the others are not under way at all: the flight does not count.
        // The pilot is asked nothing here: the own ship would be put together anew in every frame.
        var u = crew.Pilot ? null : crew.Feed(Feeds.Ship);
        var other = Active && u is { Cruise: false } && c is null && Math.Abs(now - u.T) < 1.5;
        _lone = other ? _lone + dt : 0;
        if (_lone > 1.2)
        {
            _lone = 0;
            Drop(u!.Ref);
            return;
        }

        if (_net is not { } n) return;
        if (!Active)
        {
            if (now <= n.T0 + n.Seconds + 3) return;
            crew.Put(Feeds.Cruise, null);
            _net = null;
            return;
        }
        if (crew.Pilot) Lead(crew, n, c, now, dt);
        else Trail(n, c, u, now, dt);
    }

    private bool Joins(ICrew crew, CruisePacket c, double now) => c.Seq != _lastSeq
        ? now < c.T0 + c.Seconds - 0.2
        // Arrived already while cut off, but the others still stretch the end: back to them.
        : crew.Feed(Feeds.Ship)?.Cruise == true && now < c.T0 + c.Seconds - 0.6;

    /// <summary>Takes over the flight the pilot has sent.</summary>
    private void Follow(CruisePacket c)
    {
        var w = g.World;
        var s = g.Ship;
        // The packet is checked, but its bodies are asked for by name here.
        if (Bodies.Find(c.From) is null || Bodies.Find(c.Body) is null) return;
        _lastSeq = c.Seq;
        _net = c;
        if (w.Ref.Id != c.From) g.SetRef(c.From);
        w.Jd = c.Jd0;
        w.Update(0);
        s.Pos = c.Pos;
        s.Quat = c.Quat;
        s.Fuel = c.Fuel;
        s.Landed = false;
        if (!Start(new TravelTarget(c.Body, c.Place), c.Seconds)) _net = null;
    }

    private void Lead(ICrew crew, CruisePacket n, CruisePacket? c, double now, double dt)
    {
        // This computer stood still and the others flew on: after them, instead of setting the flight anew for everybody.
        if (now - _t - n.T0 > 1) _t = now - n.T0 - dt;
        var t0 = now - _t;
        // Also: the feed may still hold a much earlier flight, from the time when I sat at the controls before.
        if (Math.Abs(t0 - n.T0) <= 0.1 && c?.Seq == n.Seq) return;
        _net = n with { T0 = t0 };
        crew.Put(Feeds.Cruise, _net);
    }

    private void Trail(CruisePacket n, CruisePacket? c, ShipPacket? u, double now, double dt)
    {
        // After a break in the line the pilot may have reported anew: the same way, the pilot's clock.
        if (c is not null && (c.Seq == n.Seq || (c.Body == n.Body && c.From == n.From && now < c.T0 + c.Seconds)))
        {
            _net = n = c;
            _lastSeq = c.Seq;
        }
        if (Math.Abs(n.Seconds - Duration) > 0.01)
        {
            // The pilot's flight may last longer than the one I began alone: the same point of the path in the pilot's duration.
            double old = Duration, a = Math.Min(3.2, old * 0.2), b = Math.Min(3.2, n.Seconds * 0.2);
            _t = _t < a ? _t / a * b : b + (_t - a) / (old - a) * (n.Seconds - b);
            Duration = n.Seconds;
        }
        // The pilot may just be stretching the end: then wait for the own ground as in solo play.
        _deaf = u is null || now - u.T > 3;
        if (_deaf && Waits()) _net = n = n with { T0 = Math.Max(n.T0, now - _t - dt) };
        var should = now - n.T0 - dt;
        // The pilot stretches the end until the ground is there: stretch as well, so that both arrive at the same time.
        _early = _t - should > 0.15;
        _pace = Math.Min(0.15, Math.Max(0, Duration - _t) / Math.Max(0.01, Duration - should));
        _t = Math.Max(_t, should);
    }

    /// <summary>Rolls the hull; the way stays the same. k: how much of it counts, 0 at the arrival.</summary>
    private void Rolled(ICrew crew, double dt, double k)
    {
        var s = g.Ship;
        var was = Roll;
        if (crew.Pilot)
        {
            _rollV += ((g.Ui?.MenuOpen == true ? 0 : g.Input.Axis("rollRight", "rollLeft")) * 0.9 - _rollV) * (1 - Math.Exp(-4 * dt));
            Roll = MathX.WrapPi(Roll + _rollV * dt);
        }
        else
        {
            if (crew.Feed(Feeds.Ship) is { Cruise: true } u) Roll = MathX.WrapPi(Roll + MathX.WrapPi(u.Rate.Z - Roll) * (1 - Math.Exp(-7 * dt)));
            _rollV = 0;
        }
        var v = MathX.WrapPi(Roll - was) / dt;
        s.RcsRot = new DVec3(0, 0, Math.Abs(v) > 0.05 && Math.Abs(v) < 0.85 ? MathX.Sign(v) * 0.6 : 0);
        if (Math.Abs(Roll) > 1e-4) s.Quat *= DQuat.FromAxisAngle(DVec3.UnitZ, Roll * k);
    }
}
