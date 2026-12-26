using Echolot.Core.Game;
using Echolot.Core.Maths;
using static Echolot.Tests.ActionKit;

namespace Echolot.Tests;

/// <summary>Port of the tests of the lightning on Jupiter and the clicks on Europa in tests/action_ice.ts.</summary>
public class JoltTests
{
    private sealed class PowerMeter : IShipView
    {
        public double Value = 1, Dark;
        public string Name => "shipView";
        public void Power(double k) => Value = k;

        public void Update(double dt)
        {
            if (Value < 0.05) Dark += dt;
        }
    }

    private sealed class Jupiter
    {
        public readonly StoryBench Bench = Game();
        public readonly PowerMeter Power = new();
        /// <summary>Heights of the strokes.</summary>
        public readonly List<double> Strokes = [];
        public int Crashes;

        public Jupiter()
        {
            var g = Bench.G;
            g.Add(Power);
            g.SetRef("jupiter");
            g.Events.On("crash", _ => Crashes++);
            g.Events.On("jolt", _ => Strokes.Add(g.Ship.Alt));
        }

        public Jolts Jolts => Bench.G.Get<Jolts>("jolts")!;

        /// <summary>Sinks evenly from one height to the other.</summary>
        public void Sink(double from, double to, double seconds, Func<bool>? stop = null)
        {
            var g = Bench.G;
            Bench.Flight.Place(MathX.LatLonToDir(10, 20), from);
            double t = 0;
            Bench.Tick(seconds, () =>
            {
                t += Dt;
                g.Ship.Pos = g.Ship.Pos.Normalized() * (g.World.Ref.R + from + (to - from) * Math.Min(1, t / seconds));
                g.Ship.Vel = DVec3.Zero;
                return stop?.Invoke() == true;
            });
        }
    }

    [Fact(DisplayName = "Zwei Blitze, Strom kehrt zurück")]
    public void TwoStrokesAndPowerReturns()
    {
        var j = new Jupiter();
        j.Jolts.Arm();
        j.Sink(90e3, 9e3, 80);
        Assert.Equal(2, j.Strokes.Count);
        Assert.Equal(2, j.Jolts.Count);
        Assert.False(j.Jolts.Armed);
        Assert.Equal(1, j.Power.Value);
        Assert.InRange(j.Power.Dark, 2.9, 3.6);
        j.Bench.Tick(40);
        Assert.Equal(2, j.Strokes.Count);
        Assert.Equal(0, j.Crashes);
    }

    [Fact(DisplayName = "Mannschaft: Einschlag auf Ansage, die Sicherung bringt den Strom früher")]
    public void HitForTheCrew()
    {
        Assert.Equal(6, Night(0), 0.05);
        Assert.Equal(3.5, Night(2.5), 0.05);

        // Seconds until the screens start again; after one second somebody changes the fuse.
        static double Night(double sooner)
        {
            var j = new Jupiter();
            j.Bench.Flight.Place(MathX.LatLonToDir(10, 20), 30e3);
            var at = j.Bench.G.Ship.Pos * 1.0001;
            j.Jolts.Hit(at, 6);
            Assert.Single(j.Strokes);
            Assert.Equal(0, j.Power.Value);
            Assert.NotNull(j.Jolts.Bolt);
            double dark = 0;
            var fuse = false;
            j.Bench.Tick(12, () =>
            {
                if (j.Power.Value > 0) return true;
                dark += Dt;
                if (dark >= 1 && !fuse)
                {
                    fuse = true;
                    if (sooner > 0) j.Jolts.Sooner(sooner);
                }
                return false;
            });
            j.Bench.Tick(3);
            Assert.Equal(1, j.Power.Value);
            return dark;
        }
    }

    [Theory(DisplayName = "Echter Sturzflug mit vollem Schub und Tempo der Automatik: beide vor dem Funkspruch bei 14 km")]
    [InlineData(1)]
    [InlineData(0.25)]
    [InlineData(0.08)]
    public void Dive(double thrust)
    {
        var j = new Jupiter();
        var g = j.Bench.G;
        j.Bench.Flight.Place(MathX.LatLonToDir(10, 20), 118e3);
        var up = g.Ship.Pos.Normalized();
        var ahead = new DVec3(0, 0, -1).Rotate(g.Ship.Quat);
        g.Ship.Quat = MathX.LookQuat((ahead * 0.35 - up).Normalized(), up);
        j.Jolts.Arm();
        j.Bench.Tick(240, () =>
        {
            g.Input.Virtual["forward"] = thrust;
            return g.Ship.Alt < 14100;
        });
        Assert.Equal(2, j.Strokes.Count);
    }

    [Fact(DisplayName = "Geladener Stand: erst nach Aufblende und Ruhe")]
    public void LoadedGame()
    {
        var j = new Jupiter();
        var g = j.Bench.G;
        g.Pipeline.Fade = 0;
        j.Jolts.Arm();
        double t = 0, first = 0;
        g.Events.On("jolt", _ => first = first == 0 ? t : first);
        j.Sink(34e3, 30e3, 12, () =>
        {
            t += Dt;
            g.Pipeline.Fade = Math.Min(1, Math.Max(0, (t - 1) / 2.2));
            return false;
        });
        Assert.True(first >= 4, $"stroke after {first} s");

        var black = new Jupiter();
        black.Bench.G.Pipeline.Fade = 0;
        black.Jolts.Arm();
        black.Sink(34e3, 30e3, 9);
        Assert.Empty(black.Strokes);
    }

    [Fact(DisplayName = "Unscharf: nichts")]
    public void NotArmed()
    {
        var j = new Jupiter();
        j.Sink(40e3, 9e3, 30);
        Assert.Empty(j.Strokes);
    }

    [Fact(DisplayName = "Nicht über Funk, nicht bei Szenen")]
    public void NotDuringRadio()
    {
        var j = new Jupiter();
        j.Bench.Story.Cine = true;
        j.Jolts.Arm();
        j.Sink(35e3, 30e3, 10);
        Assert.Empty(j.Strokes);
        j.Bench.Story.Cine = false;
        var talk = j.Bench.Story.Radio.Say("m0_01");
        Assert.True(j.Bench.Story.RadioBusy);
        j.Bench.Tick(20, () => talk.IsDone);
        Assert.Empty(j.Strokes);
        j.Bench.Tick(2);
        Assert.Single(j.Strokes);
    }

    [Theory(DisplayName = "Unterbrochen: Strom immer zurück")]
    [InlineData("disarm")]
    [InlineData("mode")]
    [InlineData("ref")]
    [InlineData("story")]
    [InlineData("arm")]
    public void Interrupted(string how)
    {
        var j = new Jupiter();
        var g = j.Bench.G;
        j.Jolts.Arm();
        j.Sink(35e3, 30e3, 12, () => j.Strokes.Count > 0);
        j.Bench.Tick(0.5);
        Assert.Equal(0, j.Power.Value);
        switch (how)
        {
            case "disarm": j.Jolts.Disarm(); break;
            case "arm": j.Jolts.Arm(); break;
            case "mode": g.SetMode("cinematic"); break;
            case "ref": g.SetRef("io"); break;
            default: g.Events.Emit("story", new StoryStep("m4", "abstieg", "")); break;
        }
        Assert.Equal(1, j.Power.Value);
        Assert.Null(j.Jolts.Bolt);
    }

    [Fact(DisplayName = "Steuerung bleibt im Dunkeln")]
    public void ControlsStay()
    {
        var j = new Jupiter();
        j.Jolts.Arm();
        j.Sink(35e3, 30e3, 12, () => j.Strokes.Count > 0);
        j.Bench.G.Input.Virtual["yaw"] = 0.5;
        j.Bench.Tick(0.6);
        Assert.True(j.Bench.G.Ship.Rate.Y > 0.3, $"rate {j.Bench.G.Ship.Rate.Y}");
    }

    [Fact(DisplayName = "Strahlungsklicks auf Europa")]
    public void Clicks()
    {
        var b = OnFoot("conamara", 40);
        var g = b.G;
        g.Add(new Capsule());
        var jolts = g.Get<Jolts>("jolts")!;
        double sum = 0;
        var n = 0;
        b.Tick(30, () =>
        {
            if (g.Time <= 5) return false;
            sum += jolts.Geiger;
            n++;
            return false;
        });
        var outside = sum / n;
        b.Eva.SetPose(g.Ship.Pos, 0);
        b.Tick(4);
        var near = jolts.Geiger;
        g.SetMode("flight");
        b.Tick(5);
        var aboard = jolts.Geiger;
        g.SetMode("dive");
        b.Tick(4);
        var below = jolts.Geiger;
        Assert.InRange(outside, 3.5, 7);
        Assert.True(near < outside * 0.6, $"{near} {outside}");
        Assert.InRange(aboard, 0, 0.2);
        Assert.InRange(below, 0, 0.2);
        var mars = OnFoot("candor", 40);
        mars.Tick(4);
        Assert.Equal(0, mars.G.Get<Jolts>("jolts")!.Geiger);
    }

    /// <summary>The clouds of Jupiter get the light of the stroke and give it back.</summary>
    [Fact]
    public void Stroke_LightsTheClouds()
    {
        var j = new Jupiter();
        var g = j.Bench.G;
        var clouds = g.Add(new Clouds());
        clouds.List[0].T = 3;
        j.Jolts.Arm();
        double brightest = 0, most = 0;
        j.Sink(35e3, 30e3, 12, () => j.Strokes.Count > 0);
        g.Light.AmbientSky = DVec3.Zero;
        j.Bench.Tick(0.3, () =>
        {
            brightest = Math.Max(brightest, clouds.List[1].W);
            most = Math.Max(most, j.Jolts.Bolt?.Level ?? 0);
            return false;
        });
        Assert.True(brightest > 0.05 * g.Light.SunRaw.X, $"clouds {brightest}");
        Assert.True(most > 0.5, $"bolt {most}");
        Assert.True(g.Light.AmbientSky.Z > g.Light.AmbientSky.X && g.Light.AmbientSky.X > 0);
        j.Bench.Tick(2);
        Assert.Equal(0, clouds.List[1].W);
        Assert.Null(j.Jolts.Bolt);
    }

    private sealed class Capsule : IDive
    {
        public string Name => "dive";
        public DVec3 Pos => default;
    }

    private sealed class Clouds : IClouds
    {
        public readonly CloudFlash[] List = [new(), new()];
        public string Name => "clouds";
        public ISite? Scene(string id) => null;
        public IReadOnlyList<CloudFlash> Flashes => List;
    }
}
