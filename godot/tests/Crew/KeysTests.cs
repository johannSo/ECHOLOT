using System.Text.Json;
using Echolot.Core.Crew;

namespace Echolot.Tests.Crew;

public class KeysTests
{
    /// <summary>"Schlüssel und Regeln" in tests/crewunit.mjs.</summary>
    [Fact]
    public void Keys_FollowTheRules()
    {
        var k = new Keys();
        k.Claim(0, "a", 1);
        k.Claim(2, "a", 2);
        Assert.True(k.Met("a", By.Any, [0, 1, 2]));
        Assert.False(k.Met("a", By.All, [0, 1, 2]));
        Assert.True(k.Met("a", By.Most, [0, 1, 2]));
        Assert.False(k.Met("a", By.Most, [0, 1, 2, 3]));
        Assert.False(k.Met("b", By.All, []));
        k.Settle("a", new Rec(0, [1]));
        Assert.Empty(k.Open(0));
        k.Revoke("a");
        Assert.Null(k.Rec("a"));
        Assert.Empty(k.Claims("a"));
        Assert.Contains("a", k.Undone);
        k.Settle("b", new Rec(1, []));
        var c = new Dictionary<string, Rec> { ["c"] = new(2, []) };
        var missing = k.Adopt(c, same: false);
        Assert.True(missing.ContainsKey("b"));
        Assert.NotNull(k.Rec("b"));
        Assert.NotNull(k.Rec("c"));
        k.Adopt(c, same: true);
        Assert.Null(k.Rec("b"));
    }

    [Fact]
    public void Keys_RefuseWhatIsNotAllowed()
    {
        var warnings = new List<string>();
        var k = new Keys { Warn = warnings.Add };
        foreach (var bad in new[] { "", "A", "a b", "a\n", "__proto__", new string('a', 21), "ä" })
        {
            k.Claim(0, bad);
            Assert.Empty(k.Claims(bad));
        }
        k.Claim(0, "a", double.NaN);
        k.Claim(0, "a", 1, 2, 3, 4, 5, 6, 7);
        k.Settle("a", new Rec(0, [double.PositiveInfinity]));
        Assert.Empty(k.Claims("a"));
        Assert.Null(k.Rec("a"));
        Assert.Equal(10, warnings.Count);
        for (var i = 0; i < 30; i++) k.Settle("k" + i, new Rec(0, []));
        Assert.Equal(Check.Done, k.Done.Count);
        Assert.Equal(11, warnings.Count);
        for (var i = 40; i < 50; i++) k.Claim(1, "k" + i);
        Assert.Equal(Check.Claims, k.Open(1).Count);
    }

    /// <summary>What Claims returned stays as it was: whoever goes through it may take claims back meanwhile.</summary>
    [Fact]
    public void Keys_ClaimsAreSnapshots()
    {
        var k = new Keys();
        k.Claim(2, "a");
        k.Claim(1, "a");
        var before = k.Claims("a");
        foreach (var s in before) k.Unclaim(s, "a");
        Assert.Equal([2, 1], before);
        Assert.Empty(k.Claims("a"));
    }

    [Fact]
    public void Keys_MatchWeb()
    {
        var k = new Keys();
        var n = 0;
        foreach (var step in CrewGolden.Part("keys").EnumerateArray())
        {
            var what = step[0].GetString();
            switch (what)
            {
                case "claim": k.Claim(step[1].GetInt32(), step[2].GetString()!, step[3].Numbers()); break;
                case "unclaim": k.Unclaim(step[1].GetInt32(), step[2].GetString()!); break;
                case "sync": k.Sync(step[1].GetInt32(), step[2].EnumerateArray().ToDictionary(e => e[0].GetString()!, e => e[1].Numbers())); break;
                case "settle": k.Settle(step[2].GetString()!, new Rec(step[1].GetInt32(), step[3].Numbers())); break;
                case "revoke": k.Revoke(step[1].GetString()!); break;
                case "reset": k.Reset(); break;
                case "adopt":
                    var missing = k.Adopt(step[1].EnumerateArray().ToDictionary(e => e[0].GetString()!, e => e[1].Rec()), step[2].GetBoolean());
                    Assert.Equal(Records(step[3].EnumerateArray().Select(e => (e[0].GetString()!, e[1].Rec()))), Records(missing.Select(m => (m.Key, m.Value))));
                    break;
                default: Assert.Fail(what); break;
            }
            var state = step[step.GetArrayLength() - 1];
            foreach (var e in state.Items("claimed"))
            {
                var key = e[0].GetString()!;
                Assert.Equal(e[1].EnumerateArray().Select(c => c[0].GetInt32()), k.Claims(key));
                foreach (var c in e[1].EnumerateArray()) Assert.Equal(c[1].Numbers(), k.Said(key, c[0].GetInt32()));
            }
            Assert.Equal(state.Items("claimed").Count(), Enumerable.Range(0, 11).Count(i => k.Claims("k" + i).Count > 0));
            Assert.Equal(Records(state.Items("done").Select(e => (e[0].GetString()!, new Rec(e[1].GetInt32(), e[2].Numbers())))), Records(k.Done.Select(d => (d.Key, d.Value))));
            Assert.Equal(state.Items("undone").Select(e => e.GetString()), k.Undone.Order(StringComparer.Ordinal));
            Assert.Equal(state.GetProperty("rev").GetInt32(), k.Rev);
            Assert.Equal(state.Items("open").Select(e => $"{e[0]} {string.Join(",", e[1].Numbers())}"), k.Open(1).Select(o => $"{o.Key} {string.Join(",", o.Value)}"));
            Assert.Equal(state.Items("met").Select(e => e.GetBoolean()), new[] { By.Any, By.All, By.Most }.Select(by => k.Met("k1", by, [0, 1, 2])));
            n++;
        }
        Assert.True(n > 300);
    }

    private static IEnumerable<string> Records(IEnumerable<(string Key, Rec Rec)> list) => list.Select(e => $"{e.Key} {e.Rec.Slot} {string.Join(",", e.Rec.V)}");

    /// <summary>Marks of the browser version; the ones of the packets are in Wire_MatchesWeb.</summary>
    [Fact]
    public void Marks_MatchWeb()
    {
        foreach (var e in CrewGolden.Part("marks").EnumerateArray()) Assert.Equal(e[1].GetString(), Marks.MarkOf(e[0].GetString()!));
        foreach (var e in Golden.Load("wire-records").GetProperty("records").Items("marks"))
        {
            Assert.Equal(e.S("mark"), Marks.MarkOf(e.S("key")));
            Assert.Equal(string.Concat(e.Items("sha").Select(x => x.GetUInt32().ToString("x8"))), Convert.ToHexStringLower(Marks.Sha(e.S("key"))));
        }
        Assert.Matches("^[A-Za-z0-9]{12}$", Marks.MarkOf("Ab3dEf6hIj9k"));
        Assert.NotEqual(Marks.MarkOf("Ab3dEf6hIj9k"), Marks.MarkOf("Ab3dEf6hIj9m"));
    }

    [Theory]
    [InlineData(1, 2, 3, 3, 11, 40, 0)]
    [InlineData(2, 3, 4, 4, 14, 34, 2)]
    [InlineData(3, 3, 5, 5, 18, 28, 3)]
    [InlineData(4, 4, 5, 5, 22, 28, 3)]
    public void Scales_ByHeadCount(int n, int moon, int mars, int free, int ice, double storm, int ropes)
    {
        var s = Scales.Of(n);
        Assert.Equal((moon, mars, free, ice, storm, ropes), (s.Moon, s.Mars, s.Free, s.Ice, s.Storm, s.Ropes));
        Assert.Equal([1, 1.6, 2.1, 2.5], s.Beams);
        Assert.Same(Scales.Of(1), Scales.Of(0));
        Assert.Same(Scales.Of(4), Scales.Of(9));
    }
}
