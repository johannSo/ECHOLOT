using Echolot.Core.Crew;
using Xunit.Abstractions;
using static Echolot.Tests.Crew.Suites;

namespace Echolot.Tests.Crew;

/// <summary>
/// Fourth part of the suite "faelle" of tests/crewsim.mjs: great dangers and what is done together come up, are the same for all and cost nothing
/// (CREW.md 6.2), and who comes into the letters above Uranus late.
/// </summary>
[Trait("Suite", "faelle")]
[Trait("Category", "Long")]
public sealed class SharedSuiteTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData("m2/anflug", "m2/wolken", 3, "kreuz_1")]
    [InlineData("m5/anflug", "m5/kapsel", 3, "guertel", "strom", "schild")]
    [InlineData("m5/anflug", "m5/kapsel", 2, "guertel", "strom", "schild")]
    [InlineData("m8/anflug", "m8/brief", 3, "ringe")]
    [InlineData("m9/eis", "m9/wahl", 3, "eis_klopf_0")]
    public void Danger_is_the_same_for_all(string from, string until, int n, params string[] keys)
    {
        var got = keys.ToDictionary(k => k, _ => new SortedDictionary<int, string>());
        Round.Play(new RoundOptions { From = from, Until = until, Limit = 400, Crew = People(n) }, each: r =>
        {
            foreach (var c in r.Here)
                foreach (var key in keys)
                    if (c.Crew.Rec(key) is { } rec) got[key][c.I] = string.Join(' ', rec.V);
        }, judge: r =>
        {
            foreach (var key in keys)
            {
                var values = got[key].Values;
                r.Must(values.Count == n, $"{key} came up for {values.Count} of {n}");
                r.Must(values.Distinct().Count() <= 1, $"{key} differs: {string.Join(" | ", values)}");
            }
            if (keys.Contains("guertel")) r.Must(got["guertel"].GetValueOrDefault(0) != "0 0", "the belt did not fit into the cruise");
        }).Close(output);
    }

    /// <summary>Whoever joins so many seconds after the beginning still hears the own letter if there is time, and the shared one with the others.</summary>
    [Theory]
    [InlineData(4)]
    [InlineData(12)]
    [InlineData(16)]
    [InlineData(20)]
    public void Late_into_the_letters(double after)
    {
        var at = new Dictionary<Mate, double>();
        Mate? n = null;
        double? on = null;
        Round.Play(new RoundOptions { From = "m8/brief", Until = "m9/neptun", Limit = 500, Crew = People(3) }, each: r =>
        {
            if (r.Stage == "m8/brief")
            {
                on ??= r.T;
                if (n is null && r.T > on + after) n = r.Late(new Player { Name = "Ann", Who = Who.Sascha });
            }
            foreach (var c in r.Here)
            {
                // Kim hears their letter twice: first alone, then with the others.
                if (at.ContainsKey(c) || c.Watch.Spoken.Count(s => s.Id == "m8_k2") <= (c.Who == Who.Kim ? 1 : 0)) continue;
                at[c] = r.T;
            }
        }, judge: r =>
        {
            r.Must(n is not null, "the late one did not come");
            var times = r.Here.ConvertAll(c => at.GetValueOrDefault(c, -99));
            r.Must(times.Max() - times.Min() < 2, $"shared letter at {string.Join(' ', times.Select(t => t.ToString("F1")))}");
            if (n is null || after > 16) return;
            foreach (var id in (string[])["m8_s1", "m8_s2"]) r.Must(n.Watch.Spoken.Exists(s => s.Id == id), $"the late one does not hear {id}");
        }).Close(output);
    }
}
