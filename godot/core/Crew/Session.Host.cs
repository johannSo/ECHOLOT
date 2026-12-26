using System.Numerics;
using Echolot.Core.Game;

namespace Echolot.Core.Crew;

// Who is the host (CREW.md section 7).
public sealed partial class Session
{
    /// <summary>Somebody who says they are the host.</summary>
    private readonly record struct Claimant(long Epoch, int Slot, string Id, bool Started);

    /// <summary>Have not taken me in.</summary>
    private readonly HashSet<string> _tried = [];
    /// <summary>Host whose casting off has failed: if they come after all, it goes on with them.</summary>
    private string _fled = "";
    /// <summary>Host before I went on alone.</summary>
    private string _before = "";
    /// <summary>It still has to be said who leads now.</summary>
    private bool _tell;
    private double _adoptAt;

    private static int Next(int n) => (n + 1) % 1_000_000_000;

    private static int Count(string?[] peers)
    {
        var n = 0;
        foreach (var p in peers) if (p is not null) n++;
        return n;
    }

    private static bool Contains(string?[] list, string id) => Array.IndexOf(list, id) >= 0;

    private void PickHost(double d)
    {
        var r = Roster;
        var virgin = Lead && !r.Started && Count(r.Peers) < 2;
        var open = !_seated || virgin;
        var best = Strongest(r, virgin, open, out var more);
        if (open && !Lead)
        {
            // Whom I follow does not take me in, and somebody else leads as well: ask the next one.
            if (best is null)
            {
                _tried.Clear();
            }
            else if (more && best.Value.Id == _hostId && _unseated > 9 && !Roster.Locked)
            {
                _tried.Add(best.Value.Id);
                _unseated = 0;
            }
        }
        if (best is { } b && b.Id != Link.Me) Follow(b, virgin);
        else if (best is null) _hostId = null;
        if (Lead) Alone(d);
        else Await(r, d);
    }

    private Claimant? Strongest(Roster r, bool virgin, bool open, out bool more)
    {
        var was = Lead || open || _hostId is null ? null : _peers.GetValueOrDefault(_hostId);
        var steady = was is { Here: true, Lost: false, Claim: not null } && _t - was.Last < CrewTime.Grey && was.Hello is not ({ Yield: true } or { Bye: true })
            ? was.Claim : null;
        more = false;
        Claimant? best = Lead ? new Claimant(r.Epoch, Me, Link.Me, r.Started) : null;
        foreach (var p in _peers.Values)
        {
            if (p.Claim is not { } c || (open && !p.Here) || p.Lost || p.Mute > _t || p.Hello is { Bye: true }) continue;
            // Whoever is on the way does not go back to the lobby.
            if ((_begun && !c.Started) || (!open && c.Epoch > _top + Leap)) continue;
            var at = Array.IndexOf(c.Peers, p.Id);
            var own = open ? -1 : Array.IndexOf(r.Peers, p.Id);
            // Who already sits has the slot that I know, not the one they name.
            var slot = own < 0 ? at : own;
            if (at < 0 || (!open && own < 0 && !MayLead(p, c)) || Barred(p)) continue;
            if (!open)
            {
                _top = Math.Max(_top, c.Epoch);
            }
            else if (_tried.Contains(p.Id))
            {
                more = true;
                continue;
            }
            if (p.Id != _hostId) more = true;
            // Two claim the same at the same time: whom I hear, I keep following.
            if (steady is not null && c.Epoch == steady.Epoch && c.Started == steady.Started && p.Id != _hostId) continue;
            var big = virgin && best?.Id == Link.Me && (c.Started || Count(c.Peers) > 1);
            var claimant = new Claimant(c.Epoch, slot, p.Id, c.Started);
            if (best is not { } b || big || Stronger(claimant, b)) best = claimant;
        }
        return best;
    }

    /// <summary>Strangers lead only if nobody else does.</summary>
    private bool MayLead(Peer p, Roster claim) =>
        Contains(claim.Peers, Link.Me) && (_iso || _noHost > CrewTime.Grey || (p.Id == _fled && claim.Started));

    private static bool Stronger(in Claimant a, in Claimant b)
    {
        if (a.Started != b.Started) return a.Started;
        if (a.Epoch != b.Epoch) return a.Epoch > b.Epoch;
        return a.Slot != b.Slot ? a.Slot < b.Slot : string.CompareOrdinal(a.Id, b.Id) < 0;
    }

    private void Follow(in Claimant b, bool virgin)
    {
        if (Lead)
        {
            Lead = _iso = false;
            _split = _begun;
            if (_yields > 0) _yields = 60;
            if (virgin)
            {
                _seated = false;
                Regain();
            }
        }
        _hostId = b.Id;
        if (_prevHost != b.Id)
        {
            _prevHost = b.Id;
            _clock.Reset();
            if (_seated && _begun)
            {
                _knownTill = _t + 6;
                _tell = true;
            }
        }
        // After an outage I may first hear somebody who also only flew on alone: tell only who really leads, and only if it is
        // somebody else than before.
        if (_tell && b.Epoch > 0)
        {
            _tell = false;
            if (b.Id != _before) Told(b.Slot, b.Id);
            _before = "";
        }
        _noHost = 0;
    }

    /// <summary>I lead.</summary>
    private void Alone(double d)
    {
        if (!_iso || !Link.Up)
        {
            _alone = 0;
        }
        else if ((_alone += d) > 8)
        {
            // Was cut off alone: back again, and nobody else leads.
            _iso = false;
            _before = "";
            Roster = Roster with { Epoch = ++_top };
        }
        if (_yields > 0) _yields = Math.Max(0.01, _yields - d);
    }

    /// <summary>Somebody else leads, or nobody: then I may have to.</summary>
    private void Await(Roster r, double d)
    {
        _yields = Math.Max(0, _yields - d);
        var host = _hostId is null ? null : _peers.GetValueOrDefault(_hostId);
        if (!_seated || (host is not null && host.Hello is not { Yield: true }))
        {
            _noHost = 0;
            return;
        }
        _noHost += d;
        if (host is null && (!Link.Up || (Count(r.Peers) > 2 && !OthersThere())))
        {
            GoIso();
            return;
        }
        // On the way whoever already plays leads; whoever still loads only if nobody else is there.
        var fit = Fit(host, false, true);
        if (fit == 0) fit = Fit(host, true, true);
        if (fit == 0) fit = Fit(host, false, false);
        if (fit == 0) fit = Fit(host, true, false);
        var mine = (fit & (1 << Me)) != 0;
        var rank = BitOperations.PopCount((uint)(fit & ((1 << Me) - 1)));
        if (mine ? _noHost >= rank * 3 : fit == 0 && host is null) Lift(_top + 1);
    }

    private bool OthersThere()
    {
        foreach (var m in _members) if (!m.Me && !m.Lost) return true;
        return false;
    }

    /// <summary>Slots of those who could lead, as bits.</summary>
    private int Fit(Peer? host, bool away, bool playing)
    {
        var fit = 0;
        foreach (var m in _members)
        {
            if (m.Peer == host?.Id || m.Lost || (m.Away && !away)) continue;
            var p = m.Me ? null : PeerOf(m);
            if (playing && Roster.Started && !(m.Me ? _begun && _entered > 0 : p?.M is { Run: > 0 })) continue;
            if (m.Me ? _yields > 0 : p?.Hello is { Yield: true } or { Bye: true }) continue;
            fit |= 1 << m.Slot;
        }
        return fit;
    }

    private void Told(int slot, string id)
    {
        string? name = null;
        foreach (var m in _members) if (m.Peer == id) name = m.Name;
        name ??= _peers.GetValueOrDefault(id)?.Hello?.Name ?? "?";
        Emit("host", slot);
        Note(Loc.L($"{name} hält jetzt die Verbindung.", $"{name} is holding the connection now."));
    }

    /// <summary>Goes on alone without a connection: leads with number 0, every other claim goes first.</summary>
    private void GoIso()
    {
        if (Lead) return;
        if (!_tell) _before = _prevHost;
        _tell = false;
        _iso = true;
        _alone = 0;
        Lift(0);
    }

    /// <summary>Takes over: stage, keys, date, machines, ice and storm go on from the last state.</summary>
    internal void Lift(long epoch)
    {
        var was = _hostId ?? _prevHost;
        Lead = true;
        _hostId = _prevHost = Link.Me;
        _top = Math.Max(_top, epoch);
        if (epoch != 0)
        {
            _tell = false;
            _before = "";
        }
        _hostAt = _t + CrewTime.Grace;
        _knownTill = _t + CrewTime.Known;
        _known = [];
        _rumors.Clear();
        Roster = Roster with { Epoch = epoch };
        _mine.TakeHosts(_got);
        _clock.Lead();
        _noHost = 0;
        HearAll(true);
        if (epoch != 0) Told(Me, Link.Me);
        if (_begun || !Roster.Started || (Truth is not null && (Soon(Truth) || (_card is not null && _lastU is not null)))) return;
        _fled = was;
        Roster = Roster with { Started = false, Pilot = Me, Seat = Next(Roster.Seat) };
        Dock();
    }

    /// <summary>Hears once more what the others claim.</summary>
    private void HearAll(bool lost)
    {
        foreach (var p in _peers.Values)
            if (p.M is not null && (lost || !p.Lost) && SlotOf(p.Id) is { } s) HearClaims(p, s);
    }

    /// <summary>The host has cast off and is gone before anybody knew their state: all sit in the lobby again, the new host can cast off.</summary>
    private void Dock()
    {
        Truth = null;
        _card = null;
        _lastU = null;
        _shipTrack.Clear();
        _got = new Contributions();
        _mine = new Contributions();
        Old = null;
        CardText = Id = "";
        _joined = false;
        _seenLobby = true;
        _seatFor = null;
        _wish = Roster.Whos[Me] ?? _wish;
        Run = new Run { Mask = 1 };
        Note(Loc.L("Der Host ist fort. Bitte neu ablegen.", "The host has gone. Please cast off again."), "warn");
    }

    public void HandOver()
    {
        if (OthersThere()) _yields = 30;
    }

    /// <summary>Takes over the roster of the host.</summary>
    private void Adopt(Roster r)
    {
        var dt = Math.Min(0.5, _t - _adoptAt);
        var back = _seated && Roster.Started && !r.Started && !_begun;
        var i = Array.IndexOf(r.Peers, Link.Me);
        var seat = Roster.Seat;
        _adoptAt = _t;
        if (!r.Started) _seenLobby = true;
        Roster = r;
        if (seat != r.Seat) _uAt = _t;
        if (back) Dock();
        if (i >= 0)
        {
            // What strangers have claimed before does not count.
            _top = _seated ? Math.Max(_top, r.Epoch) : r.Epoch;
            Me = i;
            if (!_seated || _unseated > 1) Settled();
            _seated = true;
            _unseated = 0;
        }
        else if (_seated && _begun && !Out && !Contains(r.Banned, _mark) && !Contains(r.Banned, _pastMark))
        {
            Unlisted(r, dt);
        }
        else if (_seated && (_unseated += dt) > 1)
        {
            _seated = false;
            _unseated = 0;
            if (_begun)
            {
                Astray();
                return;
            }
            Regain();
            if (r.Locked && !(_proof is not null && Contains(r.Marks, Marks.MarkOf(_proof)))) Out = true;
        }
    }

    /// <summary>
    /// On the way and not in the roster, but not removed either: I was taken in by somebody who does not lead any more. I prove myself to
    /// the new host and play on meanwhile.
    /// </summary>
    private void Unlisted(Roster r, double dt)
    {
        var was = _unseated;
        _unseated += dt;
        if (was <= 1 && _unseated > 1)
        {
            _prove = false;
            if (_options.Key is not null)
            {
                _proof = _options.Key;
            }
            else if (Contains(r.Marks, _mark))
            {
                _proof = _key;
                _key = NewKey();
                _mark = Marks.MarkOf(_key);
            }
            else
            {
                _proof = _past;
            }
        }
        if (_unseated <= 12) return;
        _unseated = 0;
        Astray();
    }

    /// <summary>Removed on the way: goes on alone, as if the others had left.</summary>
    private void Astray()
    {
        var peers = new string?[4];
        var whos = new Who?[4];
        peers[Me] = Link.Me;
        whos[Me] = My.Who;
        Out = _seated = true;
        Roster = Roster with { Peers = peers, Whos = whos, Pilot = Me, Seat = Next(Roster.Seat) };
        GoIso();
        Emit("out", Me);
        Note(Loc.L(
            "Du gehörst nicht mehr zu dieser Mannschaft. Du fliegst allein weiter, der Stand bleibt gespeichert.",
            "You are no longer part of this crew. You fly on alone, the journey stays saved."), "warn");
    }
}
