using Echolot.Core;
using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Tests.Crew;

/// <summary>The rules of src/crew/brawl.ts one by one (CREW.md 4, 6.1); whole fights are in <see cref="BrawlRoundTests"/>.</summary>
public sealed class BrawlTests : IDisposable
{
    private readonly TaskQueue _queue = TaskQueue.Current;

    /// <summary>A game leaves its queue on the thread; the next test there would report its errors to it.</summary>
    public void Dispose() => TaskQueue.Current = _queue;

    private const double Dt = PartBench.Dt;

    /// <summary>A prospector north of three friends on foot on a smooth Mars, with the brawl in the loop.</summary>
    private sealed class Yard
    {
        public readonly PartBench B;
        public readonly Brawl Brawl;
        public readonly Machines M;
        public readonly Prospector X;
        public readonly List<(double T, string Kind, int? N)> Log = [];
        /// <summary>Clock of the crew.</summary>
        public double Now => B.Crew.Clock;
        public FakeCrew Crew => B.Crew;

        public Yard(int players = 3, int me = 1, bool alone = false)
        {
            B = new PartBench(players, me, pilot: -1, body: "mars", alt: 3, height: _ => 0);
            Brawl = (Brawl)Crew.Brawl;
            B.G.InsertBefore("story", Brawl);
            B.Outside(0, 0);
            for (var i = 0; i < players; i++) if (i != me) B.Friend(i, B.Ground(alone ? 900 + 10 * i : 4 * (i - me), -2));
            var at = B.Ground(0, 12);
            M = B.G.Get<Machines>("machines")!;
            X = M.Spawn(new MachineOrder("mars", "mars", 3, At: () => at));
            B.G.Events.On<MachineEvent>("machine", e => Log.Add((Now, e.Kind, e.N)));
        }

        public int Count(string kind) => Log.Count(e => e.Kind == kind);

        /// <summary>Slot 0 computes the machine and says this, sent now.</summary>
        public MachinePacket Hear(MachinePhase phase, double since, Func<MachinePacket, MachinePacket>? change = null, int slot = 0)
        {
            var p = new MachinePacket
            {
                Id = "mars", Phase = phase, Awake = phase != MachinePhase.Sleep, Battery = true, Need = 5, Target = 0, T = since, Pos = B.Ground(0, 12),
                Fwd = MathX.EastNorth(B.G.Ship.Pos.Normalized()).North * -1, Listen = MachineRules.Listen,
            };
            p = change?.Invoke(p) ?? p;
            Crew.Others.RemoveAll(x => x.Slot == slot);
            Crew.Others.Add(new Rival(slot, Now, p));
            return p;
        }

        /// <summary>Nobody else computes: after a moment this computer does.</summary>
        public Yard Own()
        {
            Crew.Host = true;
            B.Run(0.5);
            Assert.True(Brawl.Owns("mars"));
            return this;
        }

        public bool Until(Func<bool> condition, double seconds)
        {
            for (double t = 0; t < seconds; t += Dt)
            {
                if (condition()) return true;
                B.Step();
            }
            return condition();
        }
    }

    [Theory]
    [InlineData(1, 3)]
    [InlineData(2, 4)]
    [InlineData(3, 5)]
    [InlineData(4, 5)]
    public void Need_goes_by_the_head_count(int players, int need)
    {
        var y = new Yard(players, me: 0).Own();
        y.M.Wake("mars");
        y.B.Step();
        Assert.Equal(need, y.X.Need);
    }

    [Fact]
    public void Nearest_one_takes_over_only_if_nobody_computes()
    {
        var y = new Yard();
        // The host is outside nearby: this machine is theirs, whoever is closer.
        y.B.Run(1);
        Assert.False(y.Brawl.Owns("mars"));
        // The host is on board: the nearest one.
        y.Crew[0].Body = null;
        y.B.Run(1);
        Assert.True(y.Brawl.Owns("mars"));
        // The host computes too: the higher rank goes on, the hits of both count.
        y.Hear(MachinePhase.Drive, y.Now, p => p with { Hits = 2 });
        y.B.Step();
        Assert.False(y.Brawl.Owns("mars"));
        Assert.Equal(2, y.X.Hits);
        Assert.Equal(5, y.X.Need);
    }

    [Fact]
    public void Waking_goes_to_whoever_computes()
    {
        var y = new Yard();
        y.Hear(MachinePhase.Sleep, 0);
        y.B.Step();
        y.M.Wake("mars");
        Assert.False(y.X.Awake);
        Assert.Equal([1], y.Crew.Claims("wach_mars"));
        y.Hear(MachinePhase.Drive, y.Now + MachineRules.Start);
        y.B.Step();
        Assert.True(y.X.Awake);
        Assert.Empty(y.Crew.Claims("wach_mars"));
        Assert.Equal(1, y.Count("wake"));

        // And the one who computes hears of it.
        var own = new Yard(me: 0).Own();
        own.Crew.Claims("wach_mars", 2);
        own.B.Step();
        Assert.True(own.X.Awake);
    }

    /// <summary>One single packet, then only the clock: the blows come at the same moment as at the owner.</summary>
    [Fact]
    public void Follower_runs_by_the_common_clock()
    {
        var y = new Yard();
        var start = y.Now;
        y.Hear(MachinePhase.Drive, start);
        y.B.Run(MachineRules.Drive + MachineRules.Anchor + MachineRules.Hammer + 0.5);
        Assert.Equal(MachinePhase.Listen, y.X.Phase);
        Assert.True(y.X.Open);
        var hammer = start + MachineRules.Drive + MachineRules.Anchor;
        var blows = y.Log.Where(e => e.Kind == "blow").ToList();
        Assert.Equal(MachineRules.Blows.Length, blows.Count);
        for (var i = 0; i < blows.Count; i++) Assert.InRange(blows[i].T - hammer - MachineRules.Blows[i], -1e-9, Dt + 1e-9);
        Assert.Equal("wake anchor blow blow blow ring listen", string.Join(' ', y.Log.Where(e => e.Kind is not ("drive" or "struck")).Select(e => e.Kind)));
        // It never closes the horn by itself: only the owner knows how long it listens.
        y.B.Run(1);
        Assert.Equal(MachinePhase.Listen, y.X.Phase);
    }

    [Fact]
    public void Whoever_hears_late_of_a_blow_is_not_punished()
    {
        var y = new Yard();
        y.Hear(MachinePhase.Hammer, y.Now - MachineRules.Blows[^1] - 0.3);
        y.B.Step();
        Assert.Equal(0, y.Count("ring"));
        y.B.Run(1);
        Assert.Equal(0, y.Count("struck"));
    }

    [Fact]
    public void Hits_and_the_end_only_grow()
    {
        var y = new Yard();
        y.Hear(MachinePhase.Listen, y.Now, p => p with { Hits = 3 });
        y.B.Step();
        y.Hear(MachinePhase.Listen, y.Now, p => p with { Hits = 1 });
        y.B.Step();
        Assert.Equal(3, y.X.Hits);
        Assert.Equal(3, y.Count("hit"));
        y.Hear(MachinePhase.Off, 0, p => p with { Hits = 5, Off = true, Awake = false });
        y.B.Step();
        Assert.True(y.X.Off);
        y.Hear(MachinePhase.Drive, y.Now, p => p with { Hits = 2 });
        y.B.Run(1);
        Assert.True(y.X.Off);
        Assert.Equal(1, y.Count("off"));
    }

    [Fact]
    public void Loudest_one_is_hunted_and_the_roles_follow()
    {
        var y = new Yard(4, me: 0).Own();
        y.Crew[2].Noise = 1;
        // Behind the machine, close to its stern.
        y.Crew[3].Body!.Pos = y.X.Pos.AddScaled(y.X.Fwd, -2);
        y.M.Wake("mars");
        y.B.Step();
        Assert.Equal(2, y.Brawl.Target("mars"));
        Assert.True(y.Until(() => y.X.Phase == MachinePhase.Drive && y.X.T > 0, 5));
        Assert.Equal(Part.Strahl, y.Brawl.Part("mars"));
        // A little louder is not enough, clearly louder is; it changes only before driving off or anchoring.
        y.Crew[2].Noise = 0;
        y.Crew[0].Noise = 1;
        Assert.Equal(2, y.Brawl.Target("mars"));
        Assert.True(y.Until(() => y.X.Phase == MachinePhase.Hammer, 5));
        Assert.Equal(0, y.Brawl.Target("mars"));
        Assert.Equal(Part.Krach, y.Brawl.Part("mars"));
        Loc.Here = Lang.De;
        Assert.Equal("Schürfer · hört dich", y.Brawl.Label(y.X));
        Loc.Here = null;
    }

    /// <summary>The label is asked for in every frame, so it is built only once for each name.</summary>
    [Fact]
    public void Label_names_the_one_it_hears()
    {
        var y = new Yard();
        try
        {
            Loc.Here = Lang.En;
            y.Hear(MachinePhase.Drive, y.Now, p => p with { Target = 2 });
            y.B.Step();
            Assert.Equal("Prospector · hears Cem", y.Brawl.Label(y.X));
            Assert.Same(y.Brawl.Label(y.X), y.Brawl.Label(y.X));
            Loc.Here = Lang.De;
            Assert.Equal("Schürfer · hört Cem", y.Brawl.Label(y.X));
            y.Hear(MachinePhase.Drive, y.Now, p => p with { Held = true });
            y.B.Step();
            Assert.Equal("Schürfer · festgehalten", y.Brawl.Label(y.X));
        }
        finally
        {
            Loc.Here = null;
        }
    }

    [Fact]
    public void Beams_add_up_and_held_from_behind_it_takes_two_hits()
    {
        var y = new Yard(me: 0).Own();
        y.M.Wake("mars");
        Assert.True(y.Until(() => y.X.Phase == MachinePhase.Hammer, 9));
        y.Crew.Claims("halt_mars", 1);
        Assert.True(y.Until(() => y.X.Open, 3));
        Assert.Equal(MachineRules.Listen + BrawlRules.Plus, y.X.ListenTime, 9);
        // One alone fills 0.9, two together (1 + 0.6 times) enough for a hit.
        y.Crew[1].Beam = 16;
        y.Crew[1].Fill = 0.9;
        y.B.Step();
        Assert.Equal(0.9, y.X.Fill, 6);
        y.Crew[2].Beam = 16;
        y.Crew[2].Fill = 0.5;
        y.B.Step();
        Assert.Equal(1, y.X.Hits);
        Assert.True(y.X.Open, "it cannot close the horn");
        // The same shares do not count again before their sender has heard of the hit.
        y.B.Run(0.3);
        Assert.Equal(1, y.X.Hits);
        y.Crew[1].Fill = y.Crew[2].Fill = 0;
        y.B.Step();
        y.Crew[1].Fill = 1;
        y.B.Step();
        Assert.Equal(2, y.X.Hits);
    }

    [Fact]
    public void Own_beam_goes_into_the_packet()
    {
        var y = new Yard();
        y.Hear(MachinePhase.Listen, y.Now);
        y.B.Step();
        for (var i = 0; i < 6; i++)
        {
            y.Brawl.Shoot(y.X, Dt);
            y.B.Step();
        }
        Assert.Equal(16, y.Crew.My.Beam);
        Assert.Equal(6 * Dt / MachineRules.Beam, y.Crew.My.Fill, 6);
        y.Brawl.Spill();
        y.B.Run(0.2);
        Assert.Equal(0, y.Crew.My.Beam);
        Assert.Null(y.Crew.Feed(Feeds.Machines));
    }

    [Fact]
    public void Packet_of_the_owner_says_everything()
    {
        var y = new Yard(me: 0).Own();
        y.M.Wake("mars");
        Assert.True(y.Until(() => y.X.Ring >= 0, 9));
        var p = Assert.Single(y.Crew.Feed(Feeds.Machines)!);
        Assert.Equal(("mars", MachinePhase.Hammer, true, false, 5), (p.Id, p.Phase, p.Awake, p.Off, p.Need));
        Assert.Equal(y.Now - y.X.T, p.T, 9);
        Assert.Equal(y.Now - y.X.Ring, p.Ring!.Value, 9);
        Assert.Equal((y.X.Pos, y.X.Fwd, y.X.ListenTime), (p.Pos, p.Fwd, p.Listen));
        // On the way it stays what it is, but for the rounding.
        var back = Wire.DecodeMachine(Wire.EncodeMachine(p))!;
        Assert.Equal((p.Phase, p.Hits, p.Need, p.Target), (back.Phase, back.Hits, back.Need, back.Target));
        Assert.Equal(p.T, back.T, 3);
    }

    [Fact]
    public void Two_never_stand_in_each_other()
    {
        var y = new Yard();
        y.B.Friend(0, y.B.Eva.Pos);
        y.B.Run(3);
        Assert.InRange(y.B.Eva.Pos.DistanceTo(y.Crew[0].Body!.Pos), 0.6, 0.8);
        // Whoever sits in the ship or floats above does not count.
        var free = y.B.Eva.Pos;
        y.Crew[0].Station = Station.Down;
        y.Crew[0].Body!.Pos = free;
        y.B.Run(1);
        Assert.InRange(y.B.Eva.Pos.DistanceTo(free), 0, 0.01);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Nothing_is_allocated_per_frame(bool own)
    {
        var y = new Yard(me: own ? 0 : 1);
        if (own) y.Own().M.Wake("mars");
        else y.Hear(MachinePhase.Drive, y.Now);
        Assert.True(y.Until(() => y.X.Phase == MachinePhase.Listen && y.X.T > 0.1, 9));
        Frames(5);
        var before = GC.GetAllocatedBytesForCurrentThread();
        Frames(30);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(MachinePhase.Listen, y.X.Phase);

        void Frames(int n)
        {
            for (var i = 0; i < n; i++)
            {
                y.Crew.Clock += Dt;
                y.M.Update(Dt);
                y.Brawl.Shoot(y.X, Dt / 100);
                y.Brawl.Update(Dt);
            }
        }
    }

    /// <summary>Whatever passes the check of the packets must not throw and not leave anything behind that is not a number.</summary>
    [Fact]
    public void Hostile_packets_do_no_harm()
    {
        var y = new Yard();
        var r = new Rng(5);
        var up = y.B.G.Ship.Pos.Normalized();
        DVec3[] ahead = [DVec3.Zero, up, up * -1, new(1, 0, 0)];
        double[] times = [0, 1e-9, y.Now, 1e6, 4294967, -5];
        for (var i = 0; i < 600; i++)
        {
            y.Hear((MachinePhase)(int)(r.Next() * 6), times[(int)(r.Next() * times.Length)], p => p with
            {
                Awake = r.Next() < 0.7, Off = r.Next() < 0.01, Open = r.Next() < 0.5, Hits = (int)(r.Next() * 3), Need = (int)(r.Next() * 21), Held = r.Next() < 0.5,
                Target = r.Next() < 0.5 ? 3 : null, Fwd = ahead[(int)(r.Next() * ahead.Length)], Ring = r.Next() < 0.5 ? 1e6 : null, Listen = r.Next() * 65,
                Horn = r.Next() * 6 - 3, Speed = r.Next() * 2.5, Pos = p.Pos * (0.9 + 0.2 * r.Next()),
            });
            if (r.Next() < 0.1) y.Crew.Others.Clear();
            y.B.Run(0.1);
            Assert.True(double.IsFinite(y.X.Pos.Length + y.X.Fwd.Length + y.X.Nrm.Length + y.X.HornYaw + y.X.V + y.X.Fill + y.X.WayLeft + y.X.WayRight), $"round {i}");
            Assert.True(double.IsFinite(y.B.Eva.Pos.Length));
        }
    }
}
