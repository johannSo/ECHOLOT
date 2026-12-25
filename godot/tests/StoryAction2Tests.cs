#if POSTS_AND_STORM // Taken out as soon as the systems "posts" and "storm" are on the branch (C1).
using System.Text.Json.Nodes;
using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Core.World;
using Xunit.Abstractions;

namespace Echolot.Tests;

/// <summary>Port of tests/action_story2.ts: lightning, ice, storm and free exploration in the story. The bot plays the real stages.</summary>
[Collection("Language")]
public sealed class StoryAction2Tests(ITestOutputHelper output)
{
    // ---------- Preparation ----------

    /// <summary>Ship in orbit, over a place if it is named.</summary>
    private static StoryBench Orbit(string body, string? place, double altitude)
    {
        var b = new StoryBench();
        var g = b.G;
        g.SetRef(body);
        g.World.Update(0);
        var d = place is null ? MathX.LatLonToDir(4, 30) : MathX.LatLonToDir(Places.Get(place).Lat, Places.Get(place).Lon);
        g.Ship.Pos = d * (g.World.Ref.R + altitude);
        g.Ship.Vel = DVec3.Zero;
        g.View.Pos = g.Ship.Pos;
        b.Tick(0.2);
        return b;
    }

    /// <summary>Landed at a place, still aboard.</summary>
    private static StoryBench Landed(string place)
    {
        var p = Places.Get(place);
        var b = ActionKit.At(new StoryBench(), p.Body, p.Lat, p.Lon);
        b.Eva.Active = b.Eva.Locked = false;
        b.G.SetMode("flight");
        b.Tick(0.2);
        return b;
    }

    private static ActionRun Titan(StoryBench? bench = null, string style = "normal", double max = 900, string? snap = null, Func<ActionRun, bool>? each = null) =>
        ActionRun.Play(bench ?? Landed("ligeia"), snap is null ? "m7/ufer" : null, "m7/nachricht", style, snap: snap, limit: 260, max: max, each: each);

    /// <summary>After the end: landed and outside. The posts of Moon, Mars and Titan come from the story.</summary>
    private static StoryBench Free(string body, double lat, double lon, JsonObject? flags = null, List<string>? say = null)
    {
        var b = new StoryBench();
        b.G.Settings.Resist = "normal";
        b.G.Events.On<SayStart>("say", p =>
        {
            if (p.Id.StartsWith("free_b", StringComparison.Ordinal)) say?.Add(p.Id);
        });
        b.Story.Flags = flags ?? [];
        ActionKit.At(b, body, lat, lon);
        _ = b.Story.Go("free");
        b.Tick(0.5);
        b.G.Events.Emit("eva:exit");
        b.Tick(1.5);
        return b;
    }

    /// <summary>Puts the figure so many metres in front of the machine.</summary>
    private static void Beside(StoryBench b, IMachine m, double distance)
    {
        var up = m.Pos.Normalized();
        var p = m.Pos.AddScaled(m.Fwd.AddScaled(up, -m.Fwd.Dot(up)).Normalized(), distance);
        b.Eva.SetPose(OnGround(b, p), 0);
    }

    private static DVec3 OnGround(StoryBench b, in DVec3 p, double height = 0) => p.WithLength(b.G.World.Ref.R + b.G.Terrain!.HeightAt(p) + height);

    private static IStorm Storm(StoryBench b) => b.G.Get<IStorm>("storm")!;
    private static IPosts Posts(StoryBench b) => b.G.Get<IPosts>("posts")!;
    private static Machines Machines(StoryBench b) => b.G.Get<Machines>("machines")!;
    private static string? Objective(StoryBench b) => b.Shown.Text;
    private static bool Marked(StoryBench b, string id) => b.Ui.Markers.ContainsKey(id);

    private static double Time(StoryBench.Entry? e) => e is { } x ? x.Tick * StoryBench.Dt : -1;
    private static double Said(ActionRun r, string id) => Time(r.First("say", id));
    private static double Kind(ActionRun r, string name, string kind) => Time(r.First(name, kind: kind));

    private void Info(ActionRun r) => output.WriteLine($"{r.G.Time:F0} s | " + string.Join(" ", r.B.Events
        .Where(e => e.Name is "storm" or "post" or "prop" or "jolt" or "say" && !(((string?)e.Data?["id"])?.StartsWith("bark", StringComparison.Ordinal) ?? false))
        .Select(e => $"{(string?)e.Data?["id"] ?? e.Name}{(e.Data?["kind"] is { } k ? $":{k}" : "")}@{Time(e):F1}")));

    // ---------- Jupiter ----------

    [Fact]
    public void Jupiter_TwoStrikes_LotAfterwardsAndBeforeThePressure()
    {
        var r = ActionRun.Play(Orbit("jupiter", null, 3e5), "m4/wolken", "m4/schweber", limit: 260);
        r.Ok();
        var strikes = r.B.Events.Where(e => e.Name == "jolt").ToList();
        Assert.Equal(2, strikes.Count);
        Assert.True(Said(r, "m4_l1") > Time(strikes[1]) + 2.8);
        Assert.True(Said(r, "m4_03") > Said(r, "m4_l1"));
    }

    [Fact]
    public void Jupiter_LoadedDeepDown_NoLightningAnyMore()
    {
        var r = ActionRun.Play(Orbit("jupiter", null, 9000), "m4/wolken", "m4/schweber", limit: 260);
        r.Ok();
        Assert.DoesNotContain(r.B.Events, e => e.Name == "jolt");
        Assert.Equal(-1, Said(r, "m4_l1"));
    }

    // ---------- Enceladus ----------

    private static double Probe(ActionRun r) => r.Story.Flags["probe"].Number() ?? -1;

    [Fact]
    public void Plume_FightSampleAndOn()
    {
        var r = ActionRun.Play(Orbit("enceladus", "damascus", 6e4), "m6/fontaene", "m6/spalte", limit: 260);
        r.Ok();
        double wave = Kind(r, "ice", "wave"), done = Kind(r, "ice", "done");
        output.WriteLine($"begins {wave - 2.5:F1}, done {done:F1}, hits {r.Count("ice", null, "hit")}, sample {Probe(r)}");
        Assert.True(done > 0 && done - wave < 75);
        Assert.True(Probe(r) >= 70);
        Assert.InRange(Said(r, "m6_f1"), 0.01, wave + 1);
        Assert.True(Said(r, "m6_03") >= done);
        Assert.Equal("aus", r.G.Get<IIce>("ice")!.State);
        Assert.False(Marked(r.B, "ice"));
    }

    /// <summary>Lets go of the beam between the bot and the systems.</summary>
    private sealed class NoBeam(GameCore g) : IGameSystem
    {
        public string Name => "noBeam";
        public void Update(double dt) => g.Input.Virtual.Remove("scan");
    }

    [Fact]
    public void Plume_EndsWithoutDoingAnything()
    {
        var words = new List<string>();
        var end = 0;
        var r = ActionRun.Play(Orbit("enceladus", "damascus", 6e4), "m6/fontaene", "m6/spalte", limit: 260, setup: b => b.G.AddFirst(new NoBeam(b.G)), each: x =>
        {
            var ice = x.G.Get<IIce>("ice")!;
            end = ice.Tail ? end + 1 : 0;
            if (ice.State != "läuft" || end is > 0 and <= 30) return false;
            var word = $"{(end > 0 ? "end" : "ice")}: {Objective(x.B)}";
            if (!words.Contains(word)) words.Add(word);
            return false;
        });
        r.Ok();
        Assert.InRange(Kind(r, "ice", "done") - Kind(r, "ice", "wave") + 2.5, 73.5, 76.5);
        Assert.Equal(["ice: Den Fänger vor dem Eis schützen", "end: Der Fänger füllt sich"], words);
        Assert.InRange(Probe(r), 5.01, 44.99);
    }

    [Fact]
    public void Plume_DriftedAway_TheAutopilotBringsBack()
    {
        bool pushed = false, back = false;
        var r = ActionRun.Play(Orbit("enceladus", "damascus", 6e4), "m6/fontaene", "m6/spalte", "auto", limit: 260, each: x =>
        {
            var ice = x.G.Get<IceFight>("ice")!;
            if (ice.State == "läuft" && ice.T > 12 && !pushed)
            {
                pushed = true;
                x.G.Ship.Pos = x.G.Ship.Pos.WithLength(x.G.Ship.Pos.Length + 9000);
            }
            back |= ice.State == "pause" && x.Story.Goal.Kind == "fly";
            return false;
        });
        r.Ok();
        Assert.True(pushed && back);
        Assert.True(Probe(r) >= 70);
    }

    [Fact]
    public void Crevasse_TheBotStandsExactlyOnTheTarget()
    {
        var b = Landed("damascus");
        var moved = false;
        var r = ActionRun.Play(b, "m6/spalte", "m6/zurueck", limit: 260, max: 700, each: x =>
        {
            if (moved || x.Story.Goal is not { Kind: "scan" } goal) return false;
            moved = true;
            x.Eva.SetPose(OnGround(x.B, goal.Pos!()!.Value), 0);
            return false;
        });
        Assert.True(moved);
        r.Ok();
    }

    // ---------- Titan ----------

    [Theory]
    [InlineData("normal")]
    [InlineData("auto")]
    [InlineData("ruhig")]
    [InlineData("eilig")]
    public void Titan_FromTheShoreToTheMessage(string style)
    {
        var r = Titan(style: style);
        Info(r);
        r.Ok();
        var fell = r.Count("storm", null, "fall") > 0;
        Assert.True(!fell || style == "ruhig", "the mast has fallen");
        Assert.True(Kind(r, "storm", "over") > 0);
        r.InOrder(fell ? ["m7_03", "m7_04", "m7_b1", "m7_05"] : ["m7_03", "m7_04", "m7_b1", "m7_b2", "m7_05"]);
        Assert.True(Posts(r.B).Has("titan"));
        Assert.Equal("aus", Storm(r.B).Phase);
        Assert.All(Storm(r.B).Fixed, Assert.True);
        Assert.True(r.Story.Carry.At("quelle")!.Value.DistanceTo(Posts(r.B).At("titan")!.Value) < 7.5);
        Assert.Null(r.Story.Carry.Held);
        Assert.Equal(3, r.Story.Flags["voices"].Number());
        Assert.False(r.G.Get<Interact>("interact")!.Has("anker_0"));
        Assert.DoesNotContain(r.B.Ui.Markers.Keys, k => k.Contains("anker", StringComparison.Ordinal));
    }

    /// <summary>The front comes as early as the test wants.</summary>
    [Fact]
    public void Titan_TooSlow_MastFalls_RaiseIt_OneAnchor_GoOn()
    {
        var b = Landed("ligeia");
        var early = false;
        b.G.Events.On<StormEvent>("storm", p =>
        {
            if (p.Kind != "start" || early) return;
            early = true;
            Storm(b).Begin(Posts(b).At("titan")!.Value, 6);
        });
        var r = Titan(b);
        Info(r);
        r.Ok();
        double fall = Kind(r, "storm", "fall"), over = Kind(r, "storm", "over"), raise = Kind(r, "storm", "raise");
        Assert.True(fall > 0 && fall < over);
        Assert.True(Said(r, "m7_b3") >= over);
        Assert.True(raise > Said(r, "m7_b3"));
        Assert.Single(r.B.Events, e => e.Name == "storm" && (string?)e.Data!["kind"] == "anchor" && Time(e) > raise);
        Assert.Equal(-1, Said(r, "m7_b2"));
        Assert.True(Said(r, "m7_05") > raise);
    }

    [Fact]
    public void Titan_ClimbingAboardStopsTheClock()
    {
        var step = 0;
        double before = -1, after = -1;
        var r = Titan(each: x =>
        {
            var storm = Storm(x.B);
            if (step == 0 && storm is { Phase: "zieht auf", Left: < 36 } && !x.Eva.Locked)
            {
                step = 1;
                _ = x.Eva.Enter();
            }
            if (step == 1 && x.G.Mode == "flight") (step, before) = (2, storm.Left);
            if (step == 2 && x.G.Mode == "eva") (step, after) = (3, storm.Left);
            return false;
        });
        r.Ok();
        Assert.Equal(3, step);
        Assert.InRange(before - after, -0.2, 0.2);
    }

    [Fact]
    public void Titan_AwayToEnceladusInTheStorm_ItBeginsAnew()
    {
        var b = Landed("ligeia");
        var way = new List<string>();
        b.G.Events.On<RefChange>("ref", p => way.Add(p.To));
        var step = 0;
        var r = Titan(b, max: 1500, each: x =>
        {
            var (g, storm) = (x.G, Storm(x.B));
            if (step == 0 && storm.Phase == "zieht auf" && !x.Eva.Locked && storm.Fixed[0] != storm.Fixed[1])
            {
                step = 1;
                _ = x.Eva.Enter();
            }
            if (step == 1 && g.Mode == "flight" && !x.Eva.Locked)
            {
                step = 2;
                g.Ship.Landed = false;
                g.Ship.Pos = g.Ship.Pos.WithLength(g.Ship.Pos.Length + 6000);
                g.View.Pos = g.Ship.Pos;
            }
            else if (step == 2 && g.Mode == "flight" && g.Ship.Alt > 4500)
            {
                step = 3;
                Assert.True(x.Story.Travel(new TravelTarget("enceladus")));
            }
            return false;
        });
        Info(r);
        r.Ok();
        Assert.True(way.Contains("enceladus") && way.IndexOf("titan") > way.IndexOf("enceladus"), string.Join(" > ", way));
        Assert.Equal(2, r.Count("storm", null, "start"));
        Assert.Equal(1, r.Say.Count(id => id == "m7_b2"));
    }

    [Fact]
    public void Titan_ShipLandsOnTheMastInTheStorm()
    {
        var step = 0;
        var r = Titan(max: 600, each: x =>
        {
            var g = x.G;
            if (step == 0 && Storm(x.B) is { Phase: "zieht auf", Left: < 25 } && !x.Eva.Locked)
            {
                step = 1;
                _ = x.Eva.Enter();
            }
            if (step == 1 && g.Mode == "flight" && !x.Eva.Locked)
            {
                step = 2;
                var m = Posts(x.B).At("titan")!.Value;
                g.Ship.Pos = m.WithLength(m.Length + 2.95);
                g.View.Pos = g.Ship.Pos;
                g.Events.Emit("touchdown", new Touchdown(0.5, false));
            }
            return false;
        });
        Info(r);
        r.Ok();
        Assert.Equal(2, step);
        var mast = Posts(r.B).At("titan")!.Value;
        var source = r.Story.Carry.At("quelle")!.Value;
        Assert.All(Storm(r.B).Anchors, a => Assert.InRange(a.DistanceTo(mast), 10.3, 13.7));
        Assert.True(source.DistanceTo(mast) < 4);
        Assert.True(source.DistanceTo(r.G.Ship.Pos) > 8);
    }

    /// <summary>Plays until the condition holds, saves there and goes on from that save game in a new game.</summary>
    private ActionRun Reload(Func<ActionRun, bool> when, double max)
    {
        string? snap = null;
        Titan(max: max, each: x =>
        {
            if (!when(x)) return false;
            x.Story.Save();
            snap = x.Disk;
            return true;
        });
        Assert.NotNull(snap);
        var r = Titan(Landed("ligeia"), snap: snap);
        Info(r);
        r.Ok();
        return r;
    }

    [Fact]
    public void Titan_LoadingInTheStorm()
    {
        var r = Reload(x => Storm(x.B) is { Phase: "zieht auf", Left: < 25 }, 400);
        Assert.DoesNotContain(r.B.Events, e => e.Name is "prop" or "post");
        Assert.True(Kind(r, "storm", "start") > 0);
        Assert.Equal(0, r.Count("storm", null, "fall"));
        Assert.NotNull(r.Story.Carry.At("quelle"));
    }

    [Fact]
    public void Titan_LoadingAfterTheStorm_OnlyTheMeasurementIsLeft()
    {
        var r = Reload(x => x.Story.Flags["storm"]?["o"].Number() == 1, 500);
        Assert.DoesNotContain(r.B.Events, e => e.Name == "storm");
        Assert.True(Said(r, "m7_05") > 0);
    }

    [Theory]
    [InlineData("m7", "nachricht", "moon,mars,titan")]
    [InlineData("m8", null, "moon,mars,titan")]
    [InlineData("m7", "ufer", "moon,mars")]
    [InlineData("m7", "mast", "moon,mars")]
    [InlineData("m3", "anflug", "moon")]
    public void OldSaveGames_HaveThePostOnlyBehindTitan(string step, string? stage, string posts)
    {
        var b = Landed("ligeia");
        _ = b.Story.Go(step, stage);
        b.Tick(0.3);
        Assert.Equal(posts, string.Join(",", new[] { "moon", "mars", "titan" }.Where(Posts(b).Has)));
    }

    // ---------- Europa ----------

    [Fact]
    public void Europa_ClicksOnFoot_NeitherStormNorIceBelow()
    {
        var p = Places.All.First(x => x.Body == "europa");
        var b = ActionKit.At(new StoryBench(), "europa", p.Lat, p.Lon);
        b.Tick(2);
        Assert.True(b.G.Get<Jolts>("jolts")!.Geiger > 0);
        b.G.SetMode("dive");
        b.Tick(5);
        Assert.True(b.G.Get<Jolts>("jolts")!.Geiger < 0.2);
        Assert.Equal(("aus", "aus"), (Storm(b).Phase, b.G.Get<IIce>("ice")!.State));
    }

    // ---------- Free exploration ----------

    [Fact]
    public void BeforeTheEnd_NoOffer_NoMachine()
    {
        var b = ActionKit.At(new StoryBench(), "callisto", 12, 40);
        b.G.Events.Emit("touchdown", new Touchdown(0, false));
        b.G.Events.Emit("eva:exit");
        b.Tick(2);
        Assert.Null(Machines(b).Get("callisto"));
        Assert.Null(Posts(b).Placing);
        Assert.False(Marked(b, "post_frei") || Marked(b, "schuerfer_frei"));
        Assert.False(b.Story.Flags["free_b1"].Flag());
    }

    /// <summary>Fights until the machine is off: at its horn, beam while it is open, jump when the hint says so.</summary>
    private static void Fight(StoryBench b, Prospector m)
    {
        b.Tick(200, () =>
        {
            if (m.Pos.DistanceTo(b.Eva.Pos) > 9) Beside(b, m, 6);
            ActionKit.LookAt(b, m.Horn);
            if (Machines(b).Dodge && b.Eva.Grounded) b.G.Input.Press("up");
            b.G.Input.Virtual.Clear();
            if (m.Open) b.G.Input.Virtual["scan"] = 1;
            return m.Off;
        });
        b.G.Input.Virtual.Clear();
        b.Tick(1);
        Assert.True(m.Off);
    }

    [Theory]
    [InlineData("callisto")]
    [InlineData("ganymede")]
    public void Free_TheProspector(string body)
    {
        var b = Free(body, 12, 40);
        var m = Machines(b).Get(body)!;
        Assert.True(m.Placed);
        Assert.InRange(m.Pos.DistanceTo(b.G.Ship.Pos), 40, 115);
        Assert.False(m.Awake);
        Assert.True(Marked(b, "schuerfer_frei"));
        var own = Objective(b);
        Assert.Matches("1 von|11", own);

        Beside(b, m, 7);
        b.Tick(0.5);
        Assert.True(m.Awake);
        Assert.NotEqual(own, Objective(b));
        Assert.True(Posts(b).Placing is null && !Marked(b, "post_frei"), "preview during the fight");
        Fight(b, m);
        Assert.Equal(3, m.Hits);
        Assert.Equal(own, Objective(b));
        Assert.False(Marked(b, "schuerfer_frei"));
        Assert.NotNull(Posts(b).Placing);

        // The wreck stays where it is.
        var at = m.Pos;
        b.G.Ship.Pos = ActionKit.Off(b, 6000, 0, 2.95);
        b.G.Events.Emit("touchdown", new Touchdown(0, false));
        b.Tick(1);
        var wreck = Machines(b).Get(body)!;
        Assert.True(wreck.Off && wreck.Pos.DistanceTo(at) < 1);
    }

    [Fact]
    public void Free_ClimbingAboardInTheFight()
    {
        var b = Free("callisto", 12, 40);
        var m = Machines(b).Get("callisto")!;
        Beside(b, m, 7);
        b.Tick(1);
        Assert.True(Posts(b).Placing is null && m.Awake);
        b.G.Events.Emit("eva:enter");
        b.Eva.Active = b.Eva.Locked = false;
        b.G.SetMode("flight");
        b.Tick(1);
        Assert.Null(Posts(b).Placing);
        Assert.Null(Objective(b));
        Assert.False(Marked(b, "schuerfer_frei"));
        b.Eva.Active = true;
        b.G.SetMode("eva");
        b.Eva.SetPose(ActionKit.Off(b, 8, 0), 0);
        b.G.Events.Emit("eva:exit");
        b.Tick(1);
        Assert.NotNull(Posts(b).Placing);
    }

    [Fact]
    public void Free_LandedFarAway_TheMachineIsNearAgain()
    {
        var b = Free("callisto", 12, 40);
        var before = Machines(b).Get("callisto")!.Pos;
        b.G.Ship.Pos = b.G.View.Pos = ActionKit.Off(b, 6000, 0, 2.95);
        b.Eva.SetPose(ActionKit.Off(b, 12, 0), 0);
        b.G.Events.Emit("touchdown", new Touchdown(0, false));
        b.Tick(2);
        var m = Machines(b).Get("callisto")!;
        Assert.True(m.Pos.DistanceTo(before) > 4000);
        Assert.True(m.Placed && m.Pos.DistanceTo(b.G.Ship.Pos) < 115);
    }

    [Fact]
    public void Free_TakingDownTheMastOnTitanAndPuttingItUpAgain()
    {
        var p = Places.Get("ligeia");
        var b = Free("titan", p.Lat, p.Lon);
        var posts = b.G.Get<Posts>("posts")!;
        b.Tick(3);
        Assert.Equal(3, Storm(b).Anchors.Count);
        posts.Take("titan");
        b.Tick(3);
        Assert.Empty(Storm(b).Anchors);
        posts.Offer("titan");
        b.Eva.SetPose(posts.Session!.Order.Best()!.Value, 0);
        PutUp(b, "titan");
        b.Tick(0.8);
        Assert.Empty(Storm(b).Anchors);
        b.Tick(3);
        Assert.Equal("mast", (string?)b.Story.Flags["posts"]!["titan"]!["k"]);
        var mast = posts.At("titan")!.Value;
        Assert.Equal(3, Storm(b).Anchors.Count);
        Assert.All(Storm(b).Anchors, a => Assert.InRange(a.DistanceTo(mast), 10.3, 13.7));
    }

    private static void PutUp(StoryBench b, string body)
    {
        b.G.Input.Virtual.Clear();
        b.G.Input.Virtual["interact"] = 1;
        b.Tick(6, () => Posts(b).Has(body));
        b.G.Input.Virtual.Clear();
        Assert.True(Posts(b).Has(body), $"{body}: not put up, {Posts(b).Placing?.Word}");
    }

    [Fact]
    public void Free_TheProspectorPassedByOnTheMoon_HasMarkerAndObjective()
    {
        var p = Places.Get("daedalus");
        var b = Free("moon", p.Lat, p.Lon, new JsonObject { ["posts"] = new JsonObject { ["moon"] = new JsonObject { ["body"] = "moon", ["k"] = "antenne" } } });
        Assert.False(Marked(b, "schuerfer_frei"));
        DVec3? home = ActionKit.Off(b, 60, 30);
        var m = Machines(b).Spawn(new MachineOrder("moon", "moon", 2, true, 34, () => home));
        b.Tick(1);
        b.G.Events.Emit("touchdown", new Touchdown(0, false));
        b.Tick(0.5);
        Assert.True(Marked(b, "schuerfer_frei"));
        Assert.True(!m.Awake && Objective(b) is null);
        Beside(b, m, 6);
        b.Tick(1);
        Assert.True(m.Awake);
        Assert.Contains("Schürfer", Objective(b));
        Assert.False(string.IsNullOrEmpty(b.Shown.Hint));
        m.Hits = 1;
        Fight(b, m);
        Assert.Null(Objective(b));
        Assert.False(Marked(b, "schuerfer_frei"));
    }

    [Fact]
    public void Free_ElevenPosts_FirstAndLastLineOnce()
    {
        JsonObject flags = [];
        List<string> say = [];
        List<int> counts = [];
        foreach (var body in new[] { "mercury", "io", "europa", "ganymede", "callisto", "enceladus", "miranda", "triton" })
        {
            var b = Free(body, 12, 40, flags, say);
            var posts = b.G.Get<Posts>("posts")!;
            Assert.NotNull(posts.Placing);
            Assert.Contains($"{posts.Count + 1} von 11", Objective(b));
            b.Eva.SetPose(posts.Session!.Order.Best()!.Value, 0);
            Machines(b).Remove(body);
            PutUp(b, body);
            b.Tick(1);
            counts.Add(posts.Count);
            if (posts.Count == 11)
            {
                b.Tick(15, () => say.Contains("free_b2"));
                b.Tick(10);
            }
            flags = (JsonObject)JsonNode.Parse(b.Story.Flags.ToJsonString())!;
        }
        Assert.Equal([4, 5, 6, 7, 8, 9, 10, 11], counts);
        Assert.Equal(["free_b1", "free_b2"], say);
    }
}
#endif
