using System.Text;
using System.Text.Json.Nodes;
using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Crew.Net;

public sealed record LoopOptions
{
    public uint Seed { get; init; } = 1;
    /// <summary>Travel time from, to, in s.</summary>
    public (double From, double To) Delay { get; init; }
    /// <summary>Share of packets that get lost.</summary>
    public double Loss { get; init; }
    /// <summary>So long the others still see somebody who was cut off, s.</summary>
    public double Gone { get; init; } = 6;
}

/// <summary>
/// Port of src/crew/net/loop.ts: all players in one process, for tests. Time passes only by <see cref="Tick"/>. Every packet is the
/// whole state; it reaches each receiver with a travel time of its own or gets lost, and an older one never replaces a newer one. Who
/// is new or comes back gets the last state for certain, as with a relay.
/// </summary>
/// <remarks>The browser version freezes what was received. Here <see cref="Touched"/> tells whether somebody has changed it.</remarks>
public sealed class LoopHub(LoopOptions? options = null)
{
    /// <summary>A larger object does not count.</summary>
    public const int Limit = 4096;
    private const double Grace = 3, LostAfter = 120;
    private const int Room = 8;

    private sealed record State(JsonObject Data, string Text, double At, int Seq);

    private sealed class Peer(LoopHub hub, string id, string code) : ILink
    {
        public readonly string Id = id, Code = code;
        /// <summary>Text of each entry, in the order in which they were added.</summary>
        public readonly OrderedDictionary<string, string> Parts = [];
        public State Own = new([], "", hub.T * 1000, 1);
        /// <summary>Cut off since, until; −1 = not.</summary>
        public double From = -1, Till;
        public readonly OrderedDictionary<string, State> Seen = [];
        public List<PeerInfo>? List;
        public readonly List<Action<LinkEnd>> OnEnds = [];
        public bool Dead;
        public bool IsCut => From >= 0;

        public string Kind => "loop";
        public string Me => Id;
        public bool Up => !Dead && !(IsCut && hub.T - From >= Grace);
        public void Set(JsonObject patch) => hub.Set(this, patch);
        public IReadOnlyList<PeerInfo> Peers() => Dead ? [] : List ??= Look();
        public void OnEnd(Action<LinkEnd> handler) => OnEnds.Add(handler);
        public void Leave() => hub.Drop(this);

        private List<PeerInfo> Look()
        {
            var list = new List<PeerInfo>(Seen.Count + 1) { new(Id, true, Own.Data, Own.At) };
            foreach (var (id, s) in Seen) list.Add(new PeerInfo(id, false, s.Data, s.At));
            return list;
        }
    }

    private readonly record struct Flight(double T, Peer To, Peer From, State? State);

    private sealed class LoopNet(LoopHub hub) : INet
    {
        public string Kind => "loop";
        public GameTask<ILink> Join(string code) => hub.Join(code);
        public IReadOnlyList<OpenShip> Ships => [.. hub._open.Where(x => x.Key != this).Select(x => x.Value)];

        public void Announce(OpenShip? ship)
        {
            if (ship is null) hub._open.Remove(this);
            else hub._open[this] = ship;
        }

        public void Close(int wait = 0) => hub._open.Remove(this);
    }

    private readonly List<Peer> _all = [];
    private readonly OrderedDictionary<INet, OpenShip> _open = [];
    private readonly Rng _rng = new((options ?? new()).Seed);
    private List<Flight> _fly = [];
    private int _n;

    public LoopOptions Options { get; } = options ?? new();
    /// <summary>Largest object sent in bytes, number of packets sent, lost ones among them.</summary>
    public int Max { get; private set; }
    public int Sent { get; private set; }
    public int Lost { get; private set; }
    public double T { get; private set; }
    /// <summary>Somebody has changed an object that was received.</summary>
    public bool Touched { get; private set; }
    public Action<string> Warn { get; set; } = _ => { };

    public INet Net() => new LoopNet(this);

    private Peer? Find(string id) => _all.Find(p => p.Id == id);

    private void Put(Peer to, Peer from, State? state)
    {
        var old = to.Seen.GetValueOrDefault(from.Id);
        if (state is null)
        {
            if (old is null) return;
            to.Seen.Remove(from.Id);
        }
        else
        {
            if (old is not null && old.Seq >= state.Seq) return;
            to.Seen[from.Id] = state with { At = T * 1000 };
        }
        to.List = null;
    }

    /// <summary>state null = is gone.</summary>
    private void Send(Peer to, Peer from, State? state, bool safe = false)
    {
        if (to == from || to.Code != from.Code) return;
        var (a, b) = Options.Delay;
        if (!safe && Options.Loss > 0 && _rng.Next() < Options.Loss)
        {
            Lost++;
            return;
        }
        if (b <= 0) Put(to, from, state);
        else _fly.Add(new Flight(T + a + (b - a) * _rng.Next(), to, from, state));
    }

    /// <summary>Both directions get the newest state.</summary>
    private void Greet(Peer p)
    {
        foreach (var q in _all)
        {
            if (q == p || q.IsCut) continue;
            Send(q, p, p.Own, true);
            Send(p, q, q.Own, true);
        }
    }

    /// <summary>Time of the game goes on.</summary>
    public void Tick(double dt)
    {
        T += dt;
        if (_fly.Exists(f => f.T <= T))
        {
            var due = _fly.Where(f => f.T <= T).OrderBy(f => f.T).ToList();
            _fly = _fly.FindAll(f => f.T > T);
            foreach (var f in due)
            {
                if (f.To.Dead || f.To.IsCut || (f.State is not null && (f.From.Dead || f.From.IsCut))) continue;
                Put(f.To, f.From, f.State);
            }
        }
        foreach (var p in _all.ToArray())
        {
            if (!p.IsCut) continue;
            if (T >= p.Till)
            {
                p.From = -1;
                foreach (var id in p.Seen.Keys.ToArray())
                {
                    if (_all.Exists(q => q.Id == id && !q.IsCut)) continue;
                    p.Seen.Remove(id);
                    p.List = null;
                }
                Greet(p);
            }
            else if (T - p.From >= LostAfter)
            {
                End(p.Id, LinkEnd.Lost);
            }
            else if (T - p.From >= Options.Gone)
            {
                foreach (var q in _all) if (q != p && !q.IsCut) Put(q, p, null);
            }
        }
    }

    /// <summary>Cuts a connection for so many seconds; from 120 s on it counts as lost. Afterwards the same player is there again.</summary>
    public void Cut(string id, double seconds)
    {
        if (Find(id) is not { } p) return;
        if (!p.IsCut) p.From = T;
        p.Till = T + seconds;
    }

    /// <summary>Ends a connection for good without the player wanting it.</summary>
    public void End(string id, LinkEnd why)
    {
        if (Find(id) is not { } p) return;
        Drop(p);
        foreach (var handler in p.OnEnds) handler(why);
    }

    private void Drop(Peer p)
    {
        if (p.Dead) return;
        p.Dead = true;
        _all.Remove(p);
        foreach (var q in _all) if (!q.IsCut) Send(q, p, null, true);
        p.Seen.Clear();
        p.List = null;
        Check(p);
    }

    private GameTask<ILink> Join(string code)
    {
        if (_all.Count(p => p.Code == code) >= Room)
        {
            var refused = new GameTask<ILink>();
            refused.Reject(new JoinRefused(JoinFail.Refused));
            return refused;
        }
        var me = new Peer(this, "p" + ++_n, code);
        _all.Add(me);
        Greet(me);
        return GameTask.FromResult<ILink>(me);
    }

    private void Set(Peer me, JsonObject patch)
    {
        if (me.Dead) return;
        // Whether it counts is known only at the end: until then the old entries have to stay.
        var parts = new OrderedDictionary<string, string>(me.Parts);
        foreach (var (key, value) in patch)
        {
            if (value is null) parts.Remove(key);
            else parts[key] = JsJson.Write(value);
        }
        var all = new StringBuilder("{");
        foreach (var (key, text) in parts)
        {
            if (all.Length > 1) all.Append(',');
            JsJson.Append(all, key).Append(':').Append(text);
        }
        var whole = all.Append('}').ToString();
        var size = Encoding.UTF8.GetByteCount(whole);
        if (size > Limit)
        {
            Warn($"Packet too large: {size}");
            return;
        }
        // What has not changed does not count as a new sign of life.
        if (whole != me.Own.Text)
        {
            Check(me);
            me.Parts.Clear();
            foreach (var (key, text) in parts) me.Parts.Add(key, text);
            me.Own = new State((JsonObject)JsonNode.Parse(whole)!, whole, T * 1000, me.Own.Seq + 1);
        }
        me.List = null;
        Max = Math.Max(Max, size);
        Sent++;
        if (me.IsCut) return;
        foreach (var q in _all) if (!q.IsCut) Send(q, me, me.Own);
    }

    private void Check(Peer p)
    {
        if (p.Own.Text.Length > 0 && JsJson.Write(p.Own.Data) != p.Own.Text) Touched = true;
    }
}
