using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Echolot.Core.Crew;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Core.Story.Coop;

namespace Echolot.Tests.Crew;

public class CheckTests
{
    private static readonly From Member = new(1, false, null, _ => true), Pilot = new(1, false, 1, _ => true), Stranger = new(null, false, null, _ => false);

    /// <summary>"ganzes Paket durch die Prüfung" in tests/crewunit.mjs.</summary>
    [Fact]
    public void Check_LetsWholePacketsThrough()
    {
        var mk = new RandomPackets(11);
        for (var n = 0; n < 2000; n++)
        {
            var p = JsonNode.Parse(JsJson.Write(mk.Packet()))!.AsObject();
            var q = Check.Packet(p, RandomPackets.Host);
            Assert.True(q is not null, JsJson.Write(p));
            var parts = CrewJson.Of(q!);
            foreach (var (k, _) in p) Assert.True(k == "w" ? q!.Storm is not null || q.Ice is not null : parts.ContainsKey(k), "missing: " + k);
            double Number(string part, int i) => p[part]![i]!.GetValue<double>();
            var s = q!.S!;
            Assert.Equal((Number("s", 0), Number("s", 1), Number("s", 2)), (s.No, s.I, s.J));
            Assert.Equal(4, s.Done.Count);
            Assert.Equal(p["s"]![6]!["schluessel_0"]![0]!.GetValue<double>(), s.Done["schluessel_0"].Slot);
            Assert.Equal(Number("s", 3) == 4 ? 99.5 : null, s.Launch);
            Assert.Equal(p["s"]!.AsArray().Count > 8, s.Old is not null);
            var m = q.M!;
            Assert.Equal(2.5, m.Keys["holen"][1]);
            Assert.Empty(m.Keys["a"]);
            Assert.Equal([4], m.Signals[Signal.Skip]);
            Assert.Equal(p["m"]!.AsArray().Count == 4 ? 2 : 0, m.Known.Count);
            if (p["m"]!.AsArray().Count == 5)
            {
                Assert.Equal([Scans.All[3]], m.More!.Scanned);
                Assert.Equal([Wire.Logs[0], Wire.Logs[^1]], m.More.Log);
            }
            Assert.Equal(Number("r", 2) < 0 ? null : (int?)Number("r", 2), q.R!.Pilot);
            Assert.Equal([Who.Mika, Who.Robin, null, Who.Sascha], q.R.Whos);
            Assert.Equal((EventKind.Ping, 1300.25, Lines.Ids[(int)Number("l", 1)]), (q.E![0].Kind, q.Answers![1]!.Value.Ms, q.L!.Id));
            if (q.C is { } c) Assert.Equal((p["c"]![14]!.GetValue<string>(), null), (c.From, c.Place));
        }
        var other = Check.Packet(mk.Packet(), Member)!;
        Assert.True(other is { R: null, S: null, L: null, Z: null, Answers: null, I: null, U: null, C: null });
        Assert.Null(Check.Packet(mk.Packet(), Stranger)!.O);
    }

    /// <summary>
    /// 100,000 broken packets: both generators of the browser version ("Zufallspakete" in tests/crewunit.mjs, spoil in
    /// tests/crewsim.mjs), with made up packets and with those three players really sent. No exception, the input stays as it is, no
    /// number that is not finite gets through, and no part that this sender may not send.
    /// </summary>
    [Fact]
    public void Check_SurvivesBrokenPackets()
    {
        var mk = new RandomPackets(1);
        List<JsonNode> real = [.. Enumerable.Range(0, 60).Select(_ => mk.Packet())];
        foreach (var scene in new[] { "start", "machine", "dive", "ice", "storm", "vote" })
        {
            real.AddRange(Golden.Load("wire-" + scene).Items("packets").Select(e => e.GetProperty("data").Node()!));
        }
        From[] senders = [Stranger, Member, Pilot, RandomPackets.Host];
        int good = 0, refused = 0;
        double worst = 0;
        for (var n = 0; n < 100_000; n++)
        {
            var p = mk.Next() < 0.1 ? mk.JunkPacket() : mk.Spoil(mk.Pick(real));
            // As it comes from the net: text that was read. Otherwise as it is made here, also with numbers no text can hold.
            if (mk.Bit()) p = JsonNode.Parse(JsJson.Write(p));
            var was = JsJson.Write(p);
            var from = senders[n % senders.Length];
            var time = Stopwatch.GetTimestamp();
            var q = Check.Packet(p, from);
            var o = p as JsonObject;
            var claim = Check.Claim(o);
            var hello = Check.Hello(o);
            Check.Version(o);
            worst = Math.Max(worst, Stopwatch.GetElapsedTime(time).TotalMilliseconds);
            Assert.Equal(was, JsJson.Write(p));
            if (claim is not null) AssertFinite(CrewJson.Of(claim), was);
            if (hello is not null) Assert.InRange(hello.Name.Length, 1, 32);
            if (q is null)
            {
                refused++;
                continue;
            }
            good++;
            AssertFinite(CrewJson.Of(q), was);
            if (!from.Host) Assert.True(q is { R: null, S: null, L: null, Z: null, I: null, Answers: null, Storm: null, Ice: null }, "part of the host from a member: " + was);
            if (from.Seat is null) Assert.True(q is { U: null, C: null }, "ship without the seat: " + was);
            if (from.Slot is null) Assert.Null(q.O);
        }
        Assert.True(good > 5000 && refused > 30_000, $"{good} valid, {refused} refused");
        // Far above what one costs; only shows that nothing explodes.
        Assert.True(worst < 2000, $"{worst} ms");
    }

    private static void AssertFinite(JsonNode? node, string packet) => Assert.True(IsFinite(node), packet);

    /// <summary>No number without end anywhere in it.</summary>
    internal static bool IsFinite(JsonNode? node) => node switch
    {
        JsonObject o => o.All(x => IsFinite(x.Value)),
        JsonArray a => a.All(IsFinite),
        _ => JsJson.Number(node) is not { } x || double.IsFinite(x),
    };

    /// <summary>What only text can hold: the same field twice, half characters, numbers without end, deep nesting.</summary>
    [Fact]
    public void Check_SurvivesStrangeTexts()
    {
        foreach (var text in new[]
        {
            "{\"a\":[1,2],\"a\":[1,2]}", "{\"m\":[1,{\"a\":1,\"a\":1},{}]}", "{\"a\":[1,1e999]}", "{\"a\":[1,-1e999]}", "{\"\\ud800\":1}", "{\"p\":\"\\ud800\"}",
            "{\"m\":[1,{\"\\udc00\":1},{}]}", "{\"h\":[2,\"\\ud800\",\"de\",\"x\",0,0,\"Ab3dEf6hIj9k\"]}", "{\"h\":[2,\"fda046\",\"de\",\"\\ud800x\",0,0,\"Ab3dEf6hIj9k\"]}",
            "{\"r\":[1,[\"\\ud800\",0,0,0],0,1,0,[0,0,0,0],[]]}", "{\"r\":[1,[{\"x\":1,\"x\":1},0,0,0],0,1,0,[0,0,0,0],[]]}", "{\"m\":[1,{\"a\\n\":1},{}]}",
            "{\"h\":[2,\"fda046\\n\",\"de\",\"x\",0,0,\"Ab3dEf6hIj9k\"]}", "{\"h\":[2,\"fda046\",\"de\",\"x\",0,0,\"Ab3dEf6hIj9k\\n\"]}",
        })
        {
            var p = JsonNode.Parse(text)!.AsObject();
            Assert.Null(Check.Packet(p, RandomPackets.Host));
            Assert.Null(Check.Claim(p));
            Assert.Null(Check.Hello(p));
            Check.Version(p);
        }
        var deep = new string('[', 60) + new string(']', 60);
        Assert.Null(Check.Packet(JsonNode.Parse("{\"m\":" + deep + "}"), RandomPackets.Host));
        Assert.NotNull(Check.Packet(new JsonObject(), Stranger));
    }

    [Fact]
    public void Hello_OfAnotherVersionStillTellsWho()
    {
        var p = new JsonObject { ["h"] = new JsonArray(3, "abcdef", "en", "Lea", 1, 3, "Ab3dEf6hIj9k", "Zz3dEf6hIj9k"), ["p"] = "nonsense" };
        var q = Check.Packet(p, Member)!;
        Assert.Equal((3, "abcdef", "Lea", Who.Robin, Marks.MarkOf("Zz3dEf6hIj9k")), (q.H!.Proto, q.H.Hash, q.H.Name, q.H.Who!.Value, q.H.Old));
        Assert.Equal(new VersionInfo(3, "abcdef", false), Check.Version(p));
        Assert.Equal(new VersionInfo(2, Check.ContentHash, true), Check.Version(new JsonObject { ["h"] = new JsonArray(2, Check.ContentHash) }));
        Assert.Equal(new VersionInfo(2.5, "123456789012", false), Check.Version(new JsonObject { ["h"] = new JsonArray(2.5, "1234567890123456") }));
        Assert.Null(Check.Version(null));
        Assert.Null(Check.Version(new JsonObject { ["h"] = new JsonArray(2) }));
    }

    [Fact]
    public void Names_MatchWeb()
    {
        foreach (var e in CrewGolden.Part("names").EnumerateArray()) Assert.Equal(e[1].GetString(), Check.CleanName(CrewGolden.Units(e[0])));
        foreach (var e in Golden.Load("wire-records").GetProperty("records").Items("names")) Assert.Equal(e[1].GetString(), Check.CleanName(e[0].GetString()));
        Assert.Null(Check.CleanName(null));
    }

    /// <summary>"Orte von Mitspielern" in tests/crewunit.mjs.</summary>
    [Fact]
    public void Places_OfOthersAreChecked()
    {
        Assert.False(FreePosts.Good([1e300, 0, 0, 0], "mars"));
        Assert.False(FreePosts.Good([0, 0, 0], "mars"));
        Assert.False(FreePosts.Good([], "mars"));
        Assert.False(FreePosts.Good([91, 0, 0, 0], "mars"));
        Assert.False(FreePosts.Good([10, 20, 0, 1e4], "mars"));
        Assert.False(FreePosts.Good([double.NaN, 0, 0, 0], "mars"));
        Assert.True(FreePosts.Good([10, 20, 1, 0], "mars", MathX.LatLonToDir(10, 20), 400));
        Assert.False(FreePosts.Good([10, 20.1, 1, 0], "mars", MathX.LatLonToDir(10, 20), 400));
        Assert.True(FreePosts.Good([10, 180, 0, 0], "mars", MathX.LatLonToDir(10, -180), 1));
        Assert.False(FreePosts.Good([10, 20, 1, 0], "nowhere"));
        foreach (var e in CrewGolden.Part("places").EnumerateArray())
        {
            var v = e[0].Numbers();
            var body = e[1].GetString()!;
            var at = e[2];
            var r = e[3].Maybe() ?? double.PositiveInfinity;
            var ok = e[4].GetBoolean();
            Assert.Equal(ok, at.ValueKind == JsonValueKind.Null ? FreePosts.Good(v, body) : FreePosts.Good(v, body, MathX.LatLonToDir(at.D("lat"), at.D("lon")), r));
            if (at.ValueKind != JsonValueKind.Null) Assert.Equal(ok, FreePosts.Good(v, body, MathX.LatLonToDir(at.D("lat"), at.D("lon")) * 3e6, r));
        }
    }
}
