using System.Text.Json.Nodes;
using Echolot.Core.Game;
using Echolot.Core.Story;

namespace Echolot.Core.Crew;

// What comes from the others: checking it, and taking it over.
public sealed partial class Session
{
    /// <summary>Contributions of the systems to a packet; also what the others last contributed.</summary>
    private sealed class Contributions
    {
        public CruisePacket? Cruise;
        public IReadOnlyList<MachinePacket>? Machines;
        public SpokenPacket? Spoken;
        public StormPacket? Storm;
        public IcePacket? Ice;
        public IReadOnlyList<IcePacketPiece>? Pieces;

        public object? Get(string name) => name switch
        {
            "c" => Cruise, "o" => Machines, "l" => Spoken, "storm" => Storm, "ice" => Ice, "i" => Pieces, _ => null,
        };

        public void Set(string name, object? value)
        {
            switch (name)
            {
                case "c": Cruise = (CruisePacket?)value; break;
                case "o": Machines = (IReadOnlyList<MachinePacket>?)value; break;
                case "l": Spoken = (SpokenPacket?)value; break;
                case "storm": Storm = (StormPacket?)value; break;
                case "ice": Ice = (IcePacket?)value; break;
                case "i": Pieces = (IReadOnlyList<IcePacketPiece>?)value; break;
            }
        }

        /// <summary>What the host alone writes.</summary>
        public void TakeHosts(Contributions other)
        {
            Spoken = other.Spoken ?? Spoken;
            Storm = other.Storm ?? Storm;
            Ice = other.Ice ?? Ice;
            Pieces = other.Pieces ?? Pieces;
        }
    }

    private static readonly IReadOnlyDictionary<string, double[]> Nothing = new Dictionary<string, double[]>();

    private readonly OrderedDictionary<int, double[]>[] _signals = new OrderedDictionary<int, double[]>[Enum.GetValues<Signal>().Length];
    private Action<int, EventKind, double[]>[] _ears = [];
    private Contributions _mine = new(), _got = new();
    /// <summary>What only another player has still heard from the old host.</summary>
    private readonly OrderedDictionary<string, OrderedDictionary<int, Rec>> _rumors = [];
    private Dictionary<string, Rec> _known = [];
    private readonly Track<ShipPacket> _shipTrack = new();
    private ShipPacket? _lastU;
    private double _uAt;
    private Card? _card;
    /// <summary>Who the card is from, and whose was taken over last.</summary>
    private string? _cardOf, _cardHost;
    private bool _joined, _seenLobby;
    private double _truthAt, _lag;

    /// <summary>Missing here, heard of since; entries of the log begin with a dot.</summary>
    private readonly OrderedDictionary<string, double> _lacks = [];
    private double _moreT;
    private string _more = "";

    private void Read(double d)
    {
        foreach (var p in _peers.Values)
        {
            p.Fresh = false;
            p.Here = false;
        }
        var list = Link.Peers();
        for (var i = 0; i < list.Count; i++)
        {
            var info = list[i];
            if (info.Me) continue;
            if (!_peers.TryGetValue(info.Id, out var p)) _peers.Add(info.Id, p = new Peer(info.Id, _t));
            p.Here = true;
            p.Gone = 0;
            // Only just connected, nothing sent yet: that is no state, the last one counts.
            if ((ReferenceEquals(info.Data, p.Data) && info.At == p.At) || info.Data.Count == 0) continue;
            p.Data = info.Data;
            p.At = info.At;
            p.Last = _t;
            p.N++;
            if (p.Mute > _t) continue;
            var v = Check.Version(info.Data);
            p.HasVersion = v is not null;
            p.Same = v is { Same: true };
            p.Fresh = p.Same;
            p.Claim = p.Same ? Check.Claim(info.Data) : null;
        }
        for (var i = _peers.Count - 1; i >= 0; i--)
        {
            var p = _peers.GetAt(i).Value;
            if (p.Here) continue;
            p.Gone += d;
            if (p.Gone > 180 && Array.IndexOf(Roster.Peers, p.Id) < 0) _peers.RemoveAt(i);
        }
    }

    private void Take(Peer p, bool host)
    {
        p.Fresh = false;
        if (host && p.Claim is not null) Adopt(p.Claim);
        var slot = SlotOf(p.Id);
        var r = Roster;
        var seat = slot is not null && (slot == r.Pilot || (host && r.Pilot is null)) ? r.Seat : (int?)null;
        if (Check.Packet(p.Data, new From(slot, host, seat, _ => slot is not null)) is not { } k)
        {
            Unreadable(p);
            return;
        }
        if (k.H is not null) p.Hello = k.H;
        if (slot is not { } s) return;
        var now = _clock.Now();
        if (k.P is not null) p.Track.Push(NetBody.SampleOf(k.P), now);
        if (k.M is not null)
        {
            p.M = k.M;
            HearClaims(p, s);
        }
        else if (p.M is not null)
        {
            // Started again, not back in the game yet.
            p.M = p.M with { Run = 0 };
        }
        if (k.E is not null) HearEvents(p, s, k.E);
        // Nothing has happened yet: the first event counts already.
        else p.Seq = Math.Max(0, p.Seq);
        p.O = k.O is { Count: > 0 } ? k.O : null;
        if (Lead && k.A is { } question) _clock.Asked(s, question);
        if (k.U is { } u)
        {
            if (_lastU is not null && _lastU.Seat != u.Seat) _shipTrack.Clear();
            _lastU = u;
            _uAt = _t;
            _shipTrack.Push(NetBody.SampleOf(u), now);
        }
        if (s == r.Pilot && s != Me)
        {
            if (k.C is not null) _got.Cruise = k.C;
            else if (!p.Data!.ContainsKey("c")) _got.Cruise = null;
        }
        if (host) TakeHosts(p, k);
    }

    private void TakeHosts(Peer p, Packet k)
    {
        if (k.Answers is not null) _clock.Heard(k.Answers[Me]);
        _got.Spoken = k.L;
        _got.Storm = k.Storm;
        _got.Ice = k.Ice;
        _got.Pieces = k.I;
        if (k.Z is not null)
        {
            _card = k.Z;
            _cardOf = p.Id;
            Id = k.Z.Id;
            Cards.TakeBook(Book, k.Z.Crew);
            Lack(k.Z.Scanned, k.Z.Log);
        }
        if (k.S is not null) Stage(k.S);
    }

    private void Unreadable(Peer p)
    {
        for (var i = p.Bad.Count - 1; i >= 0; i--) if (_t - p.Bad[i] >= 10) p.Bad.RemoveAt(i);
        p.Bad.Add(_t);
        if (p.Bad.Count < 3) return;
        p.Mute = _t + 60;
        p.Bad.Clear();
        p.Hello = null;
        p.Claim = null;
        Note(Loc.L(
            "Von einem Mitspieler kommen unlesbare Daten. Wir hören eine Minute lang nicht hin.",
            "Unreadable data is coming from one player. We stop listening for a minute."), "warn");
    }

    private void HearClaims(Peer p, int s)
    {
        var m = p.M!;
        for (var i = 0; i < _signals.Length; i++)
        {
            if (m.Signals.TryGetValue((Signal)i, out var v)) _signals[i][s] = v;
            else _signals[i].Remove(s);
        }
        if (m.More is not null && Lead) Lack(m.More.Scanned, m.More.Log);
        if (m.Run != _entered || _entered == 0) return;
        _keys.Sync(s, m.Keys);
        if (!Lead || _t >= _knownTill) return;
        foreach (var (key, rec) in m.Known)
        {
            if (_keys.Done.ContainsKey(key) || _keys.Undone.Contains(key)) continue;
            var q = _rumors.GetValueOrDefault(key);
            // Counted per player, so that nonsense of one does not displace what the others report.
            if (q?.ContainsKey(s) != true && RumorsOf(s) >= Check.Done) continue;
            if (q is null) _rumors.Add(key, q = []);
            q[s] = rec;
        }
    }

    private int RumorsOf(int slot)
    {
        var n = 0;
        foreach (var q in _rumors.Values) if (q.ContainsKey(slot)) n++;
        return n;
    }

    /// <summary>
    /// After a change of host: has the old host still decided key without my hearing it? Counts only when the stage itself asks for the
    /// key, and only if more than half of the others say the same: a single one could have made it up.
    /// </summary>
    internal Rec? Rumor(string key)
    {
        if (!Host || _t >= _knownTill || _rumors.Count == 0 || _keys.Undone.Contains(key)) return null;
        return _rumors.GetValueOrDefault(key) is { } q ? Believe(key, q) : null;
    }

    // Asked for every open decision in every frame: only here may something be allocated.
    private Rec? Believe(string key, IReadOnlyDictionary<int, Rec> q)
    {
        var asked = 0;
        var say = new List<Rec>();
        foreach (var m in _members)
        {
            if (m.Me || m.Lost || PeerOf(m)?.M?.Run != _entered) continue;
            asked++;
            if (q.TryGetValue(m.Slot, out var rec)) say.Add(rec);
        }
        var found = say.Find(x => say.FindAll(y => Equal(x, y)).Count * 2 > asked);
        if (found is null || (Guards.TryGetValue(key, out var ok) && !ok(found.V))) return null;
        _keys.Settle(key, found);
        return _keys.Rec(key);
    }

    private static bool Equal(Rec a, Rec b) => a.Slot == b.Slot && a.V.AsSpan().SequenceEqual(b.V);

    /// <summary>
    /// What others have measured and entered counts for all. Only after some seconds: mostly one is just doing it oneself and gets it
    /// with a message of one's own.
    /// </summary>
    private void Lack(IReadOnlyList<string> scanned, IReadOnlyList<string> log)
    {
        if (g.Get<Scan>("scan") is { } scan)
            foreach (var id in scanned) if (!scan.Done.Contains(id)) _lacks.TryAdd(id, _t);
        if (g.Get<Logbook>("log") is not { } book) return;
        foreach (var id in log) if (!book.Has(id)) _lacks.TryAdd("." + id, _t);
    }

    private void Share()
    {
        if (!_begun || _loading || _t < _moreT) return;
        _moreT = _t + 0.5;
        var scan = g.Get<Scan>("scan");
        var log = g.Get<Logbook>("log");
        for (var i = 0; i < _lacks.Count;)
        {
            var (id, since) = _lacks.GetAt(i);
            if (_t - since <= (Lead ? 2.5 : 5))
            {
                i++;
                continue;
            }
            _lacks.RemoveAt(i);
            if (id[0] == '.') log?.Unlock(id[1..]);
            else scan?.Done.Add(id);
        }
        _more = "";
        if (Lead || _card is not { } card || scan is null || log is null) return;
        List<string> scanned = [], entries = [];
        foreach (var id in Scans.All) if (scan.Done.Contains(id) && !card.Scanned.Contains(id)) scanned.Add(id);
        foreach (var id in Wire.Logs)
        {
            if (!log.Has(id) || card.Log.Contains(id)) continue;
            if (id != Cards.Letter || Book.Shared.Contains("m8_05")) entries.Add(id);
        }
        if (scanned.Count > 0 || entries.Count > 0) _more = Wire.EncodeMore(scanned, entries);
    }

    private void HearEvents(Peer p, int s, List<EventRec> events)
    {
        var top = 0;
        foreach (var e in events) top = Math.Max(top, e.Seq);
        if (p.Seq >= 0)
        {
            foreach (var e in events.OrderBy(e => e.Seq))
            {
                if (e.Seq <= p.Seq) continue;
                foreach (var hear in _ears) hear(s, e.Kind, e.V);
            }
        }
        p.Seq = Math.Max(p.Seq, top);
    }

    /// <summary>State of the stage from the host.</summary>
    private void Stage(StagePacket s)
    {
        var turned = Truth is not { } w || w.No != s.No || w.I != s.I || w.J != s.J;
        if (Truth is null) _joined = Roster.Started && !_seenLobby;
        else if (turned) _joined = false;
        if (turned) _truthAt = _t;
        Truth = s;
        SetRun(s, Run.Mask);
        if (s.No == _entered && s.I == _inI && s.J == _inJ)
        {
            var other = _split && Differs(s.Done);
            var miss = _keys.Adopt(s.Done, _t > _knownTill && !_split);
            if (_split && (other || miss.Count > 0))
            {
                // Went on alone and decided differently.
                _entered = -1;
                _lag = CrewTime.Drift;
            }
            else
            {
                _known = miss;
                // Earlier stages may have ended differently too (place of a post), for somebody cut off as for two hosts one after the
                // other: the card of whoever leads now counts.
                if (_card is not null && _cardOf == _hostId && (_split || _cardHost != _hostId)) UseCard();
            }
        }
        else
        {
            // Same number, other stage: two hosts have counted on separately, and mine has given way.
            if (_split || (s.No == _entered && s.No > 0)) _entered = -1;
            if (s.Old is not null && s.No == _entered + 1) _keys.Adopt(s.Old, false);
        }
        _split = false;
    }

    private bool Differs(Dictionary<string, Rec> done)
    {
        foreach (var (key, rec) in done) if (_keys.Done.TryGetValue(key, out var own) && !Equal(own, rec)) return true;
        return false;
    }

    private void SetRun(Run s, int mask)
    {
        var r = Run;
        if (r.No == s.No && r.I == s.I && r.J == s.J && r.Mask == mask && r.Quiet == s.Quiet && r.Rescue == s.Rescue && r.Launch == s.Launch) return;
        Run = new Run { No = s.No, I = s.I, J = s.J, Mask = mask, Quiet = s.Quiet, Rescue = s.Rescue, Launch = s.Launch };
    }

    private void UseCard()
    {
        _cardHost = _cardOf;
        Cards.Apply(g, _card!, Book);
    }

    // ---------- Shown state of the others ----------

    private void Others()
    {
        var now = _clock.Now();
        var here = g.World.Ref.Id;
        foreach (var m in _members)
        {
            if (m.Me) continue;
            var p = PeerOf(m);
            if (p is null || p.Lost)
            {
                m.Body = null;
                if (p is not null) p.Shown = null;
                m.Station = Station.None;
                m.Beam = 0;
                m.Fill = m.Noise = 0;
                continue;
            }
            var f = NetBody.Show(p.Track, now, m, p.Body, here);
            // Loading shows at once, not only when the display has come so far.
            p.Shown = f is { Loading: false } && p.Track.Last?.Data is { Loading: true } last ? last : f;
        }
    }

    /// <summary>Writes the ship of whoever has the seat into g.Ship.</summary>
    internal bool ShowShip() => !Pilot && _begun && !_loading && NetBody.ShowShip(g, _shipTrack, _clock.Now());

    // ---------- Signals, events, contributions of the systems ----------

    internal void Signal(Signal name, double[]? v)
    {
        if (v is null) _signals[(int)name].Remove(Me);
        else _signals[(int)name][Me] = v;
    }

    internal OrderedDictionary<int, double[]> Signals(Signal name) => _signals[(int)name];

    internal void Event(EventKind kind, double[] v)
    {
        _ring.Add(new EventRec(++_seq, kind, v.Length > 4 ? v[..4] : v));
        if (_ring.Count > 6) _ring.RemoveAt(0);
        foreach (var hear in _ears) hear(Me, kind, v);
    }

    internal Action OnEvent(Action<int, EventKind, double[]> handler)
    {
        // A new array each time: handlers may come and go while events are being told.
        _ears = [.. _ears, handler];
        return () => _ears = [.. _ears.Where(x => x != handler)];
    }

    /// <summary>May I write this? The session itself builds the ship.</summary>
    private bool May(string name) => name switch { "o" => true, "u" => false, "c" => Pilot, _ => Lead };

    internal void Put<T>(FeedKey<T> key, T? value) where T : class => _mine.Set(key.Name, May(key.Name) ? value : null);

    internal T? Feed<T>(FeedKey<T> key) where T : class
    {
        if (key.Name == "u") return (T?)(object?)(Keeper ? NetBody.ShipOf(g, _clock.Now(), Roster.Seat, _seqU) : _lastU);
        if (key.Name == "o") return (T?)(object?)AllMachines();
        return (T?)(May(key.Name) ? _mine : _got).Get(key.Name);
    }

    /// <summary>Machines of all owners, the host's word first.</summary>
    private List<MachinePacket>? AllMachines()
    {
        List<MachinePacket>? all = null;
        for (var pass = 0; pass < 2; pass++)
        {
            foreach (var m in _members)
            {
                if ((m.Peer == _hostId) != (pass == 0)) continue;
                if ((m.Me ? _mine.Machines : m.Lost ? null : PeerOf(m)?.O) is not { } list) continue;
                foreach (var o in list) if (all?.Exists(x => x.Id == o.Id) != true) (all ??= []).Add(o);
            }
        }
        return all;
    }

    private readonly Dictionary<string, List<Rival>> _rivals = [];

    /// <summary>
    /// Packets of the others about a machine, the host first; whoever is silent for 3 s does not count. The list is valid until the
    /// next question about the same machine.
    /// </summary>
    internal IReadOnlyList<Rival> Rivals(string id)
    {
        if (!_rivals.TryGetValue(id, out var list)) _rivals.Add(id, list = []);
        list.Clear();
        foreach (var m in _members)
        {
            if (m.Me || m.Lost || m.Gap >= CrewTime.Grey || PeerOf(m) is not { O: { } o, Track.Last: { } last }) continue;
            foreach (var x in o)
            {
                if (x.Id != id) continue;
                // The members are in the order of their slots.
                list.Insert(m.Peer == _hostId ? 0 : list.Count, new Rival(m.Slot, last.T, x));
                break;
            }
        }
        return list;
    }
}
