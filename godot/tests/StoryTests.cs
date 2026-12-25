using System.Text.Json;
using System.Text.Json.Nodes;
using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Core.Story.Missions;
using Echolot.Core.World;
using Xunit.Abstractions;

namespace Echolot.Tests;

/// <summary>Story, radio, logbook, m0 and m1 against goldens/story-m0-m1.json.gz.</summary>
[Collection("Language")]
public sealed class StoryTests(ITestOutputHelper output) : IDisposable
{
    private static readonly Lazy<JsonElement> Reference = new(() => Golden.Load("story-m0-m1"));

    public void Dispose() => Loc.Lang = Lang.De;

    private static JsonElement RunOf(string style, string lang, bool brave) => Reference.Value.Items("runs").Single(r =>
    {
        var o = r.GetProperty("options");
        return o.S("style") == style && o.S("lang") == lang && o.GetProperty("brave").GetBoolean() == brave;
    });

    /// <summary>Places that the systems of phase C find; taken from the reference run.</summary>
    private static StoryBench.FakeWorld WorldOf(JsonElement run)
    {
        var spot = run.Items("events").First(e => e[1].GetString() == "post")[2].V("pos");
        var record = JsonObject.Create(run.Items("saves").First(s => s[2].GetProperty("flags").TryGetProperty("machines", out _))[2].GetProperty("flags").GetProperty("machines").GetProperty("moon"))!;
        var dir = MathX.LatLonToDir((double)record["lat"]!, (double)record["lon"]!);
        var r = Bodies.Get("moon").R;
        var height = 40 * Math.Sin(dir.X * r / 9000) * Math.Cos(dir.Z * r / 7000) + 1.2 * Math.Sin(dir.X * r / 60);
        return new StoryBench.FakeWorld(spot, dir * (r + height), record);
    }

    private static readonly StoryBench.FakeWorld AnyWorld = WorldOf(RunOf("normal", "de", false));

    // ---------- The whole run ----------

    [Theory]
    [InlineData("normal", "de", false)]
    [InlineData("normal", "en", false)]
    [InlineData("auto", "de", false)]
    [InlineData("auto", "en", false)]
    [InlineData("auto", "de", true)]
    [InlineData("auto", "en", true)]
    public void Story_M0M1_MatchesWeb(string style, string lang, bool brave)
    {
        Loc.Lang = Loc.Parse(lang, Lang.De);
        var run = RunOf(style, lang, brave);
        var bench = new StoryBench(world: WorldOf(run));
        bench.Play(new BotOptions { Style = style, Brave = brave, Until = "m2" });
        Compare("events", run, bench.Events);
        Compare("ui", run, bench.UiCalls);
        Compare("saves", run, bench.Saves);
        Assert.Equal(run.GetProperty("ticks").GetInt32(), bench.Tick);
        Assert.Empty(bench.Warnings);
    }

    /// <summary>
    /// The other two styles exist only as runs through the whole story: compared up to the stage in which the bot needs a
    /// system of phase C (ruhig fights the prospector on the Moon in those runs).
    /// </summary>
    [Theory]
    [InlineData("eilig", "de", "m2/anflug")]
    [InlineData("eilig", "en", "m2/anflug")]
    [InlineData("ruhig", "de", "m1/bericht")]
    [InlineData("ruhig", "en", "m1/bericht")]
    public void Story_OtherStyles_MatchWeb(string style, string lang, string until)
    {
        Loc.Lang = Loc.Parse(lang, Lang.De);
        var run = Golden.Load($"story-{style}-answer-{lang}").Items("runs").Single();
        var stage = until.Split('/');
        var last = run.Items("events").First(e => e[1].GetString() == "story" && e[2].S("step") == stage[0] && e[2].S("stage") == stage[1])[0].GetInt32();
        var bench = new StoryBench(world: WorldOf(run));
        bench.Play(new BotOptions { Style = style, Brave = true, Until = until });
        Compare("events", run, bench.Events, last);
        Compare("ui", run, bench.UiCalls, last);
        Compare("saves", run, bench.Saves, last);
        Assert.Empty(bench.Warnings);
    }

    /// <summary>Same entries in the same order, in the same tick, numbers within 1e-6 (positions 1 cm).</summary>
    private void Compare(string list, JsonElement run, List<StoryBench.Entry> actual, int last = int.MaxValue)
    {
        var expected = run.Items(list).Where(e => e[0].GetInt32() <= last).ToList();
        for (var i = 0; i < Math.Max(expected.Count, actual.Count); i++)
        {
            var want = i < expected.Count ? expected[i].ToString() : "nothing";
            var got = i < actual.Count ? $"[{actual[i].Tick},\"{actual[i].Name}\",{actual[i].Data?.ToJsonString()}]" : "nothing";
            var why = i >= expected.Count || i >= actual.Count ? "missing" : Difference(expected[i], actual[i]);
            Assert.True(why is null, $"{list}[{i}] {why}\nweb  {want}\nport {got}");
        }
        output.WriteLine($"{list}: {expected.Count} equal");
    }

    private static string? Difference(JsonElement want, StoryBench.Entry got)
    {
        if (want[0].GetInt32() != got.Tick) return "tick";
        if (want[1].GetString() != got.Name) return "name";
        return Difference(want[2], got.Data, "");
    }

    private static string? Difference(JsonElement want, JsonNode? got, string path)
    {
        switch (want.ValueKind)
        {
            case JsonValueKind.Null:
                return got is null ? null : $"{path} is not null";
            case JsonValueKind.Number:
                if (got is not JsonValue || got.GetValueKind() != JsonValueKind.Number) return $"{path} is no number";
                double a = want.GetDouble(), b = got.GetValue<double>();
                return Math.Abs(a - b) <= (Math.Abs(a) > 1e3 ? 0.01 : 1e-6) ? null : $"{path} differs by {b - a}";
            case JsonValueKind.Array:
                // A call without its last arguments has their defaults.
                if (got is not JsonArray list || list.Count < want.GetArrayLength()) return $"{path} has another length";
                return want.EnumerateArray().Select((x, i) => Difference(x, list[i], $"{path}[{i}]")).FirstOrDefault(x => x is not null);
            case JsonValueKind.Object:
                if (got is not JsonObject o) return $"{path} is no object";
                var known = want.EnumerateObject().Where(p => p.Value.ValueKind != JsonValueKind.Null).ToDictionary(p => p.Name, p => p.Value);
                if (o.FirstOrDefault(p => !known.ContainsKey(p.Key)) is { Key: { } extra }) return $"{path}.{extra} is new";
                return known.Select(p => o[p.Key] is { } x ? Difference(p.Value, x, $"{path}.{p.Key}") : $"{path}.{p.Key} is missing").FirstOrDefault(x => x is not null);
            default:
                return want.ToString() == (got is JsonValue v && v.TryGetValue(out string? s) ? s : got?.ToString() is "true" ? "True" : got?.ToString() is "false" ? "False" : null)
                    ? null : $"{path} differs";
        }
    }

    // ---------- Giving up, saving, loading ----------

    /// <summary>Every stage of m0 and m1 with the first line LOT or Falk says in it when the game goes on there.</summary>
    public static readonly TheoryData<string, string, string> Stages = new()
    {
        { "m0", "boot", "m0_01" }, { "m0", "lage", "m0_05" }, { "m0", "schub", "m0_06" }, { "m0", "kurs", "m0_07" },
        // On board again, the way back past the prospector is over: the report comes next.
        { "m1", "anflug", "m1_01" }, { "m1", "station", "m1_05" }, { "m1", "signal", "m1_07" }, { "m1", "bericht", "m1_10" },
    };

    [Fact]
    public void Stages_AreThoseOfTheTable() =>
        Assert.Equal(MissionList.All.Take(2).SelectMany(m => m.Stages.Select(s => $"{m.Id}/{s.Id}")), Stages.Select(r => $"{r[0]}/{r[1]}"));

    /// <summary>Save games as they lie on the disk when each stage begins, from one run of the bot.</summary>
    private static readonly Lazy<Dictionary<string, string>> SavesAtStages = new(() =>
    {
        var saves = new Dictionary<string, string>();
        var storage = new MemoryStorage();
        var bench = new StoryBench(storage, AnyWorld);
        bench.G.Events.On<StoryStep>("story", p => saves.TryAdd($"{p.Step}/{p.Stage}", storage.Values[SaveGame.Key]));
        bench.Play(new BotOptions { Style = "auto", Until = "m2" });
        return saves;
    });

    private static MemoryStorage Disk(string save) => new() { Values = { [SaveGame.Key] = save } };

    [Theory]
    [MemberData(nameof(Stages))]
    public void Save_ResumesAtStage(string mission, string stage, string line)
    {
        var storage = Disk(SavesAtStages.Value[$"{mission}/{stage}"]);
        var saved = JsonNode.Parse(storage.Values[SaveGame.Key])!;
        var bench = new StoryBench(storage, AnyWorld);
        Assert.Equal((mission, false), (bench.Story.HasSave()!.Step, bench.Story.HasSave()!.Done));
        _ = bench.Story.ContinueGame();
        Assert.True(bench.RunUntil(() => bench.Events.Any(e => e.Name == "story"), 30));
        var first = bench.Events.First(e => e.Name == "story").Data!;
        Assert.Equal((mission, stage), ((string)first["step"]!, (string)first["stage"]!));
        Assert.Equal(((JsonArray)saved["log"]!).Count, bench.G.Get<Logbook>("log")!.Count);
        Assert.Equal(((JsonArray)saved["heard"]!).Count, bench.Story.Radio.Heard.Count);

        // And from there to the end of m1, with the bot.
        bench.Play(new BotOptions { Style = "auto", Fresh = false, Until = "m2" });
        Assert.Equal(line, bench.Events.Where(e => e.Name == "say").Select(e => (string)e.Data!["id"]!).First(id => !id.StartsWith("bark_", StringComparison.Ordinal)));
        Assert.Equal(1, bench.Events.Count(e => e.Name == "story" && (string)e.Data!["stage"]! == "bericht"));
        Assert.Empty(bench.Warnings);
    }

    [Theory]
    [MemberData(nameof(Stages))]
    public void Stage_Cancel_StopsAllWaits(string mission, string stage, string line)
    {
        var bench = new StoryBench(Disk(SavesAtStages.Value[$"{mission}/{stage}"]), AnyWorld);
        _ = bench.Story.ContinueGame();
        Assert.True(bench.RunUntil(() => bench.Story.Radio.Heard.Contains(line) && bench.Story.Stage?.Id == stage, 300) || mission == "m1");
        // In the middle of the stage, at different moments.
        foreach (var seconds in new[] { 0, 0.1, 3 })
        {
            _ = bench.Story.Go(mission, stage);
            bench.RunUntil(() => false, seconds);
            _ = bench.Story.Go("free");
            bench.G.Tasks.Run();
            var from = bench.Events.Count;
            bench.RunUntil(() => false, 60);
            Assert.Equal("free", bench.Story.Step);
            // Nothing of the old stage speaks, sets goals or saves its progress any more.
            Assert.DoesNotContain(bench.Events.Skip(from), e => e.Name is "story" or "story:goal" or "objective" or "log");
            Assert.DoesNotContain(bench.Events.Skip(from), e => e.Name == "say" && !((string)e.Data!["id"]!).StartsWith("bark_", StringComparison.Ordinal));
            Assert.Empty(bench.Ui.Markers);
            Assert.DoesNotContain("mission", bench.Ui.Prompts.Keys);
            Assert.False(bench.G.Get<Interact>("interact")!.Has("boot"));
            Assert.False(bench.G.Get<Flight>("flight")!.Locked);
            Assert.Empty(bench.Story.Props);
            Assert.Null(bench.G.Get<Receiver>("receiver")!.Source);
        }
        Assert.Empty(bench.Story.Errors);
        Assert.Empty(bench.Warnings);
    }

    [Fact]
    public void Cancel_BreaksEveryKindOfWait()
    {
        var bench = new StoryBench();
        _ = bench.Story.Go("m0", "lage");
        var c = new Ctx(bench.Story, bench.Story.Token);
        GameTask[] waits =
        [
            c.Until(() => false), c.Delay(1e9), c.Event("nie"), c.Ext(GameTask.Never), c.Hold(() => false, 1, "x"), c.Say("m0_02"), c.Spoken(),
            c.Travel("mars"), c.Press("taste", "x"), c.Cine(null, async () => await c.Delay(1e9)),
        ];
        bench.RunUntil(() => false, 1);
        Assert.All(waits, w => Assert.False(w.IsDone));
        _ = bench.Story.Go("free");
        bench.G.Tasks.Run();
        Assert.All(waits, w => Assert.IsType<StageCancelled>(w.Error));
        Assert.IsType<StageCancelled>(c.Until(() => true).Error);
    }

    [Fact]
    public void Stage_ThatFails_IsTriedAgainAndThenLeft()
    {
        var bench = new StoryBench();
        var said = 0;
        // Breaks the first wait of the stage "lage" on both tries.
        bench.G.Events.On<Goal>("story:goal", goal =>
        {
            if (goal.Kind != "align") return;
            said++;
            throw new InvalidOperationException("Test");
        });
        _ = bench.Story.Go("m0", "lage");
        Assert.True(bench.RunUntil(() => bench.Story.Stage?.Id == "schub", 60));
        Assert.Equal(2, said);
        Assert.Equal(2, bench.Story.Errors.Count);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("[1,2]")]
    [InlineData("{}")]
    [InlineData("""{"v":2,"step":"m1"}""")]
    [InlineData("""{"v":1}""")]
    [InlineData("""{"v":1,"step":7}""")]
    [InlineData("""{"v":1,"v":1,"step":"m1"}""")]
    [InlineData("""{"v":1,"step":"m99"}""")]
    public void Save_Unreadable_StartsNewGame(string text)
    {
        var bench = new StoryBench(Disk(text));
        Assert.Null(bench.Story.HasSave());
        _ = bench.Story.ContinueGame();
        Assert.True(bench.RunUntil(() => bench.Story.Stage?.Id == "boot", 30));
        Assert.Empty(bench.Story.Errors);
    }

    [Theory]
    [InlineData("""{"v":1,"step":"m1","stage":"station"}""")]
    [InlineData("""{"v":1,"step":"m1","stage":"gibtsnicht","flags":[],"log":"x","scanned":[1,null],"heard":{},"jd":"heute","playTime":-1,"ship":5}""")]
    [InlineData("""{"v":1,"step":"m1","jd":1e300,"log":["gibtsnicht",3],"ship":{"ref":"nirgends","pos":[1,2,3],"quat":[0,0,0,1]}}""")]
    [InlineData("""{"v":1,"step":"m1","ship":{"ref":"moon","pos":[0,0,0],"quat":[0,0,0,0]}}""")]
    [InlineData("""{"v":1,"step":"m1","flags":{"props":{"a":3,"b":{"n":"unsinn"},"c":{"n":"quelle","body":"moon","lat":"x"}},"machines":{"moon":null},"posts":7},"ship":{"ref":"earth","pos":[7e6,0,0],"quat":[0,0,0,1],"fuel":"voll"}}""")]
    public void Save_WithBrokenFields_KeepsTheProgress(string text)
    {
        var bench = new StoryBench(Disk(text));
        Assert.Equal("m1", bench.Story.HasSave()!.Step);
        _ = bench.Story.ContinueGame();
        Assert.True(bench.RunUntil(() => bench.Story.Mission?.Id == "m1", 30));
        bench.RunUntil(() => false, 5);
        // The stage leads the player back to the Moon.
        Assert.Equal(("travel", "moon"), (bench.Story.Goal.Kind, bench.Story.Goal.Body));
        Assert.Empty(bench.Story.Errors);
        Assert.Empty(bench.Warnings);
    }

    [Fact]
    public void Save_HasTheFormOfTheBrowserVersion()
    {
        // A save game of the browser version, read and written again.
        var web = RunOf("normal", "de", false).Items("saves").Last()[2];
        var storage = Disk(web.GetRawText());
        var file = SaveFile.Load(storage)!;
        storage.Values.Clear();
        Assert.True(file.Store(storage));
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(web.GetRawText()), JsonNode.Parse(storage.Values[SaveGame.Key])));
    }

    [Fact]
    public void Save_FullDisk_DoesNotStopTheStory()
    {
        var bench = new StoryBench(new FullDisk());
        bench.Story.NewGame();
        Assert.True(bench.RunUntil(() => bench.Story.Radio.Heard.Contains("m0_01"), 30));
        Assert.Empty(bench.Story.Errors);
        // The player is told, once.
        bench.Story.Autosave();
        Assert.Single(bench.UiCalls, c => c.Name == "notify" && ((string)c.Data![0]!).Contains("nicht speichern"));
    }

    private sealed class FullDisk : IStorage
    {
        public string? Get(string key) => key == SaveGame.Key ? "{}" : null;
        public void Set(string key, string value) => throw new IOException("full");
        public void Remove(string key) => throw new IOException("full");
    }

    // ---------- Goal and way back ----------

    [Fact]
    public void ActiveGoal_StaysTheSameObject()
    {
        var bench = new StoryBench(Disk("""{"v":1,"step":"m2","stage":"wolken","ship":{"ref":"earth","pos":[7e6,0,0],"quat":[0,0,0,1]}}"""));
        _ = bench.Story.ContinueGame();
        // The stage plays at Venus: the way back is the goal, and the same one in every frame.
        Assert.True(bench.RunUntil(() => bench.Story.Away is not null, 10));
        var goal = bench.Story.ActiveGoal;
        Assert.Equal(("travel", "venus"), (goal.Kind, goal.Body));
        bench.RunUntil(() => false, 5);
        Assert.Same(goal, bench.Story.ActiveGoal);
        Assert.Equal("Zurück: Venus", (string?)bench.UiCalls.Last(c => c.Name == "objective").Data![0]);
        _ = bench.Story.Go("m0", "schub");
        goal = bench.Story.ActiveGoal;
        Assert.Equal("thrust", goal.Kind);
        bench.RunUntil(() => false, 1);
        Assert.Same(goal, bench.Story.ActiveGoal);
    }

    [Fact]
    public void Courses_OpenWithTheStory()
    {
        var story = new StoryBench().Story;
        _ = story.Go("m0", "kurs");
        Assert.True(story.CanTravel("moon").Ok);
        Assert.False(story.CanTravel("venus").Ok);
        Assert.False(story.CanTravel("gibtsnicht").Ok);
        _ = story.Go("m2");
        Assert.True(story.CanTravel("mercury").Ok);
        Assert.StartsWith("Darmstadt gibt Jupiter", story.CanTravel("io").Reason);
        Assert.StartsWith("So weit reicht", story.CanTravel("pluto").Reason);
        _ = story.Go("free");
        Assert.True(story.CanTravel("pluto").Ok);
    }

    // ---------- Radio ----------

    private static List<string> Spoken(StoryBench bench, string name = "say") => [.. bench.Events.Where(e => e.Name == name).Select(e => (string)e.Data!["id"]!)];

    [Fact]
    public void Radio_QueueKeepsOrder_AndPausesByVoice()
    {
        var bench = new StoryBench();
        var radio = bench.Story.Radio;
        // lot, lot, falk
        var done = radio.Say("m0_05", "m0_06", "m0_02");
        Assert.True(radio.Busy);
        Assert.False(radio.Bark("bark_scan"));
        Assert.True(bench.RunUntil(() => done.IsDone, 60));
        Assert.Equal(["m0_05", "m0_06", "m0_02"], Spoken(bench));
        Assert.Equal(Spoken(bench), radio.Heard);
        double Gap(string before, string after) =>
            (bench.Events.Single(e => e.Name == "say" && (string)e.Data!["id"]! == after).Tick - bench.Events.Single(e => e.Name == "say:end" && (string)e.Data!["id"]! == before).Tick) * StoryBench.Dt;
        // Same voice 0.35 s, another one 0.75 s.
        Assert.InRange(Gap("m0_05", "m0_06"), 0.34, 0.41);
        Assert.InRange(Gap("m0_06", "m0_02"), 0.74, 0.81);
        Assert.False(radio.Busy);
    }

    [Fact]
    public void Radio_UnknownLine_DoesNotBlock()
    {
        var bench = new StoryBench();
        var done = bench.Story.Radio.Say("m0_05", "gibtsnicht");
        bench.G.Tasks.Run();
        Assert.True(done.IsDone);
        Assert.Single(bench.Warnings);
    }

    [Fact]
    public void Radio_BarksGiveWayAndCoolDown()
    {
        var bench = new StoryBench();
        var radio = bench.Story.Radio;
        Assert.True(radio.Bark("bark_scan", 60));
        Assert.False(radio.Bark("bark_scan2"));
        // The story comes first: the remark is dropped.
        var done = radio.Say("m0_05");
        Assert.True(bench.RunUntil(() => done.IsDone, 30));
        Assert.Equal(["m0_05"], Spoken(bench));
        bench.RunUntil(() => false, 2);
        Assert.False(radio.Bark("bark_scan", 60));
        Assert.True(radio.Bark("bark_scan2", 60));
        Assert.True(bench.RunUntil(() => Spoken(bench).Contains("bark_scan2"), 3));
        // Remarks do not count as heard radio messages.
        Assert.DoesNotContain("bark_scan2", radio.Heard);
    }

    [Fact]
    public void Radio_Skipping()
    {
        var bench = new StoryBench();
        var radio = bench.Story.Radio;
        var done = radio.Say("m0_05", "m0_06");
        Assert.True(bench.RunUntil(() => radio.Current?.Id == "m0_05", 5));
        // A press skips one line.
        bench.G.Input.Press("skip");
        bench.Step();
        Assert.Equal(["m0_05"], Spoken(bench, "say:end"));
        Assert.Equal("", bench.Ui.Subtitles[^1].Text);
        Assert.True(bench.RunUntil(() => radio.Current?.Id == "m0_06", 0.3));
        Assert.False(done.IsDone);
        // Holding the key lets whole conversations run through; the lines count as heard.
        var more = radio.Say("m0_07", "m0_08");
        bench.G.Input.Virtual["skip"] = 1;
        Assert.True(bench.RunUntil(() => more.IsDone, 1));
        Assert.Equal(["m0_05", "m0_06", "m0_07", "m0_08"], radio.Heard);
        Assert.True(radio.Hurry);
        // Not while a menu is open.
        bench.Ui.MenuOpen = true;
        bench.Step();
        Assert.False(radio.Hurry);
    }

    [Fact]
    public void Radio_LengthFollowsTheRecording()
    {
        var bench = new StoryBench();
        var sound = new FakeSound();
        bench.G.Add(sound);
        var done = bench.Story.Radio.Say("m0_05");
        bench.Step();
        sound.Started.Resolve(2);
        bench.G.Tasks.Run();
        var from = bench.Tick;
        Assert.True(bench.RunUntil(() => done.IsDone, 10));
        Assert.InRange((bench.Tick - from) * StoryBench.Dt, 2.3, 2.45);
        Assert.Equal(["m0_05"], sound.Preloaded);
        // A failed recording leaves the estimated length.
        done = bench.Story.Radio.Say("m0_06");
        sound.Started = new GameTask<double>();
        Assert.True(bench.RunUntil(() => bench.Story.Radio.Current is not null, 2));
        sound.Started.Reject(new IOException("Test"));
        Assert.True(bench.RunUntil(() => done.IsDone, 10));
        Assert.Contains("m0_06", Assert.Single(bench.Warnings));
    }

    private sealed class FakeSound : ISound
    {
        public GameTask<double> Started = new();
        public IReadOnlyList<string> Preloaded = [];
        public string Name => "sound";
        public void PreloadVoice(IReadOnlyList<string> ids) => Preloaded = Preloaded.Count == 0 ? ids : Preloaded;
        public GameTask<double> Voice(string id) => Started;
        public void StopVoice() { }
        public void Pulse(int voices, double level) { }
    }

    // ---------- Texts and logbook ----------

    [Fact]
    public void Texts_AreCompleteInBothLanguages()
    {
        // Counted in the sources of the browser version themselves.
        var root = Path.Combine(Golden.Root, "src", "story");
        var lines = JsonNode.Parse(File.ReadAllText(Path.Combine(root, "lines.json")))!.AsArray().Where(l => l!["crew"] is null).ToList();
        var entries = JsonNode.Parse(File.ReadAllText(Path.Combine(root, "log.json")))!.AsArray();
        Assert.Equal(lines.Select(l => (string)l!["id"]!), Lines.All.Select(l => l.Id));
        Assert.Equal(entries.Select(e => (string)e!["id"]!), LogEntries.All.Select(e => e.Id));
        Assert.All(Lines.All, l =>
        {
            Assert.Contains(l.Who, new[] { "falk", "lot", "johanna" });
            Complete(l.Text);
        });
        Assert.All(LogEntries.All, e =>
        {
            Assert.Contains(e.Kind, new[] { "welt", "ort", "leben", "technik", "person", "wissen" });
            Complete(e.Title);
            Complete(e.Place);
            Complete(e.Text);
            Assert.All(e.Facts, Complete);
        });
        Assert.All(entries, e => Assert.Equal(e!["facts"]!.AsArray().Count, e["en"]!["facts"]!.AsArray().Count));
        Assert.All(MissionList.All, m => Complete(m.Title));

        static void Complete(LText t) => Assert.False(string.IsNullOrWhiteSpace(t.De) || string.IsNullOrWhiteSpace(t.En));
    }

    [Fact]
    public void Logbook_UnlocksOnce_AndSaves()
    {
        var bench = new StoryBench();
        var log = bench.G.Get<Logbook>("log")!;
        _ = bench.Story.Go("m0", "schub");
        var saves = bench.Saves.Count;
        Assert.True(log.Unlock("pers_lot"));
        Assert.False(log.Unlock("pers_lot"));
        Assert.True(log.Unlock("pers_falk"));
        Assert.Equal(["pers_lot", "pers_falk"], log.List);
        Assert.Equal("pers_falk", log.Last);
        Assert.Equal(2, bench.Events.Count(e => e.Name == "log"));
        Assert.Equal(saves + 2, bench.Saves.Count);
        Assert.False(log.Unlock("gibtsnicht"));
        Assert.Single(bench.Warnings);
        log.Restore(["tech_horcher", "gibtsnicht"]);
        Assert.Equal(["tech_horcher"], log.List);
    }

    [Fact]
    public void Scan_UnlocksTheEntry()
    {
        var bench = new StoryBench();
        _ = bench.Story.Go("free");
        var g = bench.G;
        // From orbit, looking at the Earth.
        bench.RunUntil(() =>
        {
            g.Ship.Pos = new DVec3(0, 0, 3e7);
            g.Ship.Vel = DVec3.Zero;
            g.Ship.Quat = DQuat.Identity;
            g.Input.Virtual["scan"] = 1;
            return bench.Events.Any(e => e.Name == "scanned");
        }, 10);
        Assert.Equal("body_earth", (string?)bench.Events.Single(e => e.Name == "scanned").Data!["id"]);
        Assert.True(g.Get<Logbook>("log")!.Has("body_earth"));
        Assert.Contains("body_earth", bench.Saves[^1].Data!["scanned"]!.AsArray().Select(x => (string)x!));
    }

    [Fact]
    public void Rhythm_BeatsLubDub()
    {
        Assert.Equal(1, Rhythm.Voices.Take(2).Max(v => Enumerable.Range(0, 240).Max(i => Rhythm.PulseAtPhase(i / 240.0))), 2);
        Assert.True(Rhythm.PulseAtPhase(0.55) < 0.01);
        Assert.True(Rhythm.PulseAtPhase(1.6 / 2.4 + 0.05, 2) > 0.2);
        Assert.True(Rhythm.Sounds(-2, 2) && !Rhythm.Sounds(-2, 1));
    }

    /// <summary>While flying with a fixed objective, nothing here may produce garbage in every frame.</summary>
    [Fact]
    public void Update_AllocatesNothing()
    {
        var bench = new StoryBench(world: AnyWorld);
        _ = bench.Story.Go("m0", "schub");
        bench.RunUntil(() => false, 20);
        string[] names = ["interact", "scan", "receiver", "log", "story"];
        foreach (var system in bench.G.Systems.Where(s => names.Contains(s.Name)))
        {
            for (var i = 0; i < 60; i++) system.Update(StoryBench.Dt);
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 300; i++)
            {
                system.Update(StoryBench.Dt);
                system.Late(StoryBench.Dt);
            }
            Assert.True(GC.GetAllocatedBytesForCurrentThread() == before, $"{system.Name}: {(GC.GetAllocatedBytesForCurrentThread() - before) / 300.0:F1} bytes per frame");
        }
    }
}
