using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story.Coop;

namespace Echolot.Core.Story;

// What somebody in a crew does differently: taking a seat, working at a sensor head, helping, waiting for the others.
public sealed partial class Bot
{
    /// <summary>Offers that belong to something else, or that would only be in the way.</summary>
    private static readonly string[] NotOffered = ["ship_exit", "ship_hatch", "post_take", "post_place"];

    /// <summary>What it has decided about an offer once, it keeps to.</summary>
    private readonly Dictionary<string, bool> _yes = [];
    /// <summary>Seconds without anybody at the controls; at a head without a seat; waiting as pilot; since the beginning (rhythm for power and marks).</summary>
    private double _empty, _seatless, _wait, _crewT;
    private bool _tapped;

    /// <summary>True = the input is taken; otherwise the usual way to the goal counts (in a Par too: there it is the nearest open task).</summary>
    private bool Crewmate(ICrew crew, Goal goal, double dt)
    {
        var me = crew.My;
        // Twice a second.
        var beat = Math.Floor(_t * 2) != Math.Floor((_t - dt) * 2);
        _crewT += dt;
        // Lies without air: only wait.
        if (me.Station == Station.Down) return true;
        if (me.Body is { } body)
        {
            _empty = _wait = 0;
            return Outside(crew, body, goal, beat, dt);
        }
        if (g.Mode is not ("flight" or "cruise")) return false;
        TakeControls(crew, beat, dt);
        var foot = g.Ship.Landed && g.Mode == "flight"
            && (goal.Kind is "exit" or "walk" or "receiver" or "lampOff" || (goal.Kind is "use" or "scan" && goal.Pos is not null && (goal.R ?? 0) < 200));
        if (foot)
        {
            if (Pulse(2, 1)) Keys["interact"] = 1;
            return true;
        }
        if (crew.Repair.Mark is { } fix)
        {
            // Hold, and let go with the stroke.
            if (fix.Held < 0.8 || Math.Abs(fix.Off) > 0.12) Keys["interact"] = 1;
        }
        else if (Offered(crew, goal))
        {
            Keys["interact"] = 1;
            return true;
        }
        return crew.Pilot ? AtControls(crew, goal, dt) : AtHead(crew, goal, beat, dt);
    }

    private static bool Other(Member m) => !m.Me && !m.Lost && !m.Away;

    // ---------- Outside ----------

    private bool Outside(ICrew crew, CrewBody body, Goal goal, bool beat, double dt)
    {
        var from = body.Pos;
        if (g.Mode == "eva" && InNeed(crew, from) is { } friend)
        {
            var q = friend.Body!.Pos;
            if (q.DistanceTo(from) > 1.8)
            {
                Walk(q, 1.4, dt);
            }
            else
            {
                Aim(q, dt);
                Keys["interact"] = 1;
            }
            return true;
        }
        if (beat && g.Mode == "eva") KeepUp(crew, from, goal);
        if (goal.Kind == "choice")
        {
            // Deciding with the feet: stand in the ring; whoever has the last word holds F there.
            var site = story.Site("triton_feld");
            var ring = _options.Choice == "answer" ? site.At("klopfer", 26, 46, 1) : site.At("klareis", 20, 40, 0.1);
            if (ring() is { } p && p.DistanceTo(from) > 2) Walk(p, 1.6, dt);
            else if (Offered(crew, goal)) Keys["interact"] = 1;
            return true;
        }
        if (!Offered(crew, goal)) return false;
        Keys["interact"] = 1;
        return true;
    }

    private static bool Near(Member m, in DVec3 from, double r) => m.Body is { Dive: false } body && body.Pos.DistanceTo(from) < r;

    /// <summary>A friend lies on the ground, has been knocked over or has hardly any air left.</summary>
    private static Member? InNeed(ICrew crew, in DVec3 from)
    {
        foreach (var m in crew.Members)
        {
            if (!Other(m)) continue;
            if ((m.Station == Station.Down && Near(m, from, 60)) || (crew.Help.Fallen(m.Slot) && Near(m, from, 8))) return m;
            if (m.O2 < 0.25 && crew.My.O2 > m.O2 + 0.15 && Near(m, from, 40)) return m;
        }
        return null;
    }

    /// <summary>Left behind, and the others are much closer to the goal: catching up. In between a mark and a phrase, as people do.</summary>
    private void KeepUp(ICrew crew, in DVec3 from, Goal goal)
    {
        if (goal.Kind == "walk" && !crew.Quiet && goal.Pos?.Invoke() is { } p)
        {
            foreach (var m in crew.Members)
            {
                if (!Other(m) || !Near(m, from, 2e4) || Near(m, from, 180) || m.Body!.Pos.DistanceTo(p) >= from.DistanceTo(p) - 120) continue;
                g.Input.Press("group");
                Note("gruppe");
                break;
            }
        }
        var n = (int)Math.Floor(_crewT * 2) + crew.Me * 37;
        if (n % 90 == 0) g.Input.Press("mark");
        if (n % 130 == 0) crew.Pings.Phrase(n / 130 % 8);
    }

    // ---------- On board ----------

    /// <summary>If nobody is at the controls, the first one takes the seat; if all others are outside, only after the offer.</summary>
    private void TakeControls(ICrew crew, bool beat, double dt)
    {
        bool flown = crew.Pilot, outside = false;
        foreach (var m in crew.Members)
        {
            if (!Other(m)) continue;
            flown |= m.Station == Station.Pilot;
            outside |= m.Body is not null;
        }
        _empty = flown ? 0 : _empty + dt;
        if (flown || !beat || _empty <= (outside ? 22 : 1.5) + crew.Me * 1.2) return;
        g.Input.Press("seat1");
        Note("sitz");
    }

    private bool AtControls(ICrew crew, Goal goal, double dt)
    {
        // All shall come along: whoever waits on board begins the countdown after a while. What the story wants counts, not the own work.
        var wants = ((story.Ctx as CrewCtx)?.Asks ?? goal).Kind;
        _wait = g.Ship.Landed && g.Mode == "flight" && crew.AnyOut() && wants is "enter" or "wait" ? _wait + dt : 0;
        if (_wait > 20)
        {
            Keys["up"] = 1;
            return true;
        }
        if (g.Mode != "cruise") return false;
        if (goal.Kind == "aim")
        {
            if (goal.Pos?.Invoke() is { } p) Aim(p, dt);
        }
        else if (goal.Kind is "key" or "tap")
        {
            Press(goal, dt);
        }
        return true;
    }

    private bool AtHead(ICrew crew, Goal goal, bool beat, double dt)
    {
        _seatless = crew.My.Station == Station.None ? _seatless + dt : 0;
        if (_seatless > 1.5 && beat)
        {
            var n = 0;
            foreach (var m in crew.Members) if (Other(m) && m.Slot < crew.Me && m.Station != Station.Pilot) n++;
            g.Input.Press("seat" + (2 + n % 3));
        }
        if ((goal.Kind == "use" && goal.Pos is null) || goal.Kind is "key" or "tap") return false;
        // The pilot sleeps.
        if (goal.Kind == "travel" && g.Mode == "flight" && beat && _t - _lastKey > 55 && story.CanLaunch().Ok) g.Input.Press("cruise");
        Watchman(crew, goal, beat, dt);
        return true;
    }

    /// <summary>
    /// Something to hold is offered that is not the running goal (repair, ignition, last word, letter): what is not necessary
    /// only every second one accepts.
    /// </summary>
    private bool Offered(ICrew crew, Goal goal)
    {
        // What begins with halten_ belongs to the fight.
        if (g.Get<Interact>("interact")?.Current is not { } current || NotOffered.Contains(current.Id) || current.Id.StartsWith("halten_", StringComparison.Ordinal)) return false;
        if (current.Id == goal.Id || goal.Kind == "choice") return Pulse(2.6, 2.3);
        if (!_yes.TryGetValue(current.Id, out var yes))
        {
            var h = (uint)(crew.Me * 7 + 3);
            foreach (var x in current.Id) h = unchecked(h * 31 + x);
            _yes[current.Id] = yes = (h >> 3) % 2 == 0;
        }
        return yes && Pulse(2.6, 2.3);
    }

    /// <summary>A key for the own work (Jobs): first look, then press or hold; "tap" in time with the heartbeat.</summary>
    private void Press(Goal goal, double dt)
    {
        if (goal.Pos?.Invoke() is { } p && Aim(p, dt) > (goal.R ?? 0.12) * 0.7) return;
        if (goal.Kind == "tap")
        {
            // Everybody a little beside the others.
            var beat = Rhythm.BeatCount(g.Time) + (g.Crew?.Me ?? 0) * 0.03 - 0.03;
            var f = beat - Math.Floor(beat);
            if (goal.Min is not (null or 0))
            {
                // Hold, and let go with the stroke.
                Keys["interact"] = f > 0.55 ? 1 : 0;
                return;
            }
            var on = f is < 0.08 or (> 0.155 and < 0.23);
            // Tapping is a press, not a hold.
            if (on && !_tapped) g.Input.Press("interact");
            _tapped = on;
            return;
        }
        if (goal.Id is not { } key) return;
        if (goal.Min is { } held and not 0)
        {
            Keys[key] = _t % (held + 1.4) < held + 0.5 ? 1 : 0;
            return;
        }
        // Read for a moment, press, and only then see what happens.
        var s = _t - _lastKey + 4;
        if (Math.Floor(s / 5) != Math.Floor((s - dt) / 5)) g.Input.Press(key);
    }

    /// <summary>At a sensor head: ice, find, goal of the story, otherwise measuring what is in reach; and marking the landing place and giving power.</summary>
    private void Watchman(ICrew crew, Goal goal, bool beat, double dt)
    {
        var heads = crew.Heads;
        if (g.Get<IIce>("ice") is { State: "läuft" } ice)
        {
            if (beat && !heads.Locked && crew.IceCrew.Free is { } free) g.Input.Press(SeatOf(free));
            Defend(ice, dt);
            return;
        }
        var found = crew.Finds.Current is { } find ? Jobs.PlaceOf(g, find) : (DVec3?)null;
        var p = found ?? (goal.Kind is "scan" or "aim" or "align" or "land" or "fly" ? goal.Pos?.Invoke() : null);
        var scan = found is not null || goal.Kind == "scan";
        if (p is null && ToMeasure(heads) is { } next)
        {
            p = next;
            scan = true;
        }
        if (p is { } to)
        {
            // If another head sees it better, change there.
            if (beat && !heads.Locked && heads.Seer(to) is { } head && head != heads.Head) g.Input.Press(SeatOf(head));
            var a = Aim(to, dt);
            if (scan && a < 0.12) Keys["scan"] = 1;
            if (goal.Kind == "land" && a < 0.1 && beat && Math.Floor(_crewT) % 9 == 0) g.Input.Press("mark");
        }
        // Giving power.
        if (_crewT % 13 > 12.3) Keys["up"] = 1;
    }

    private static string SeatOf(Head head) => "seat" + (2 + (int)head);

    /// <summary>What is in reach, has not been measured and lies closest to the middle of the picture.</summary>
    private DVec3? ToMeasure(IHeads heads)
    {
        if (g.Get<Scan>("scan") is not { } scan) return null;
        var eye = g.View.Pos;
        var ahead = new DVec3(0, 0, -1).Rotate(g.View.Quat);
        DVec3? best = null;
        // rad
        double least = 3;
        foreach (var point in scan.Points)
        {
            if (scan.Has(point.Id) || point.Enabled?.Invoke() == false) continue;
            if (point.Pos() is not { } q || q.DistanceTo(eye) > point.Range() || heads.Seer(q) is null) continue;
            var a = (q - eye).AngleTo(ahead);
            if (a >= least) continue;
            least = a;
            best = q;
        }
        return best;
    }

    // ---------- Fight ----------

    /// <summary>The part of this player: stepping behind the machine and holding it, or making noise. True = the input is taken.</summary>
    private bool Part(ICrew crew, Prospector x, IEva eva, double d, double dt)
    {
        var part = crew.Brawl.Part(x.Id);
        var driving = x.Phase == MachinePhase.Drive;
        if (part == Core.Crew.Part.Griff && (!driving || x.T > 1) && x.Plus == 0 && !x.Rolling && !(x.Phase == MachinePhase.Hammer && x.T > 0.3))
        {
            if (g.Get<Interact>("interact")?.Current?.Id == "halten_" + x.Id)
            {
                Aim(x.Pos.AddScaled(x.Fwd, -0.8).AddScaled(x.Up, 0.8), dt);
                Keys["interact"] = 1;
                return true;
            }
            var behind = x.Pos.AddScaled(x.Fwd, -1.35);
            if (behind.DistanceTo(eva.Pos) > 0.5 && (x.Phase != MachinePhase.Listen || x.T < 0.6))
            {
                Walk(behind, 0.4, dt);
                return true;
            }
        }
        if (part == Core.Crew.Part.Krach && driving && x.T < 1.6 && !Calm && eva.Grounded && eva.JumpT < 0 && d > 3.6) g.Input.Press("up");
        return false;
    }

    /// <summary>A friend stands in the picture: a step to the side.</summary>
    private static bool FriendAhead(ICrew crew, IMachine m, IEva eva, double d)
    {
        var to = m.Pos - eva.Pos;
        foreach (var x in crew.Members)
        {
            if (!x.Me && x.Body is { } body && body.Pos.DistanceTo(eva.Pos) < d && (body.Pos - eva.Pos).AngleTo(to) < 0.3) return true;
        }
        return false;
    }
}
