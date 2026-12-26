using Echolot.Core;
using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Xunit.Abstractions;

namespace Echolot.Tests.Crew;

/// <summary>Small repairs of src/crew/repair.ts (CREW.md 5.8): one by one, and the suite "takt" of tests/crewsim.mjs with whole games.</summary>
public sealed class RepairTests(ITestOutputHelper output) : IDisposable
{
    private readonly TaskQueue _queue = TaskQueue.Current;

    /// <summary>A game leaves its queue on the thread; the next test there would report its errors to it.</summary>
    public void Dispose() => TaskQueue.Current = _queue;

    private const double Dt = PartBench.Dt;

    /// <summary>A passenger in flight high above the moon.</summary>
    private sealed class Cabin
    {
        public readonly PartBench B;
        public readonly Repair Repair;
        public FakeCrew Crew => B.Crew;
        public FakeJolts Jolts { get; } = new();

        public Cabin(int players = 3, int me = 1)
        {
            B = new PartBench(players, me);
            Repair = (Repair)Crew.Repair;
            B.G.InsertBefore("story", Repair, Jolts);
            _ = Repair.Init();
            B.G.Tasks.Run();
            B.Before = () => Repair.Keys(Dt);
        }

        public void Offer(RepairKind kind = RepairKind.Eis)
        {
            Repair.Offer(kind, [0, 1, 2, 3]);
            B.Step();
            B.Step();
        }

        public void Hold(bool on) => B.Keys["interact"] = on ? 1 : 0;

        /// <summary>Holds and lets go as soon as the mark is so many seconds from the beat.</summary>
        public void Try(double off, double least = 0.8)
        {
            Hold(true);
            for (var i = 0; i < 300; i++)
            {
                B.Step();
                if (Repair.Mark is { } m && m.Held > least && Math.Abs(m.Off - off) < Dt) break;
            }
            Hold(false);
            B.Step();
        }
    }

    private sealed class FakeJolts : IJolts
    {
        public string Name => "jolts";
        public double Gained { get; private set; }
        public int Count => 0;
        public bool Armed => false;
        public void Arm() { }
        public void Disarm() { }
        public void Sooner(double seconds) => Gained += seconds;
    }

    [Fact]
    public void Letting_go_on_the_beat_repairs_and_tells_the_others()
    {
        var c = new Cabin();
        c.Offer(RepairKind.Blitz);
        Assert.True(c.Repair.Busy);
        c.Try(0);
        Assert.Equal((1, 0), (c.Repair.Done, c.Repair.Missed));
        Assert.Equal((EventKind.Repair, (double)(int)RepairKind.Blitz), (c.Crew.Sent[^1].Kind, c.Crew.Sent[^1].V[0]));
        Assert.Contains("repair_hit", c.Crew.Sound.Played);
        // The power comes back a second sooner, also for the repairs of the others.
        Assert.Equal(RepairRules.Sooner, c.Jolts.Gained);
        c.Crew.Hear(2, EventKind.Repair, (double)(int)RepairKind.Blitz);
        c.Crew.Hear(2, EventKind.Repair, (double)(int)RepairKind.Eis);
        c.Crew.Hear(2, EventKind.Repair);
        c.Crew.Hear(2, EventKind.Repair, double.NaN);
        Assert.Equal(2 * RepairRules.Sooner, c.Jolts.Gained);
        Assert.True(c.Repair.Fixed);
        c.B.Run(RepairRules.Glad + 0.1);
        Assert.False(c.Repair.Busy);
        Assert.DoesNotContain("interact", c.B.G.Input.Mute);
    }

    [Fact]
    public void Beside_the_beat_or_only_tapped_does_not_count()
    {
        var c = new Cabin();
        c.Offer();
        c.Try(0.8);
        Assert.Equal((0, 1), (c.Repair.Done, c.Repair.Missed));
        Assert.Contains("repair_miss", c.Crew.Sound.Played);
        c.Hold(true);
        c.B.Run(0.3);
        c.Hold(false);
        c.B.Step();
        Assert.Equal((0, 1), (c.Repair.Done, c.Repair.Missed));
        Assert.True(c.Repair.Busy);
        c.Try(-0.2);
        Assert.Equal(1, c.Repair.Done);
    }

    [Fact]
    public void Goes_away_by_itself()
    {
        var c = new Cabin();
        c.Offer();
        c.B.Run(RepairRules.Self - 0.5);
        Assert.True(c.Repair.Busy);
        c.B.Run(0.6);
        Assert.False(c.Repair.Busy);
        Assert.Equal((0, 0), (c.Repair.Done, c.Repair.Missed));
    }

    [Fact]
    public void Never_for_the_pilot_never_two_at_once_never_outside()
    {
        var pilot = new Cabin(me: 0);
        pilot.Offer();
        Assert.False(pilot.Repair.Busy);
        var alone = new Cabin(players: 2);
        alone.Crew[0].Lost = true;
        alone.Offer();
        Assert.False(alone.Repair.Busy);
        var c = new Cabin();
        c.Repair.Offer(RepairKind.Eis, [0, 2]);
        Assert.False(c.Repair.Busy);
        c.Offer(RepairKind.Eis);
        c.Offer(RepairKind.Blitz);
        Assert.Equal(RepairKind.Eis, c.Repair.Kind);
        c.Crew.GiveSeat(1);
        c.B.Step();
        Assert.False(c.Repair.Busy);
    }

    [Theory]
    [InlineData("quiet")]
    [InlineData("scene")]
    [InlineData("launch")]
    [InlineData("vote")]
    [InlineData("goal")]
    [InlineData("menu")]
    public void Everything_else_goes_first(string what)
    {
        var c = new Cabin();
        c.Offer();
        Assert.NotNull(c.Repair.Mark);
        Assert.True(c.Repair.Shown);
        switch (what)
        {
            case "quiet":
                c.Crew.Quiet = true;
                break;
            case "scene":
                c.B.Story.Cine = true;
                break;
            case "launch":
                c.Crew.SetLaunch(c.Crew.Clock + 5);
                break;
            case "vote":
                _ = c.Crew.Ui.Offer(new Offer("x", "", "interact", 20));
                break;
            case "goal":
                c.B.Story.Goal = new Goal { Kind = "key", Id = "interact" };
                break;
            case "menu":
                c.B.Ui.MenuOpen = true;
                break;
        }
        c.Hold(true);
        c.B.Run(0.2);
        Assert.Null(c.Repair.Mark);
        Assert.False(c.Repair.Shown);
        Assert.True(c.Repair.Busy);
        Assert.DoesNotContain("interact", c.B.G.Input.Mute);
    }

    /// <summary>Whoever holds F for something else has to let go first.</summary>
    [Fact]
    public void Key_that_is_held_already_does_not_count()
    {
        var c = new Cabin();
        c.Hold(true);
        c.B.Run(0.2);
        c.Offer();
        c.B.Run(1);
        Assert.Equal(0, c.Repair.Mark!.Value.Held);
        Assert.DoesNotContain("interact", c.B.G.Input.Mute);
        c.Hold(false);
        c.B.Step();
        c.Hold(true);
        c.B.Run(1);
        Assert.InRange(c.Repair.Mark!.Value.Held, 0.9, 1.01);
        Assert.Contains("interact", c.B.G.Input.Mute);
    }

    [Fact]
    public void Hard_landing_rattles_and_a_soft_one_does_not()
    {
        var c = new Cabin();
        c.B.G.Events.Emit("touchdown", new Touchdown(4.4, false));
        Assert.False(c.Repair.Busy);
        c.B.G.Events.Emit("touchdown", new Touchdown(6, true));
        Assert.Equal(RepairKind.Landung, c.Repair.Kind);
        var pilot = new Cabin(me: 0);
        pilot.B.G.Events.Emit("touchdown", new Touchdown(6, true));
        Assert.False(pilot.Repair.Busy);
    }

    [Fact]
    public void After_a_crash_it_waits_until_the_ship_stands_again()
    {
        var c = new Cabin();
        c.Crew.Hear(0, EventKind.Crash);
        c.B.Story.Recovering = true;
        c.B.Run(5);
        Assert.False(c.Repair.Busy);
        c.B.Story.Recovering = false;
        c.B.Step();
        Assert.Equal(RepairKind.Crash, c.Repair.Kind);
        var pilot = new Cabin(me: 0);
        pilot.B.G.Events.Emit("crash", new SpeedEvent(20));
        Assert.Equal(EventKind.Crash, pilot.Crew.Sent[^1].Kind);
        pilot.B.Run(3);
        Assert.False(pilot.Repair.Busy);
    }

    [Fact]
    public void Picture_gets_place_zone_veil_and_texts()
    {
        var c = new Cabin();
        try
        {
            Loc.Here = Lang.De;
            Assert.Equal(0, c.Repair.Veil);
            c.Offer(RepairKind.Eis);
            Assert.Equal(("Eis auf deiner Scheibe", "F  halten, beim Schlag loslassen", 1.0), (c.Repair.Title, c.Repair.How, c.Repair.Veil));
            // As in repair.css: left 35.4 %, width 29.2 %.
            Assert.Equal(0.354, Repair.ZoneFrom, 3);
            Assert.Equal(0.292, Repair.ZoneTo - Repair.ZoneFrom, 3);
            double least = 1, most = 0;
            for (var i = 0; i < 90; i++)
            {
                c.B.Step();
                least = Math.Min(least, c.Repair.Place);
                most = Math.Max(most, c.Repair.Place);
                Assert.InRange(c.Repair.Place, 0, 1);
                Assert.Equal(0.5 + c.Repair.Mark!.Value.Off / Rhythm.Period, c.Repair.Place, 9);
            }
            Assert.True(least < 0.05 && most > 0.95);
            c.Hold(true);
            c.B.Run(0.1);
            Assert.True(c.Repair.Holding);
            Assert.Equal("beim Schlag loslassen", c.Repair.How);
            c.Try(0);
            Assert.Equal(("Sitzt", "", 0.0, true), (c.Repair.Title, c.Repair.How, c.Repair.Veil, c.Repair.Shown));
            Loc.Here = Lang.En;
            Assert.Equal("Fixed", c.Repair.Title);
        }
        finally
        {
            Loc.Here = null;
        }
    }

    // ---------- Whole games ----------

    private static void Must(Round r, bool ok, string text)
    {
        if (!ok) r.Bad("case", text);
    }

    private void Tell(Round r, string extra)
    {
        output.WriteLine(extra);
        output.WriteLine(r.Cause());
        output.WriteLine(string.Join("\n", r.Notes));
        r.AssertClean();
    }

    /// <summary>What the player sees of the mark, instead of the real one; judged is the real one.</summary>
    private sealed class Seen(Repair real, Func<RepairMark?, RepairMark?> change) : IRepair
    {
        public string Name => real.Name;
        public bool Busy => real.Busy;
        public RepairMark? Mark => change(real.Mark);
        public void Offer(RepairKind kind, IReadOnlyList<int> slots) => real.Offer(kind, slots);
        public void Keys(double dt) => real.Keys(dt);
    }

    [Fact]
    [Trait("Suite", "takt")]
    public void Two_repair_everything() => Offered(2);

    [Theory]
    [Trait("Suite", "takt")]
    [Trait("Category", "Long")]
    [InlineData(3)]
    [InlineData(4)]
    public void Crew_repairs_everything(int n) => Offered(n);

    [Fact]
    [Trait("Suite", "takt")]
    [Trait("Category", "Long")]
    public void Nobody_helps_and_it_goes_away_by_itself() => Offered(3, "idle");

    [Fact]
    [Trait("Suite", "takt")]
    [Trait("Category", "Long")]
    public void Twice_beside_the_beat_then_right() => Offered(3, "slip");

    /// <summary>Offers all four kinds to everybody on board, one after the other; the player of the test meets the beat.</summary>
    private void Offered(int n, string? how = null)
    {
        RepairKind[] kinds = [RepairKind.Blitz, RepairKind.Eis, RepairKind.Landung, RepairKind.Crash];
        var told = new Dictionary<Mate, int>();
        var parts = new Dictionary<Mate, Repair>();
        var early = new HashSet<Mate>();
        var took = new List<double>();
        var next = 0;
        double? at = null;
        var extra = "";
        var round = Round.Play(new RoundOptions
        {
            From = "m4/anflug", Until = "m4/wolken", Limit = 300, Crew = [.. CrewTables.Everybody.Take(n)],
        }, r =>
        {
            r.Trouble = true;
            r.OnAdd = c =>
            {
                var real = parts[c] = (Repair)c.Crew.Repair;
                told[c] = 0;
                c.Crew.OnEvent((_, kind, _) =>
                {
                    if (kind == EventKind.Repair) told[c]++;
                });
                if (how == "idle") c.Crew.Repair = new Seen(real, _ => null);
                // Sees the beat half a beat aside for the first two times.
                if (how == "slip") c.Crew.Repair = new Seen(real, m => m is not { } x || real.Missed >= 2 ? m : x with { Off = Math.Abs(x.Off) > 0.5 ? 0 : 0.6 });
            };
        }, r =>
        {
            if (next == 0) foreach (var c in r.Here) if (c.Crew.Repair.Busy) early.Add(c);
            if (r.T <= 25 || next >= kinds.Length || r.Here.Exists(c => c.Crew.Repair.Busy)) return;
            if (at is { } before) took.Add(r.T - before);
            at = r.T;
            foreach (var c in r.Here) c.C.Run(() => c.Crew.Repair.Offer(kinds[next], [.. c.Crew.Active.Select(m => m.Slot)]));
            next++;
        }, r =>
        {
            var pilot = r.All.Find(c => c.Crew.Pilot);
            var work = r.All.FindAll(c => c != pilot);
            Must(r, pilot is not null && parts[pilot].Done == 0, "the pilot has repaired");
            Must(r, early.Count == 0, "something is broken right after casting off");
            foreach (var c in work) Must(r, how == "idle" ? parts[c].Done == 0 : parts[c].Done >= 3, $"slot {c.I} has repaired {parts[c].Done}");
            var sum = work.Sum(c => parts[c].Done);
            foreach (var c in r.All) Must(r, told[c] == sum, $"slot {c.I} has heard of {told[c]} of {sum}");
            Must(r, !r.All.Exists(c => c.G.Input.Mute.Contains("interact")), "F stays mute");
            if (how == "slip") foreach (var c in work) Must(r, parts[c].Missed >= 2, $"slot {c.I} was beside the beat only {parts[c].Missed} times");
            if (how == "idle") Must(r, took.TrueForAll(t => t is > 24 and < 27), "by itself after " + string.Join(", ", took));
            extra = $"repaired {string.Join('/', work.Select(c => parts[c].Done))}, beside {string.Join('/', work.Select(c => parts[c].Missed))}, each {string.Join('/', took.Select(t => $"{t:F1}"))} s";
        });
        Tell(round, extra);
    }

    /// <summary>The pilot crashes, afterwards it rattles for the others and not for them; the same after a hard landing.</summary>
    [Fact]
    [Trait("Suite", "takt")]
    [Trait("Category", "Long")]
    public void Crash_and_hard_landing_rattle_for_the_passengers()
    {
        var got = new HashSet<(int, RepairKind)>();
        var first = new List<string>();
        double hit = 0;
        var hard = false;
        Mate? flew = null;
        var round = Round.Play(new RoundOptions
        {
            From = "m4/wolken", Until = "m5/anflug", Limit = 400, Crew = [.. CrewTables.Everybody.Take(3)],
        }, r => r.Trouble = true, r =>
        {
            foreach (var c in r.Here)
                if (((Repair)c.Crew.Repair).Kind is { } kind and (RepairKind.Crash or RepairKind.Landung) && got.Add((c.I, kind))) first.Add($"{kind} slot {c.I} after {r.T - hit:F1} s");
            if (hit == 0 && r.T > 12 && r.Pilot?.G.Mode == "flight")
            {
                hit = r.T;
                flew = r.Pilot;
                flew.C.Run(() => flew.G.Events.Emit("crash", new SpeedEvent(20)));
            }
            if (hit == 0 || r.T <= hit + 18 || hard) return;
            hard = true;
            foreach (var c in r.Here) c.C.Run(() => c.G.Events.Emit("touchdown", new Touchdown(6, true)));
        }, r =>
        {
            Must(r, hit > 0, "no crash");
            foreach (var c in r.All)
                foreach (var kind in (RepairKind[])[RepairKind.Crash, RepairKind.Landung])
                    Must(r, got.Contains((c.I, kind)) == (c != flew), $"{kind}: slot {c.I} {(got.Contains((c.I, kind)) ? "has it" : "has nothing")}");
        });
        Tell(round, string.Join(", ", first));
    }
}
