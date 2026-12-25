using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json.Nodes;
using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Story;
using Echolot.Core.Story.Missions;
using Xunit.Abstractions;

namespace Echolot.Tests;

/// <summary>The whole story, played by the bot, against goldens/story-&lt;style&gt;-&lt;ending&gt;-&lt;lang&gt;.json.gz, and every stage loaded from its save game.</summary>
[Collection("Language")]
public sealed class StoryFullTests(ITestOutputHelper output) : IDisposable
{
    private static readonly string[] Styles = ["normal", "auto", "ruhig", "eilig"], Endings = ["answer", "listen"];

    public void Dispose() => Loc.Lang = Lang.De;

    /// <summary>
    /// Every event, every call to the display and every save game, in the same tick. The runs of a language go side by side;
    /// all sixteen have to take less than a minute together, so that they can run after every merge.
    /// </summary>
    [Theory]
    [InlineData("de")]
    [InlineData("en")]
    public void Story_Full_MatchesWeb(string lang)
    {
        Loc.Lang = Loc.Parse(lang, Lang.De);
        var clock = Stopwatch.StartNew();
        var cpu = Process.GetCurrentProcess().TotalProcessorTime;
        var reports = SideBySide(Styles.SelectMany(s => Endings.Select(e => (Style: s, Ending: e))), run =>
        {
            var web = Golden.Load($"story-{run.Style}-{run.Ending}-{lang}").Items("runs").Single();
            var bench = new StoryBench();
            string? stopped = null;
            try
            {
                bench.Play(new BotOptions { Style = run.Style, Brave = true, Choice = run.Ending });
            }
            catch (Exception e)
            {
                // The first difference says more than where the bot got stuck because of it.
                stopped = e.Message;
            }
            var equal = string.Join(", ", StoryCompare.Lists("events", web, bench.Events), StoryCompare.Lists("ui", web, bench.UiCalls), StoryCompare.Lists("saves", web, bench.Saves));
            Assert.True(stopped is null, stopped);
            Assert.Equal(web.GetProperty("ticks").GetInt32(), bench.Tick);
            Assert.Empty(bench.Warnings);
            return $"{run.Style} {run.Ending} {lang}: {bench.Tick} ticks, {equal}";
        });
        foreach (var report in reports) output.WriteLine(report);
        output.WriteLine($"{clock.Elapsed.TotalSeconds:F1} s");
        // Computing time per processor: beside other work on the same computer the clock says nothing about the port.
        var busy = (Process.GetCurrentProcess().TotalProcessorTime - cpu).TotalSeconds / Math.Min(Environment.ProcessorCount, Styles.Length * Endings.Length);
        output.WriteLine($"{busy:F1} s of computing on every processor");
        Assert.True(Math.Min(busy, clock.Elapsed.TotalSeconds) < 30, $"Half of the runs took {clock.Elapsed.TotalSeconds:F0} s, {busy:F0} s of computing on every processor");
    }

    /// <summary>What tests/legs.mjs looks for in a log of the browser version: goals one has to walk or fly to without any marker.</summary>
    [Fact]
    public void Bot_FindsAMarkerAtEveryGoal()
    {
        var bench = new StoryBench();
        var log = bench.Play(new BotOptions { Style = "normal", Brave = true }).Log;
        string[] needNone = ["wait", "travel", "still", "choice", "exit", "aim", "quiet", "receiver"];
        var goal = "";
        var found = new Dictionary<string, int>();
        var without = new List<string>();
        foreach (var note in log)
        {
            if (note.Kind == "goal") goal = note.What!;
            if (note.Kind != "marke") continue;
            found[note.What!] = found.GetValueOrDefault(note.What!) + 1;
            if (note.What == "NEIN" && !needNone.Contains(goal.Split('/')[2])) without.Add(goal);
        }
        output.WriteLine(string.Join(", ", found.Select(f => $"{f.Value} {f.Key}")));
        Assert.True(found["ja"] > 40);
        Assert.Empty(without);
    }

    /// <summary>Quits when each stage has just begun and goes on in a new game: the same stage, the same lines, and on to the next stage.</summary>
    [Fact]
    public void Save_EveryStage_Resumes()
    {
        var disk = new MemoryStorage();
        var first = new StoryBench(disk);
        var saves = new Dictionary<string, string>();
        first.G.Events.On<StoryStep>("story", p => saves[$"{p.Step}/{p.Stage}"] = disk.Values[SaveGame.Key]);
        first.Play(new BotOptions { Style = "auto" });
        var stages = MissionList.All.SelectMany(m => m.Stages.Select(s => (Mission: m, Stage: s))).ToList();
        Assert.Equal(stages.Count + 1, saves.Count);

        var reports = SideBySide(Enumerable.Range(0, stages.Count), i =>
        {
            var (mission, stage) = stages[i];
            var name = $"{mission.Id}/{stage.Id}";
            var next = i + 1 < stages.Count ? $"{stages[i + 1].Mission.Id}/{stages[i + 1].Stage.Id}" : "free/";
            var bench = new StoryBench(new MemoryStorage { Values = { [SaveGame.Key] = saves[name] } });
            _ = bench.Story.ContinueGame();
            bench.Play(new BotOptions { Style = "auto", Fresh = false, Until = next == "free/" ? null : next });
            Assert.Empty(bench.Warnings);
            var saved = $"{mission.Id}/{stage.Save ?? stage.Id}";
            Assert.Equal(saved, Stages(bench).First());
            Assert.Equal(next, Stages(bench).Last());
            // What was still being said when the stage began belongs to the stage before.
            var want = Lines(first, saved, next);
            var got = Lines(bench, saved, next);
            Assert.True(got.Count > 0 || want.Count == 0, $"{name}: nothing is said, but {string.Join(" ", want)} before");
            Assert.True(want.TakeLast(got.Count).SequenceEqual(got), $"{name}: before {string.Join(" ", want)}\nafter loading {string.Join(" ", got)}");
            return $"{name}: {string.Join(" ", got)}{(want.Count > got.Count ? "   (before: " + string.Join(" ", want.SkipLast(got.Count)) + ")" : "")}";
        });
        foreach (var report in reports) output.WriteLine(report);
    }

    private static IEnumerable<string> Stages(StoryBench bench) =>
        bench.Events.Where(e => e.Name == "story").Select(e => $"{(string)e.Data!["step"]!}/{(string)e.Data["stage"]!}");

    /// <summary>Lines of the story (no remarks) said from the beginning of one stage to that of another.</summary>
    private static List<string> Lines(StoryBench bench, string from, string to) =>
    [
        .. bench.Events
            .SkipWhile(e => !Is(e, from)).TakeWhile(e => !Is(e, to))
            .Where(e => e.Name == "say").Select(e => (string)e.Data!["id"]!).Where(id => !id.StartsWith("bark_", StringComparison.Ordinal)),
    ];

    private static bool Is(StoryBench.Entry e, string stage) => e.Name == "story" && $"{(string)e.Data!["step"]!}/{(string)e.Data["stage"]!}" == stage;

    /// <summary>Runs the work for all items on as many threads as there are processors and reports every failure, in the order of the items.</summary>
    private static List<string> SideBySide<T>(IEnumerable<T> items, Func<T, string> work)
    {
        var done = new ConcurrentDictionary<int, string>();
        var failed = new ConcurrentDictionary<int, string>();
        Parallel.ForEach(items.Index(), new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, x =>
        {
            try
            {
                done[x.Index] = work(x.Item);
            }
            catch (Exception e)
            {
                failed[x.Index] = $"{x.Item}: {e.Message}";
            }
        });
        Assert.True(failed.IsEmpty, string.Join("\n\n", failed.OrderBy(f => f.Key).Select(f => f.Value)));
        return [.. done.OrderBy(d => d.Key).Select(d => d.Value)];
    }
}
