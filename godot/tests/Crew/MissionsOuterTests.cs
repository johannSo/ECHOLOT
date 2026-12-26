using System.Text;
using System.Text.RegularExpressions;
using Echolot.Core;
using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Core.Story.Coop;
using Echolot.Core.World;

namespace Echolot.Tests.Crew;

/// <summary>
/// Saturn to the way home with a crew (m6 to m10): the stages against the browser version, and whole missions with bots (suite "story"
/// of tests/crewsim.mjs and the choice with the feet). One round takes a few seconds; the whole
/// table of missions together takes longer and is in the category "Long".
/// </summary>
public sealed partial class MissionsOuterTests(Xunit.Abstractions.ITestOutputHelper output) : IDisposable
{
    private static readonly string[] Missions = ["m6", "m7", "m8", "m9", "m10"];

    private readonly TaskQueue _queue = TaskQueue.Current;

    /// <summary>A game leaves its queue on the thread; the next test there would report its errors to it.</summary>
    public void Dispose() => TaskQueue.Current = _queue;

    // ---------- Against the source of the browser version ----------

    private static string Browser(string mission) => File.ReadAllText(Path.Combine(Golden.Root, "src", "story", "crew", mission + ".ts"));

    /// <summary>All parts of the ported mission, for example M7.cs and M7.Storm.cs.</summary>
    private static string Ported(string mission)
    {
        var name = mission.ToUpperInvariant();
        var files = Directory.GetFiles(Path.Combine(Golden.Root, "godot", "core", "Story", "Coop"), name + "*.cs");
        return string.Join("\n", files.Where(f => Path.GetFileName(f).StartsWith(name + ".")).Order(StringComparer.Ordinal).Select(File.ReadAllText));
    }

    [GeneratedRegex(@"^  (?:async )?(\w+)(?:\(c\)|:)", RegexOptions.Multiline)]
    private static partial Regex StagePattern();

    [GeneratedRegex(@"['""](m\d+_\w+)['""]")]
    private static partial Regex IdPattern();

    [Theory]
    [InlineData("m6")]
    [InlineData("m7")]
    [InlineData("m8")]
    [InlineData("m9")]
    [InlineData("m10")]
    public void Stages_in_the_order_of_the_browser(string mission)
    {
        var source = Browser(mission);
        var table = source[source.IndexOf($"export const {mission}: CrewStages", StringComparison.Ordinal)..];
        table = table[..table.IndexOf("\n};", StringComparison.Ordinal)];
        var want = StagePattern().Matches(table).Select(m => $"{mission}/{m.Groups[1].Value}").ToList();
        Assert.NotEmpty(want);
        Assert.Equal(want, CrewStages.All.Keys.Where(k => k.StartsWith(mission + "/")));
        Assert.Equal(CrewStages.Names.Where(k => k.StartsWith(mission + "/")), want);
    }

    /// <summary>Same lines and cues as the browser; what is no cue is a line that exists.</summary>
    [Theory]
    [InlineData("m6")]
    [InlineData("m7")]
    [InlineData("m8")]
    [InlineData("m9")]
    [InlineData("m10")]
    public void Lines_exist(string mission)
    {
        var (browser, ported) = (Browser(mission), Ported(mission));
        var ids = Ids(ported);
        Assert.Equal(Ids(browser), ids);
        var cues = Regex.Matches(browser, @"\.cue\('(\w+)'\)").Select(m => m.Groups[1].Value).ToHashSet();
        Assert.Empty(ids.Except(cues).Except(Lines.Ids));

        static SortedSet<string> Ids(string source) => [.. IdPattern().Matches(source).Select(m => m.Groups[1].Value)];
    }

    /// <summary>The keys go over the network, so they are spelled as in the browser version.</summary>
    [Theory]
    [InlineData("m6")]
    [InlineData("m7")]
    [InlineData("m8")]
    [InlineData("m9")]
    [InlineData("m10")]
    public void Keys_spelled_as_in_the_browser(string mission)
    {
        var port = Ported(mission);
        // Of those with a number at the end only the beginning.
        var keys = KeyPattern().Matches(Browser(mission)).Select(m => $"\"{m.Groups[1].Value}{(m.Groups[2].Success ? "" : "\"")}").Distinct().ToList();
        Assert.DoesNotContain(keys, k => !port.Contains(k));
    }

    [GeneratedRegex(@"\b(?:once|aside|decide|keep|stamp|go|together|each|climb|gather|listen|split|rec|due|settle|claim|claims|unclaim|said)\('(\w+)'( \+)?")]
    private static partial Regex KeyPattern();

    /// <summary>Every text for the player in both languages, letter by letter.</summary>
    [Theory]
    [InlineData("m6")]
    [InlineData("m7")]
    [InlineData("m8")]
    [InlineData("m9")]
    [InlineData("m10")]
    public void Texts_in_both_languages(string mission)
    {
        var want = Texts(Browser(mission), "L(", "${");
        var have = Texts(Ported(mission), "Loc.L(", "{");
        Assert.NotEmpty(want);
        Assert.All(want, t => Assert.True(t.De.Length > 0 && t.En.Length > 0, $"{t}"));
        Assert.Equal(want.Order(), have.Order());
    }

    /// <summary>The pairs of a source; what is put in stands as "{}".</summary>
    private static HashSet<(string De, string En)> Texts(string source, string call, string hole)
    {
        var found = new HashSet<(string, string)>();
        for (var i = source.IndexOf(call, StringComparison.Ordinal); i >= 0; i = source.IndexOf(call, i + 1, StringComparison.Ordinal))
        {
            if (i > 0 && (char.IsLetterOrDigit(source[i - 1]) || source[i - 1] is '.' or '_')) continue;
            var at = i + call.Length;
            if (Literal(source, ref at, hole) is not { } de) continue;
            while (source[at] is ',' or ' ' or '\n' or '\r') at++;
            if (Literal(source, ref at, hole) is { } en) found.Add((de, en));
        }
        return found;
    }

    private static string? Literal(string s, ref int at, string hole)
    {
        while (char.IsWhiteSpace(s[at])) at++;
        var holes = s[at] is '`' or '$';
        if (s[at] == '$') at++;
        var end = s[at];
        if (end is not ('\'' or '"' or '`')) return null;
        var text = new StringBuilder();
        for (at++; s[at] != end; at++)
        {
            if (s[at] == '\\')
            {
                text.Append(s[++at]);
            }
            else if (holes && string.CompareOrdinal(s, at, hole, 0, hole.Length) == 0)
            {
                text.Append("{}");
                var depth = 0;
                for (at += hole.Length - 1; ; at++)
                {
                    if (s[at] == '{') depth++;
                    if (s[at] == '}' && --depth == 0) break;
                }
            }
            else
            {
                text.Append(s[at]);
            }
        }
        at++;
        return text.ToString();
    }

    // ---------- Rounds ----------

    private static IReadOnlyList<Who> People(int n) => [.. CrewTables.Everybody.Take(n)];

    private Round Play(RoundOptions o, Action<Round>? each = null, Action<Round>? judge = null)
    {
        var r = Round.Play(o, each: each, judge: r =>
        {
            Voices(r, o.Choice, o.Choices.Count > 0);
            r.Uncut();
            judge?.Invoke(r);
        });
        output.WriteLine(r.Cause() + r.Report() + string.Join("\n", r.Notes));
        r.AssertClean();
        return r;
    }

    /// <summary>A line about somebody who is not here, twice, or for somebody else (voices() in tests/crewsim.mjs).</summary>
    private static void Voices(Round r, string choice, bool split)
    {
        var there = r.All.Select(c => c.Who).ToHashSet();
        var crew = Lines.OfCrew.Select(l => l.Id).ToHashSet();
        string[] other = choice == "answer" ? ["m10_b"] : ["m10_a", "m9_a1"];
        // A crew that disagrees may end otherwise than the wish of the first.
        var once = Lines.OfCrew.Select(l => l.For).OfType<string>().Distinct().Where(id => (split || !other.Contains(id)) && id != "m8_06").ToList();
        string[] shared = ["m8_r2", "m8_k2", "m8_s2", "m8_05"];
        foreach (var c in r.All)
        {
            var p = c.Describe();
            if (c.Who != Who.Mika && !c.Crew.Book.Shared.Contains("m8_05") && c.G.Get<Logbook>("log")!.Has("pers_johanna_brief"))
                r.Bad("lines", $"{p} has Johanna's letter in the logbook, Mika has kept it");
            foreach (var s in c.Watch.Spoken)
            {
                var about = crew.Contains(s.Id) ? PersonOf(s.Id) : null;
                if (about is not null && !there.Contains(about)) r.Bad("lines", $"{p} hears {s.Id}, {about} is not on board");
                if (about is not null && Watch.Private.Contains(s.Id) && c.Who != about && !shared.Contains(s.Id)) r.Bad("lines", $"{p} hears the personal line {s.Id}");
                if (s.Base is "m8_04" or "m8_06" && c.Who != Who.Mika) r.Bad("lines", $"{p} hears {s.Id}, that is only for Mika");
                // An own calculation, not Radio.Pick: that is what shall be checked.
                var want = Lines.OfCrew.FirstOrDefault(l => l.For == s.Base && (l.To is null || l.To == c.Who) && l.Not != c.Who)
                    ?? Lines.FindCrew(s.Base) ?? Lines.Find(s.Base);
                var text = c.Player.Lang == Lang.En ? want?.Text.En : want?.Text.De;
                if (s.Text is null) r.Bad("lines", $"{p}: event say without text ({s.Id})");
                else if (want is not null && s.Text != text) r.Bad("lines", $"{p}: {s.Id} in the wrong wording");
            }
            foreach (var id in once) if (c.Watch.Spoken.Count(s => s.Base == id) is > 1 and var n) r.Bad("lines", $"{p}: {id} {n} times");
        }
    }

    [GeneratedRegex(@"_([rks])\d?$")]
    private static partial Regex PersonPattern();

    private static Who? PersonOf(string id) => PersonPattern().Match(id).Groups[1].Value switch
    {
        "r" => Who.Robin,
        "k" => Who.Kim,
        "s" => Who.Sascha,
        _ => null,
    };

    /// <summary>Records what the host has decided for these keys, as each one sees it.</summary>
    private sealed class Decided(params string[] keys)
    {
        private readonly Dictionary<string, Dictionary<int, string>> _got = [];

        public void Look(Round r)
        {
            foreach (var c in r.Here)
            {
                foreach (var key in keys)
                {
                    if (c.Crew.Rec(key) is not { } rec) continue;
                    if (!_got.TryGetValue(key, out var by)) _got[key] = by = [];
                    by[c.I] = string.Join(' ', rec.V.Select(v => v.ToString("R", System.Globalization.CultureInfo.InvariantCulture)));
                }
            }
        }

        public void Judge(Round r)
        {
            foreach (var key in keys)
            {
                var values = _got.GetValueOrDefault(key)?.Values.ToList() ?? [];
                if (values.Count != r.O.Crew.Count) r.Bad("key", $"{key} came up for {values.Count} of {r.O.Crew.Count}");
                if (values.Distinct().Count() > 1) r.Bad("key", $"{key} differs: {string.Join(" | ", values)}");
            }
        }
    }

    // One short round per mission that runs with every build.

    [Theory]
    [InlineData("m6/zurueck", "m7", 3)]
    [InlineData("m7/mast", "m7/nachricht", 3)]
    [InlineData("m7/nachricht", "m8", 2)]
    [InlineData("m8/horchen", "m8/brief", 4)]
    [InlineData("m9/neptun", "m9/landung", 3)]
    [InlineData("m10/aufbruch", "m10/erde", 3)]
    public void Stage_with_a_crew(string from, string until, int n) =>
        Play(new RoundOptions { Seed = 61, From = from, Until = until, Crew = People(n) });

    [Theory]
    [Trait("Category", "Long")]
    [InlineData("m6", "m7", 2)]
    [InlineData("m6", "m7", 3)]
    [InlineData("m6", "m7", 4)]
    [InlineData("m7", "m8", 2)]
    [InlineData("m7", "m8", 3)]
    [InlineData("m7", "m8", 4)]
    [InlineData("m8", "m9", 2)]
    [InlineData("m8", "m9", 3)]
    [InlineData("m8", "m9", 4)]
    public void Mission_with_a_crew(string from, string until, int n) =>
        Play(new RoundOptions { Seed = 62 + (uint)n, From = from, Until = until, Crew = People(n) });

    [Theory]
    [Trait("Category", "Long")]
    [InlineData("answer", 2)]
    [InlineData("answer", 3)]
    [InlineData("answer", 4)]
    [InlineData("listen", 2)]
    [InlineData("listen", 3)]
    [InlineData("listen", 4)]
    public void Triton_with_a_crew(string choice, int n)
    {
        var r = Play(new RoundOptions { Seed = 70 + (uint)n, From = "m9", Until = "m10", Crew = People(n), Choice = choice });
        Assert.All(r.Here, c => Assert.Equal(choice, c.Story.Flags["branch"].Text()));
    }

    [Theory]
    [Trait("Category", "Long")]
    [InlineData("answer", 2)]
    [InlineData("answer", 3)]
    [InlineData("answer", 4)]
    [InlineData("listen", 2)]
    [InlineData("listen", 3)]
    [InlineData("listen", 4)]
    public void Way_home_with_a_crew(string choice, int n)
    {
        var r = Play(new RoundOptions { Seed = 80 + (uint)n, From = "m10", Crew = People(n), Choice = choice });
        Assert.Equal("free/", r.Stage);
        var (own, other) = choice == "answer" ? ("m10_a", "m10_b") : ("m10_b", "m10_a");
        Assert.All(r.Here, c => Assert.True(c.Story.Done));
        Assert.All(r.Here, c => Assert.Contains(c.Watch.Spoken, s => s.Base == own));
        Assert.All(r.Here, c => Assert.DoesNotContain(c.Watch.Spoken, s => s.Base == other));
    }

    /// <summary>Everybody is given the same numbers by the host.</summary>
    [Theory]
    [InlineData("m6/fontaene", "m6/spalte", "probe")]
    [InlineData("m8/anflug", "m8/brief", "ringe")]
    [InlineData("m9/eis", "m9/wahl", "eis_klopf_0")]
    public void Key_is_decided_the_same_for_all(string from, string until, string key)
    {
        var decided = new Decided(key);
        Play(new RoundOptions { Seed = 91, From = from, Until = until, Limit = 400, Crew = People(3) }, decided.Look, decided.Judge);
    }

    // ---------- Somebody drops out ----------

    /// <summary>
    /// 15 s into every stage somebody is gone without a word, in turn the host and a passenger, and comes back 25 s later with the old key
    /// (as the suite "trouble" of tests/crewsim.mjs does).
    /// </summary>
    [Theory]
    [Trait("Category", "Long")]
    [InlineData("m6")]
    [InlineData("m7")]
    [InlineData("m8")]
    [InlineData("m9")]
    [InlineData("m10")]
    public void Somebody_gone_in_every_stage(string mission)
    {
        var gone = new List<string>();
        Disturbed(mission, 200, (r, stage) => r.Plan.Add((r.T + 15, () =>
        {
            var who = gone.Count % 2 == 0 ? r.Host : r.Here.Find(c => !c.Crew.Host && !c.Crew.Pilot);
            if (who is null || r.Here.Count < 3) return;
            gone.Add(stage);
            r.Drop(who, Going.Silent);
            r.Back(who, 25);
        })));
        output.WriteLine("Somebody gone in " + string.Join(", ", gone));
        Assert.True(gone.Count >= 2, $"Only {gone.Count} disturbances");
    }

    /// <summary>In the second stage the pilot leaves for good; the two others get on without them.</summary>
    [Theory]
    [Trait("Category", "Long")]
    [InlineData("m6")]
    [InlineData("m7")]
    [InlineData("m8")]
    [InlineData("m9")]
    [InlineData("m10")]
    public void Pilot_leaves_for_good(string mission)
    {
        var stages = 0;
        var r = Disturbed(mission, 300, (r, _) =>
        {
            if (++stages == 2) r.Plan.Add((r.T + 12, () => r.Drop(r.Pilot ?? r.Here[^1])));
        });
        Assert.Equal(2, r.Here.Count);
    }

    /// <summary>A mission with three players to its end, with something to go wrong whenever a stage of it begins.</summary>
    private Round Disturbed(string mission, uint seed, Action<Round, string> begins)
    {
        var no = Array.IndexOf(Missions, mission);
        var next = no + 1 < Missions.Length ? Missions[no + 1] : null;
        var r = Round.Play(new RoundOptions { Seed = seed + (uint)no, From = mission, Until = next, Crew = People(3) }, r =>
        {
            r.Trouble = true;
            r.OnStage = (stage, _) =>
            {
                if (stage.StartsWith(mission + "/", StringComparison.Ordinal)) begins(r, stage);
            };
        });
        output.WriteLine(r.Cause() + r.Report() + string.Join("\n", r.Notes));
        r.AssertClean();
        Assert.StartsWith((next ?? "free") + "/", r.Stage);
        return r;
    }

    // ---------- The choice with the feet (CREW.md section 9) ----------

    private void Choose(string from, string[] choices, Style[] styles, string end, string? says)
    {
        Play(new RoundOptions { Seed = 1, From = from, Until = "m10/aufbruch", Crew = People(3), Choices = choices, Style = styles }, judge: r =>
        {
            foreach (var c in r.Here)
            {
                if (c.Story.Flags["branch"].Text() is var branch && branch != end) r.Bad("choice", $"{c.Describe()}: {branch} instead of {end}");
                foreach (var line in new[] { "m9_c1", "m9_c2" })
                {
                    if (c.Story.Radio.Heard.Contains(line) != (line == says)) r.Bad("choice", $"{c.Describe()}: {line} heard: {line != says}");
                }
                for (var i = 0; i < 3; i++)
                {
                    // Whoever does not play for themselves has not chosen anything.
                    var want = styles[Math.Min(i, styles.Length - 1)] == Style.Normal ? choices[i] : null;
                    var hand = c.Crew.Book.Hands.GetValueOrDefault((Who)i);
                    if (hand != want) r.Bad("choice", $"{c.Describe()}: hand of {(Who)i} is {hand ?? "-"} instead of {want ?? "-"}");
                }
            }
        });
    }

    [Fact]
    public void Choice_everybody_wants_the_same() => Choose("m9/wahl", ["listen", "listen", "listen"], [Style.Normal], "listen", "m9_c1");

    [Fact]
    public void Choice_disagreeing_and_Mika_decides() => Choose("m9/wahl", ["listen", "answer", "answer"], [Style.Normal], "listen", "m9_c2");

    [Fact]
    public void Choice_somebody_else_decides_while_Mika_sleeps() =>
        Choose("m9/wahl", ["answer", "listen", "answer"], [Style.Faul, Style.Normal, Style.Normal], "listen", "m9_c2");

    [Fact]
    public void Choice_somebody_else_decides_if_Mika_only_watches() =>
        Choose("m9/wahl", ["answer", "listen", "answer"], [Style.Stumm, Style.Normal, Style.Normal], "listen", "m9_c2");

    [Fact]
    public void Choice_who_touches_nothing_does_not_count() =>
        Choose("m9/wahl", ["answer", "answer", "answer"], [Style.Normal, Style.Normal, Style.Faul], "answer", "m9_c1");

    [Fact]
    public void Choice_the_third_decides_if_nobody_else_does() =>
        Choose("m9/landung", ["answer", "answer", "listen"], [Style.Stumm, Style.Wanderer, Style.Normal], "listen", null);
}
