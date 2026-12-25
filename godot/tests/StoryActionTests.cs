#if POSTS_AND_STORM // Taken out as soon as the systems "posts" and "storm" are on the branch (C1).
using Echolot.Core;
using System.Text.Json.Nodes;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Core.World;
using Xunit.Abstractions;

namespace Echolot.Tests;

/// <summary>Port of tests/action_story.ts: fighting and building in the story on the Moon and on Mars. The bot plays the real stages.</summary>
[Collection("Language")]
public sealed class StoryActionTests(ITestOutputHelper output)
{
    /// <summary>In front of the station: the save game right after the landing.</summary>
    private static readonly Lazy<string> OnTheMoon = new(() => ActionRun.Play(from: "m1/anflug", until: "m1/signal").SaveOf("m1/station"));
    private static readonly Lazy<string> OnMars = new(() => ActionRun.Play(from: "m3/anflug", until: "m3/schuerfer").SaveOf("m3/hoehle"));

    private static Prospector Machine(ActionRun r, string id) => r.G.Get<Machines>("machines")!.Get(id)!;
    private static IPosts Posts(ActionRun r) => r.G.Get<IPosts>("posts")!;
    private static Receiver Receiver(ActionRun r) => r.G.Get<Receiver>("receiver")!;

    [Theory]
    [InlineData("normal")]
    [InlineData("auto")]
    [InlineData("ruhig")]
    [InlineData("eilig")]
    public void Moon_AntennaByEar_ThenTheCabinet(string style)
    {
        int tone = 0, beat = 0;
        var r = ActionRun.Play(snap: OnTheMoon.Value, until: "m1/signal", style: style, each: x =>
        {
            var receiver = Receiver(x);
            if (Posts(x).IsPlacing && receiver is { Tone: true, Level: > 0.4 }) tone++;
            if (!receiver.Tone && receiver.On && receiver.Level > 0.04) beat++;
            return false;
        });
        r.Ok();
        r.InOrder("m1_05", "m1_b1", "m1_b2", "m1_06");
        Assert.True(Posts(r).Has("moon"));
        Assert.True(tone >= 20, $"carrier tone in {tone} frames");
        Assert.Equal(0, beat);
        Assert.DoesNotContain(r.B.Events, e => e.Name == "pulse");
        Assert.Contains("post_antenne,post_place,rack_door,rack_core", string.Join(",", r.Ids("interact")));
        Assert.Equal(0, r.Count("machine", "moon", "wake"));
        Assert.Null(r.Story.Carry.Held);
        var (start, placed) = (r.First("post", kind: "start")!.Value, r.First("post", kind: "placed")!.Value);
        output.WriteLine($"stage {r.B.Tick * StoryBench.Dt:F0} s, search {(placed.Tick - start.Tick) * StoryBench.Dt:F0} s, {ActionRun.Pos(placed).DistanceTo(ActionRun.Pos(start)):F1} m from the best place");
    }

    [Fact]
    public void Moon_AfterLoading_ThereIsNoSecondAntenna()
    {
        var before = ActionRun.Play(snap: OnTheMoon.Value, until: "m1/signal", each: x => x.Count("post", null, "placed") > 0);
        var saved = JsonNode.Parse(before.Disk)!;
        Assert.Equal("station", (string)saved["stage"]!);
        Assert.NotNull(saved["flags"]!["posts"]!["moon"]);
        var r = ActionRun.Play(snap: before.Disk, until: "m1/signal");
        r.Ok();
        Assert.DoesNotContain("m1_b1", r.Say);
        Assert.DoesNotContain("post_antenne", r.Ids("interact"));
        Assert.Empty(r.Story.Props);
    }

    [Theory]
    [InlineData("normal")]
    [InlineData("auto")]
    public void Moon_PassingTheProspector(string style)
    {
        var wrong = "";
        var r = ActionRun.Play(snap: OnTheMoon.Value, until: "m2", style: style, each: x =>
        {
            var kind = x.Story.Goal.Kind;
            if (x.Story.Stage?.Id == "bericht" && x.G.Mode == "eva" && !x.Eva.Locked && kind is not ("enter" or "wait")) wrong = kind;
            return false;
        });
        r.Ok();
        Assert.Equal("", wrong);
        Assert.False(Machine(r, "moon").Off);
        if (style == "normal")
        {
            Assert.Equal(1, r.Count("machine", "moon", "wake"));
            Assert.Equal(1, r.Say.Count(id => id == "m1_f1"));
        }
        Assert.DoesNotContain(r.B.Events, e => e.Name == "eva:rescue");
    }

    [Fact]
    public void Moon_TheProspectorStandsHalfWay_AndStaysThere()
    {
        var r = ActionRun.Play(snap: OnTheMoon.Value, until: "m1/bericht");
        r.Ok();
        var at = Machine(r, "moon").Pos;
        var hatch = r.Eva.HatchPos();
        var way = r.Story.Site("daedalus").At("rack", 22, 14)()!.Value - hatch;
        var share = (at - hatch).Dot(way) / way.LengthSq;
        var up = at.Normalized();
        var beside = (at - hatch).AddScaled(way, -share);
        beside = beside.AddScaled(up, -beside.Dot(up));
        output.WriteLine($"share {share:F2}, beside the way {beside.Length:F1} m, way {way.Length:F0} m");
        Assert.InRange(share, 0.35, 0.65);
        Assert.InRange(beside.Length, 1.8, 7);
        var again = ActionRun.Play(snap: r.Disk, until: "m1/bericht");
        Assert.True(Machine(again, "moon").Pos.DistanceTo(at) < 0.05);
    }

    [Fact]
    public void Moon_ShuttingItDown()
    {
        var r = ActionRun.Play(snap: OnTheMoon.Value, until: "m2", brave: true);
        r.Ok();
        r.InOrder("m1_09", "m1_f1", "m1_f2", "m1_10");
        var m = Machine(r, "moon");
        Assert.True(m.Off);
        Assert.Equal(2, m.Hits);
        Assert.True(r.G.Get<Logbook>("log")!.Has("tech_schuerfer"));
    }

    [Fact]
    public void Moon_WhoeverDoesNotJump_GetsAboardAllTheSame()
    {
        var r = ActionRun.Play(snap: OnTheMoon.Value, until: "m2", style: "ruhig", brave: true, each: x =>
        {
            x.G.Settings.Resist = "normal";
            return false;
        });
        r.Ok();
        Assert.True(r.Count("machine", "moon", "struck") >= 1);
        Assert.True(r.Say.Count(id => id == "bark_struck") <= 1);
    }

    [Theory]
    [InlineData("normal")]
    [InlineData("auto")]
    [InlineData("ruhig")]
    [InlineData("eilig")]
    public void Mars_CaveFightBatteryPostBearing(string style)
    {
        var beat = 0;
        var r = ActionRun.Play(snap: OnMars.Value, until: "m4", style: style, each: x =>
        {
            if (Posts(x).IsPlacing && Receiver(x).Level > 0.5) beat++;
            return false;
        });
        r.Ok();
        r.InOrder("m3_05", "m3_f1", "m3_f2", "m3_f3", "m3_b1", "m3_07");
        var m = Machine(r, "mars");
        Assert.True(m.Off);
        Assert.False(m.Battery);
        Assert.True(Posts(r).Has("mars"));
        var log = r.G.Get<Logbook>("log")!;
        Assert.True(log.Has("tech_horchposten") && log.Has("tech_schuerfer"));
        Assert.Null(r.Story.Carry.Held);
        Assert.True(beat >= 10, $"reception in {beat} frames");
        Assert.True(r.First("machine", "mars", "wake")!.Value.Tick >= r.StageTick("m3", "schuerfer"), "wakes in the cave");
        if (style == "ruhig")
        {
            Assert.Equal(0, r.Count("machine", "mars", "struck"));
            Assert.True(r.Eva.O2 >= 0.8);
        }
        var post = Posts(r).At("mars") ?? ActionRun.Pos(r.First("post", kind: "placed")!.Value);
        Assert.True(post.DistanceTo(m.Pos) <= 60);
        output.WriteLine($"fight {(r.First("machine", "mars", "off")!.Value.Tick - r.StageTick("m3", "schuerfer")) * StoryBench.Dt:F0} s, hits on the player {r.Count("machine", "mars", "struck")}, post {post.DistanceTo(m.Pos):F0} m from the machine");
    }

    /// <summary>LOT speaks here as long as in the game.</summary>
    [Theory]
    [InlineData("moon", "m1_f1", "m2", "bericht")]
    [InlineData("mars", "m3_f2", "m4", "schuerfer")]
    public void NoBlow_WhileLotExplainsTheRule(string body, string line, string until, string stage)
    {
        bool on = false;
        var said = 0;
        double since = 0, first = -1;
        var early = "";
        var r = ActionRun.Play(snap: body == "moon" ? OnTheMoon.Value : OnMars.Value, until: until, brave: true,
            setup: b =>
            {
                b.G.Events.On<SayStart>("say", p =>
                {
                    if (p.Id != line) return;
                    on = true;
                    said++;
                    since = b.G.Time;
                });
                b.G.Events.On("say:end", _ => on = false);
            },
            each: x =>
            {
                if (x.G.Get<Machines>("machines")!.Get(body) is not { Awake: true } m || x.Story.Stage?.Id != stage) return false;
                if (on && (m.Phase != MachinePhase.Drive || m.T > 0)) early = $"{m.Phase} {m.T:F1}";
                if (first < 0 && m.Phase == MachinePhase.Hammer) first = x.G.Time - since;
                return false;
            });
        r.Ok();
        Assert.Equal(1, said);
        Assert.Equal("", early);
        Assert.True(first >= 4, $"first blow after {first:F1} s");
    }

    [Fact]
    public void Mars_SavingAndLoadingInTheMiddleOfTheFight()
    {
        var before = ActionRun.Play(snap: OnMars.Value, until: "m4", each: x => x.Count("machine", "mars", "hit") >= 1);
        var saved = JsonNode.Parse(before.Disk)!;
        Assert.Equal(("schuerfer", 1), ((string)saved["stage"]!, (int)(double)saved["flags"]!["machines"]!["mars"]!["hits"]!));
        var first = -1;
        var r = ActionRun.Play(snap: before.Disk, until: "m4", each: x =>
        {
            if (first < 0 && x.G.Get<Machines>("machines")!.Get("mars") is { } m) first = m.Hits;
            return false;
        });
        r.Ok();
        Assert.Equal(1, first);
        Assert.DoesNotContain("m3_f1", r.Say);
        Assert.Equal(2, r.Count("machine", "mars", "hit"));
    }

    [Fact]
    public void Mars_ClimbingAboardInterrupts_HitsStay()
    {
        var entered = false;
        var r = ActionRun.Play(snap: OnMars.Value, until: "m4", each: x =>
        {
            if (entered || x.Count("machine", "mars", "hit") != 1 || x.Eva.Locked) return false;
            entered = true;
            _ = x.Eva.Enter();
            return false;
        });
        r.Ok();
        Assert.True(entered);
        Assert.Equal(3, r.Count("machine", "mars", "hit"));
    }

    [Fact]
    public void Mars_LoadingBetweenBatteryAndPost()
    {
        var before = ActionRun.Play(snap: OnMars.Value, until: "m3/posten");
        var carries = false;
        var r = ActionRun.Play(snap: before.SaveOf("m3/posten"), until: "m4", each: x =>
        {
            carries |= x.Story.Stage?.Id == "posten" && x.G.Mode == "eva" && x.Story.Carry.Held == "batterie";
            return false;
        });
        r.Ok();
        Assert.True(Posts(r).Has("mars"));
        Assert.True(carries);
        Assert.Equal(0, r.Count("machine", "mars", "wake"));
    }

    [Fact]
    public void Remarks_OnlyOnceInTheGame()
    {
        var r = ActionRun.Play(snap: OnMars.Value, until: "m4", style: "ruhig", each: x =>
        {
            x.G.Settings.Resist = "normal";
            // Holds the beam into the hammering a few times.
            var machines = x.G.Get<Machines>("machines")!;
            if (machines.Get("mars") is { Phase: MachinePhase.Hammer } m && x.Count("machine", "mars", "jam") < 4 && x.Say.Contains("m3_f2") && !x.Story.Radio.Busy) machines.Beam(m, 0.05);
            return false;
        });
        r.Ok();
        Assert.True(r.Count("machine", "mars", "jam") >= 2);
        Assert.Equal((1, 1), (r.Say.Count(id => id == "bark_struck"), r.Say.Count(id => id == "bark_jam")));
    }

    [Theory]
    [InlineData("m1", "anflug", "")]
    [InlineData("m1", "station", "")]
    [InlineData("m1", "signal", "moon")]
    [InlineData("m2", "wolken", "moon")]
    [InlineData("m3", "hoehle", "moon")]
    [InlineData("m3", "posten", "moon")]
    [InlineData("m3", "peilung", "mars,moon")]
    [InlineData("m5", "anflug", "mars,moon")]
    public void OldSaveGames_GetTheirPosts(string step, string stage, string posts)
    {
        var save = JsonNode.Parse(OnTheMoon.Value)!;
        save["step"] = step;
        save["stage"] = stage;
        save["flags"] = new JsonObject();
        var b = new StoryBench(new MemoryStorage { Values = { [SaveGame.Key] = save.ToJsonString() } });
        _ = b.Story.ContinueGame();
        b.RunUntil(() => false, 3);
        Assert.Equal(posts, string.Join(",", ((b.Story.Flags["posts"] as JsonObject) ?? []).Select(p => p.Key).Order(StringComparer.Ordinal)));
    }

    [Fact]
    public void WithoutMachinesAndPosts_TheStoryGoesOn()
    {
        ActionRun.Play(snap: OnTheMoon.Value, until: "m2", without: ["machines", "posts"]).Ok();
        ActionRun.Play(snap: OnMars.Value, until: "m4", without: ["machines", "posts"]).Ok();
    }
}
#endif
