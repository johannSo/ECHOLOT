using System.Text;
using System.Text.Json.Nodes;
using Echolot.Core.Maths;
using Echolot.Core.Story;

namespace Echolot.Core.Crew;

public static partial class Wire
{
    private const int IdLength = 8, NameBytes = 32;
    /// <summary>Greatest angle in degrees that a rounded longitude may have.</summary>
    private const double MaxLon = 180.000001;

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private static int BytesFor(IReadOnlyList<string> table) => (table.Count + 7) / 8;

    private static void WriteSet(ref Writer o, IReadOnlyList<string> table, IEnumerable<string> has)
    {
        var set = has.ToHashSet();
        for (var i = 0; i < table.Count; i += 8)
        {
            var b = 0;
            for (var k = 0; k < 8 && i + k < table.Count; k++) if (set.Contains(table[i + k])) b |= 1 << k;
            o.U8(b);
        }
    }

    private static List<string> ReadSet(ref Reader i, IReadOnlyList<string> table)
    {
        var has = new List<string>();
        for (var n = 0; n < table.Count; n += 8)
        {
            var b = i.U8();
            for (var k = 0; k < 8 && n + k < table.Count; k++) if (On(b, k)) has.Add(table[n + k]);
        }
        return has;
    }

    // ---------- What the host is missing ----------

    public static string EncodeMore(IReadOnlyList<string> scanned, IReadOnlyList<string> log)
    {
        var o = new Writer(new byte[BytesFor(More)]);
        WriteSet(ref o, More, [.. scanned, .. log.Select(i => "." + i)]);
        return o.Text();
    }

    public static MoreFound? DecodeMore(string? text)
    {
        if (Unpack(text, BytesFor(More)) is not { } bytes) return null;
        var i = new Reader(bytes);
        var has = ReadSet(ref i, More);
        return new MoreFound([.. has.Where(e => e[0] != '.')], [.. has.Where(e => e[0] == '.').Select(e => e[1..])]);
    }

    // ---------- `z` state card ----------

    private static void WritePlace(ref Writer o, double lat, double lon)
    {
        o.I32(lat * 1e7);
        o.I32(lon * 1e7);
    }

    public static string EncodeCard(Card c)
    {
        var o = new Writer(new byte[1200]);
        o.U8(1);
        for (var i = 0; i < IdLength; i++) o.U8(i < c.Id.Length && c.Id[i] != 0 ? c.Id[i] : '0');
        o.U8(Posts.Count(c.Posts.ContainsKey));
        for (var i = 0; i < Posts.Count; i++)
        {
            if (!c.Posts.TryGetValue(Posts[i], out var p)) continue;
            o.U8(i | (p.K << 4) | (p is { Lat: not null, Lon: not null } ? 64 : 0) | (p.Y is not null ? 128 : 0));
            if (p.Lat is not { } lat || p.Lon is not { } lon) continue;
            WritePlace(ref o, lat, lon);
            o.F32(p.H ?? 0);
            if (p.Y is { } y) o.F32(y);
        }
        o.U8(CrewTables.Machines.Count(c.Machines.ContainsKey));
        for (var i = 0; i < CrewTables.Machines.Count; i++)
        {
            if (!c.Machines.TryGetValue(CrewTables.Machines[i], out var m)) continue;
            o.U8(i | (m.Off ? 16 : 0) | (m.Battery ? 32 : 0));
            WritePlace(ref o, m.Lat, m.Lon);
            o.F32(m.Heading);
            o.U8(m.Hits);
        }
        o.U8(Props.Count(c.Props.ContainsKey));
        for (var i = 0; i < Props.Count; i++)
        {
            if (!c.Props.TryGetValue(Props[i], out var p)) continue;
            o.U8(i | (p.Wire ? 16 : 0));
            WritePlace(ref o, p.Lat, p.Lon);
            o.F32(p.H);
        }
        o.U8(c.Storm is null ? 0 : 1 + IndexIn(Posts, c.Storm.P));
        if (c.Storm is { } s)
        {
            foreach (var x in s.M) o.F64(x);
            foreach (var anchor in s.A) for (var k = 0; k < 3; k++) o.F32(anchor[k] - s.M[k]);
            o.U8(Bits(s.S[0] != 0, s.S[1] != 0, s.S[2] != 0, s.O != 0));
        }
        WriteStory(ref o, c);
        WriteCrew(ref o, c.Crew);
        o.U32(c.PlayTime);
        o.U16(c.Fuel * 65535);
        o.U8(c.Receiver ? 1 : 0);
        return o.Text();
    }

    private static void WriteStory(ref Writer o, Card c)
    {
        uint flags = 0;
        for (var i = 0; i < Flags.Count; i++) if (Truthy(c.Flags[Flags[i]])) flags |= 1u << i;
        o.U32(flags);
        o.U8(JsJson.Text(c.Flags["branch"]) is { } branch ? 1 + IndexIn(Branches, branch) : 0);
        foreach (var (name, max) in Counts) o.U8(JsJson.Number(c.Flags[name]) is { } x ? Limit(x, 0, max) : None);
        WriteSet(ref o, Logs, c.Log);
        WriteSet(ref o, Scans.All, c.Scanned);
        WriteSet(ref o, Lines.Ids, c.Heard);
    }

    private static void WriteCrew(ref Writer o, CrewSave crew)
    {
        var hands = 0;
        foreach (var who in CrewTables.Everybody) hands |= (1 + IndexIn(Branches, crew.Hands.GetValueOrDefault(who, ""))) << (2 * (int)who);
        o.U8(hands);
        WriteSet(ref o, Letters, crew.Shared);
        Span<byte> name = stackalloc byte[NameBytes + 4];
        foreach (var who in CrewTables.Everybody)
        {
            // Cut between two characters, never within one.
            var length = 0;
            foreach (var c in crew.Names.GetValueOrDefault(who, "").EnumerateRunes())
            {
                if (length + c.Utf8SequenceLength > NameBytes) break;
                length += c.EncodeToUtf8(name[length..]);
            }
            o.U8(length);
            foreach (var x in name[..length]) o.U8(x);
        }
    }

    public static Card? DecodeCard(string? text)
    {
        if (Unpack(text, 40, CardBytes) is not { } bytes) return null;
        var i = new Reader(bytes);
        if (i.U8() != 1) return null;
        Span<char> id = stackalloc char[IdLength];
        for (var k = 0; k < IdLength; k++) id[k] = (char)i.U8();
        foreach (var c in id) if (c is not (>= 'a' and <= 'z' or >= '0' and <= '9')) return null;
        var card = new Card { Id = new string(id) };
        if (!ReadThings(ref i, card) || !ReadStorm(ref i, out var storm) || !ReadStory(ref i, card.Flags)) return null;
        card = card with { Storm = storm, Log = ReadSet(ref i, Logs), Scanned = ReadSet(ref i, Scans.All), Heard = ReadSet(ref i, Lines.Ids) };
        if (!ReadCrew(ref i, card.Crew)) return null;
        card = card with { PlayTime = i.U32(), Fuel = i.U16() / 65535.0 };
        var receiver = i.U8();
        return receiver > 1 || i.Left > 0 || i.Short ? null : card with { Receiver = receiver == 1 };
    }

    private static bool ReadPlace(ref Reader i, out double lat, out double lon)
    {
        lat = i.I32() / 1e7;
        lon = i.I32() / 1e7;
        return Math.Abs(lat) <= 90 && Math.Abs(lon) <= MaxLon;
    }

    private static bool ReadWithin(ref Reader i, double max, out double x)
    {
        x = i.F32();
        return Math.Abs(x) <= max;
    }

    private static bool ReadThings(ref Reader i, Card card)
    {
        var count = i.U8();
        if (count > Posts.Count) return false;
        while (count-- > 0)
        {
            var b = i.U8();
            if (At(Posts, b & 15) is not { } id || (b & 192) == 128) return false;
            var post = new CardPost((b >> 4) & 3);
            if ((b & 64) != 0)
            {
                if (!ReadPlace(ref i, out var lat, out var lon) || !ReadWithin(ref i, 20, out var h)) return false;
                post = post with { Lat = lat, Lon = lon, H = h };
            }
            if ((b & 128) != 0)
            {
                if (!ReadWithin(ref i, 1e4, out var y)) return false;
                post = post with { Y = y };
            }
            card.Posts[id] = post;
        }
        count = i.U8();
        if (count > CrewTables.Machines.Count) return false;
        while (count-- > 0)
        {
            var b = i.U8();
            if (At(CrewTables.Machines, b & 15) is not { } id || b > 63) return false;
            if (!ReadPlace(ref i, out var lat, out var lon) || !ReadWithin(ref i, 20, out var heading)) return false;
            var hits = i.U8();
            if (hits > 20) return false;
            card.Machines[id] = new CardMachine(lat, lon, heading, hits, (b & 16) != 0, (b & 32) != 0);
        }
        count = i.U8();
        if (count > Props.Count) return false;
        while (count-- > 0)
        {
            var b = i.U8();
            if (At(Props, b & 15) is not { } id || b > 31) return false;
            if (!ReadPlace(ref i, out var lat, out var lon) || !ReadWithin(ref i, 20, out var h)) return false;
            card.Props[id] = new CardProp(lat, lon, h, (b & 16) != 0);
        }
        return !i.Short;
    }

    private static bool ReadStorm(ref Reader i, out StormSave? storm)
    {
        storm = null;
        var post = i.U8();
        if (post == 0) return true;
        if (At(Posts, post - 1) is not { } id) return false;
        double[] mast = [i.F64(), i.F64(), i.F64()];
        if (new DVec3(mast[0], mast[1], mast[2]).Length is not (> 1e5 and < 1e8)) return false;
        var anchors = new double[3][];
        for (var n = 0; n < anchors.Length; n++)
        {
            anchors[n] = new double[3];
            for (var k = 0; k < 3; k++)
            {
                if (!ReadWithin(ref i, 100, out var d)) return false;
                anchors[n][k] = mast[k] + d;
            }
        }
        var b = i.U8();
        if (b > 15) return false;
        storm = new StormSave(id, mast, anchors, [b & 1, (b >> 1) & 1, (b >> 2) & 1], b >> 3);
        return true;
    }

    private static bool ReadStory(ref Reader i, JsonObject flags)
    {
        var bits = i.U32();
        if (bits >= 1u << Flags.Count) return false;
        for (var n = 0; n < Flags.Count; n++) if (((bits >> n) & 1) != 0) flags[Flags[n]] = 1.0;
        var branch = i.U8();
        if (branch > Branches.Count) return false;
        if (branch > 0) flags["branch"] = Branches[branch - 1];
        foreach (var (name, max) in Counts)
        {
            var x = i.U8();
            if (x == None) continue;
            if (x > max) return false;
            flags[name] = (double)x;
        }
        return true;
    }

    private static bool ReadCrew(ref Reader i, CrewSave crew)
    {
        var hands = i.U8();
        foreach (var who in CrewTables.Everybody)
        {
            var hand = (hands >> (2 * (int)who)) & 3;
            if (hand > Branches.Count) return false;
            if (hand > 0) crew.Hands[who] = Branches[hand - 1];
        }
        crew.Shared.AddRange(ReadSet(ref i, Letters));
        foreach (var who in CrewTables.Everybody)
        {
            var length = i.U8();
            if (length > NameBytes || length > i.Left) return false;
            var bytes = i.Next(length);
            // A mark for the order of the bytes at the beginning belongs to no text.
            if (bytes is [0xef, 0xbb, 0xbf, ..]) bytes = bytes[3..];
            try
            {
                if (Utf8.GetString(bytes) is { Length: > 0 } name) crew.Names[who] = name;
            }
            catch (DecoderFallbackException)
            {
                return false;
            }
        }
        return true;
    }
}
