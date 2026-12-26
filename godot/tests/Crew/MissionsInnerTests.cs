using System.Text.RegularExpressions;
using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Story;
using Echolot.Core.Story.Coop;
using Echolot.Core.Story.Missions;
using Xunit.Abstractions;

namespace Echolot.Tests.Crew;

/// <summary>
/// The missions m0 to m5 with several players: their stages, texts and lines against the sources of the browser version, and rounds of
/// bots that play them (tests/crewsim.mjs, suite story, cut into missions).
/// </summary>
public sealed partial class MissionsInnerTests(ITestOutputHelper output) : IDisposable
{
    private readonly TaskQueue _queue = TaskQueue.Current;

    public void Dispose() => TaskQueue.Current = _queue;

    public static TheoryData<string> Missions => ["m0", "m1", "m2", "m3", "m4", "m5"];

    private static string Original(string mission) => File.ReadAllText(Path.Combine(Golden.Root, "src", "story", "crew", mission + ".ts"));

    /// <summary>The port, all partial files, without line breaks inside a call.</summary>
    private static string Port(string mission)
    {
        var folder = Path.Combine(Golden.Root, "godot", "core", "Story", "Coop");
        var name = mission.ToUpperInvariant();
        var files = Directory.GetFiles(folder, name + "*.cs").Where(f => Path.GetFileName(f).Split('.')[0] == name).Order();
        return Breaks().Replace(string.Join("\n", files.Select(File.ReadAllText)), " ");
    }

    // ---------- Against the sources ----------

    [Theory]
    [MemberData(nameof(Missions))]
    public void Stages_InTheOrderOfTheBrowser(string mission)
    {
        var wanted = StageName().Matches(Original(mission)).Select(m => $"{mission}/{m.Groups[1].Value}").ToList();
        Assert.Equal(MissionList.All.Single(m => m.Id == mission).Stages.Select(s => $"{mission}/{s.Id}"), wanted);
        Assert.Equal(wanted, CrewStages.All.Keys.Where(k => k.StartsWith(mission + "/")));
    }

    [Theory]
    [MemberData(nameof(Missions))]
    public void Lines_TheSameAndAllThere(string mission)
    {
        var port = LineIds(Port(mission));
        Assert.Equal(LineIds(Original(mission)), port);
        Assert.NotEmpty(port);
        // Cues of the music are called alike.
        Assert.Empty(port.Except(Lines.Ids).Except(CueName().Matches(Original(mission)).Select(m => m.Groups[1].Value)));
    }

    /// <summary>Every text of the browser version stands in the port, character by character, in both languages.</summary>
    [Theory]
    [MemberData(nameof(Missions))]
    public void Texts_TheSameInBothLanguages(string mission)
    {
        var port = Port(mission);
        var pairs = Pair().Matches(Original(mission));
        Assert.True(pairs.Count > 10, $"{pairs.Count} texts found");
        var missing = new List<string>();
        foreach (Match pair in pairs)
        {
            string de = Pattern(pair.Groups["de"].Value), en = Pattern(pair.Groups["en"].Value);
            Assert.True(de.Length > 0 && en.Length > 0, pair.Value);
            if (!Regex.IsMatch(port, $"Loc\\.L\\(\\$?\"{de}\", \\$?\"{en}\"\\)")) missing.Add(pair.Value);
        }
        Assert.True(missing.Count == 0, string.Join("\n", missing));
    }

    /// <summary>The keys go over the network and into the comparison of the states.</summary>
    [Theory]
    [MemberData(nameof(Missions))]
    public void Keys_SpelledAsInTheBrowser(string mission)
    {
        var port = Port(mission);
        // Those with a number at the end: only the beginning.
        var keys = KeyName().Matches(Original(mission)).Select(m => $"\"{m.Groups[1].Value}{(m.Groups[2].Success ? "" : "\"")}").Distinct().ToList();
        Assert.DoesNotContain(keys, k => !port.Contains(k));
    }

    private static List<string> LineIds(string source) => [.. LineId().Matches(source).Select(m => m.Groups[1].Value).Distinct().Order(StringComparer.Ordinal)];

    /// <summary>A literal of the original with its quotes, as a pattern for the literal in C#.</summary>
    private static string Pattern(string literal)
    {
        var inner = literal[1..^1];
        var parts = literal[0] == '`' ? Hole().Split(inner) : [inner];
        return string.Join("\\{[^{}]*(?:\\{[^{}]*\\}[^{}]*)*\\}", parts.Select(p => Regex.Escape(p.Replace("\\'", "'").Replace("\"", "\\\""))));
    }

    [GeneratedRegex(@"\s*\n\s*")] private static partial Regex Breaks();
    [GeneratedRegex(@"^ {2}async (\w+)\(c\)", RegexOptions.Multiline)] private static partial Regex StageName();
    [GeneratedRegex(@"['""](m\d_\w+)['""]")] private static partial Regex LineId();
    [GeneratedRegex(@"\bcue\('(\w+)'\)")] private static partial Regex CueName();
    [GeneratedRegex(@"\bL\((?<de>'(?:[^'\\]|\\.)*'|""[^""]*""|`(?:[^`$]|\$\{[^{}`']*\})*`), (?<en>'(?:[^'\\]|\\.)*'|""[^""]*""|`(?:[^`$]|\$\{[^{}`']*\})*`)\)")]
    private static partial Regex Pair();
    [GeneratedRegex(@"\$\{[^{}`']*\}")] private static partial Regex Hole();
    [GeneratedRegex(@"\b(?:once|aside|decide|keep|stamp|go|together|each|climb|gather|listen|rec|due|settle|claim)\('(\w+)'( \+)?")] private static partial Regex KeyName();

    // ---------- Rounds ----------

    /// <summary>One stage or two of each mission, so that every run of the tests plays all of them for a moment.</summary>
    [Theory]
    [InlineData(null, "m0/kurs", 3)]
    [InlineData("m1/station", "m1/signal", 3)]
    [InlineData("m2/wolken", "m2/probe", 3)]
    [InlineData("m3/hoehle", "m3/schuerfer", 3)]
    [InlineData("m4/wolken", "m4/schweber", 3)]
    [InlineData("m5/kapsel", "m5/wasser", 3)]
    public void Stage_WithThree(string? from, string until, int n) => Play(from, until, n, 51);

    [Theory]
    [Trait("Suite", "missions")]
    [Trait("Category", "Long")]
    [MemberData(nameof(Whole))]
    public void Mission_ToTheNext(string mission, int n)
    {
        var no = mission[1] - '0';
        Play(no == 0 ? null : mission, $"m{no + 1}", n, (uint)(60 + 10 * no + n));
    }

    /// <summary>
    /// 15 s into every stage somebody is gone without a word, in turn the host and a passenger, and comes back 25 s later with the old key
    /// (as the suite "trouble" of tests/crewsim.mjs does).
    /// </summary>
    [Theory]
    [Trait("Suite", "missions")]
    [Trait("Category", "Long")]
    [InlineData("m0")]
    [InlineData("m1")]
    [InlineData("m2")]
    [InlineData("m3")]
    [InlineData("m4")]
    [InlineData("m5")]
    public void Mission_WithSomebodyGoneInEveryStage(string mission)
    {
        var gone = new List<string>();
        var r = Disturbed(mission, 200, (r, stage) => r.Plan.Add((r.T + 15, () =>
        {
            var who = gone.Count % 2 == 0 ? r.Host : r.Here.Find(c => !c.Crew.Host && !c.Crew.Pilot);
            if (who is null || r.Here.Count < 3) return;
            gone.Add(stage);
            r.Drop(who, Going.Silent);
            r.Back(who, 25);
        })));
        Assert.True(gone.Count >= 2, $"Only {gone.Count} disturbances");
        output.WriteLine("Somebody gone in " + string.Join(", ", gone));
    }

    /// <summary>In the second stage the pilot leaves for good; the two others get on without them.</summary>
    [Theory]
    [Trait("Suite", "missions")]
    [Trait("Category", "Long")]
    [InlineData("m0")]
    [InlineData("m1")]
    [InlineData("m2")]
    [InlineData("m3")]
    [InlineData("m4")]
    [InlineData("m5")]
    public void Mission_AfterThePilotHasLeft(string mission)
    {
        var stages = 0;
        var r = Disturbed(mission, 300, (r, _) =>
        {
            if (++stages == 2) r.Plan.Add((r.T + 12, () => r.Drop(r.Pilot ?? r.Here[^1])));
        });
        Assert.Equal(2, r.Here.Count);
    }

    /// <summary>A mission with three players to the next one, with something to go wrong whenever a stage of it begins.</summary>
    private Round Disturbed(string mission, uint seed, Action<Round, string> begins)
    {
        var no = mission[1] - '0';
        var r = Round.Play(new RoundOptions { Seed = seed + (uint)no, From = no == 0 ? null : mission, Until = $"m{no + 1}", Crew = [.. CrewTables.Everybody.Take(3)] }, r =>
        {
            r.Trouble = true;
            r.OnStage = (stage, _) =>
            {
                if (stage.StartsWith(mission + "/", StringComparison.Ordinal)) begins(r, stage);
            };
        });
        output.WriteLine(r.Cause() + string.Join("\n", r.Notes));
        r.AssertClean();
        Assert.StartsWith($"m{no + 1}/", r.Stage);
        return r;
    }

    public static TheoryData<string, int> Whole
    {
        get
        {
            var data = new TheoryData<string, int>();
            for (var m = 0; m < 6; m++) foreach (var n in new[] { 3, 2, 4 }) data.Add($"m{m}", n);
            return data;
        }
    }

    private void Play(string? from, string until, int n, uint seed)
    {
        var r = Round.Play(new RoundOptions { Seed = seed, From = from, Until = until, Crew = [.. CrewTables.Everybody.Take(n)] });
        if (r.Fail.Count == 0)
        {
            Heard(r);
            r.Uncut();
        }
        // How long each stage took, to compare with a run of the browser version.
        output.WriteLine(string.Join("   ", r.Path.Select((p, i) => FormattableString.Invariant($"{p.Stage} {(i + 1 < r.Path.Count ? r.Path[i + 1].T : r.T) - p.T:F0} s"))));
        foreach (var c in r.All)
        {
            output.WriteLine($"{c.Describe()} hears " + string.Join("   ", c.Watch.Spoken.Select(x => FormattableString.Invariant($"{x.T:F0} {x.Id}"))));
            foreach (var x in c.G.Get<Machines>("machines")!.List) output.WriteLine($"  machine {x.Id}: {x.Hits} hits, {(x.Off ? "off" : "running")}");
        }
        output.WriteLine(r.Cause() + r.Report() + string.Join("\n", r.Notes));
        r.AssertClean();
        Assert.StartsWith(until, r.Stage);
        Assert.Equal(n, r.Here.Count);
    }

    /// <summary>voices(): everybody hears the version meant for them, nothing private of somebody else, and nothing twice.</summary>
    private static void Heard(Round r)
    {
        foreach (var c in r.All)
        {
            var me = c.Who!.Value;
            foreach (var s in c.Watch.Spoken)
            {
                var want = Lines.OfCrew.FirstOrDefault(l => l.For == s.Base && (l.To is null || l.To == me) && l.Not != me)
                    ?? Lines.OfCrew.FirstOrDefault(l => l.Id == s.Base) ?? Lines.All.FirstOrDefault(l => l.Id == s.Base);
                var text = c.Player.Lang == Core.Lang.En ? want?.Text.En : want?.Text.De;
                if (want is not null && s.Text != text) r.Bad("lines", $"{c.Describe()}: {s.Id} in the wrong words: {s.Text}");
                if (Person(s.Id) is not { } who) continue;
                if (!r.All.Exists(x => x.Who == who)) r.Bad("lines", $"{c.Describe()} hears {s.Id}, {who} is not aboard");
                if (Watch.Private.Contains(s.Id) && who != me) r.Bad("lines", $"{c.Describe()} hears the personal line {s.Id}");
            }
            foreach (var twice in c.Watch.Spoken.Where(s => Lines.OfCrew.Any(l => l.For == s.Base)).GroupBy(s => s.Base).Where(g => g.Count() > 1))
                r.Bad("lines", $"{c.Describe()}: {twice.Key} {twice.Count()} times");
        }

        static Who? Person(string id) => PersonOf().Match(id) is { Success: true } m && Lines.FindCrew(id) is not null
            ? m.Groups[1].Value switch { "r" => Who.Robin, "k" => Who.Kim, _ => Who.Sascha }
            : null;
    }

    [GeneratedRegex(@"_([rks])\d?$")] private static partial Regex PersonOf();
}
