using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Crew;

// Beams on a piece, and what becomes of it.
public sealed partial class IceCrew
{
    /// <summary>Tests only: at these times (s into the fight) the own beam does nothing.</summary>
    internal Func<double, bool>? Deaf { get; set; }
    /// <summary>So many pieces were blown apart while the own beam was on them.</summary>
    internal int Shared { get; private set; }

    // ---------- Beam ----------

    /// <summary>The own beam is on it. What is full here is blown apart: the host hears it at once.</summary>
    public void Shoot(IceFight fight, IcePiece piece, double dt)
    {
        var k = IndexOf(fight, piece);
        if (k < 0 || Deaf?.Invoke(fight.T) == true) return;
        var s = _slabs[k];
        var now = Crew.Now();
        s.Shot = now;
        s.Own = Math.Min(1, s.Own + dt / (piece.Big ? IceRules.Big : IceRules.Small) * Heads.Boost("beam", Crew.Me));
        Sum(piece, s, k);
        if (!piece.Half && piece.Crack >= 0.5)
        {
            piece.Half = true;
            fight.Emit("crack", piece);
        }
        if (piece.Crack < 1) return;
        s.Claim = now;
        Broke(fight, piece, s, now);
    }

    private static int IndexOf(IceFight fight, IcePiece piece)
    {
        for (var k = 0; k < Slabs; k++) if (fight.Pieces[k] == piece) return k;
        return -1;
    }

    /// <summary>The strongest beam counts in full, every other one with what it adds (<see cref="Scale.Beams"/>).</summary>
    private void Sum(IcePiece p, Slab s, int k)
    {
        var crew = Crew;
        var beams = crew.Scale.Beams;
        var old = crew.Now() - s.T0 > 0.5;
        for (var i = 0; i < crew.Members.Count; i++)
        {
            var m = crew.Members[i];
            if (m.Me) s.By[m.Slot] = s.Own;
            else if (m.Beam == k + 1 && !m.Lost && old) s.By[m.Slot] = Math.Max(s.By[m.Slot], m.Fill);
        }
        Span<double> by = stackalloc double[CrewTables.Max];
        s.By.CopyTo(by);
        for (var i = 1; i < by.Length; i++)
            for (var j = i; j > 0 && by[j] > by[j - 1]; j--) (by[j], by[j - 1]) = (by[j - 1], by[j]);
        double sum = 0;
        for (var i = 0; i < by.Length; i++) sum += by[i] * (beams[i] - (i > 0 ? beams[i - 1] : 0));
        p.Crack = Math.Min(1, sum);
    }

    /// <summary>Beams of the others to be seen, from their head or from the bow.</summary>
    private void Friends(IcePiece p, int k)
    {
        var crew = Crew;
        for (var i = 0; i < crew.Members.Count; i++)
        {
            var m = crew.Members[i];
            if (m.Me || m.Lost || m.Beam != k + 1 || crew.Figure(m.Slot)?.Scanning != true) continue;
            p.Glow = Math.Max(p.Glow, 0.9);
            if (_rays.Count >= CrewTables.Max) continue;
            var from = Heads.Pose(m.Slot) is { } pose ? Below(pose.Pos, pose.Quat) : new DVec3(0, -1.7, -7.6).Rotate(g.Ship.Quat);
            _rays.Add(new IceRay(from, p));
        }
    }

    // ---------- What becomes of a piece ----------

    private static void Leave(IcePiece p, Slab s, double now)
    {
        p.Live = false;
        s.Free = now;
    }

    private void Broke(IceFight fight, IcePiece p, Slab s, double now)
    {
        if (now - s.Shot < 0.2) Shared++;
        Leave(p, s, now);
        s.Due = 0;
        if (Crew.Host) fight.Broken++;
        fight.Debris?.Burst(p, false);
        fight.Emit("break", p);
    }

    /// <summary>
    /// At the hull: bursts everywhere at the same moment. If a beam was on it just now, the host waits for what it has done.
    /// </summary>
    private void Land(IceFight fight, IcePiece p, Slab s, int k, double now)
    {
        // I was away: costs nothing.
        if (now - s.T0 > IceRules.Eta + 2)
        {
            Leave(p, s, now);
            return;
        }
        fight.Debris?.Burst(p, true);
        Leave(p, s, now);
        if (!Crew.Host) return;
        s.Due = now + (Shot(s, k, now) ? IceTeam.Late : 0);
        Judge(fight, p, s, k, now);
    }

    /// <summary>Somebody's beam was on it a moment ago.</summary>
    private bool Shot(Slab s, int k, double now)
    {
        for (var i = 0; i < Crew.Members.Count; i++)
        {
            var m = Crew.Members[i];
            if (m.Me ? now - s.Shot < 0.3 : m.Beam == k + 1 || s.By[m.Slot] > 0.05) return true;
        }
        return false;
    }

    private void Judge(IceFight fight, IcePiece p, Slab s, int k, double now)
    {
        Sum(p, s, k);
        if (p.Crack >= 1)
        {
            s.Due = 0;
            fight.Broken++;
        }
        else if (now >= s.Due)
        {
            s.Due = 0;
            fight.Hits++;
            var was = fight.Sample;
            if (g.Settings.Resist != "ruhig" && !fight.Shield) fight.Sample = Math.Max(0, fight.Sample - IceTeam.Cost);
            Struck(fight, p, was - fight.Sample);
        }
    }

    /// <summary>A hit: the fright is a matter of each player (setting "ruhig"), the loss one of the host.</summary>
    private void Struck(IceFight fight, IcePiece p, double lost)
    {
        var ship = g.Ship;
        var calm = g.Settings.Resist == "ruhig";
        fight.Lost = lost;
        fight.Loss = 1.8;
        g.Get<Flight>("flight")?.AddShake(calm ? 0.18 : p.Big ? 1.1 : 0.7);
        if (Crew.Pilot && !calm)
        {
            var k = p.Big ? 0.16 : 0.09;
            var d = p.Offset.Normalized().Rotate(ship.Quat.Inverse());
            ship.Rate.X += k * (d.Y > 0 ? -1 : 1);
            ship.Rate.Z += k * (d.X > 0 ? 1 : -1);
        }
        fight.Emit("hit", p, calm: calm);
        // Whoever looked in this direction has ice on the window now.
        if (!calm && Heads.On && new DVec3(0, 0, -1).Rotate(g.View.Quat).AngleTo(p.Offset) < 1.1) Crew.Repair.Offer(RepairKind.Eis, [Crew.Me]);
    }
}
