using Echolot.Core.Audio;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Xunit.Abstractions;
using static Echolot.Tests.ActionKit;

namespace Echolot.Tests.Audio;

/// <summary>
/// Port of tests/action_sound.ts, tests of the same names: fight, building and thrills with the real systems and the real sound
/// direction, whose silent engine writes down what is played.
/// </summary>
public sealed class ActionSoundTests(ITestOutputHelper output) : IDisposable
{
    /// <summary>The next test on this thread finds the beat as it was.</summary>
    public void Dispose() => Rhythm.Reset();

    private const double Dt = 1 / 60.0;

    private sealed class Hit
    {
        public required string Id;
        public required double T;
        public required PlayOptions O;
        public double? Stopped;
        public double At => O.At ?? 0;
        public double From => O.From ?? 0;
        public bool Odd => !double.IsFinite((O.Gain ?? 1) + (O.Pan ?? 0) + (O.Lowpass ?? 0) + From + At) || Math.Abs(O.Pan ?? 0) > 1;
    }

    private sealed class Notes(GameCore g) : SilentEngine(g)
    {
        public readonly List<Hit> Hits = [];
        public readonly Dictionary<string, (double Max, double Now)> Loops = [];
        public readonly Dictionary<string, double> Layers = [];
        public readonly List<double> Contact = [];

        public IEnumerable<Hit> All(string id, Category? bus = null) => Hits.Where(h => h.Id == id && (bus is null || h.O.Bus == bus));
        public double Danger => Layers.GetValueOrDefault("danger");
        public (double Max, double Now) Loop(string key) => Loops.GetValueOrDefault(key);

        public override IShot Play(string id, in PlayOptions o = default)
        {
            var hit = new Hit { Id = id, T = Now, O = o };
            Hits.Add(hit);
            return new Shot(this, hit);
        }

        protected override void OnLoop(string id, string key, in LoopSettings p)
        {
            if (p.Gain is { } gain) Loops[key] = (Math.Max(Loop(key).Max, gain), gain);
        }

        public override void SetLayer(string id, double gain, double seconds = 2.4) => Layers[id] = gain;
        public override void SetContact(double v) => Contact.Add(v);

        private sealed class Shot(Notes notes, Hit hit) : IShot
        {
            public void Stop(double fade = 0.2) => hit.Stopped = notes.Now;
        }
    }

    /// <summary>Gives a running game its sound.</summary>
    private static (Sound Sound, Notes Notes) Hear(StoryBench b)
    {
        var notes = new Notes(b.G);
        return (b.G.Add(new Sound(b.G, notes, new Rng(1))), notes);
    }

    private sealed record Duel(StoryBench B, Notes Notes, Prospector X, List<(string Kind, double T, double Distance)> Events, double Heat);

    private static Duel Fight(string body, double lat, double lon, bool dodge = true)
    {
        var b = At(Game(), body, lat, lon);
        var g = b.G;
        var (_, notes) = Hear(b);
        var m = g.Get<Machines>("machines")!;
        var p = Off(b, 40, 0);
        var x = m.Spawn(new MachineOrder("m", body, 2, At: () => p, Fixed: false));
        var events = new List<(string, double, double)>();
        g.Events.On<MachineEvent>("machine", e => events.Add((e.Kind, g.Time, e.Pos.DistanceTo(g.View.Pos))));
        b.Tick(0.1, dt: Dt);
        b.Eva.SetPose(x.Pos.AddScaled(MathX.EastNorth(x.Pos.Normalized()).East, 12), 0);
        m.Wake("m");
        double heat = 0;
        b.Tick(60, () =>
        {
            heat = Math.Max(heat, notes.Danger);
            LookAt(b, x.Horn);
            g.Input.Virtual["scan"] = dodge && x.Phase == MachinePhase.Listen ? 1 : 0;
            if (dodge && m.Dodge) g.Input.Press("up");
            if (!dodge) b.Eva.O2 = 1;
            return x.Off || (!dodge && events.Count(e => e.Item1 == "struck") > 1);
        }, Dt);
        g.Input.Virtual["scan"] = 0;
        b.Tick(8, dt: Dt);
        Assert.DoesNotContain(notes.Hits, h => h.Odd);
        return new Duel(b, notes, x, events, heat);
    }

    [Fact]
    public void Moon_BlowsOnlyThroughTheGround()
    {
        var (_, notes, x, events, heat) = Fight("moon", -5.8, 179.2);
        Assert.True(x.Off);
        var blows = new[] { 1, 2, 3 }.Select(i => notes.All("schuerfer_blow_" + i).ToList()).ToList();
        foreach (var blow in blows)
        {
            Assert.True(blow.Count >= 2);
            Assert.All(blow, h => Assert.Equal(Category.Ground, h.O.Bus));
        }
        Assert.Equal(0.3, blows[1][0].T - blows[0][0].T, 0.04);
        Assert.Equal(0.35, blows[2][0].T - blows[1][0].T, 0.04);

        // The recording of the ring is a clock: wherever one stands, its front passes when the ring of dust does.
        var ring = notes.All("schuerfer_ring").First();
        var began = events.First(e => e.Kind == "ring");
        output.WriteLine($"ring from {ring.From:0.00} s at {began.Distance:0.0} m, danger {heat:0.00} -> {notes.Danger:0.00}, contact changes {notes.Contact.Count}");
        Assert.Equal(began.T - 10 / 9.0 + began.Distance / 9, ring.At - ring.From, 0.05);

        Assert.True(notes.All("schuerfer_open").Count() >= 2);
        Assert.All(notes.All("schuerfer_open"), h => Assert.NotNull(h.Stopped));
        Assert.Equal(2, notes.All("beam_confirm").Count());
        Assert.Single(notes.All("schuerfer_off"));
        Assert.True(notes.Loop("beam_hit_loop") is { Max: > 0.8, Now: 0 });
        Assert.True(notes.Loop("drive_ground") is { Max: > 0.1, Now: 0 });
        Assert.False(notes.Loop("drive_air").Max > 0);
        // Whoever jumps hears nothing through the ground.
        Assert.Contains(0.0, notes.Contact);
        Assert.Equal(1, notes.Contact[^1]);
        Assert.True(heat > 0.5 && notes.Danger < 0.12);
    }

    [Fact]
    public void Mars_ThroughThinAirTooAndLater()
    {
        var notes = Fight("mars", -5.97, -69.44).Notes;
        var air = notes.All("schuerfer_blow_3", Category.Air).First();
        var ground = notes.All("schuerfer_blow_3", Category.Ground).First();
        Assert.True(air.O.Lowpass < 2600);
        Assert.InRange(air.At - ground.At, 0.005, 0.08);
        Assert.True(notes.Loop("drive_air").Max > 0.05);
    }

    [Fact]
    public void StruckAndJammed()
    {
        var (_, notes, _, events, _) = Fight("moon", -5.8, 179.2, dodge: false);
        var struck = events.Count(e => e.Kind == "struck");
        Assert.True(struck > 0);
        Assert.Equal(struck, notes.All("knock_suit").Count());

        // Machine and beam both report it: heard once.
        var b = OnFoot("candor");
        var jammed = Hear(b).Notes;
        b.G.Events.Emit("machine", new MachineEvent("x", "jam", null, DVec3.Zero));
        b.G.Events.Emit("scan:jam");
        Assert.Single(jammed.All("beam_jam"));
    }

    [Fact]
    public void StormOnTitan()
    {
        var b = OnFoot("ligeia");
        var notes = Hear(b).Notes;
        var storm = b.G.Get<Storm>("storm")!;
        storm.Begin(Off(b, 34, 14));
        b.Tick(10);
        storm.Set(0);
        b.Tick(62);
        Assert.True(storm.Fallen);
        var fall = notes.All("mast_fall", Category.Air).First();
        var hit = notes.All("mast_hit", Category.Air).First();
        Assert.NotNull(fall.Stopped);
        Assert.Equal(hit.T, fall.Stopped.Value, 0.05);
        storm.Raise();
        b.Tick(3);
        storm.Set(storm.Loose!.Value);
        b.Tick(20);
        Assert.NotEmpty(notes.All("anchor_set"));
        Assert.True(notes.Loop("gust_loop") is { Max: > 0.9, Now: < 0.05 });
        Assert.True(notes.All("mast_creak").Count() >= 3);
        Assert.True(notes.Danger < 0.1);
        Assert.DoesNotContain(notes.Hits, h => h.Odd);
    }

    [Fact]
    public void IceFight_EveryHitIsHeard()
    {
        var b = Game();
        var g = b.G;
        g.SetRef("enceladus");
        var place = Places.Get("damascus");
        g.Get<Flight>("flight")!.Place(MathX.LatLonToDir(place.Lat, place.Lon), 14000, 0.4);
        b.Tick(Dt, dt: Dt);
        var notes = Hear(b).Notes;
        var ice = g.Get<IceFight>("ice")!;
        var center = g.Ship.Pos;
        var hits = 0;
        g.Events.On<IceEvent>("ice", e => hits += e.Kind == "hit" ? 1 : 0);
        ice.Begin(() => center);
        b.Tick(90, () => ice.State == "fertig");
        Assert.True(hits > 0);
        Assert.Equal(hits, notes.All("ice_hull").Count());
        Assert.DoesNotContain(notes.Hits, h => h.Odd);
    }

    [Fact]
    public void GeigerCounter_RightRateAndSilentInThePause()
    {
        var b = OnFoot("candor");
        var g = b.G;
        var (sound, notes) = Hear(b);
        var jolts = g.Get<Jolts>("jolts")!;
        b.Eva.Active = false;
        g.SetMode("flight");
        At(b, "europa", 9, -90);
        b.Tick(2);
        notes.Hits.Clear();
        var rate = jolts.Geiger;
        b.Tick(60);
        var heard = notes.All("geiger").Count() / 60.0;
        output.WriteLine($"{rate:0.0} per s wanted, {heard:0.0} heard");
        Assert.True(rate > 1);
        Assert.InRange(heard / rate, 0.75, 1.25);
        notes.Hits.Clear();
        g.Paused = true;
        for (var i = 0; i < 60; i++) sound.Update(0);
        Assert.Empty(notes.All("geiger"));
    }
}
