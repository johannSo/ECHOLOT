using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Echolot.Core.Game;
using Echolot.Core.Story;

namespace Echolot.Core.Crew;

// The own packet (CREW.md 3.4), the save game of the crew, and leaving.
public sealed partial class Session
{
    private static readonly string[] Sent = ["h", "p", "m", "e", "a", "u", "c", "o", "r", "s", "l", "w", "i", "z", "T", "t"];
    /// <summary>Left out one after the other if the packet is too large: what may be missing soonest first. h, p, u and r always go, otherwise one would count as lost.</summary>
    private static readonly string[] Spare = ["e", "old", "z", "i", "s", "m", "o", "w"];
    /// <summary>So long the goodbye has time to get to the others, s.</summary>
    private const double GoodbyeTime = 0.3;

    private readonly List<EventRec> _ring = [];
    private int _seq, _seqU;
    private int _sentKeys, _look;
    private double _leaveIn;
    private Action? _afterLeave;

    /// <summary>Largest packet sent, in bytes.</summary>
    internal int Max { get; set; }
    /// <summary>The card as it was last written, and when.</summary>
    internal string CardText { get; set; } = "";
    internal double CardAt { get; set; } = -1e9;
    internal double SentAt { get; set; } = -1e9;

    private static JsonArray Numbers(double[] v)
    {
        var a = new JsonArray();
        foreach (var x in v) a.Add(x);
        return a;
    }

    private static JsonObject Pack(IEnumerable<KeyValuePair<string, Rec>> recs)
    {
        var o = new JsonObject();
        foreach (var (key, rec) in recs)
        {
            var a = Numbers(rec.V);
            a.Insert(0, rec.Slot);
            o[key] = a;
        }
        return o;
    }

    private static JsonArray Texts(string?[] list)
    {
        var a = new JsonArray();
        foreach (var x in list) a.Add(x is null ? 0 : x);
        return a;
    }

    /// <summary>The whole state as a packet. card = also the state of the story, once a second anew.</summary>
    internal JsonObject Build(bool card)
    {
        var now = _clock.Now();
        var o = new JsonObject { ["h"] = BuildHello() };
        if (!Lead)
        {
            var a = _clock.Ask();
            o["a"] = new JsonArray(a.N, a.Ms);
        }
        // Some relays pass on only what changes: in a silent lobby this is the sign of life.
        if (!_begun) o["t"] = Math.Floor(_t);
        BuildClaims(o);
        if (_ring.Count > 0) o["e"] = new JsonArray([.. _ring.Select(BuildEvent)]);
        if (_begun) BuildFigure(o, now);
        if (Lead) BuildHost(o, card);
        return o;
    }

    private JsonArray BuildHello()
    {
        var away = !_seated || _unseated > 1;
        var bits = (_ready ? 1 : 0) | (_loading ? 2 : 0) | (_bye ? 4 : 0) | (_yields > 0 ? 8 : 0) | (_proof is not null && away ? 16 : 0);
        var h = new JsonArray(CrewTables.Proto, Check.ContentHash, Loc.En ? "en" : "de", _name, _wish is { } who ? (int)who : -1, bits, _mark);
        if (_proof is not null && _prove && away) h.Add(_proof);
        return h;
    }

    private static JsonNode BuildEvent(EventRec e)
    {
        var a = new JsonArray(e.Seq, (int)e.Kind);
        foreach (var x in e.V) a.Add(JsJson.Precise(x, 8));
        return a;
    }

    private void BuildClaims(JsonObject o)
    {
        var keys = new JsonObject();
        if (_entered > 0) foreach (var (key, v) in _keys.Open(Me)) keys[key] = v.Length > 0 ? Numbers(v) : 1;
        var signals = new JsonObject();
        for (var i = 0; i < _signals.Length; i++)
            if (_signals[i].TryGetValue(Me, out var v)) signals[((Signal)i).Id()] = v.Length == 1 ? v[0] : Numbers(v);
        if (!_begun && signals.Count == 0 && keys.Count == 0) return;
        var m = new JsonArray(Math.Max(0, _entered), keys, signals);
        if (_known.Count > 0 || _more.Length > 0) m.Add(Pack(Some(_known, 6)));
        if (_more.Length > 0) m.Add(_more);
        o["m"] = m;
    }

    /// <summary>At most n, in turn, so that none is left behind.</summary>
    private IEnumerable<KeyValuePair<string, Rec>> Some(Dictionary<string, Rec> all, int n)
    {
        if (all.Count <= n) return all;
        return all.Concat(all).Skip((int)(Math.Floor(_t) % all.Count)).Take(n);
    }

    private void BuildFigure(JsonObject o, double now)
    {
        o["p"] = Wire.EncodeFigure(NetBody.FigureOf(g, My, now, _joining));
        if (Keeper && !_loading)
        {
            o["u"] = Wire.EncodeShip(NetBody.ShipOf(g, now, Roster.Seat, ++_seqU));
            if (Pilot && _mine.Cruise is { } c)
            {
                o["c"] = new JsonArray(
                    c.Seq, c.Body, c.Place is null ? 0 : c.Place, JsJson.Fixed(c.T0, 3), JsJson.Fixed(c.Seconds, 3), c.Jd0, JsJson.Fixed(c.Fuel, 3),
                    JsJson.Fixed(c.Pos.X, 3), JsJson.Fixed(c.Pos.Y, 3), JsJson.Fixed(c.Pos.Z, 3),
                    JsJson.Fixed(c.Quat.X, 7), JsJson.Fixed(c.Quat.Y, 7), JsJson.Fixed(c.Quat.Z, 7), JsJson.Fixed(c.Quat.W, 7), c.From);
            }
        }
        if (_mine.Machines is { Count: > 0 } machines) o["o"] = new JsonArray([.. machines.Take(2).Select(x => (JsonNode?)Wire.EncodeMachine(x))]);
    }

    private void BuildHost(JsonObject o, bool card)
    {
        var r = Roster;
        var bits = (r.Locked ? 1 : 0) | (r.Started ? 2 : 0) | (r.SameRoom ? 4 : 0);
        for (var i = 0; i < 4; i++) if (r.Whos[i] is { } who) bits |= ((int)who + 1) << (3 + 3 * i);
        o["r"] = new JsonArray(r.Epoch, Texts(r.Peers), r.Pilot ?? -1, r.Seat, bits, Texts(r.Marks), Texts(r.Banned));
        var answers = _clock.Answers();
        if (Array.Exists(answers, x => x is not null)) o["T"] = new JsonArray([.. answers.Select(x => x is { } a ? new JsonArray(a.N, a.Ms) : (JsonNode?)0)]);
        if (Truth is not { } t || !r.Started) return;
        var here = t.No == _entered;
        var run = here ? Run : t;
        var s = new JsonArray(
            t.No, t.I, t.J, (run.Quiet ? 1 : 0) | (run.Rescue ? 2 : 0) | (run.Launch is not null ? 4 : 0), g.World.Jd, run.Mask,
            Pack(here ? _keys.Done : t.Done));
        if (run.Launch is not null || Old is not null) s.Add(run.Launch is { } at ? JsJson.Fixed(at, 3) : 0);
        if (Old is not null) s.Add(Pack(Old));
        o["s"] = s;
        if (_mine.Spoken is { } l) o["l"] = new JsonArray(l.Seq, LineIndex(l.Id), JsJson.Fixed(l.T0, 3), l.Bark ? 1 : 0);
        if (_mine.Storm is not null || _mine.Ice is not null) o["w"] = Wire.EncodeFight(_mine.Storm, _mine.Ice);
        if (_mine.Pieces is { Count: > 0 } pieces) o["i"] = Wire.EncodePieces(pieces);
        if (card && !_loading && _begun && here && _t - CardAt > 1)
        {
            CardAt = _t;
            CardText = BuildCard();
        }
        if (CardText.Length > 0 && _begun) o["z"] = CardText;
    }

    private static int LineIndex(string id)
    {
        for (var i = 0; i < Lines.Ids.Count; i++) if (Lines.Ids[i] == id) return i;
        return -1;
    }

    private string BuildCard()
    {
        var c = Cards.Read(g, Id.Length > 0 ? Id : "ohne0000", Book);
        foreach (var (id, post) in c.Posts.ToArray())
        {
            // Already put down here, but not decided yet: perhaps the place of somebody else counts.
            var key = "post_" + id;
            var open = _keys.Rec(key) is { } d
                ? d.Slot != Me && (d.V.Length < 2 || d.V[0] != post.Lat || d.V[1] != post.Lon)
                : _keys.Claims(key).Count > 0;
            if (open) c.Posts.Remove(id);
        }
        return Wire.EncodeCard(c);
    }

    // ---------- Sending ----------

    /// <summary>At the end of the frame: 10 times a second, 8 with four players, twice if nothing moves.</summary>
    public void Late()
    {
        if (Out && !_bye) return;
        var gap = _t - SentAt;
        var there = 0;
        foreach (var m in _members) if (!m.Lost) there++;
        if (gap < (there > 3 ? 0.125 : 0.1) - 0.004) return;
        var look = Look();
        var stir = Stir();
        if (stir == _sentKeys && gap < 0.496 && look == _look && !Moves()) return;
        Send(stir);
        _look = look;
    }

    /// <summary>Where I look, as coarse as it matters. Like <see cref="Stir"/> asked in most frames, therefore a number and not a text.</summary>
    private int Look() => My.Body is { } b
        ? HashCode.Combine(true, Coarse(b.Fwd.X), Coarse(b.Fwd.Y), Coarse(b.Fwd.Z), Coarse(b.Pitch))
        : HashCode.Combine(false, Coarse(My.AimYaw), Coarse(My.AimPitch), (int)My.Station);

    private static long Coarse(double v) => (long)Math.Round(v * 100);

    private bool Moves()
    {
        if (My.Body is { Vel.LengthSq: > 0.0025 } || (Pilot && _begun && !g.Ship.Landed)) return true;
        return _mine.Machines is { Count: > 0 } || _mine.Storm is not null || _mine.Ice is not null || _mine.Pieces is not null;
    }

    /// <summary>
    /// Everything whose change has to be told at once. Should two states ever have the same number, the change is told half a second later.
    /// </summary>
    private int Stir()
    {
        var r = Roster;
        var h = new HashCode();
        h.Add(_keys.Rev);
        _keys.AddOpen(Me, ref h);
        for (var i = 0; i < _signals.Length; i++)
        {
            if (!_signals[i].TryGetValue(Me, out var v)) continue;
            h.Add(i);
            foreach (var x in v) h.Add(x);
        }
        h.Add(_seq);
        h.Add(r.Epoch);
        h.Add(r.Seat);
        foreach (var x in r.Peers) h.Add(x);
        foreach (var x in r.Whos) h.Add(x is { } who ? (int)who : -1);
        foreach (var x in r.Marks) h.Add(x);
        foreach (var x in r.Banned) h.Add(x);
        h.Add(_prove);
        h.Add(Truth?.No ?? -1);
        h.Add(_entered);
        h.Add(_ready);
        h.Add(_wish is { } w ? (int)w : -1);
        h.Add(r.Locked);
        h.Add(r.Started);
        h.Add(_loading);
        h.Add(_mine.Spoken?.Seq ?? -1);
        h.Add(_mine.Cruise?.T0 ?? -1);
        h.Add(Run.Launch ?? -1);
        h.Add(_more);
        return h.ToHashCode();
    }

    internal void Send(int stir)
    {
        SentAt = _t;
        _sentKeys = stir;
        var o = Build(true);
        var size = Size(o);
        if (size > Wire.Cap)
        {
            var full = size;
            var off = new List<string>();
            foreach (var key in Spare)
            {
                if (size <= Wire.Cap) break;
                if (key == "old")
                {
                    if (o["s"] is not JsonArray { Count: >= 9 } s) continue;
                    s.RemoveAt(8);
                }
                else if (!o.Remove(key))
                {
                    continue;
                }
                off.Add(key);
                size = Size(o);
            }
            g.Warn($"Packet too large {full} {size} {string.Join(',', off)}", null);
        }
        Max = Math.Max(Max, size);
        foreach (var key in Sent) if (!o.ContainsKey(key)) o[key] = null;
        Link.Set(o);
    }

    private static int Size(JsonObject o) => Encoding.UTF8.GetByteCount(JsJson.Write(o));

    // ---------- Saving and leaving ----------

    /// <summary>Save game of the crew: everybody stores it, everybody can be host next time.</summary>
    internal void Keep(SaveFile save)
    {
        if (!_begun || Id.Length == 0 || save.Ship is null) return;
        var book = new CrewSave { Who = My.Who, Names = new(Book.Names), Hands = new(Book.Hands), Shared = [.. Book.Shared] };
        _saves.Store(new CoopFile(Id, _wall(), _key, save with { Crew = book }));
    }

    /// <summary>Says goodbye, nobody waits for me; done is called a moment later, when the connection has ended.</summary>
    internal void Quit(Action done)
    {
        if (_bye)
        {
            done();
            return;
        }
        SayGoodbye();
        _afterLeave = done;
        _leaveIn = GoodbyeTime;
    }

    private void Farewell(double d)
    {
        if (_afterLeave is null || (_leaveIn -= d) > 0) return;
        var done = _afterLeave;
        _afterLeave = null;
        Link.Leave();
        done();
    }

    /// <summary>The game is closing right now.</summary>
    internal void Gone()
    {
        if (_bye) return;
        SayGoodbye();
        Link.Leave();
    }

    private void SayGoodbye()
    {
        _bye = true;
        try
        {
            Send(0);
        }
        catch (Exception e)
        {
            // Leaving must always be possible.
            g.Warn("Goodbye", e);
        }
    }
}
