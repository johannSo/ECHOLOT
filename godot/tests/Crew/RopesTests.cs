using Echolot.Core;
using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Tests.Crew;

/// <summary>The rules of src/crew/ropes.ts and the crew branches of src/game/storm.ts one by one (CREW.md 4, 6.2); whole storms are in <see cref="StormSuiteTests"/>.</summary>
[Collection("Language")]
public sealed class RopesTests
{
    private const double Dt = PartBench.Dt;

    /// <summary>All on foot on a smooth Titan around a mast 30 m north of the ship.</summary>
    private sealed class Shore
    {
        public readonly PartBench B;
        public readonly Storm Storm;
        public readonly Ropes Ropes;
        public readonly DVec3 Mast;
        public readonly List<(double T, string Kind, int? N)> Log = [];
        /// <summary>Every rope that has begun to creak, and the time shown then.</summary>
        public readonly List<int> Creaks = [];
        private int? _was;
        public FakeCrew Crew => B.Crew;
        public double Since => Storm.Since;

        public Shore(int players = 3, int me = 0, bool host = true, string resist = "normal")
        {
            B = new PartBench(players, me, pilot: -1, body: "titan", alt: 3, height: _ => 0);
            Crew.Host = host;
            B.G.Settings.Resist = resist;
            Storm = new Storm(B.G);
            Ropes = (Ropes)Crew.Ropes;
            B.G.InsertBefore("story", Storm, Ropes);
            _ = Storm.Init();
            B.G.Ship.Landed = true;
            B.Outside(0, 28);
            Mast = B.Ground(0, 30);
            for (var i = 0; i < players; i++) if (i != me) B.Friend(i, B.Ground(-3 + 2 * i, 24));
            B.G.Events.On<StormEvent>("storm", e => Log.Add((Since, e.Kind, e.N)));
        }

        /// <summary>The storm begins with all three anchors set, and arrives in so many seconds.</summary>
        public Shore Begin(double seconds = 2, bool set = true)
        {
            Storm.Begin(Mast, seconds);
            for (var i = 0; i < 3 && set; i++) Assert.True(Storm.Set(i));
            return this;
        }

        public void Step()
        {
            B.Step();
            if (Ropes.Creak is { } i && _was != i) Creaks.Add(i);
            _was = Ropes.Creak;
        }

        public void Run(double seconds)
        {
            for (var i = 0; i < (int)Math.Round(seconds / Dt); i++) Step();
        }

        public bool Until(Func<bool> condition, double seconds)
        {
            for (double t = 0; t < seconds; t += Dt)
            {
                if (condition()) return true;
                Step();
            }
            return condition();
        }

        public int Creaking()
        {
            Assert.True(Until(() => Ropes.Creak is not null, 12), "no rope creaked");
            return Ropes.Creak!.Value;
        }

        public int Count(string kind) => Log.Count(e => e.Kind == kind);

        /// <summary>A friend stands there and holds F, or not.</summary>
        public void Holds(int slot, DVec3 at, bool on = true)
        {
            Crew[slot].Body!.Pos = at;
            Crew.Shown[slot] = new Figure { Hold = on };
        }

        /// <summary>What the host says.</summary>
        public StormPacket Hear(Func<StormPacket, StormPacket>? change = null)
        {
            var p = new StormPacket { Phase = Storm.Phase, Fixed = [true, true, true], T = Crew.Clock - Since };
            p = change?.Invoke(p) ?? p;
            Crew.Put(Feeds.Storm, p);
            return p;
        }
    }

    // ---------- Creaking ----------

    [Theory]
    [InlineData(1, 0)]
    [InlineData(2, 2)]
    [InlineData(3, 3)]
    [InlineData(4, 3)]
    public void So_many_ropes_creak_if_all_are_tightened(int players, int creaks)
    {
        var y = new Shore(players).Begin();
        y.Until(() =>
        {
            if (y.Ropes.Creak is { } i) y.Ropes.Tighten(i);
            return false;
        }, 16);
        Assert.Equal(creaks, y.Creaks.Count);
        Assert.Equal(creaks, y.Creaks.Distinct().Count());
        Assert.Equal((0, "vorbei"), (y.Count("fall"), y.Storm.Phase));
        Assert.True(y.Storm.Done);
    }

    [Fact]
    public void A_rope_creaks_for_4_seconds_and_the_second_missed_one_brings_the_mast_down()
    {
        var y = new Shore(4).Begin();
        // A friend stands at each anchor, but nobody pulls.
        for (var i = 0; i < 3; i++) y.Holds(i + 1, y.Storm.Anchors[i], false);
        var first = y.Creaking();
        Assert.InRange(y.Since, 1.2, 1.3);
        var from = y.Since;
        Assert.True(y.Until(() => y.Ropes.Creak is null, 12));
        // 0.4 s more for the network.
        Assert.InRange(y.Since - from, 4.35, 4.5);
        Assert.Contains("repair_miss", y.Crew.Sound.Played);
        Assert.Equal((0, false), (y.Count("fall"), y.Storm.Fallen));
        var second = y.Creaking();
        Assert.NotEqual(first, second);
        Assert.True(y.Until(() => y.Storm.Fallen, 12));
        Assert.Equal((1, second), (y.Count("fall"), y.Storm.Loose));
        Assert.False(y.Storm.Fixed[second]);
        Assert.Null(y.Ropes.Creak);
        Assert.True(y.Until(() => y.Storm.Pose == MastPose.Lies, 15));
        // It creaks no more in this storm, not even once it stands again.
        y.Creaks.Clear();
        Assert.True(y.Storm.Raise());
        y.Run(3);
        Assert.True(y.Storm.Set(second));
        y.Run(6);
        Assert.Empty(y.Creaks);
    }

    [Fact]
    public void Calm_it_never_falls()
    {
        var y = new Shore(resist: "ruhig").Begin();
        y.Run(25);
        Assert.InRange(y.Creaks.Count, 2, 3);
        Assert.Equal(0, y.Count("fall"));
        Assert.True(y.Storm.Done);
    }

    [Fact]
    public void Only_the_host_says_that_a_rope_is_tight()
    {
        var y = new Shore().Begin();
        var i = y.Creaking();
        y.Ropes.Tighten((i + 1) % 3);
        Assert.Equal(i, y.Ropes.Creak);
        Assert.False(y.Storm.Done);
        y.Ropes.Tighten(i);
        Assert.Null(y.Ropes.Creak);
        // At least 0.9 s of rest.
        var from = y.Since;
        y.Creaking();
        Assert.InRange(y.Since - from, 0.9, 1);

        var guest = new Shore(me: 1, host: false).Begin();
        guest.Hear(p => p with { Creak = 1, CreakT = 4 });
        guest.Step();
        Assert.Equal(1, guest.Ropes.Creak);
        guest.Ropes.Tighten(1);
        Assert.Equal(1, guest.Ropes.Creak);
    }

    [Fact]
    public void Two_hold_and_one_tightens_whoever_pulls_already_has_a_moment_more()
    {
        double Lasts(bool pulls)
        {
            var y = new Shore().Begin();
            var i = y.Creaking();
            var from = y.Since;
            y.Holds(1, y.Storm.Anchors[i], pulls);
            Assert.True(y.Until(() => y.Ropes.Creak is null, 14));
            return y.Since - from;
        }

        // 1 s instead of 0.4 s after the time.
        Assert.Equal(0.6, Lasts(true) - Lasts(false), 0.05);
    }

    [Fact]
    public void Nobody_counts_down_while_packets_are_missing()
    {
        var y = new Shore().Begin();
        var i = y.Creaking();
        y.Crew[1].Gap = 1.5;
        y.Run(11);
        Assert.Equal(i, y.Ropes.Creak);
        y.Crew[1].Gap = 0;
        Assert.True(y.Until(() => y.Ropes.Creak is null, 11));
    }

    [Fact]
    public void Nothing_creaks_and_no_time_passes_while_nobody_is_outside()
    {
        var y = new Shore().Begin();
        y.Run(1);
        for (var i = 0; i < 3; i++) y.Crew[i].Body = null;
        var since = y.Since;
        y.Run(5);
        Assert.Equal(since, y.Since);
        Assert.Empty(y.Creaks);
        // One is enough, even if it is not me.
        y.B.Friend(2, y.B.Ground(3, 24));
        y.Run(5);
        Assert.InRange(y.Since - since, 4.9, 30);
        Assert.NotEmpty(y.Creaks);
    }

    // ---------- Mast ----------

    [Fact]
    public void Somebody_holds_the_mast_it_sways_half_as_much_and_the_rope_holds_longer()
    {
        (double Sway, double Time) Of(bool held)
        {
            var y = new Shore().Begin();
            y.Holds(1, y.Mast, held);
            y.Holds(2, y.Mast, false);
            y.Step();
            Assert.Equal(held, y.Ropes.Steady);
            y.Creaking();
            var time = y.Crew.Feed(Feeds.Storm)!.CreakT;
            double most = 0;
            y.Until(() =>
            {
                if (y.Ropes.Creak is { } i) y.Ropes.Tighten(i);
                most = Math.Max(most, 2 * Math.Acos(Math.Min(1, Math.Abs(y.Storm.MastTurn.W))));
                return y.Since > 10;
            }, 12);
            return (most, time);
        }

        var (sway, time) = Of(false);
        var (less, longer) = Of(true);
        Assert.InRange(less / sway, 0.3, 0.75);
        Assert.Equal(1.5, longer - time, 0.05);
    }

    [Fact]
    public void Place_at_the_foot_of_the_mast()
    {
        var y = new Shore(4);
        var things = y.B.G.Get<Interact>("interact")!;
        Assert.False(things.Has("mast_halten"));
        y.Begin(seconds: 12);
        Assert.True(things.Has("mast_halten"));
        y.B.Eva.SetPose(y.B.Ground(0, 29.2));
        y.Step();
        // Only when the front is close.
        Assert.NotEqual("mast_halten", things.Current?.Id);
        Assert.True(y.Until(() => things.Current?.Id == "mast_halten", 9));
        Assert.True(y.Storm.Left < 8);
        Assert.Equal("Mast festhalten", things.Current!.Label());
        Assert.False(y.Ropes.Steady);
        y.B.Keys["interact"] = 1;
        y.Run(0.2);
        Assert.True(y.Ropes.Steady);
        y.B.Keys.Remove("interact");
        y.Run(0.4);
        Assert.False(y.Ropes.Steady);
        y.Storm.End();
        y.Step();
        Assert.False(things.Has("mast_halten"));
        Assert.Null(y.Crew.Feed(Feeds.Storm));
    }

    [Fact]
    public void Hands_that_raise_the_mast()
    {
        var y = new Shore(4).Begin();
        Assert.Equal(1, y.Ropes.Hands);
        y.B.Eva.SetPose(y.Mast);
        y.Step();
        Assert.Equal(1, y.Ropes.Hands);
        y.Holds(1, y.Mast);
        y.Holds(2, y.Mast, false);
        y.Holds(3, y.B.Ground(0, 26));
        Assert.Equal(3, y.Ropes.Hands);
    }

    [Fact]
    public void Places_ropes_first_then_the_foot()
    {
        var y = new Shore(4, me: 3).Begin();
        // Whoever has set an anchor stays there; the others get what is left.
        y.Crew.Settle("anker_0", new Rec(2, []));
        y.Crew.Settle("anker_1", new Rec(2, []));
        y.Crew.Settle("anker_2", new Rec(0, []));
        var goal = y.Ropes.Goal()!;
        Assert.Equal(("use", "mast_halten"), (goal.Kind, goal.Id));
        Assert.Equal("Den Mast am Fuß festhalten: Er schwankt nur halb so viel", y.Ropes.Text());
        Assert.Equal("F  gedrückt halten", y.Ropes.Hint());
        Assert.Same(goal, y.Ropes.Goal());
        // Slot 1 has the rope between; if they go, it is mine.
        y.Crew[1].Body = null;
        goal = y.Ropes.Goal()!;
        Assert.Equal("walk", goal.Kind);
        Assert.Equal(y.Storm.Anchors[1], goal.Pos!());
        Assert.Equal("An deinem Seil bleiben und hinhören", y.Ropes.Text());
        Assert.Equal("Wenn es knarrt: hin und F halten", y.Ropes.Hint());
        y.Creaking();
        Assert.Equal("F  am knarrenden Seil halten", y.Ropes.Hint());
        y.Storm.Topple();
        Assert.Null(y.Ropes.Goal());
        Assert.Null(y.Ropes.Text());
        Assert.Null(y.Ropes.Hint());
    }

    // ---------- Guests and another host ----------

    [Fact]
    public void A_guest_takes_the_clock_the_rope_and_the_fall_from_the_host()
    {
        var y = new Shore(me: 1, host: false).Begin(seconds: 20);
        y.Hear(p => p with { Phase = "da", T = y.Crew.Clock - 3, Creak = 2, CreakT = 5 });
        y.Step();
        Assert.Equal(3, y.Since, 0.05);
        Assert.Equal("da", y.Storm.Phase);
        Assert.Equal(1, y.Count("front"));
        Assert.Equal(2, y.Ropes.Creak);
        // It runs on without new packets.
        y.Run(1);
        Assert.Equal(4, y.Since, 0.05);
        y.Hear(p => p with { Creak = null, Missed = 1 });
        y.Step();
        Assert.Null(y.Ropes.Creak);
        y.Hear(p => p with { State = (int)MastPose.Falls, Loose = 1, Fixed = [true, false, true], Missed = 2, FallX = -1, FallY = 0 });
        y.Step();
        Assert.Equal((1, 1, MastPose.Falls), (y.Count("fall"), y.Storm.Loose, y.Storm.Pose));
        Assert.True(y.Until(() => y.Storm.Lean > 1, 5));
        // Against the wind, because the host says so.
        var up = y.Mast.Normalized();
        var tip = up.Rotate(y.Storm.MastTurn);
        Assert.True(tip.Dot(y.Storm.Dir) < -0.8);
        Assert.Equal((-1, 0), (Math.Round(y.Storm.Falling.X, 6), Math.Round(y.Storm.Falling.Y, 6)));
    }

    [Fact]
    public void It_fell_only_here_the_mast_stands_again()
    {
        var y = new Shore(me: 1, host: false).Begin();
        y.Hear();
        y.Step();
        y.Storm.Topple();
        y.Run(1);
        Assert.True(y.Storm.Fallen);
        y.Run(1);
        Assert.Equal((false, MastPose.Stands, 0.0), (y.Storm.Fallen, y.Storm.Pose, y.Storm.Lean));
    }

    [Fact]
    public void Whoever_comes_late_takes_over_what_holds()
    {
        var y = new Shore(me: 1, host: false).Begin(set: false);
        y.Hear(p => p with { Fixed = [true, false, true] });
        y.Run(1.2);
        Assert.Equal([false, false, false], y.Storm.Fixed);
        y.Run(0.6);
        Assert.Equal([true, false, true], y.Storm.Fixed);
        // Lies already.
        y = new Shore(me: 1, host: false).Begin(set: false);
        y.Hear(p => p with { State = (int)MastPose.Lies, Loose = 0, Lean = 1.5, FallX = 1, Fixed = [false, false, false] });
        y.Step();
        Assert.Equal((true, MastPose.Lies, 1.5, 0), (y.Storm.Fallen, y.Storm.Pose, y.Storm.Lean, y.Storm.Loose));
    }

    [Fact]
    public void Two_guests_do_not_topple_the_mast_themselves()
    {
        var y = new Shore(me: 1, host: false).Begin(set: false);
        y.Hear(p => p with { Fixed = [false, false, false] });
        y.Run(8);
        Assert.Equal((1, 0), (y.Count("creak"), y.Count("fall")));
        // As host it does so at once.
        y.Crew.Host = true;
        y.Run(0.2);
        Assert.Equal(1, y.Count("fall"));
    }

    [Fact]
    public void A_new_host_goes_on_with_the_rope_that_creaks()
    {
        var y = new Shore(me: 1, host: false).Begin(seconds: 20);
        y.Hear(p => p with { Phase = "da", T = y.Crew.Clock - 3, Creak = 2, CreakT = 4, Missed = 1 });
        y.Step();
        y.Crew[0].Lost = true;
        y.Crew[0].Body = null;
        y.Crew.Host = true;
        y.Step();
        Assert.Equal(2, y.Ropes.Creak);
        Assert.True(y.Until(() => y.Storm.Fallen, 5));
        Assert.Equal(2, y.Storm.Loose);
    }

    // ---------- Signs ----------

    [Fact]
    public void Time_it_still_holds_as_a_line_and_the_rope_that_flaps()
    {
        var y = new Shore().Begin();
        y.Step();
        Assert.DoesNotContain("mission", y.B.Ui.Prompts.Keys);
        var i = y.Creaking();
        y.Run(0.5);
        var (text, opts) = y.B.Ui.Prompts["mission"];
        Assert.Equal("Seil knarrt", text);
        Assert.InRange(opts!.Progress!.Value, 0.8, 0.95);
        Assert.Contains("creak", y.Crew.Sound.Played);
        Assert.InRange(y.Ropes.Stir(i), 0.85, 1);
        Assert.Equal(0, y.Ropes.Stir((i + 1) % 3));
        // The picture: a longer rope sags.
        double Sag(int w)
        {
            var points = y.Storm.Rig!.Points;
            const int n = MastRig.Segments + 1;
            return points[w * n + 12].DistanceTo(points[w * n].Lerp(points[w * n + 24], 0.5));
        }

        Assert.True(Sag(i) > 2 * Sag((i + 1) % 3), $"{Sag(i):F3} m, {Sag((i + 1) % 3):F3} m");
        y.Ropes.Tighten(i);
        y.Step();
        Assert.DoesNotContain("mission", y.B.Ui.Prompts.Keys);
        y.Run(0.6);
        Assert.InRange(y.Ropes.Stir(i), 0, 0.02);
    }

    [Fact]
    public void Broken_packets_do_no_harm()
    {
        var y = new Shore(me: 1, host: false).Begin();
        var random = new RandomPackets(9);
        for (var i = 0; i < 1500; i++)
        {
            var p = Wire.DecodeFight(Wire.EncodeFight(random.Storm() with { T = random.Bit() ? y.Crew.Clock - 3 : random.Next() * 4e6 }, null))!.Value.Storm;
            y.Crew.Put(Feeds.Storm, p);
            y.Step();
            Assert.True(double.IsFinite(y.Since) && double.IsFinite(y.Storm.Lean) && double.IsFinite(y.Storm.Gust));
            Assert.True(y.Ropes.Creak is null or >= 0 and <= 2);
        }
        y.Hear(p => p with { Phase = "da", T = y.Crew.Clock - 5 });
        y.Run(3);
        Assert.Equal((false, MastPose.Stands), (y.Storm.Fallen, y.Storm.Pose));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_frame_in_which_nothing_happens_allocates_nothing(bool host)
    {
        var y = new Shore(4, me: 1, host: host).Begin();
        if (!host) y.Hear(p => p with { Phase = "da", T = y.Crew.Clock - 1.5, Creak = 1, CreakT = 9 });
        y.Creaking();
        y.Holds(2, y.Mast);
        y.B.Friend(3, y.Storm.Anchors[0]);
        y.Run(0.3);
        IGameSystem ropes = y.Ropes;
        int frames = 0, free = 0;
        for (var i = 0; i < 60; i++)
        {
            y.Crew.Clock += Dt;
            var before = GC.GetAllocatedBytesForCurrentThread();
            y.Storm.Update(Dt);
            ropes.Update(Dt);
            y.Storm.Late(Dt);
            ropes.Late(Dt);
            frames++;
            if (GC.GetAllocatedBytesForCurrentThread() == before) free++;
        }
        // The line with the time changes some twenty times in a row of frames, the sound comes once a second.
        Assert.True(free >= frames - 25, $"{free} of {frames} frames");
    }
}
