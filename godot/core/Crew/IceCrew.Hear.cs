using Echolot.Core.Game;

namespace Echolot.Core.Crew;

// The others listen to the host.
public sealed partial class IceCrew
{
    private void Hear(IceFight fight)
    {
        var crew = Crew;
        if (crew.Feed(Feeds.Ice) is not { } q || ReferenceEquals(q, _seen)) return;
        var old = _seen;
        if (q.State == "fertig")
        {
            if (fight.T <= 3 && old is not null) return;
            fight.Sample = q.Sample;
            fight.Hits = q.Hits;
            fight.Broken = q.Broken;
            _seen = q;
            fight.Finish();
            return;
        }
        if (q.State == "aus") return;
        _seen = q;
        if (q.State == "pause")
        {
            if (fight.State == "läuft") fight.Pause();
        }
        else if (fight.State == "pause" && g.Mode == "flight")
        {
            fight.State = "läuft";
        }
        if (Math.Abs(fight.T - q.T) > 0.5) fight.T = q.T;
        var lost = fight.Sample - q.Sample;
        var more = q.Hits > fight.Hits;
        fight.Hits = q.Hits;
        fight.Broken = q.Broken;
        if (lost > 0.03 || q.Sample > fight.Sample) fight.Sample = q.Sample;
        if (fight.State != "läuft") return;
        var now = crew.Now();
        if (old is not null && more) Hit(fight, now, Math.Max(0, lost));
        Compare(fight, q, now);
    }

    /// <summary>The host counted a hit: by the piece that burst at the hull here last, or is just arriving.</summary>
    private void Hit(IceFight fight, double now, double lost)
    {
        var at = -1;
        for (var k = 0; k < Slabs; k++)
        {
            var s = _slabs[k];
            if (s.T0 == 0 || (s.Claim != 0 && !fight.Pieces[k].Live)) continue;
            if (at < 0 || Math.Abs(now - s.T0 - IceRules.Eta) < Math.Abs(now - _slabs[at].T0 - IceRules.Eta)) at = k;
        }
        if (at < 0) return;
        var p = fight.Pieces[at];
        if (p.Live && p.Left < 0.6)
        {
            fight.Debris?.Burst(p, true);
            Leave(p, _slabs[at], now);
        }
        Struck(fight, p, lost);
    }

    /// <summary>Takes over new pieces, and drops what does not fly any more at the host.</summary>
    private void Compare(IceFight fight, IcePacket q, double now)
    {
        var heard = Crew.Feed(Feeds.Pieces);
        for (var i = 0; heard is not null && i < heard.Count; i++)
        {
            var x = heard[i];
            if (x.Slot is < 0 or >= Slabs || (q.Live & (1 << x.Slot)) == 0) continue;
            if (Math.Abs(x.T0 - _slabs[x.Slot].T0) > 0.05 && Math.Abs(now - x.T0) < IceRules.Eta) Fresh(fight, x);
        }
        for (var k = 0; k < Slabs; k++)
        {
            var p = fight.Pieces[k];
            var s = _slabs[k];
            if ((q.Live & (1 << k)) != 0) continue;
            if (p.Live && now - s.T0 > 0.6 && p.Left > 0.15) Broke(fight, p, s, now);
            s.Claim = 0;
        }
    }
}
