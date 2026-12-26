using Echolot.Core.Game;

namespace Echolot.Core.Crew;

// Members, cards and the pilot's seat.
public sealed partial class Session
{
    /// <summary>State of the own line last frame, and last told.</summary>
    private bool _line = true, _wasUp = true;
    private double _upAt = -1e9, _downAt = -1e9;
    /// <summary>The seat was taken from this pilot when they went missing.</summary>
    private (int Slot, double T)? _took;
    /// <summary>Whoever was there when casting off is not announced again.</summary>
    private readonly HashSet<string> _seenStart = [];
    private readonly HashSet<Who> _met = [];
    /// <summary>Ids that I have removed.</summary>
    private readonly HashSet<string> _banned = [];
    /// <summary>Who wants the pilot's seat, in the order of asking.</summary>
    private readonly List<int> _seats = [];
    /// <summary>Gets the seat as soon as they know where the ship is.</summary>
    private int? _seatFor;
    private readonly Who?[] _cards = new Who?[4];

    /// <summary>
    /// Silent for so long. After a gap of the own line it counts anew: perhaps the others connect again only after me.
    /// </summary>
    private double Silent(Peer p) => _t - Math.Max(p.Last, p.Lost ? -1e9 : _upAt);

    private void People(double d)
    {
        Line();
        if (!_seated)
        {
            _unseated += d;
            Reveal();
            var free = Array.IndexOf(Roster.Peers, null);
            Me = free < 0 ? 3 : free;
        }
        else if (_unseated > 1)
        {
            Reveal();
        }
        for (var s = 0; s < 4; s++) if (Roster.Peers[s] is { } id && id != Link.Me) Watch(id, s);
        if (_begun) Welcome();
    }

    private void Line()
    {
        var up = Link.Up;
        if (up != _line)
        {
            _line = up;
            if (!up)
            {
                _downAt = _t;
            }
            else
            {
                _upAt = _t;
                // The pilot was missing only because my line was down: they get the seat back.
                if (Lead && _took is { } took && took.T > _downAt - 2 && Roster.Pilot == Me) _seatFor = took.Slot;
                _took = null;
            }
        }
        if (up == _wasUp || !_begun || Out) return;
        _wasUp = up;
        if (up) Note(Loc.L("Die Verbindung steht wieder.", "The connection is back."));
        else Note(Loc.L("Die Verbindung ist unterbrochen. Du fliegst weiter, bis sie wieder da ist.", "The connection has dropped. You fly on until it is back."), "warn");
    }

    /// <summary>Is this player still there?</summary>
    private void Watch(string id, int s)
    {
        if (!_peers.TryGetValue(id, out var p))
        {
            p = new Peer(id, -1e9) { Lost = true, Since = _t };
            _peers.Add(id, p);
        }
        var gap = Silent(p);
        var loading = p.Hello is { Loading: true };
        // Whoever loads is silent for long, but their line is up.
        var lost = p.Hello is { Bye: true } || p.Mute > _t
            || (!p.Here && gap > (loading ? CrewTime.Silent : CrewTime.Gone))
            || gap > (loading ? CrewTime.Loading : CrewTime.Silent);
        if (lost == p.Lost) return;
        p.Lost = lost;
        p.Since = _t;
        // Not they are missing but my line: no messages.
        var still = Out || !Link.Up || (!lost && p.Still);
        p.Still = lost && still;
        if (!lost)
        {
            if (_begun && p.Told && !still) Emit("back", s);
            return;
        }
        p.Track.Clear();
        p.Shown = null;
        p.O = null;
        Hush(s);
        if (_begun && !still) Emit("lost", s);
    }

    /// <summary>Signals and claims of a slot do not count any more.</summary>
    private void Hush(int s)
    {
        foreach (var signal in _signals) signal.Remove(s);
        _keys.Sync(s, Nothing);
    }

    /// <summary>Tells who has come aboard.</summary>
    private void Welcome()
    {
        foreach (var m in _members)
        {
            if (m.Me || !m.Picked || PeerOf(m) is not { Told: false, Lost: false, Hello.Loading: false, M.Run: > 0 } p) continue;
            p.Told = true;
            var isNew = _met.Add(m.Who);
            if (_seenStart.Contains(m.Peer)) continue;
            Emit(isNew ? "join" : "back", m.Slot);
            Note(Loc.L($"{m.Name} ist an Bord.", $"{m.Name} is aboard."));
        }
    }

    /// <summary>Members by the roster; the objects stay the same. A changed list is a new object.</summary>
    private void Sync()
    {
        var r = Roster;
        var list = _spareMembers;
        list.Clear();
        var free = 0;
        for (var s = 0; s < 4; s++)
        {
            var id = !_seated && s == Me ? Link.Me : r.Peers[s];
            if (id is null) continue;
            var who = r.Whos[s] ?? NextFree(r, ref free);
            var m = id == Link.Me ? My : Known(id);
            m ??= Blank(s, id, false, Book.Names.GetValueOrDefault(who) ?? "?");
            m.Slot = s;
            if (m.Who != who)
            {
                m.Who = who;
                m.Color = CrewTables.ColorOf(who);
            }
            m.Picked = r.Whos[s] is not null && _seated;
            if (_peers.TryGetValue(id, out var p))
            {
                if (p.Hello is { } h)
                {
                    m.Name = h.Name;
                    m.Lang = h.Lang;
                    m.Ready = h.Ready;
                    m.Loading = h.Loading;
                }
                m.Lost = p.Lost;
                m.Gap = Math.Max(0, Silent(p));
            }
            if (m.Picked && _begun && m.Name != "?") Book.Names[who] = m.Name;
            list.Add(m);
        }
        if (Same(list, _members)) return;
        _members = list;
        _spareMembers = [];
    }

    private Member? Known(string id)
    {
        foreach (var m in _members) if (!m.Me && m.Peer == id) return m;
        return null;
    }

    /// <summary>The next person nobody has the card of.</summary>
    private static Who NextFree(Roster r, ref int from)
    {
        while (from < 4)
        {
            var who = (Who)from++;
            if (Array.IndexOf(r.Whos, who) < 0) return who;
        }
        return Who.Sascha;
    }

    private static Member Blank(int slot, string peer, bool me, string name) => new() { Slot = slot, Peer = peer, Me = me, Name = name };

    // ---------- Host: slots and cards ----------

    /// <summary>Confirms cards as wished, first come, first served.</summary>
    private void Assign()
    {
        var r = Roster;
        var w = _cards;
        r.Whos.CopyTo(w, 0);
        for (var s = 0; s < 4; s++)
        {
            if (r.Peers[s] is not { } id)
            {
                w[s] = null;
                continue;
            }
            if (r.Started && w[s] is not null) continue;
            var want = id == Link.Me ? _wish : _peers.GetValueOrDefault(id)?.Hello is { } h ? h.Who : w[s];
            if (want is null || Array.IndexOf(w, want) < 0) w[s] = want;
        }
        if (!w.AsSpan().SequenceEqual(r.Whos)) Roster = r with { Whos = [.. w] };
    }

    internal void Kick(int s)
    {
        if (!Lead || s is < 0 or > 3 || Roster.Peers[s] is not { } id || s == Me) return;
        _banned.Add(id);
        var marks = new List<string>();
        if (Roster.Marks[s] is { } mark) marks.Add(mark);
        if (_peers.GetValueOrDefault(id)?.Hello?.Mark is { } shown && !marks.Contains(shown)) marks.Add(shown);
        Drop(s);
        Roster = Roster with { Banned = [.. Roster.Banned.Where(x => !marks.Contains(x)).Concat(marks).TakeLast(4)] };
    }

    /// <summary>Removed by this or an earlier host (then only the mark tells).</summary>
    private bool Barred(Peer p)
    {
        if (_banned.Contains(p.Id)) return true;
        return p.Hello is { } h && (Contains(Roster.Banned, h.Mark) || (h.Old is not null && Contains(Roster.Banned, h.Old)));
    }

    private static T?[] With<T>(T?[] list, int i, T? value)
    {
        var copy = (T?[])list.Clone();
        copy[i] = value;
        return copy;
    }

    private void Drop(int s)
    {
        var r = Roster;
        _clock.Forget(s);
        Hush(s);
        r = r with { Peers = With(r.Peers, s, null), Whos = With(r.Whos, s, null), Marks = With(r.Marks, s, null) };
        Roster = r.Pilot == s ? r with { Pilot = null, Seat = Next(r.Seat) } : r;
    }

    /// <summary>Host: gives slots and cards, the pilot's seat, the switches of the stage.</summary>
    private void Rule(double d)
    {
        for (var s = 0; s < 4; s++)
            if (Roster.Peers[s] is { } id && id != Link.Me && !Roster.Started && _peers.GetValueOrDefault(id) is { Lost: true }) Drop(s);
        foreach (var p in _peers.Values) Admit(p, d);
        Assign();
        Cockpit();
        Switches();
    }

    /// <summary>Somebody without a slot: do they get one?</summary>
    private void Admit(Peer p, double d)
    {
        if (Out || p.Hello is not { Bye: false } h || !p.Here || !p.Same || p.Mute > _t || Contains(Roster.Peers, p.Id) || Barred(p) || _t - p.Last > CrewTime.Grey) return;
        // Will prove themselves in a moment.
        if (h.Waits && h.Old is null && (p.Wait += d) < 6) return;
        var r = Roster;
        var own = -1;
        if (h.Old is not null) for (var i = 3; i >= 0; i--) if (r.Marks[i] == h.Old && i != Me) own = i;
        if (own >= 0)
        {
            var q = r.Peers[own] is { } sits ? _peers.GetValueOrDefault(sits) : null;
            if (q is null || q.Lost || !q.Here || q.Hello is { Bye: true } || _t - q.Last > CrewTime.Grey)
            {
                Seat(p, own);
                return;
            }
            if ((p.Wait += d) < 6) return;
        }
        if (r.Locked) return;
        // Has the name of somebody lost but cannot prove it: gets that slot only once it would be free for everybody.
        var s = -1;
        for (var i = 3; i >= 0; i--)
            if (LostAt(r, i) is not null && r.Whos[i] is { } who && Book.Names.GetValueOrDefault(who) == h.Name) s = i;
        if (s >= 0 && _t - LostAt(r, s)!.Since <= CrewTime.Free) return;
        if (s < 0) s = Array.IndexOf(r.Peers, null);
        if (s < 0)
        {
            for (var i = 3; i >= 0; i--) if (LostAt(r, i) is { } q && _t - q.Since > CrewTime.Free) s = i;
            if (s >= 0) Drop(s);
        }
        if (s >= 0) Seat(p, s);
    }

    private Peer? LostAt(Roster r, int s) => r.Peers[s] is { } id && id != Link.Me && _peers.GetValueOrDefault(id) is { Lost: true } p ? p : null;

    private void Seat(Peer p, int s)
    {
        var r = Roster;
        var fresh = r.Started && r.Pilot == s && r.Peers[s] != p.Id;
        if (!_kept) KeepKey();
        p.Wait = 0;
        Roster = r with { Peers = With(r.Peers, s, p.Id), Marks = With(r.Marks, s, p.Hello!.Mark) };
        // The old wish for the seat does not count for the new game: otherwise it would get the seat before it knows where the ship is,
        // and nobody would tell it.
        Hush(s);
        _seats.Remove(s);
        if (fresh) Lend(s);
        _clock.Forget(s);
    }

    /// <summary>The host decides these; <see cref="Truth"/> and <see cref="Run"/> stay the same objects while nothing changes.</summary>
    private void Switches()
    {
        if (Truth is not { } t) return;
        var p = Roster.Pilot;
        var quiet = g.Crew is { Quiet: true };
        var rescue = p == Me || p is null ? Story is { Recovering: true } && _begun && !_loading : _lastU is { Crashed: true };
        // The script of the ship (Bord) runs the countdown.
        var launch = Run.Launch;
        if (Run.Quiet != quiet || Run.Rescue != rescue) Run = Run with { Quiet = quiet, Rescue = rescue };
        if (t.Quiet != quiet || t.Rescue != rescue || t.Launch != launch) Truth = t = t with { Quiet = quiet, Rescue = rescue, Launch = launch };
        if (_old is not null && (_t - _oldAt > 10 || !Behind(t.No))) _old = null;
    }

    /// <summary>Is somebody still in an earlier stage?</summary>
    private bool Behind(int no)
    {
        foreach (var m in _members) if (!m.Me && !m.Lost && (PeerOf(m)?.M?.Run ?? 0) < no) return true;
        return false;
    }

    // ---------- Pilot's seat ----------

    private static double First(double[]? v) => v is { Length: > 0 } ? v[0] : double.NaN;

    /// <summary>
    /// Pilot's seat (CREW.md 5.6): free if nobody has it or the pilot is missing; in flight the host steps in after 3 s.
    /// </summary>
    private void Cockpit()
    {
        if (_seatFor is { } back)
        {
            var m = MemberAt(back);
            var p = m is null ? null : PeerOf(m);
            if (m is null || m.Lost || (Roster.Pilot != Me && Roster.Pilot is not null))
            {
                _seatFor = null;
            }
            else if (p is { Hello.Loading: false } && m.Gap < 1 && Truth is not null && Truth.No == _entered && p.M?.Run == Truth.No && g.Mode != "cruise")
            {
                _seatFor = null;
                Give(back);
                return;
            }
        }
        // Sits at the controls but does not say where the ship is.
        if (MemberAt(Roster.Pilot) is { Me: false, Lost: false, Loading: false } q && q.Gap < CrewTime.Grey && _begun && !_loading && _entered > 0
            && _t - Math.Max(Math.Max(_uAt, _truthAt), _upAt) > CrewTime.Ship) Lend(q.Slot);

        var pilot = MemberAt(Roster.Pilot);
        var wishes = Signals(Crew.Signal.Seat);
        for (var i = _seats.Count - 1; i >= 0; i--) if (First(wishes.GetValueOrDefault(_seats[i])) != 1) _seats.RemoveAt(i);
        foreach (var (slot, v) in wishes) if (First(v) == 1 && !_seats.Contains(slot)) _seats.Add(slot);
        var next = NextPilot();
        var up = Roster.Pilot is { } at && First(wishes.GetValueOrDefault(at)) == 0;
        var gone = pilot is null || pilot.Lost || (!pilot.Me && pilot.Gap >= CrewTime.Grey);
        var air = g.Mode == "flight" && !g.Ship.Landed && _begun;
        // With the pilot outside, whoever is aboard may sit down.
        if (next is not null && (gone || up || pilot!.Away || (pilot.Body is not null && g.Ship.Landed)))
        {
            Give(next);
            return;
        }
        if (up)
        {
            if (!air) Give(null);
            return;
        }
        if (!gone) return;
        if (Roster.Started && (air || g.Mode == "cruise") && (pilot is null || pilot.Lost || g.Mode != "cruise"))
        {
            Give(Me);
            if (pilot is { Lost: false }) _took = (pilot.Slot, _t);
            if (air) g.Get<Flight>("flight")?.Hold();
            Emit("pilot_lost", pilot?.Slot ?? Me);
        }
        else if (pilot is { Lost: true })
        {
            Give(null);
        }
    }

    private int? NextPilot()
    {
        foreach (var s in _seats)
        {
            if (s == Roster.Pilot || MemberAt(s) is not { Lost: false } m) continue;
            if (m.Me || m.Gap < CrewTime.Grey) return s;
        }
        return null;
    }

    /// <summary>
    /// The pilot has started again and does not know where the ship is: until they play again the host says it, then they get the seat back.
    /// </summary>
    private void Lend(int s)
    {
        Give(null);
        _seatFor = s;
    }

    private void Give(int? s)
    {
        _uAt = _t;
        Roster = Roster with { Pilot = s, Seat = Next(Roster.Seat) };
        if (s is { } slot) _seats.Remove(slot);
        if (s == Me) Signal(Crew.Signal.Seat, null);
        Emit("seat", s ?? Me, s is null);
    }

    internal void TakeSeat()
    {
        if (Pilot) return;
        if (Lead && Roster.Pilot is null) Give(Me);
        else Signal(Crew.Signal.Seat, [1]);
    }

    internal void LeaveSeat()
    {
        if (!Pilot) Signal(Crew.Signal.Seat, null);
        else if (Lead && !_begun) Give(null);
        else Signal(Crew.Signal.Seat, [0]);
    }
}
