using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Crew;

// A round of the machine per frame: the owner applies the rules, the others run along by the common clock.
public sealed partial class Brawl
{
    public void Step(Prospector x, double dt, Eva eva)
    {
        var f = Of(x.Id);
        if (f.Lit > 0) f.Lit--;
        var was = x.Phase;
        if (f.Mine) Rule(x, f, dt, eva);
        else Follow(x, f, dt, eva);
        if (x.Phase != was && x.Phase == MachinePhase.Drive)
        {
            f.Held = false;
            f.Round++;
        }
        if (x.Phase != MachinePhase.Listen && f.Late <= 0) f.Fill = 0;
        else if (f.Lit == 0 && x.Fill < 1 && x.Open) f.Fill = Math.Max(0, f.Fill - MachineRules.Fall * dt);
        Deal(x, f);
    }

    // ---------- Beam ----------

    public void Shoot(Prospector x, double dt)
    {
        var f = Of(x.Id);
        f.Lit = 2;
        f.Fill = Math.Min(1, f.Fill + dt / MachineRules.Beam * Crew.Heads.Boost("beam", Crew.Me));
    }

    public void Spill()
    {
        foreach (var f in _fights) f.Fill = 0;
    }

    /// <summary>Shares of all together: the strongest counts whole, every further one with the part it adds (<see cref="Scale.Beams"/>).</summary>
    private double Sum(Fight f)
    {
        Span<double> shares = stackalloc double[CrewTables.Max];
        var n = 0;
        var members = Crew.Members;
        for (var i = 0; i < members.Count && n < shares.Length; i++)
        {
            var m = members[i];
            if (!m.Me && (m.Beam != f.Code || m.Lost || m.Body is null || f.Spent[m.Slot] != 0)) continue;
            shares[n++] = m.Me ? f.Fill : m.Fill;
        }
        shares = shares[..n];
        shares.Sort();
        var beams = Crew.Scale.Beams;
        double sum = 0;
        for (var i = 0; i < n; i++) sum += shares[n - 1 - i] * (beams[i] - (i > 0 ? beams[i - 1] : 0));
        return Math.Min(1, sum);
    }

    /// <summary>Somebody's beam is on it.</summary>
    private bool Beamed(Fight f)
    {
        if (f.Lit > 0) return true;
        var members = Crew.Members;
        for (var i = 0; i < members.Count; i++)
        {
            var m = members[i];
            if (!m.Me && m.Beam == f.Code && Crew.Figure(m.Slot) is { Scanning: true }) return true;
        }
        return false;
    }

    // ---------- Owner ----------

    /// <summary>The rules of solo play against the one it hears.</summary>
    private void Rule(Prospector x, Fight f, double dt, Eva eva)
    {
        var machines = Machines!;
        var need = NeededFor(x);
        if (x.Many is not { } many || need < many) x.Many = Math.Max(1, need);
        if (x.Hits >= x.Many)
        {
            // One less on board: it is enough already.
            x.Hits--;
            machines.Hit(x);
            return;
        }
        Watch(x, f, dt);
        if (f.Heard != x.Phase)
        {
            f.Heard = x.Phase;
            if (x.Phase != MachinePhase.Listen) x.Told = null;
            if (x.Phase == MachinePhase.Drive) x.Plus = 0;
            if (x.Phase is MachinePhase.Drive or MachinePhase.Anchor) Choose(x, f);
        }
        if (x.Plus == 0 && x.Phase != MachinePhase.Drive && Crew.Claims(f.Halt).Count > 0)
        {
            x.Plus = BrawlRules.Plus;
            if (x.Told is not null) x.Told += BrawlRules.Plus;
        }
        if (x.Ring >= 0)
        {
            if (!f.Ringing) f.Reach = false;
            if (!f.Reach && Reached(x)) f.Reach = true;
        }
        f.Ringing = x.Ring >= 0;
        if (x.Phase == MachinePhase.Listen) x.Missed = !f.Reach && (x.Ring < 0 || x.Ring * MachineRules.RingSpeed >= MachineRules.RingReach);

        if (x.Open && Beamed(f)) x.Beamed = 2;
        var was = x.Phase;
        machines.Advance(x, dt, eva, Hunted(f, eva));
        if (was == MachinePhase.Listen && x.Phase == MachinePhase.Drive) f.Late = BrawlRules.Late;
        if (x.Open)
        {
            x.Fill = Sum(f);
            if (x.Fill >= 1) Score(x, f);
        }
        else if (f.Late > 0)
        {
            f.Late -= dt;
            if (Sum(f) >= 1) Score(x, f);
        }
    }

    /// <summary>Noise and oxygen of all.</summary>
    private void Watch(Prospector x, Fight f, double dt)
    {
        const double loss = 0.6 * MachineRules.Oxygen;
        var members = Crew.Members;
        for (var i = 0; i < members.Count; i++)
        {
            var m = members[i];
            var s = m.Slot;
            if (f.Spent[s] != 0 && (m.Fill < f.Spent[s] - 0.02 || m.Beam == 0)) f.Spent[s] = 0;
            f.Ear[s] = Math.Max(m.Lost ? 0 : m.Noise, f.Ear[s] - BrawlRules.Calm * dt);
            if (m.Me) continue;
            // That the others have been knocked over shows in their oxygen.
            if (f.O2[s] - m.O2 > loss && m.Body is not null && x.Phase != MachinePhase.Drive) x.Struck++;
            f.O2[s] = m.O2 < f.O2[s] - loss || m.O2 > f.O2[s] ? m.O2 : f.O2[s] - 0.03 * Math.Min(1, dt);
        }
    }

    /// <summary>Somebody stands where the ring gets to.</summary>
    private bool Reached(Prospector x)
    {
        var members = Crew.Members;
        for (var i = 0; i < members.Count; i++)
        {
            if (!Out(members[i], x, 60)) continue;
            var d = members[i].Body!.Pos - x.RingAt;
            if (d.AddScaled(x.Up, -d.Dot(x.Up)).Length < MachineRules.RingReach + 0.3) return true;
        }
        return false;
    }

    /// <summary>Where the one it hunts is.</summary>
    private DVec3? Hunted(Fight f, Eva eva)
    {
        var members = Crew.Members;
        for (var i = 0; i < members.Count; i++)
        {
            var m = members[i];
            if (m.Slot == f.Target) return m.Body is { Dive: false } body ? m.Me ? eva.Pos : body.Pos : null;
        }
        return null;
    }

    /// <summary>A hit. If it is being held from behind it cannot close the horn: one more hit is possible in the same round.</summary>
    private void Score(Prospector x, Fight f)
    {
        var machines = Machines!;
        f.Late = f.Fill = 0;
        if (x is not { Plus: > 0, Open: true } || x.Hits + 1 >= x.Need || x.ListenTime - x.T <= 0.5)
        {
            machines.Hit(x);
            return;
        }
        var members = Crew.Members;
        for (var i = 0; i < members.Count; i++) f.Spent[members[i].Slot] = members[i].Me ? 0 : members[i].Fill;
        x.Hits++;
        x.Fill = 0;
        machines.Emit(x, "hit", x.Hits);
        machines.Save(x, true);
    }

    /// <summary>
    /// Listens to the loudest one; changes only before it drives off or anchors, and only if somebody else is clearly louder.
    /// </summary>
    private void Choose(Prospector x, Fight f)
    {
        var members = Crew.Members;
        // Whoever is away from the computer only counts if there is nobody else.
        var awake = false;
        for (var i = 0; i < members.Count; i++) if (Audible(members[i], x) && !members[i].Away) awake = true;
        Member? loudest = null, now = null;
        for (var i = 0; i < members.Count; i++)
        {
            var m = members[i];
            if (!Audible(m, x) || (awake && m.Away)) continue;
            if (loudest is null || Loudness(m) > Loudness(loudest)) loudest = m;
            if (m.Slot == f.Target) now = m;
        }
        if (loudest is null) f.Target = null;
        else if (now is null || Loudness(loudest) > BrawlRules.Louder * Loudness(now)) f.Target = loudest.Slot;

        double Loudness(Member m) => (BrawlRules.Still + f.Ear[m.Slot]) / (BrawlRules.Ear + m.Body!.Pos.DistanceTo(x.Pos));
    }

    private static bool Audible(Member m, Prospector x) => Out(m, x, BrawlRules.Range) && m.Station != Station.Down;

    // ---------- Follower ----------

    private static double? Length(MachinePhase phase) => phase switch
    {
        MachinePhase.Drive => MachineRules.Drive,
        MachinePhase.Anchor => MachineRules.Anchor,
        MachinePhase.Hammer => MachineRules.Hammer,
        _ => null,
    };

    /// <summary>Phase and time from the last packet and the common clock, the place follows softly.</summary>
    private void Follow(Prospector x, Fight f, double dt, Eva eva)
    {
        if (f.Packet is not { Awake: true } p || x.Off) return;
        var machines = Machines!;
        var phase = p.Phase;
        var t = Crew.Now() - p.T;
        while (Length(phase) is { } length && t >= length)
        {
            t -= length;
            // Drive, Anchor, Hammer, Listen.
            phase++;
        }
        x.Told = p.Listen;
        x.Plus = p.Held ? BrawlRules.Plus : 0;
        if (phase != x.Phase) Jump(x, phase, t, eva);
        x.T = t;
        x.Mute = phase == MachinePhase.Drive && t < 0 && x.Order.Wait?.Invoke() == true;
        if (phase == MachinePhase.Hammer) machines.Blows(x, eva);
        if (phase == MachinePhase.Listen)
        {
            x.Open = t < p.Listen + MachineRules.Grace + 1;
            x.Fill = Sum(f);
            if (x.Open && Beamed(f)) x.Beamed = 2;
        }
        if (f.Track.At(Crew.Now(), out var shown) && g.Terrain is { } terrain) Trail(x, shown, terrain, phase, p.Horn, dt);
    }

    private void Trail(Prospector x, in Sample<MachinePacket> shown, ITerrain terrain, MachinePhase phase, double horn, double dt)
    {
        var old = x.Pos;
        var before = x.V;
        x.Up = shown.Pos.Normalized();
        x.Pos = x.Up * (g.World.Ref.R + terrain.HeightAt(x.Up));
        var ahead = new DVec3(0, 0, -1).Rotate(shown.Quat);
        ahead = ahead.AddScaled(x.Up, -ahead.Dot(x.Up)).Normalized();
        var angle = Math.Atan2(x.Fwd.Cross(ahead).Dot(x.Up), x.Fwd.Dot(ahead));
        var way = MathX.Clamp((x.Pos - old).Dot(ahead), -0.1, 0.1);
        x.Fwd = ahead;
        x.WayLeft += way - angle * MachineMotion.Gauge;
        x.WayRight += way + angle * MachineMotion.Gauge;
        if (dt > 0)
        {
            var v = MathX.Clamp(way / dt, 0, 1.5);
            x.V = v < 0.02 ? 0 : v;
            x.Turn = Math.Abs(angle) / dt < 0.01 ? 0 : MathX.Clamp(angle / dt, -1, 1);
            if (x.V > 0.05 && before <= 0.05 && phase == MachinePhase.Drive) Machines!.Emit(x, "drive");
        }
        if (x.V != 0 || x.Turn != 0) x.Nrm = x.Nrm.Lerp(terrain.NormalAt(x.Pos, 0.9), 1 - Math.Exp(-6 * dt)).Normalized();
        x.HornYaw = MathX.WrapPi(x.HornYaw + MathX.WrapPi(horn - x.HornYaw) * (1 - Math.Exp(-8 * dt)));
    }

    /// <summary>
    /// The phase changes: the same events as at the owner. Whoever hears of it only in the middle is not punished for what they missed.
    /// </summary>
    private void Jump(Prospector x, MachinePhase phase, double t, Eva eva)
    {
        var machines = Machines!;
        var blows = MachineRules.Blows;
        var was = x.Phase;
        if (was == MachinePhase.Hammer && phase == MachinePhase.Listen && t < 0.4)
        {
            x.T = MachineRules.Hammer;
            machines.Blows(x, eva);
        }
        x.Enter(phase, t);
        if (phase != MachinePhase.Drive) x.V = x.Turn = 0;
        switch (phase)
        {
            case MachinePhase.Anchor:
                machines.Emit(x, "anchor");
                break;
            case MachinePhase.Listen:
                machines.Emit(x, "listen");
                break;
            case MachinePhase.Drive when was == MachinePhase.Listen:
                machines.Emit(x, "close");
                machines.Save(x);
                break;
            case MachinePhase.Hammer:
                while (x.Blow < blows.Length && t - blows[x.Blow] > 0.25) x.Blow++;
                if (x.Blow < blows.Length) break;
                x.Ring = t - blows[^1];
                x.RingAt = x.Pos.AddScaled(x.Fwd, MachineMotion.StrikeAhead);
                x.Passed = true;
                break;
        }
    }
}
