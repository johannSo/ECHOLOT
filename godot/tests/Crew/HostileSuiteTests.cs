using System.Text.Json.Nodes;
using Echolot.Core.Crew;
using Echolot.Core.Story;
using Xunit.Abstractions;
using static Echolot.Tests.Crew.Suites;

namespace Echolot.Tests.Crew;

/// <summary>Last part of the suite "faelle" of tests/crewsim.mjs: players who lie (CREW.md 13.6).</summary>
[Trait("Suite", "faelle")]
[Trait("Category", "Long")]
public sealed class HostileSuiteTests(ITestOutputHelper output)
{
    private static JsonArray Numbers(params double[] v) => new([.. v.Select(x => (JsonNode)x)]);

    [Fact]
    public void Huge_number_of_the_host_then_a_change_of_host()
    {
        var r = Gather(4);
        r.SetSail();
        r.Run(5);
        var c = r.Here[3];
        var ids = r.Here.ConvertAll(x => x.C.Id);
        JsonNode? last = null;
        c.Turn(p =>
        {
            if ((r.Here[0].Packet()?["r"] ?? last)?.DeepClone() is not JsonArray roster) return p;
            last = roster;
            roster[0] = 1e9;
            roster[1] = new JsonArray([.. ids.Select(x => (JsonNode)x)]);
            p["r"] = roster.DeepClone();
            return p;
        });
        r.Run(3);
        r.Hub.End(c.C.Id, Core.Crew.Net.LinkEnd.Lost);
        c.Gone = true;
        r.Run(3);
        r.Drop(r.Here[0]);
        r.Run(25);
        var leads = r.Here.FindAll(x => x.C.Session.Lead);
        r.Must(leads.Count == 1, "hosts: " + string.Join(' ', leads.Select(x => x.I)));
        r.Must(r.Here.TrueForAll(x => x.Crew.Members.Count(m => !m.Lost) == 2), "separated");
        r.Close(output);
    }

    [Theory]
    [InlineData("endlessly far", new[] { 1e300, 1e300, 1e300, 1e300 })]
    [InlineData("at the wrong place", new[] { 0.0, 0, 0, 0 })]
    [InlineData("empty", new double[0])]
    public void False_place_of_a_post(string what, double[] v)
    {
        var on = false;
        output.WriteLine(what);
        Round.Play(new RoundOptions { From = "m7/mast", Until = "m8", Crew = People(3) }, r => r.Trouble = true, r =>
        {
            if (on) return;
            on = true;
            r.Passenger().Turn(p =>
            {
                if (p["m"] is JsonArray m)
                    foreach (var key in (string[])["post_titan", "post_moon", "post_mast"]) m[1]![key] = Numbers(v);
                return p;
            });
        }, r =>
        {
            foreach (var c in r.Here)
            {
                if (c.Story.Flags["posts"] is not JsonObject posts) continue;
                foreach (var (id, post) in posts)
                {
                    if (post?["lat"].Number() is not { } lat) continue;
                    r.Must(Math.Abs(lat) <= 90 && !(lat == 0 && post["lon"].Number() == 0), $"post {id} at {c.Describe()}: {post.ToJsonString()}");
                }
            }
        }).Close(output);
    }

    // ---------- What the old host is said to have decided ----------

    /// <summary>The host vanishes, and somebody tells the new one for 40 s what the old one is supposed to have decided before.</summary>
    private static (Action<Round> Act, Func<Mate?> Liar) Rumor(Func<JsonObject> keys)
    {
        Mate? liar = null;
        return (r =>
        {
            var till = r.T + 40;
            liar = r.Passenger();
            liar.Turn(p =>
            {
                if (r.T >= till || p["m"] is not JsonArray m) return p;
                while (m.Count < 4) m.Add(new JsonObject());
                m[3] = keys();
                return p;
            });
            r.Drop(r.Host!, Going.Close);
        }, () => liar);
    }

    [Fact]
    public void Invented_keys_after_a_change_of_host()
    {
        var n = 0;
        var (act, liar) = Rumor(() =>
        {
            var keys = new JsonObject();
            for (var i = 0; i < 6; i++) keys["mist_" + n++ % 40] = Numbers(2);
            return keys;
        });
        Once("m3/posten", 4, act, new RoundOptions { Until = "m4" }, judge: r =>
        {
            r.Must(n > 0, "nothing was invented");
            foreach (var c in r.Here) if (c != liar()) r.Must(!c.Crew.Keys.Done.Keys.Any(k => k.StartsWith("mist_")), "invented keys count");
        }).Close(output);
    }

    [Fact]
    public void Invented_date_after_a_change_of_host()
    {
        var (act, _) = Rumor(() => new JsonObject { ["spaeter"] = Numbers(2, 2.6e6), ["besetzung"] = Numbers(2, 77), ["ignite2"] = Numbers(2, -1e8) });
        Once("m10/aufbruch", 0.5, act, new RoundOptions { Until = "m10/erde" }, judge: r =>
        {
            foreach (var c in r.Here) r.Must(c.G.World.Jd is > 2.4e6 and < 2.5e6, $"date {c.G.World.Jd} at {c.Describe()}");
        }).Close(output);
    }
}
