using System.Text.Json;
using System.Text.Json.Nodes;
using Echolot.Core.Crew;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Core.Story.Coop;

namespace Echolot.Tests.Crew;

public class WireTests
{
    private static readonly string[] Scenes = ["start", "machine", "dive", "ice", "storm", "vote"];

    /// <summary>Decoded numbers come from the same whole numbers by the same calculation; only roots may differ in the last bits.</summary>
    private static double Bits(string at) => 1e-14;

    private static int Size(string text) => Convert.FromBase64String(text).Length;

    /// <summary>
    /// All recorded packets: decoded as in the browser version, and every binary part encoded again gives the same text (or, where a
    /// direction is normalised in between, the same other text as in the browser version).
    /// </summary>
    [Fact]
    public void Wire_MatchesWeb()
    {
        var other = CrewGolden.Part("again").EnumerateArray().ToDictionary(e => $"{e[0].GetString()} {e[1].GetInt32()} {e[2].GetString()} {e[3].GetInt32()}", e => e[4].GetString()!);
        int packets = 0, parts = 0, changed = 0;
        foreach (var scene in Scenes)
        {
            var index = 0;
            foreach (var e in Golden.Load("wire-" + scene).Items("packets"))
            {
                var what = $"{scene} {index}";
                var data = e.GetProperty("data").Node()!;
                var from = e.GetProperty("from");
                var decoded = Check.Packet(data, new From((int?)from.GetProperty("slot").Maybe(), from.GetProperty("host").GetBoolean(),
                    (int?)from.GetProperty("seat").Maybe(), _ => true));
                CrewJson.Same(e.GetProperty("decoded").Node(), decoded is null ? null : CrewJson.Of(decoded), Bits, what);
                void Again(string part, int i, string text, string next)
                {
                    parts++;
                    if (other.TryGetValue($"{what} {part} {i}", out var expected)) changed++;
                    Assert.True((expected ?? text) == next, $"{what} {part} {i}: {next} instead of {expected ?? text}");
                }
                string? Text(string part) => JsJson.Text(data[part]);
                if (Text("p") is { } p && Wire.DecodeFigure(p) is { } figure) Again("p", 0, p, Wire.EncodeFigure(figure));
                if (Text("u") is { } u) Again("u", 0, u, Wire.EncodeShip(Wire.DecodeShip(u)!));
                if (data["o"] is JsonArray machines)
                {
                    for (var i = 0; i < machines.Count; i++) Again("o", i, JsJson.Text(machines[i])!, Wire.EncodeMachine(Wire.DecodeMachine(JsJson.Text(machines[i]))!));
                }
                if (Text("w") is { } w && Wire.DecodeFight(w) is var (storm, ice)) Again("w", 0, w, Wire.EncodeFight(storm, ice));
                if (Text("i") is { } pieces) Again("i", 0, pieces, Wire.EncodePieces(Wire.DecodePieces(pieces)!));
                if (Text("z") is { } z) Again("z", 0, z, Wire.EncodeCard(Wire.DecodeCard(z)!));
                if (data["m"] is JsonArray { Count: > 4 } m && Wire.DecodeMore(JsJson.Text(m[4])) is { } more) Again("m", 4, JsJson.Text(m[4])!, Wire.EncodeMore(more.Scanned, more.Log));
                index++;
                packets++;
            }
        }
        Assert.Equal(906, packets);
        Assert.Equal(other.Count, changed);
        Assert.True(parts > 1500, $"{parts} binary parts");
        Records();
    }

    /// <summary>Single records: encoded from the same values, decoded from the same texts.</summary>
    private static void Records()
    {
        var records = Golden.Load("wire-records").GetProperty("records");
        void Both<T>(string name, Func<T, string> encode, Func<string?, T?> decode) where T : class
        {
            foreach (var e in records.Items(name))
            {
                Assert.Equal(e.S("text"), encode(CrewJson.Read<T>(e.GetProperty("in"))));
                CrewJson.Same(e.GetProperty("out").Node(), CrewJson.Of(decode(e.S("text"))), Bits, name);
            }
        }
        Both<Figure>("figure", Wire.EncodeFigure, Wire.DecodeFigure);
        Both<ShipPacket>("ship", Wire.EncodeShip, Wire.DecodeShip);
        Both<MachinePacket>("machine", Wire.EncodeMachine, Wire.DecodeMachine);
        Both<List<IcePacketPiece>>("pieces", Wire.EncodePieces, Wire.DecodePieces);
        Both<Card>("card", Wire.EncodeCard, Wire.DecodeCard);
        foreach (var e in records.Items("fight"))
        {
            JsonElement value = e.GetProperty("in"), storm = value.GetProperty("storm"), ice = value.GetProperty("ice");
            Assert.Equal(e.S("text"), Wire.EncodeFight(storm.ValueKind == JsonValueKind.Null ? null : CrewJson.Read<StormPacket>(storm),
                ice.ValueKind == JsonValueKind.Null ? null : CrewJson.Read<IcePacket>(ice)));
            var decoded = Wire.DecodeFight(e.S("text"))!.Value;
            CrewJson.Same(e.GetProperty("out").Node(), new JsonObject { ["storm"] = CrewJson.Of(decoded.Storm), ["ice"] = CrewJson.Of(decoded.Ice) }, Bits, "fight");
        }
        var more = records.GetProperty("more");
        var found = CrewJson.Read<MoreFound>(more.GetProperty("in"));
        Assert.Equal(more.S("text"), Wire.EncodeMore(found.Scanned, found.Log));
        CrewJson.Same(more.GetProperty("out").Node(), CrewJson.Of(Wire.DecodeMore(more.S("text"))), Bits, "more");
        foreach (var e in records.Items("octahedron"))
        {
            var (x, y) = Wire.Fold(e.V("v"));
            Assert.Equal((e.GetProperty("oct")[0].GetDouble(), e.GetProperty("oct")[1].GetDouble()), (x, y));
            Golden.Near(e.V("back"), Wire.Unfold(x, y), 1e-15);
        }
        var rejected = records.GetProperty("rejected");
        Assert.All(rejected.Items("figure"), t => Assert.Null(Wire.DecodeFigure(t.GetString())));
        Assert.All(rejected.Items("ship"), t => Assert.Null(Wire.DecodeShip(t.GetString())));
        Assert.All(rejected.Items("machine"), t => Assert.Null(Wire.DecodeMachine(t.GetString())));
        Assert.All(rejected.Items("card"), t => Assert.Null(Wire.DecodeCard(t.GetString())));
        foreach (var bad in new[] { null, "", "=", "====", "A===", "AA==AA==", "AAAA\n", "    " })
        {
            Assert.Null(Wire.DecodeFigure(bad));
            Assert.Null(Wire.DecodeCard(bad));
        }
    }

    [Fact]
    public void Tables_MatchWeb()
    {
        var web = Golden.Load("wire-records").GetProperty("tables");
        static string[] Texts(JsonElement list) => [.. list.EnumerateArray().Select(e => e.GetString()!)];
        Assert.Equal(Texts(web.GetProperty("logs")), Wire.Logs);
        Assert.Equal(Texts(web.GetProperty("posts")), Wire.Posts);
        Assert.Equal(Texts(web.GetProperty("props")), Wire.Props);
        Assert.Equal(Texts(web.GetProperty("letters")), Wire.Letters);
        Assert.Equal(Texts(web.GetProperty("flags")), Wire.Flags);
        Assert.Equal(web.Items("counts").Select(e => (e[0].GetString()!, e[1].GetInt32())), Wire.Counts);
        var size = web.GetProperty("size");
        Assert.Equal((size.D("p"), size.D("u"), size.D("o"), size.D("storm"), size.D("ice"), size.D("i")),
            (Wire.FigureBytes, Wire.ShipBytes, Wire.MachineBytes, Wire.StormBytes, Wire.IceBytes, Wire.PieceBytes));
        Assert.Equal((web.D("cap"), web.D("card")), (Wire.Cap, Wire.CardBytes));
        var tables = CrewGolden.Part("tables");
        Assert.Equal(Texts(tables.GetProperty("stages")), CrewStages.Names);
        Assert.Equal(Texts(tables.GetProperty("scans")), Scans.All);
        Assert.Equal(Texts(tables.GetProperty("lines")), Lines.Ids);
        Assert.Equal(Texts(tables.GetProperty("freePosts")), GoodPosts.Worlds);
    }

    /// <summary>The value both versions compare before anybody comes on board; the text shows where it differs.</summary>
    [Fact]
    public void ContentHash_MatchesWeb()
    {
        string web = CrewGolden.Part("hash").S("text"), here = Check.ContentText();
        var at = web.Zip(here).TakeWhile(c => c.First == c.Second).Count();
        Assert.True(web == here, $"at {at}: \"{Around(here, at)}\" instead of \"{Around(web, at)}\"");
        Assert.Equal(CrewGolden.Part("hash").S("value"), Check.ContentHash);
        Assert.Equal(Golden.Load("wire-records").S("contentHash"), Check.ContentHash);
    }

    private static string Around(string text, int at) => text[Math.Max(0, at - 40)..Math.Min(text.Length, at + 40)];

    /// <summary>Numbers and texts exactly as JSON.stringify writes them, and rounded as toPrecision and toFixed do.</summary>
    [Fact]
    public void JsJson_WritesLikeTheWeb()
    {
        var numbers = 0;
        foreach (var e in CrewGolden.Part("numbers").EnumerateArray())
        {
            var x = BitConverter.UInt64BitsToDouble(Convert.ToUInt64(e[0].GetString(), 16));
            Assert.Equal(e[1].GetString(), JsJson.Number(x));
            // Rounded up the greatest number of all is infinite.
            Assert.Equal(e[2].Maybe() ?? double.PositiveInfinity, JsJson.Precise(x, 11));
            Assert.Equal(e[3].GetDouble(), JsJson.Fixed(x, 3));
            Assert.Equal(e[4].GetDouble(), JsJson.Fixed(x, 7));
            numbers++;
        }
        Assert.True(numbers > 3000);
        foreach (var e in CrewGolden.Part("texts").EnumerateArray()) Assert.Equal(e[1].GetString(), JsJson.Write(JsonValue.Create(CrewGolden.Units(e[0]))));
        Assert.Equal("[null,null,1,2,3.5,true,{\"b\":null}]", JsJson.Write(new JsonArray(double.NaN, double.PositiveInfinity, 1, 2L, 3.5f, true, new JsonObject { ["b"] = null })));
        // Whole packets as they were sent.
        foreach (var scene in Scenes)
        {
            foreach (var e in Golden.Load("wire-" + scene).Items("packets"))
            {
                var raw = e.GetProperty("data").GetRawText();
                Assert.Equal(WithoutSpaces(raw), JsJson.Write(JsonNode.Parse(raw)));
            }
        }
    }

    private static string WithoutSpaces(string json)
    {
        var text = new System.Text.StringBuilder();
        var inText = false;
        for (var i = 0; i < json.Length; i++)
        {
            if (json[i] == '"') inText = !inText;
            if (inText || !char.IsWhiteSpace(json[i])) text.Append(json[i]);
            if (inText && json[i] == '\\') text.Append(json[++i]);
        }
        return text.ToString();
    }

    /// <summary>"Formate hin und zurück, genaue Größen" in tests/crewunit.mjs.</summary>
    [Fact]
    public void Formats_ThereAndBack()
    {
        var mk = new RandomPackets(11);
        static Func<string, double> Within(double other, params (string Name, double Eps)[] fields) => at =>
        {
            foreach (var part in at.Split('.')) foreach (var (name, eps) in fields) if (part == name) return eps;
            return other;
        };
        var figures = Within(0.002, ("t", 0.00051), ("pos", 0), ("vel", 0.0051), ("fwd", 1e-4), ("face", 1e-4), ("pitch", 6e-5), ("speed", 0.026), ("stride", 0.011), ("footH", 0.011),
            ("clipT", 0.051), ("fill", 1e-5));
        var ships = Within(0.002, ("t", 0.00051), ("pos", 0), ("vel", 1e-3), ("rate", 6e-5), ("fuel", 1e-5), ("shake", 0.004),
            ("rcs", 0.004), ("rcsRot", 0.004), ("autoDist", 0.01), ("quat", 5e-5));
        var machines = Within(0.002, ("t", 0.00051), ("ring", 0.00051), ("pos", 0), ("fwd", 1e-4), ("horn", 6e-5), ("speed", 0.0051), ("listen", 0.00051));
        var fights = Within(0.002, ("t", 0.0051), ("lean", 1e-6), ("fall", 4e-5), ("creakT", 0.0051));
        var ices = Within(0.002, ("t0", 0.00051), ("off", 2e-4), ("vel", 0.0051), ("r", 0.0051));
        var cards = Within(0, ("lat", 5.1e-8), ("lon", 5.1e-8), ("h", 1e-5), ("y", 1e-5), ("heading", 1e-6), ("a", 1e-4), ("fuel", 1e-5), ("playTime", 0.5));
        for (var i = 0; i < 3000; i++)
        {
            var f = mk.Figure();
            var text = Wire.EncodeFigure(f);
            Assert.Equal(66, Size(text));
            var back = Wire.DecodeFigure(text)!;
            var gait = back.Gait;
            var d = Math.Abs(gait.Phase - f.Gait.Phase);
            if (Math.Min(d, 1 - d) < 0.003) gait.Phase = f.Gait.Phase;
            Same(f, back with { Gait = gait }, figures);
            var u = mk.Ship();
            text = Wire.EncodeShip(u);
            Assert.Equal(80, Size(text));
            Same(u, Wire.DecodeShip(text)!, ships);
            var m = mk.Machine();
            text = Wire.EncodeMachine(m);
            Assert.Equal(48, Size(text));
            Same(m, Wire.DecodeMachine(text)!, machines);
            var storm = mk.Storm();
            var ice = mk.Ice();
            foreach (var (s, k, bytes) in new[] { (storm, ice, 34), (storm, null, 20), ((StormPacket?)null, ice, 14) })
            {
                text = Wire.EncodeFight(s, k);
                Assert.Equal(bytes, Size(text));
                var fight = Wire.DecodeFight(text)!.Value;
                Same(s, fight.Storm, fights);
                Same(k, fight.Ice, fights);
            }
            var pieces = mk.Pieces();
            text = Wire.EncodePieces(pieces);
            Assert.Equal(28 * pieces.Count, Size(text));
            Same(pieces, Wire.DecodePieces(text)!, ices);
            var card = mk.Card();
            Same(card, Assert.IsType<Card>(Wire.DecodeCard(Wire.EncodeCard(card))), cards);
        }
    }

    /// <summary>Difference of single numbers, not relative: the limits of the test are those of the browser version.</summary>
    private static void Same<T>(T expected, T actual, Func<string, double> eps)
    {
        void Walk(JsonNode? a, JsonNode? b, string at)
        {
            if (JsJson.Number(a) is { } x && JsJson.Number(b) is { } y)
            {
                // Bigger than the step of a 32-bit number the rounding of the format decides.
                Assert.True(Math.Abs(x - y) <= eps(at), $"{at}: {y:R} instead of {x:R}");
                return;
            }
            if (a is JsonObject o && b is JsonObject p) foreach (var name in o.Select(f => f.Key).Union(p.Select(f => f.Key))) Walk(o[name], p[name], $"{at}.{name}");
            else if (a is JsonArray v && b is JsonArray w && v.Count == w.Count) for (var i = 0; i < v.Count; i++) Walk(v[i], w[i], $"{at}.{i}");
            else Assert.True(JsJson.Write(a) == JsJson.Write(b), $"{at}: {JsJson.Write(b)} instead of {JsJson.Write(a)}");
        }
        Walk(CrewJson.Of(expected), CrewJson.Of(actual), "");
    }

    /// <summary>
    /// The part about sizes of "alle Ansagen im größten Paket" in tests/crewunit.mjs: the fullest card, and the parts of the fullest
    /// packet a host can send in a usual worst case, written as the session does. What the session leaves out if it gets too much
    /// belongs to its own tests.
    /// </summary>
    [Fact]
    public void LargestPacket_FitsIntoTheCap()
    {
        var mk = new RandomPackets(14);
        var card = Wire.EncodeCard(mk.Card(full: true));
        Assert.True(Size(card) <= Wire.CardBytes, $"card {Size(card)} bytes");
        static double Round(double x) => JsJson.Precise(x, 11);
        JsonArray Numbers(int n) => [.. Enumerable.Range(0, n).Select(_ => (JsonNode)Round(-mk.Next() * 12345.678901))];
        JsonObject Recs(string name, int n, Func<int, double[]> v)
        {
            var o = new JsonObject();
            for (var i = 0; i < n; i++) o[name + i.ToString("00")] = new JsonArray([3, .. v(i).Select(x => (JsonNode)Round(x))]);
            return o;
        }
        var p = mk.Packet();
        var keys = new JsonObject();
        for (var i = 0; i < Check.Claims; i++) keys["sehr_langer_name_" + i] = new JsonArray(1.5, 2.5);
        p["m"] = new JsonArray(200, keys, new JsonObject
        {
            ["skip"] = 123, ["cruise"] = 123, ["rot"] = 123, ["ready"] = 123, ["course"] = new JsonArray(3, 11),
        });
        p["e"] = new JsonArray([.. Enumerable.Range(0, 6).Select(i => new JsonArray([90 + i, 3, .. Numbers(4).Select(x => x!.DeepClone())]))]);
        p["i"] = Wire.EncodePieces([.. Enumerable.Range(0, 6).Select(i => new IcePacketPiece(i, true, 9, 5, new DVec3(1, 2, 3), new DVec3(4, 5, 6), 2))]);
        p["w"] = Wire.EncodeFight(mk.Storm(), mk.Ice());
        p["o"] = new JsonArray(Wire.EncodeMachine(mk.Machine()), Wire.EncodeMachine(mk.Machine()));
        p["z"] = card;
        p["l"] = new JsonArray(99, Lines.Ids.Count - 1, 98765.432, 1);
        p["s"] = new JsonArray(200, 3, 2, 4, 2461234.567891, 15, Recs("entschieden_lang_", 12, i => i % 3 > 0 ? [] : [12.345678901, -122.34567, 0.5, 1.25]), 98765.432,
            Recs("voriger_schlue_", 12, i => i % 3 > 0 ? [] : [1.25, 2.5]));
        p.Remove("c");
        var bytes = System.Text.Encoding.UTF8.GetByteCount(JsJson.Write(p));
        Assert.True(bytes <= Wire.Cap, $"{bytes} bytes");
        Assert.NotNull(Check.Packet(p, RandomPackets.Host));
    }
}
