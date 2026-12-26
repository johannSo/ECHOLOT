using System.Text.Json.Nodes;
using Echolot.Core;
using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Story;
using Echolot.Core.Story.Coop;
using Echolot.Core.Story.Missions;
using Echolot.Core.World;

namespace Echolot.Tests.Crew;

/// <summary>
/// The story of a crew: skeleton() of tests/crewsim.mjs, and the tools of the stages (<see cref="CrewCtx"/>) with several players.
/// </summary>
public class CrewStoryTests
{
    private static List<string> Wanted() => [.. MissionList.All.SelectMany(m => m.Stages.Select(s => $"{m.Id}/{s.Id}"))];

    // ---------- skeleton() ----------

    [Fact]
    public void Stages_AllThere()
    {
        var want = Wanted();
        Assert.Equal(41, want.Count);
        Assert.Equal(want, CrewStages.All.Keys);
    }

    /// <summary>Holds while the missions are still being ported, too.</summary>
    [Fact]
    public void Stages_NoneUnknown()
    {
        Assert.Empty(CrewStages.All.Keys.Except(Wanted()));
        Assert.Equal(Wanted(), CrewStages.Names);
    }

    [Fact]
    public void Lines_OfTheCrew()
    {
        var crew = Lines.OfCrew;
        Assert.Equal(53, crew.Count);
        Assert.Equal(Lines.All.Count + 53, Lines.Ids.Distinct().Count());
        Assert.Equal(crew.Select(l => l.Id), Lines.Ids.TakeLast(53));
        var raw = JsonNode.Parse(File.ReadAllText(Path.Combine(Repo, "src", "story", "lines.json")))!.AsArray().TakeLast(53).ToList();
        for (var i = 0; i < crew.Count; i++)
        {
            Assert.True(crew[i].For is not { } instead || Lines.Ids.Contains(instead), crew[i].Id);
            Assert.True(crew[i].EnVoice is not { } voice || Lines.Ids.Contains(voice), crew[i].Id);
            // An unknown name would have become null.
            Assert.Equal((string?)raw[i]!["to"], crew[i].To?.Id());
            Assert.Equal((string?)raw[i]!["not"], crew[i].Not?.Id());
        }
        Assert.Equal(Lines.Ids, WorldData.Read<OrderedDictionary<string, double[]>>("durations.json").Keys);
    }

    [Fact]
    public void Alone_NoLineOfTheCrew()
    {
        var bench = new StoryBench();
        var said = new List<string>();
        bench.G.Events.On<SayStart>("say", p => said.Add(p.Id));
        var radio = bench.Story.Radio;
        foreach (var line in Lines.OfCrew)
        {
            _ = radio.Say(line.Id);
            Assert.False(radio.Bark(line.Id), line.Id);
            Assert.Null(radio.Pick(line.Id));
            if (line.For is { } instead && Lines.Find(instead) is not null) Assert.Equal(instead, radio.Pick(instead)?.Id);
        }
        Assert.Equal(53, bench.Warnings.Count);
        for (var i = 0; i < 300; i++) bench.Step(StoryBench.Dt);
        Assert.Empty(said);
        Assert.Null(bench.G.Crew);
    }

    [Fact]
    public void Alone_InACrew()
    {
        var table = new Table(1);
        var c = table.Add(true, name: "  Le\u202ea\n ");
        var said = new List<string>();
        c.G.Events.On<SayStart>("say", p => said.Add(p.Id));
        table.Run(1);
        Assert.Same(c.Crew, c.G.Crew);
        Assert.Equal("Lea", c.Crew.My.Name);
        c.G.SetMode("flight");
        var radio = c.Story.Radio;
        Become(Who.Kim);
        Assert.Equal("m5_13_c", radio.Pick("m5_13")?.Id);
        Become(Who.Mika);
        Assert.Equal("m5_13", radio.Pick("m5_13")?.Id);
        Assert.Equal("m0_01_c", radio.Pick("m0_01")?.Id);
        GameTask spoken = null!;
        c.Run(() => { spoken = radio.Say("m0_c1"); });
        Assert.True(table.Run(20, () => spoken.IsDone));

        c.Run(() => c.Crew.Lobby.CastOff(CastOff.New));
        Assert.True(table.Run(20, () => c.Crew.At.No > 0));
        said.Remove("m0_01_c");
        var n = 0;
        double[]? decided = null;
        (int N, int Rank) size = default;
        Play(table, 60, async x =>
        {
            await x.Once("a", () => ++n > 3, v: () => [1, 2]);
            decided = await x.Decide("b", () => [7], v => v.Length == 1);
            await x.Window([new Letter(Who.Mika, "m8_04")]);
            size = (x.N, x.Rank);
        });
        Assert.Equal(["m0_c1", "m8_04"], said);
        Assert.Equal(0, c.Crew.Rec("a")!.Slot);
        Assert.Equal([1, 2], c.Crew.Rec("a")!.V);
        Assert.Equal([7], decided!);
        Assert.Equal((1, 0), size);
        table.AssertClean();

        void Become(Who who)
        {
            c.Run(() => c.Crew.Lobby.Pick(who));
            Assert.True(table.Run(3, () => c.Crew.My.Who == who), who.ToString());
        }
    }

    [Fact]
    public void Sofar_ThreeSentences()
    {
        foreach (var m in MissionList.All)
        {
            Assert.True(Sofar.All.TryGetValue(m.Id, out var sentences), m.Id);
            Assert.Equal(3, sentences!.Count);
            foreach (var s in sentences)
            {
                Assert.InRange(s.De.Length, 11, 159);
                Assert.InRange(s.En.Length, 11, 159);
            }
        }
    }

    [Fact]
    public void ScanTargets_AreInTheList()
    {
        var bench = new StoryBench();
        var log = bench.G.Get<Logbook>("log")!;
        // Without an entry it is never offered.
        var missing = bench.G.Get<Scan>("scan")!.Points.Select(p => p.Id).Where(id => !Scans.All.Contains(id) && (!id.StartsWith("body_") || log.Entry(id) is not null));
        Assert.Empty(missing);
        Assert.Equal(Scans.All.Count, Scans.All.Distinct().Count());
    }

    // ---------- Tools with several players ----------

    [Fact]
    public void Once_OneDecidesForAll()
    {
        var table = Crewed(3);
        var got = new Rec[3];
        Play(table, 20, async c =>
        {
            var t = 0.0;
            // Only the third one does it.
            got[c.Crew.Me] = await c.Once("tat", () => c.Crew.Me == 2 && (t += c.S.Dt) > 1, v: () => [c.Crew.Me * 10]);
        });
        Assert.All(got, r => Assert.Equal(2, r.Slot));
        Assert.All(got, r => Assert.Equal([20], r.V));
        table.AssertClean();
    }

    [Fact]
    public void Once_AllMustDoIt_OrTheTimeRunsOut()
    {
        var table = Crewed(3);
        var before = new bool[3];
        var early = false;
        Play(table, 40, async c =>
        {
            var t = 0.0;
            await c.Once("alle", () => before[c.Crew.Me] = (t += c.S.Dt) > 1 + c.Crew.Me, By.All);
            early |= before.Contains(false);
            // Nobody does this; the host helps out with its own numbers.
            var r = await c.Once("keiner", () => false, timeout: 2, fallback: () => [5]);
            Assert.Equal([5], r.V);
        });
        Assert.False(early);
        table.AssertClean();
    }

    [Fact]
    public void Window_EverybodyHearsOnlyTheirPart()
    {
        var table = Crewed(4);
        var said = Heard(table);
        var ends = new double[4];
        Play(table, 90, async c =>
        {
            await c.Window([new Letter(Who.Mika, "m8_04"), new Letter(Who.Robin, "m8_r1"), new Letter(Who.Kim, "m8_k1"), new Letter(Who.Sascha, "m8_s1")]);
            ends[c.Crew.Me] = table.T;
        });
        Assert.Equal(["m8_04"], said[0]);
        Assert.Equal(["m8_r1"], said[1]);
        Assert.Equal(["m8_k1"], said[2]);
        Assert.Equal(["m8_s1"], said[3]);
        // All wait for the longest.
        Assert.InRange(ends.Max() - ends.Min(), 0, 0.6);
        table.AssertClean();
    }

    [Fact]
    public void Say_AllHearTheVersionForThem()
    {
        var table = Crewed(3);
        var said = Heard(table);
        var texts = new string?[3];
        foreach (var c in table.All)
        {
            c.G.Events.On<SayStart>("say", p =>
            {
                if (p.Id == "m5_13") texts[c.Index] = p.Text;
            });
        }
        Play(table, 60, c => c.Say("m5_13", "m0_c1"));
        // The event names the line of the solo game, whatever the version.
        Assert.All(said, ids => Assert.Equal(["m5_13", "m0_c1"], ids));
        Assert.Equal(Lines.Find("m5_13")!.Text.De, texts[0]);
        Assert.Equal(Lines.FindCrew("m5_13_c")!.Text.De, texts[2]);
        table.AssertClean();
    }

    [Fact]
    public void Skipping_TakesTheVoteOfAll()
    {
        var table = Crewed(2);
        var said = Heard(table);
        var ends = new double[2];
        var tasks = Begin(table, async c =>
        {
            await c.Say("m8_04");
            ends[c.Crew.Me] = table.T;
        });
        Assert.True(table.Run(8, () => said.All(s => s.Count == 1)));
        // One alone does not cut it off.
        table.All[0].G.Input.Press("skip");
        table.Run(2);
        Assert.Equal(0, ends.Max());
        table.All[1].G.Input.Press("skip");
        Assert.True(table.Run(4, () => tasks.All(t => t.IsDone)));
        table.AssertClean();
    }

    [Fact]
    public void Together_WaitsForTheLast()
    {
        var table = Crewed(3);
        var tasks = Begin(table, c => c.Together("halten", "Halten", 1.5, 60));
        table.Run(1);
        for (var i = 0; i < 2; i++) table.All[i].G.Input.Virtual["interact"] = 1;
        table.Run(4);
        Assert.All(tasks, t => Assert.False(t.IsDone));
        table.All[2].G.Input.Virtual["interact"] = 1;
        Assert.True(table.Run(5, () => tasks.All(t => t.IsDone)));
        table.AssertClean();
    }

    [Fact]
    public void Par_AllTasksGetDone()
    {
        var table = Crewed(3);
        var done = new List<string>[] { [], [], [] };
        Play(table, 40, c => c.Par(
            ("eins", async x =>
            {
                await x.Once("eins_a", () => x.Crew.Me == 0);
                done[c.Crew.Me].Add("eins");
            }),
            ("zwei", async x =>
            {
                await x.Once("zwei_a", () => x.Crew.Me == 1);
                await x.Delay(1);
                done[c.Crew.Me].Add("zwei");
            })));
        Assert.All(done, d => Assert.Equal(["eins", "zwei"], d.Order()));
        table.AssertClean();
    }

    /// <summary>The mail runs through, and nobody hears the letter of another one.</summary>
    [Fact]
    public void Mail_NobodyAnswers()
    {
        var table = Crewed(3);
        var said = Heard(table);
        Play(table, 240, Mail.Run);
        Assert.Equal(["m8_c1", "m8_04", "m8_06", "m8_c2", "m8_05"], said[0]);
        Assert.Equal(["m8_c1", "m8_r1", "m8_r2", "m8_05"], said[1]);
        Assert.Equal(["m8_c1", "m8_k1", "m8_k2", "m8_05"], said[2]);
        Assert.All(table.All, c => Assert.Equal(["m8_05"], c.Crew.Book.Shared));
        Assert.All(table.All, c => Assert.False(c.Crew.Heads.Locked));
        Assert.All(table.All, c => Assert.False(c.Crew.Quiet));
        table.AssertClean();
    }

    /// <summary>Robin and Kim hold F, so all hear their letters too; Mika keeps the one of Johanna.</summary>
    [Fact]
    public void Mail_PassedOn()
    {
        var table = Crewed(3);
        var said = Heard(table);
        var tasks = Begin(table, Mail.Run);
        table.Run(240, () =>
        {
            foreach (var c in table.All) c.G.Input.Virtual["interact"] = c.G.Get<Interact>("interact")?.Current?.Id == "post" ? 1 : 0;
            return tasks.All(t => t.IsDone);
        });
        Assert.All(tasks, t => Assert.True(t.IsDone));
        Assert.Contains("m8_05", said[0]);
        Assert.DoesNotContain("m8_05", said[1]);
        Assert.DoesNotContain("m8_05", said[2]);
        Assert.Equal(["m8_r2", "m8_k2"], said[0].TakeLast(2));
        Assert.All(table.All, c => Assert.Equal(["m8_r2", "m8_k2"], c.Crew.Book.Shared));
        table.AssertClean();
    }

    // ---------- Tools of the tests ----------

    private static string Repo
    {
        get
        {
            var dir = AppContext.BaseDirectory;
            while (!File.Exists(Path.Combine(dir, "src", "story", "lines.json"))) dir = Path.GetDirectoryName(dir)!;
            return dir;
        }
    }

    private static Table Crewed(int n) => new Table(7).Crewed(n);

    private static List<string>[] Heard(Table table) => [.. table.All.Select(c =>
    {
        var said = new List<string>();
        c.G.Events.On<SayStart>("say", p => said.Add(p.Id));
        return said;
    })];

    /// <summary>All give up the stage they have just begun, and play this one instead of it.</summary>
    private static List<GameTask> Begin(Table table, Func<CrewCtx, GameTask> stage)
    {
        var tasks = new List<GameTask>();
        foreach (var c in table.Here)
        {
            c.Run(() =>
            {
                c.Story.Reset();
                c.G.SetMode("flight");
                tasks.Add(Stage(c));
            });
        }
        return tasks;

        async GameTask Stage(CrewClient c)
        {
            var ctx = new CrewCtx(c.Story, c.Story.Token);
            try
            {
                await stage(ctx);
            }
            finally
            {
                ctx.Dispose();
            }
        }
    }

    private static void Play(Table table, double seconds, Func<CrewCtx, GameTask> stage)
    {
        var tasks = Begin(table, stage);
        var ended = table.Run(seconds, () => tasks.All(t => t.IsDone));
        Assert.Empty(table.All.SelectMany(c => c.Errors));
        Assert.All(tasks, t => Assert.False(t.IsFailed));
        Assert.True(ended, "The stage does not end: " + string.Join("; ", table.Here.Select((c, i) =>
            $"{i} done {tasks[i].IsDone}, mode {c.G.Mode}, token {c.Story.Token}, at {c.Crew.At}, fast {c.Crew.Fast}, step {c.Story.Step}/{c.Story.Stage?.Id}, down {c.Story.Bord.Down}")));
    }
}
