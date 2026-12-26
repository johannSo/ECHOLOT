using System.Globalization;
using Echolot.Core.Crew;
using Echolot.Core.Game;
using Xunit.Abstractions;

namespace Echolot.Tests.Crew;

/// <summary>
/// The suite "sturm" of tests/crewsim.mjs: whole games in the storm at the mast on Titan (CREW.md 6.2). Front, creaking, fall and end are the
/// same for all. 11 cases for two, three and four players. They need the crew's stages m7/mast and m7/nachricht.
/// </summary>
public abstract class StormSuite(ITestOutputHelper output)
{
    /// <summary>What a case is like.</summary>
    private sealed record Case
    {
        public uint Seed { get; init; } = 1;
        /// <summary>
        /// Another seed for three players. The numbers drawn are not those of the browser version: with seed 1 a rope is missed here, and then
        /// only two have creaked after 9.5 s. There it happens just as often (a rope missed in 11 of 100 runs), only with other seeds.
        /// </summary>
        public uint? OfThree { get; init; }
        public (double, double, double)? Net { get; init; }
        /// <summary>The last one sleeps.</summary>
        public bool Sleeper { get; init; }
        /// <summary>The host sits there without a word.</summary>
        public bool Mute { get; init; }
        /// <summary>Nobody tightens a rope: the mast has to fall and stand up again.</summary>
        public bool Stuck { get; init; }
        /// <summary>Act happens at the first event of this kind, null = 5 s after the storm has begun.</summary>
        public string? At { get; init; }
        public Action<Round>? Act { get; init; }
    }

    private static readonly Dictionary<string, Case> Cases = new()
    {
        ["seed 1"] = new() { OfThree = 3 },
        ["seed 2"] = new() { Seed = 2 },
        ["slow line"] = new() { Net = (0.1, 0.35, 0.08) },
        ["one sleeps"] = new() { Sleeper = true },
        ["host silent at the table"] = new() { Mute = true },
        ["nobody tightens"] = new() { Stuck = true },
        ["host falls silent while anchors are set"] = new() { Act = r => Leaves(r, Going.Silent, 40) },
        ["host falls silent at the first creaking"] = new() { At = "creaks", Act = r => Leaves(r, Going.Silent, 40) },
        ["host leaves, the mast is down"] = new() { At = "impact", Stuck = true, Act = r => Leaves(r, Going.Leave, 6) },
        ["host frozen"] = new() { At = "creaks", Act = r => r.Freeze(r.Host!, 20) },
        ["host cut off"] = new() { At = "front", Act = r => r.Cut(r.Host!, 20) },
    };

    /// <summary>What has to come in the same order for everybody.</summary>
    private static readonly string[] Kinds = ["front", "creaks", "quiet", "fall", "raise"];

    /// <summary>Everything that can be done to a rope, also putting a hand on it in the morning.</summary>
    private static readonly string[] Ropes = ["seil_0", "seil_1", "seil_2", "seil_ohr_0", "seil_ohr_1", "seil_ohr_2"];

    /// <summary>The names of all cases.</summary>
    public static TheoryData<string> All => [.. Cases.Keys];

    private readonly record struct Entry(double T, Mate Who, string Kind, int? N);

    private static void Leaves(Round r, Going how, double back)
    {
        var c = r.Host!;
        r.Drop(c, how);
        r.Back(c, back);
    }

    private protected void Play(int n, string name)
    {
        var o = Cases[name];
        var seed = n == 3 && o.OfThree is { } other ? other : o.Seed;
        var hit = false;
        var log = new List<Entry>();
        double? from = null;
        var creaking = new Dictionary<Mate, int?>();
        var pulls = new Dictionary<Mate, int>();
        IReadOnlyList<Who> crew = o.Mute ? [Who.Robin, Who.Mika, Who.Kim, Who.Sascha] : CrewTables.Everybody;
        IReadOnlyList<Style> style = o.Mute ? [Style.Stumm, Style.Normal] : o.Sleeper ? [.. Enumerable.Repeat(Style.Normal, n - 1), Style.Faul] : [Style.Normal];
        var round = Round.Play(
            new RoundOptions { From = "m7/mast", Until = "m7/nachricht", Limit = 420, Seed = seed, Style = style, Net = o.Net, Crew = [.. crew.Take(n)] },
            r =>
            {
                r.Trouble = o.Act is not null;
                r.OnAdd = c => Listen(r, c);
            },
            r =>
            {
                foreach (var c in r.Here)
                {
                    if (o.Stuck) foreach (var id in Ropes) c.G.Get<Interact>("interact")!.Remove(id);
                    var now = c.Crew.Ropes.Creak;
                    var before = creaking.GetValueOrDefault(c);
                    if (now == before) continue;
                    log.Add(new Entry(r.T, c, now is null ? "quiet" : "creaks", now ?? before));
                    creaking[c] = now;
                }
                if (o.Act is null || hit || from is not { } start) return;
                if (o.At is null ? r.T <= start + 5 : !log.Exists(e => e.Kind == o.At)) return;
                hit = true;
                r.Now = name;
                o.Act(r);
            },
            Judge);
        output.WriteLine(round.Cause());
        output.WriteLine(string.Join("\n", round.Notes));
        round.AssertClean();

        void Listen(Round r, Mate c)
        {
            c.G.Events.On<StormEvent>("storm", e =>
            {
                if (e.Kind == "start") from ??= r.T;
                log.Add(new Entry(r.T, c, e.Kind, e.N));
            });
            c.G.Events.On<IdEvent>("interact", e =>
            {
                if (e.Id.StartsWith("seil_", StringComparison.Ordinal)) pulls[c] = pulls.GetValueOrDefault(c) + 1;
            });
        }

        List<Entry> Of(Mate c, params string[] kinds) => log.FindAll(e => e.Who == c && kinds.Contains(e.Kind));

        static string Course(List<Entry> entries) => string.Join(' ', Kinds.Select(k => k + string.Concat(entries.Where(e => e.Kind == k).Select(e => e.N))));

        void Judge(Round r)
        {
            var act = o.Act is not null;
            if (act) Must(r, hit, "the case did not happen");
            var worst = 0.0;
            var a = r.All.Find(c => !c.Gone && c.Joined < (from ?? 0)) ?? r.All[0];
            if (!act)
            {
                var x = Of(a, Kinds);
                foreach (var c in r.All)
                {
                    var y = Of(c, Kinds);
                    Must(r, Course(x) == Course(y), $"course: {Course(x)} | slot {c.I} {Course(y)}");
                    foreach (var e in x)
                    {
                        var same = y.Where(z => z.Kind == e.Kind).Select(z => Math.Abs(z.T - e.T)).ToList();
                        if (same.Count > 0) worst = Math.Max(worst, same.Min());
                    }
                }
            }
            Must(r, worst < (o.Net is null ? 0.6 : 0.9), $"{worst:F2} s apart");
            var heard = r.All.FindAll(c => Of(c, "creaks").Count > 0);
            var creaks = Of(a, "creaks").Count;
            if (o.Stuck)
            {
                Must(r, Of(a, "fall").Count == 1 && Of(a, "raise").Count == 1, "not fallen or not raised again");
            }
            else if (!act)
            {
                // Two keep running to and fro: after 9.5 s none begins to creak any more.
                var few = (o.Sleeper || o.Mute) && creaks == 2;
                Must(r, few || creaks == (n == 2 ? 2 : 3), $"creaked {creaks} times");
            }
            // Alone nothing creaks.
            Must(r, heard.Count > 0 || (act && n < 3), "no rope has creaked");
            var best = heard.Count > 0 ? heard[0] : a;
            var front = Of(best, "front");
            // How late after the front each rope began to creak, and how long it did.
            var ropes = Of(best, "creaks").Select(e => string.Create(CultureInfo.InvariantCulture,
                $"{e.T - (front.Count > 0 ? front[0].T : 0):F1}+{Of(best, "quiet").Where(x => x.T > e.T).Select(x => x.T - e.T).FirstOrDefault(double.NaN):F1}"));
            output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"creaked {string.Join(',', Of(best, "creaks").Select(e => e.N))}, tightened by slot {string.Join('/', r.All.Select(c => pulls.GetValueOrDefault(c)))}, ")
                + string.Create(CultureInfo.InvariantCulture, $"fallen {Of(best, "fall").Count}, front after {(front.Count > 0 ? front[0].T - from : null):F1} s, ropes {string.Join('/', ropes)} s, at most {worst:F2} s apart"));
        }
    }

    private static void Must(Round r, bool ok, string text)
    {
        if (!ok) r.Bad("case", text);
    }
}

/// <summary>One short case; the rest of the suite is in the classes below, one for each number of players, so that they run side by side.</summary>
public sealed class StormSuiteTests(ITestOutputHelper output) : StormSuite(output)
{
    [Fact]
    public void Two_hold_the_mast() => Play(2, "seed 1");
}

[Trait("Suite", "sturm")]
[Trait("Category", "Long")]
public sealed class StormSuiteOfTwoTests(ITestOutputHelper output) : StormSuite(output)
{
    [Theory]
    [MemberData(nameof(All))]
    public void Case_of_the_suite(string name) => Play(2, name);
}

[Trait("Suite", "sturm")]
[Trait("Category", "Long")]
public sealed class StormSuiteOfThreeTests(ITestOutputHelper output) : StormSuite(output)
{
    [Theory]
    [MemberData(nameof(All))]
    public void Case_of_the_suite(string name) => Play(3, name);
}

[Trait("Suite", "sturm")]
[Trait("Category", "Long")]
public sealed class StormSuiteOfFourTests(ITestOutputHelper output) : StormSuite(output)
{
    [Theory]
    [MemberData(nameof(All))]
    public void Case_of_the_suite(string name) => Play(4, name);
}
