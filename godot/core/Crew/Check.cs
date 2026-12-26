using System.Text.Json.Nodes;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Core.Story.Missions;
using Echolot.Core.World;

namespace Echolot.Core.Crew;

/// <summary>Who sent a packet, by own knowledge and never by what they say.</summary>
/// <param name="Slot">Null = without a slot so far.</param>
/// <param name="Seat">Valid number of the seat if they have the pilot's seat, otherwise null.</param>
/// <param name="Owns">Computes this machine.</param>
public readonly record struct From(int? Slot, bool Host, int? Seat, Func<string, bool> Owns);

public readonly record struct VersionInfo(double Proto, string Hash, bool Same);

/// <summary>
/// Port of src/crew/check.ts. Everything received is hostile until it has come through here (CREW.md 3.4). This file: the parts of a
/// packet. Check.Values.cs: reading single values. Check.Names.cs: names. Check.Hash.cs: content hash.
/// </summary>
public static partial class Check
{
    /// <summary>Index of free exploration in `s`.</summary>
    public const int Free = 11;
    /// <summary>At most so many open claims per player, and decisions per stage.</summary>
    public const int Claims = 8, Done = 24;

    /// <summary>Days for which the orbits mean something.</summary>
    private const double MinJd = 2.4e6, MaxJd = 2.7e6;
    /// <summary>Lengths in characters: mark of a key, name of a peer.</summary>
    private const int MarkLength = 12, MaxPeer = 80;
    private const int MaxClaimed = 6, MaxEvents = 6, MaxNumbers = 6;
    private static readonly int EventKinds = Enum.GetValues<EventKind>().Length, SignalKinds = Enum.GetValues<Signal>().Length;
    private static readonly HashSet<string> Parts = ["h", "p", "m", "e", "a", "u", "c", "o", "r", "s", "l", "w", "i", "z", "T", "t"];

    /// <summary>Body on which a machine of the table stands. The second one only exists on Mars.</summary>
    public static readonly IReadOnlyDictionary<string, string> MachineBody = new Dictionary<string, string>
    {
        ["moon"] = "moon", ["mars"] = "mars", ["callisto"] = "callisto", ["ganymede"] = "ganymede", ["zwei"] = "mars",
    };

    /// <summary>Name of a key: 1 to 20 of a-z, 0-9 and _, and harmless in the browser version too, where it names a field of an ordinary object.</summary>
    public static bool KeyOk(string? key)
    {
        if (key is not { Length: >= 1 and <= 20 } || key.StartsWith("__", StringComparison.Ordinal)) return false;
        foreach (var c in key) if (c is not (>= 'a' and <= 'z' or >= '0' and <= '9' or '_')) return false;
        return true;
    }

    // ---------- Whole packets ----------

    /// <summary>Claim to be the host: anybody may send it, the session decides whether it counts.</summary>
    public static Roster? Claim(JsonObject? raw) => Safely(() => raw is not null && raw.TryGetPropertyValue("r", out var r) ? ReadRoster(r) : null);

    /// <summary>Version of the sender, even if nothing else can be read; null = has not introduced themselves yet.</summary>
    public static VersionInfo? Version(JsonObject? raw)
    {
        try
        {
            if (raw?["h"] is not JsonArray { Count: >= 2 } h || JsJson.Number(h[0]) is not { } proto || JsJson.Text(h[1]) is not { } hash) return null;
            return new VersionInfo(proto, hash.Length > 12 ? hash[..12] : hash, proto == CrewTables.Proto && hash == ContentHash);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException)
        {
            // The same field twice, or half a character in a name.
            return null;
        }
    }

    /// <summary>Only who the sender is.</summary>
    public static Hello? Hello(JsonObject? raw) => Safely(() => raw is not null && raw.TryGetPropertyValue("h", out var h) ? ReadHello(h) : null);

    /// <summary>
    /// Null = bad packet (counts against the sender). Parts this sender may not send fall away silently: that happens when the seat or
    /// the host changes.
    /// </summary>
    public static Packet? Packet(JsonNode? raw, From from) => Safely(() => ReadPacket(raw, from));

    private static Packet ReadPacket(JsonNode? raw, From from)
    {
        var o = Fields(raw, Parts.Count);
        foreach (var (name, _) in o) Must(Parts.Contains(name));
        var p = new Packet();
        if (o.TryGetPropertyValue("h", out var part))
        {
            p.H = ReadHello(part);
            // Another version: nothing else in it can be relied on.
            if (p.H.Proto != CrewTables.Proto || p.H.Hash != ContentHash) return p;
        }
        if (o.TryGetPropertyValue("p", out part)) p.P = ReadFigure(part);
        if (o.TryGetPropertyValue("m", out part)) p.M = ReadClaims(part);
        if (o.TryGetPropertyValue("e", out part)) p.E = [.. Items(part, 0, MaxEvents).Select(ReadEvent)];
        if (o.TryGetPropertyValue("a", out part)) p.A = ReadPair(part);
        if (o.TryGetPropertyValue("t", out part)) Whole(part);
        if (from.Seat is { } seat)
        {
            if (o.TryGetPropertyValue("u", out part) && ReadShip(part) is var ship && ship.Seat == (seat & 0xffff)) p.U = ship;
            if (o.TryGetPropertyValue("c", out part)) p.C = ReadCruise(part);
        }
        if (from.Slot is not null && o.TryGetPropertyValue("o", out part)) p.O = ReadMachines(part, from.Owns);
        if (!from.Host) return p;
        if (o.TryGetPropertyValue("r", out part)) p.R = ReadRoster(part);
        if (o.TryGetPropertyValue("s", out part)) p.S = ReadStage(part);
        if (o.TryGetPropertyValue("l", out part)) p.L = ReadSpoken(part);
        if (o.TryGetPropertyValue("w", out part)) (p.Storm, p.Ice) = Wire.DecodeFight(JsJson.Text(part)) ?? throw new BadPacket();
        if (o.TryGetPropertyValue("i", out part)) p.I = Must(Wire.DecodePieces(JsJson.Text(part)));
        if (o.TryGetPropertyValue("z", out part)) p.Z = ReadCard(part);
        if (o.TryGetPropertyValue("T", out part)) p.Answers = [.. Items(part, CrewTables.Max).Select(q => IsZero(q) ? null : (ClockPair?)ReadPair(q))];
        return p;
    }

    // ---------- Parts ----------

    private static Hello ReadHello(JsonNode? x)
    {
        var a = Items(x, 7, 8);
        int who = Small(a[4], -1, 3), bits = Small(a[5], 0, 31);
        var hash = Text(a[1], 6);
        Must(hash.Length == 6 && hash.All(char.IsAsciiHexDigitLower));
        var lang = Text(a[2], 2) switch { "de" => Lang.De, "en" => Lang.En, _ => throw new BadPacket() };
        return new Hello(Small(a[0], 0, 1_000_000), hash, lang, Must(CleanName(JsJson.Text(a[3]))), who < 0 ? null : (Who)who, (bits & 1) != 0, (bits & 2) != 0,
            (bits & 4) != 0, (bits & 8) != 0, Mark(a[6]), (bits & 16) != 0, a.Count > 7 ? Marks.MarkOf(Mark(a[7])) : null);
    }

    private static string Mark(JsonNode? x)
    {
        var mark = Text(x, MarkLength);
        Must(mark.Length == MarkLength && mark.All(char.IsAsciiLetterOrDigit));
        return mark;
    }

    private static Roster ReadRoster(JsonNode? x)
    {
        var a = Items(x, 7);
        string?[] peers = [.. Items(a[1], CrewTables.Max).Select(p => IsZero(p) ? null : Text(p, MaxPeer))];
        int pilot = Small(a[2], -1, 3), bits = Small(a[4], 0, 0x7fff);
        var whos = new Who?[CrewTables.Max];
        for (var i = 0; i < whos.Length; i++)
        {
            var who = (bits >> (3 + 3 * i)) & 7;
            Must(who <= whos.Length);
            if (who > 0) whos[i] = (Who)(who - 1);
        }
        Must(AllDifferent(peers.OfType<string>()) && AllDifferent(whos.OfType<Who>()));
        // The epoch may be far above everything that is ever written; the session refuses jumps.
        return new Roster(Whole(a[0]), peers, whos, pilot < 0 ? null : pilot, Small(a[3], 0, 1_000_000_000), (bits & 1) != 0, (bits & 2) != 0, (bits & 4) != 0,
            [.. Items(a[5], CrewTables.Max).Select(m => IsZero(m) ? null : Mark(m))], [.. Items(a[6], 0, 4).Select(Mark)]);
    }

    private static bool AllDifferent<T>(IEnumerable<T> list)
    {
        var known = new HashSet<T>();
        return list.All(known.Add);
    }

    /// <summary>Number that belongs to a key: places in degrees, metres, times, dates, indices; none of them is greater.</summary>
    private static double Value(JsonNode? x) => Number(x, -1e9, 1e9);

    private static Rec ReadRec(JsonNode? x)
    {
        var a = Items(x, 1, 1 + MaxNumbers);
        return new Rec(Small(a[0], 0, 3), [.. a.Skip(1).Select(Value)]);
    }

    private static Dictionary<string, Rec> ReadRecs(JsonNode? x, int max)
    {
        var recs = new Dictionary<string, Rec>();
        foreach (var (key, rec) in Fields(x, max))
        {
            Must(KeyOk(key));
            recs[key] = ReadRec(rec);
        }
        return recs;
    }

    private static Claims ReadClaims(JsonNode? x)
    {
        var a = Items(x, 3, 5);
        var keys = new Dictionary<string, double[]>();
        foreach (var (key, v) in Fields(a[1], Claims))
        {
            Must(KeyOk(key));
            keys[key] = JsJson.Number(v) == 1 ? [] : [.. Items(v, 0, MaxNumbers).Select(Value)];
        }
        var signals = new Dictionary<Signal, double[]>();
        foreach (var (name, v) in Fields(a[2], SignalKinds))
        {
            var signal = CrewTables.SignalOf(name) ?? throw new BadPacket();
            signals[signal] = JsJson.Number(v) is not null ? [Number(v)] : [.. Items(v, 0, MaxNumbers).Select(n => Number(n))];
        }
        return new Claims(Small(a[0]), keys, signals, a.Count > 3 ? ReadRecs(a[3], MaxClaimed) : [], a.Count > 4 ? Must(Wire.DecodeMore(JsJson.Text(a[4]))) : null);
    }

    private static EventRec ReadEvent(JsonNode? x)
    {
        var a = Items(x, 2, 6);
        return new EventRec(Small(a[0]), (EventKind)Small(a[1], 0, EventKinds - 1), [.. a.Skip(2).Select(v => Number(v))]);
    }

    private static ClockPair ReadPair(JsonNode? x)
    {
        var a = Items(x, 2);
        return new ClockPair(Whole(a[0]), Number(a[1], 0, 1e12));
    }

    private static Figure ReadFigure(JsonNode? x)
    {
        var f = Must(Wire.DecodeFigure(JsJson.Text(x)));
        // True position as Dive.Pos has it: height from the middle of Europa.
        if (f.Dive) Must(Math.Abs(f.Pos.X) <= 5000 && Math.Abs(f.Pos.Y - DiveLayout.RY) <= 5000 && Math.Abs(f.Pos.Z) <= 5000);
        else if (f.Ref is not null) MustBeNear(f.Pos, f.Ref);
        Must(f.Out == (f.Dive || f.Ref is not null));
        return f;
    }

    private static ShipPacket ReadShip(JsonNode? x)
    {
        var u = Must(Wire.DecodeShip(JsJson.Text(x)));
        MustBeNear(u.Pos, u.Ref);
        Must(u.Vel.Length <= 1e8 && u.AutoDist is >= 0 and < 1e13);
        return u;
    }

    private static CruisePacket ReadCruise(JsonNode? x)
    {
        var a = Items(x, 15);
        string body = Body(a[1]), from = Body(a[14]);
        string? place = null;
        if (!IsZero(a[2]))
        {
            place = Text(a[2], MaxPeer);
            Must(Places.Find(place)?.Body == body);
        }
        var pos = new DVec3(Number(a[7]), Number(a[8]), Number(a[9]));
        var quat = new DQuat(Number(a[10], -1.1, 1.1), Number(a[11], -1.1, 1.1), Number(a[12], -1.1, 1.1), Number(a[13], -1.1, 1.1));
        MustBeNear(pos, from);
        Must(quat.Length is > 0.9 and < 1.1 && (from != body || place is not null));
        return new CruisePacket(Small(a[0]), from, body, place, Number(a[3], -1e7, 1e7), Number(a[4], 1, 900), Number(a[5], MinJd, MaxJd), Number(a[6], 0, 1),
            pos, quat.Normalized());
    }

    private static StagePacket ReadStage(JsonNode? x)
    {
        var a = Items(x, 7, 9);
        int i = Small(a[1], 0, Free), j = Small(a[2], 0, i == Free ? 0 : MissionList.All[i].Stages.Length - 1), bits = Small(a[3], 0, 7);
        Must((bits & 4) == 0 || a.Count >= 8);
        return new StagePacket
        {
            No = Small(a[0]), I = i, J = j, Quiet = (bits & 1) != 0, Rescue = (bits & 2) != 0, Launch = (bits & 4) != 0 ? Number(a[7], 0, 1e7) : null,
            Jd = Number(a[4], MinJd, MaxJd), Mask = Small(a[5], 0, 15), Done = ReadRecs(a[6], Done), Old = a.Count > 8 ? ReadRecs(a[8], Done) : null,
        };
    }

    private static SpokenPacket ReadSpoken(JsonNode? x)
    {
        var a = Items(x, 4);
        return new SpokenPacket(Small(a[0], 0, SpokenPacket.MaxSeq), Lines.Ids[Small(a[1], 0, Lines.Ids.Count - 1)], Number(a[2], 0, 1e7), Small(a[3], 0, 1) == 1);
    }

    private static Card ReadCard(JsonNode? x)
    {
        var card = Must(Wire.DecodeCard(JsJson.Text(x)));
        var names = card.Crew.Names;
        foreach (var who in CrewTables.Everybody)
        {
            if (!names.TryGetValue(who, out var name)) continue;
            if (CleanName(name) is { } clean) names[who] = clean;
            else names.Remove(who);
        }
        return card;
    }

    private static List<MachinePacket> ReadMachines(JsonNode? x, Func<string, bool> owns)
    {
        List<MachinePacket> machines = [.. Items(x, 0, 2).Select(m => Must(Wire.DecodeMachine(JsJson.Text(m))))];
        foreach (var m in machines) MustBeNear(m.Pos, MachineBody[m.Id], 1.1 * Bodies.Get(MachineBody[m.Id]).R);
        machines.RemoveAll(m => !owns(m.Id));
        return machines;
    }
}
