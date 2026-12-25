using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Xunit.Abstractions;
using static Echolot.Tests.ActionKit;

namespace Echolot.Tests;

/// <summary>Port of the tests of the fight with the ice in tests/action_ice.ts (lightning and clicks: JoltTests).</summary>
public class IceTests(ITestOutputHelper output)
{
    private sealed class Plume
    {
        public readonly StoryBench Bench;
        public readonly GameCore G;
        public readonly IceFight Ice;
        public readonly Dictionary<string, int> Events = [];
        public readonly DVec3 Center;
        public int Crashes;

        public Plume(string resist = "normal", string cam = "cockpit", uint seed = 12345)
        {
            Bench = Game(seed);
            G = Bench.G;
            Ice = G.Get<IceFight>("ice")!;
            G.Settings.Resist = resist;
            G.SetRef("enceladus");
            var p = Places.Get("damascus");
            Bench.Flight.Place(MathX.LatLonToDir(p.Lat, p.Lon), 14000, 0.4);
            Bench.Flight.Cam = cam;
            Bench.Step();
            G.Events.On("crash", _ => Crashes++);
            G.Events.On<IceEvent>("ice", e => Events[e.Kind] = Count(e.Kind) + 1);
            Center = G.Ship.Pos;
        }

        public int Count(string kind) => Events.GetValueOrDefault(kind);
        public void Begin() => Ice.Begin(() => Center);

        /// <summary>Fights to the end; returns the seconds it took.</summary>
        public double Fight(Action? player = null, double max = 100)
        {
            Begin();
            var n = 0;
            Bench.Tick(max, () =>
            {
                n++;
                player?.Invoke();
                return Ice.State == "fertig";
            });
            G.Input.Virtual.Clear();
            return n * Dt;
        }

        public string Sum(double seconds) => $"{seconds:F1} s, {Count("spawn")} pieces, hits {Count("hit")}, broken {Count("break")}, sample {Ice.Sample * 100:F0} %";
    }

    /// <summary>Aims like a person with the mouse: reaction time, limited turning rate, beam only when it covers the target.</summary>
    private static Action Aimer(Plume plume, double delay, double rate, double slip = 0, int seed = 7)
    {
        double wait = 0, current = 0;
        long s = seed;
        double Roll() => (s = s * 16807 % 2147483647) / 2147483647.0;
        return () =>
        {
            var g = plume.G;
            var chase = plume.Bench.Flight.Cam == "chase";
            var pos = chase ? g.Ship.Pos : g.View.Pos;
            var quat = chase ? g.Ship.Quat : g.View.Quat;
            g.Input.Virtual["scan"] = 0;
            if (plume.Ice.Target is not { } target)
            {
                current = 0;
                return;
            }
            var piece = plume.Ice.Urgent is { Live: true } urgent ? urgent.Seed : -1;
            if (piece != current)
            {
                current = piece;
                wait = delay * (0.6 + 0.8 * Roll()) + (Roll() < slip ? 4 : 0);
            }
            wait -= Dt;
            if (wait > 0) return;
            var d = (target - pos).Normalized().Rotate(quat.Inverse());
            double yaw = Math.Atan2(d.X, -d.Z), pitch = Math.Atan2(d.Y, MathX.Hypot(d.X, d.Z)), k = Dt / 0.0021 / 0.42;
            g.Input.MouseDX += Math.Clamp(yaw * 2.4, -rate, rate) * k;
            g.Input.MouseDY -= Math.Clamp(pitch * 2.4, -rate, rate) * k;
            if (MathX.Hypot(yaw, pitch) < 0.13) g.Input.Virtual["scan"] = 1;
        };
    }

    [Fact(DisplayName = "Untätig: endet von selbst, kein Absturz")]
    public void Idle()
    {
        var p = new Plume();
        var seconds = p.Fight();
        output.WriteLine(p.Sum(seconds));
        Assert.Equal("fertig", p.Ice.State);
        Assert.True(seconds <= IceRules.Cap + 0.2, $"{seconds}");
        Assert.Equal(IceRules.Plan.Length, p.Count("hit"));
        Assert.Equal(3, p.Count("wave"));
        Assert.Equal(1, p.Count("done"));
        Assert.Equal(0, p.Crashes);
        Assert.True(p.G.Ship.Pos.DistanceTo(p.Center) <= 50);
        Assert.False(p.Bench.Scan.Fight);
        Assert.Equal(double.PositiveInfinity, p.Bench.Flight.Cap);
        Assert.Null(p.Ice.Label);
        Assert.DoesNotContain("ice", p.Bench.Ui.Markers.Keys);
        Assert.InRange(p.Ice.Sample, 0, 0.4);
    }

    [Fact(DisplayName = "Guter Spieler: gut 40 s, kein Treffer")]
    public void GoodPlayer()
    {
        var p = new Plume();
        var seconds = p.Fight(Aimer(p, 0.35, 1));
        output.WriteLine(p.Sum(seconds));
        Assert.InRange(seconds, 40, 45.5);
        Assert.Equal(0, p.Count("hit"));
        Assert.Equal(p.Count("spawn"), p.Count("break"));
        Assert.True(p.Count("spawn") >= 12);
        Assert.Equal(1, p.Ice.Sample);
    }

    [Fact(DisplayName = "Durchschnitt: meist 45 bis 62 s, nie lange leer")]
    public void AveragePlayer()
    {
        var times = new List<double>();
        double hits = 0;
        foreach (var seed in new[] { 3, 11, 17, 29, 38, 45, 57, 66, 73, 80, 94, 101 })
        {
            var p = new Plume(seed: (uint)seed * 7919);
            var aim = Aimer(p, 0.9, 0.5, 0.3, seed);
            double last = 0, gap = 0;
            times.Add(p.Fight(() =>
            {
                aim();
                if (p.Ice.Target is not null) last = p.Ice.T;
                gap = Math.Max(gap, p.Ice.T - last);
            }));
            Assert.True(gap <= 8.5, $"{gap:F1} s without ice");
            hits += p.Count("hit");
        }
        times.Sort();
        double middle = (times[5] + times[6]) / 2, mean = hits / times.Count;
        output.WriteLine($"{string.Join(' ', times.Select(t => t.ToString("F0")))} s, {mean:F1} hits on average");
        Assert.InRange(middle, 45, 62);
        Assert.True(times[9] <= 70);
        Assert.True(mean is > 1 and < 5, $"{mean}");
    }

    [Fact(DisplayName = "Außenansicht spielbar")]
    public void OutsideView()
    {
        var p = new Plume(cam: "chase");
        output.WriteLine(p.Sum(p.Fight(Aimer(p, 0.5, 0.8))));
        Assert.True(p.Count("hit") <= 1);
    }

    [Theory(DisplayName = "Außenansicht, nur R gehalten: gewinnt nicht")]
    [InlineData(0)]
    [InlineData(0.6)]
    [InlineData(1.5)]
    [InlineData(3)]
    public void OutsideView_HoldingIsNotEnough(double yaw)
    {
        var p = new Plume(cam: "chase");
        p.Bench.Flight.Chase.Yaw = yaw;
        output.WriteLine(p.Sum(p.Fight(() => p.G.Input.Virtual["scan"] = 1)));
        Assert.True(p.Count("hit") >= 6);
        Assert.True(Math.Abs(Math.Sin(p.Bench.Flight.Chase.Yaw)) <= 0.05, "The camera is not behind the ship");
    }

    [Fact(DisplayName = "Außenansicht, nur R gehalten: gewinnt nicht (V im Gefecht)")]
    public void ChangingTheView_IsNotEnough()
    {
        var p = new Plume();
        var k = 0;
        output.WriteLine(p.Sum(p.Fight(() =>
        {
            if (k++ == 60) p.G.Input.Press("view");
            p.G.Input.Virtual["scan"] = 1;
        })));
        Assert.True(p.Count("hit") >= 6);
    }

    [Theory(DisplayName = "Außenansicht: T zielt mit der Nase / Nur Tastatur: T zielt, R gehalten")]
    [InlineData("chase", 30)]
    [InlineData("cockpit", 80)]
    public void AutopilotAims(string cam, int from)
    {
        var p = new Plume(cam: cam);
        var k = 0;
        output.WriteLine(p.Sum(p.Fight(() =>
        {
            if (k++ == from) p.G.Input.Press("cruise");
            p.G.Input.Virtual["scan"] = 1;
        })));
        Assert.Equal(0, p.Count("hit"));
        Assert.False(p.G.Input.Virtual.ContainsKey("yaw"));
        Assert.False(p.Ice.Auto);
    }

    [Fact(DisplayName = "Steuertaste oder Maus beendet das Zielen")]
    public void ControlsEndTheAiming()
    {
        var p = new Plume();
        var g = p.G;
        p.Begin();
        p.Bench.Tick(4);
        g.Input.Press("cruise");
        p.Bench.Step();
        Assert.True(p.Ice.Auto);
        p.Bench.Tick(0.3);
        for (var i = 0; i < 5; i++)
        {
            g.Input.MouseDX = 3;
            p.Bench.Step();
            p.Bench.Tick(0.2);
        }
        Assert.True(p.Ice.Auto, "A wobble has ended it");
        for (var i = 0; i < 4; i++)
        {
            g.Input.MouseDX = 12;
            p.Bench.Step();
        }
        Assert.False(p.Ice.Auto);
        Assert.False(g.Input.Virtual.ContainsKey("yaw"));
        g.Input.Press("cruise");
        p.Bench.Step();
        Assert.True(p.Ice.Auto);
        g.Input.Virtual["left"] = 1;
        p.Bench.Step();
        Assert.False(p.Ice.Auto);
    }

    [Fact(DisplayName = "Gamepad: Steuerkreuz rechts zielt, landet nicht")]
    public void Gamepad()
    {
        var p = new Plume();
        var g = p.G;
        var flight = p.Bench.Flight;
        g.Input.Pad.Connected = true;
        flight.StartAuto(null);
        p.Begin();
        Assert.Null(flight.Auto);
        p.Bench.Tick(4);
        Tap();
        Assert.True(p.Ice.Auto);
        Assert.Null(flight.Auto);
        Tap();
        Assert.False(p.Ice.Auto);
        Assert.Null(flight.Auto);
        g.Input.Press("autoland");
        p.Bench.Step();
        Assert.Null(flight.Auto);
        p.Ice.End();
        p.Bench.Step();
        g.Input.Press("autoland");
        p.Bench.Step();
        Assert.NotNull(flight.Auto);

        void Tap()
        {
            g.Input.Pad.Buttons[15] = 1;
            p.Bench.Tick(0.2);
            g.Input.Pad.Buttons[15] = 0;
            p.Bench.Tick(0.2);
        }
    }

    [Fact(DisplayName = "Alle Stücke im Kegel, erreichbar, rund 8 s")]
    public void PiecesAreReachable()
    {
        double worst = 0, low = 99, high = 0;
        for (var run = 0; run < 12; run++)
        {
            var p = new Plume(cam: run % 3 != 0 ? "cockpit" : "chase", seed: 100 + (uint)run);
            var born = new Dictionary<double, double>();
            p.G.Events.On<IceEvent>("ice", e =>
            {
                if (e.Kind == "spawn")
                {
                    var d = e.Pos!.Value - p.G.Ship.Pos;
                    worst = Math.Max(worst, new DVec3(0, 0, -1).Rotate(p.G.Ship.Quat).AngleTo(d));
                    Assert.InRange(d.Length, IceRules.Far - 1, IceRules.Far + 1);
                    foreach (var x in p.Ice.Pieces) if (x.Live) born.TryAdd(x.Seed, p.Ice.T);
                }
                else if (e.Kind == "hit")
                {
                    var x = p.Ice.Pieces.First(x => x.Pos.DistanceTo(e.Pos!.Value) < 0.01);
                    var t = p.Ice.T - born[x.Seed];
                    low = Math.Min(low, t);
                    high = Math.Max(high, t);
                }
            });
            p.Fight();
        }
        output.WriteLine($"largest angle {worst * 57.3:F1}°, flight time {low:F2} to {high:F2} s");
        Assert.True(worst <= IceRules.Cone + 0.001);
        Assert.True(low > 7.3 && high < 8.6);
        Assert.True(2 * worst / 1.1 + 0.4 + IceRules.Big < 4);
    }

    [Fact(DisplayName = "Strahlzeit klein 0,5 s, Block 1,2 s, Risse bleiben")]
    public void BeamTime()
    {
        var p = new Plume();
        p.Begin();
        var times = new List<double>();
        foreach (var big in new[] { false, true })
        {
            p.Ice.Clear();
            p.Ice.Spawn(big);
            var piece = p.Ice.Pieces.First(x => x.Live);
            double t = 0;
            while (piece.Live && t < 3)
            {
                piece.Point.Beam!(0.02);
                t += 0.02;
            }
            times.Add(t);
        }
        p.Ice.Spawn(true);
        var block = p.Ice.Pieces.First(x => x.Live);
        block.Point.Beam!(0.6);
        p.Bench.Tick(1);
        Assert.Equal(0.5, times[0], 0.03);
        Assert.Equal(1.2, times[1], 0.03);
        Assert.Equal(0.5, block.Crack, 0.01);
    }

    [Fact(DisplayName = "Treffer kostet 10 %, Schiff heil")]
    public void HitCosts()
    {
        var p = new Plume();
        p.Begin();
        double before = 0, after = 0;
        var fuel = p.G.Ship.Fuel;
        p.G.Events.On<IceEvent>("ice", e =>
        {
            if (e.Kind == "hit" && after == 0) after = p.Ice.Sample;
        });
        p.Bench.Tick(14, () =>
        {
            if (after == 0) before = p.Ice.Sample;
            return after != 0;
        });
        var rate = p.G.Ship.Rate.Length;
        p.Bench.Tick(1.5);
        Assert.Equal(0.1, before - after, 0.002);
        Assert.True(rate > 0.02);
        Assert.True(p.G.Ship.Rate.Length < 0.01);
        Assert.True(fuel - p.G.Ship.Fuel < 0.01);
        Assert.Equal(0, p.Crashes);
    }

    [Fact(DisplayName = "Ruhig: kein Verlust")]
    public void Calm()
    {
        var p = new Plume("ruhig");
        var seconds = p.Fight();
        output.WriteLine(p.Sum(seconds));
        Assert.InRange(seconds, 43, 45.3);
        Assert.Equal(1, p.Ice.Sample);
        Assert.Equal(p.Count("spawn"), p.Count("hit"));
        Assert.True(p.Count("spawn") >= 12);
    }

    [Fact(DisplayName = "Pause jenseits 3 km und weiter")]
    public void Break()
    {
        var p = new Plume();
        var ship = p.G.Ship;
        p.Begin();
        p.Bench.Tick(12);
        var up = p.Center.Normalized();
        var t0 = p.Ice.T;
        ship.Pos = ship.Pos.AddScaled(up, 3300);
        p.Bench.Step();
        Assert.Equal("pause", p.Ice.State);
        Assert.Null(p.Ice.Target);
        Assert.False(p.Bench.Scan.Fight);
        Assert.DoesNotContain(p.Ice.Pieces, x => x.Live);
        var sample = p.Ice.Sample;
        p.Bench.Tick(20);
        Assert.Equal(sample, p.Ice.Sample);
        Assert.True(p.Ice.T - t0 <= 0.05);
        ship.Pos = p.Center.AddScaled(up, 1600);
        p.Bench.Step();
        Assert.Equal("pause", p.Ice.State);
        ship.Pos = p.Center;
        p.Bench.Step();
        Assert.Equal("läuft", p.Ice.State);
        p.Bench.Tick(70, () => p.Ice.State == "fertig");
        Assert.Equal("fertig", p.Ice.State);
        Assert.True(p.Ice.T <= IceRules.Cap + 0.1);
    }

    [Fact(DisplayName = "Ein Schubstoß wirft nicht aus der Fontäne")]
    public void OneBurstOfThrust()
    {
        double[] near = [Far("forward", 1), Far("right", 1), Far("up", 1)];
        var ahead = Far("forward", 10);
        output.WriteLine($"{string.Join(", ", near.Select(x => x.ToString("F0")))}, {ahead:F0} m");
        Assert.All(near, x => Assert.True(x < 260, $"{x}"));
        Assert.True(ahead < 2200);
        Assert.True(Far("forward", 2, true) > 2600);

        static double Far(string key, double seconds, bool boost = false)
        {
            var p = new Plume();
            p.Begin();
            p.Bench.Tick(3);
            p.G.Input.Virtual[key] = 1;
            if (boost) p.G.Input.Virtual["boost"] = 1;
            p.Bench.Tick(seconds);
            p.G.Input.Virtual.Clear();
            p.Bench.Tick(4);
            return p.Ice.State == "läuft" ? p.G.Ship.Pos.DistanceTo(p.Center) : 1e9;
        }
    }

    [Fact(DisplayName = "W dauernd gedrückt: wird trotzdem fertig")]
    public void AlwaysForward()
    {
        var p = new Plume();
        var g = p.G;
        p.Begin();
        var n = 0;
        var was = "";
        p.Bench.Tick(200, () =>
        {
            if (p.Ice.State != was)
            {
                was = p.Ice.State;
                n++;
            }
            if (was == "läuft") g.Input.Virtual["forward"] = 1;
            else
            {
                // The way back as with T.
                g.Input.Virtual.Clear();
                g.Ship.Pos = g.Ship.Pos.Lerp(p.Center, 0.02);
            }
            return was == "fertig";
        });
        Assert.Equal("fertig", p.Ice.State);
        Assert.True(n <= 16, $"{n} changes");
    }

    [Fact(DisplayName = "W gedrückt verlässt die Fontäne, Brems- und Rückweg gehen")]
    public void ForwardLeaves()
    {
        var p = new Plume();
        p.Begin();
        p.Bench.Tick(3);
        p.G.Input.Virtual["forward"] = 1;
        p.Bench.Tick(20, () => p.Ice.State == "pause");
        p.G.Input.Virtual.Clear();
        p.G.Input.Virtual["brake"] = 1;
        p.Bench.Tick(4);
        Assert.Equal("pause", p.Ice.State);
        Assert.Equal(0, p.Crashes);
    }

    [Fact(DisplayName = "Menü und Moduswechsel")]
    public void MenuAndMode()
    {
        var p = new Plume();
        p.Begin();
        p.Bench.Tick(6);
        var t = p.Ice.T;
        for (var i = 0; i < 30; i++) p.Ice.Update(0);
        Assert.Equal(t, p.Ice.T);
        p.G.SetMode("cinematic");
        Assert.Equal("pause", p.Ice.State);
        p.G.SetMode("flight");
        p.Bench.Step();
        Assert.Equal("läuft", p.Ice.State);
    }

    [Fact(DisplayName = "Abbruch, neue Etappe, Neustart sauber")]
    public void Restart()
    {
        var p = new Plume();
        p.Begin();
        p.Bench.Tick(15);
        p.G.Events.Emit("story", new StoryStep("m6", "fontaene", ""));
        Assert.Equal("aus", p.Ice.State);
        Assert.False(p.Bench.Scan.Fight);
        Assert.Null(p.Ice.Label);
        Assert.DoesNotContain("ice", p.Bench.Ui.Markers.Keys);
        p.Bench.Tick(4);
        Assert.Null(p.Ice.Debris);
        p.Begin();
        p.Bench.Step();
        Assert.True(p.Ice.Sample <= 0.01);
        Assert.True(p.Ice.T <= 0.1);
        Assert.Equal(0, p.Ice.Hits);
        Assert.True(p.Fight(Aimer(p, 0.35, 1)) <= 45.5);
        p.Ice.End();
        Assert.Equal("aus", p.Ice.State);
    }

    [Fact(DisplayName = "Himmelskörper im Gefecht nicht messbar")]
    public void NothingElseCanBeMeasured()
    {
        var p = new Plume();
        p.Begin();
        p.Bench.Tick(80, () =>
        {
            p.G.Input.Virtual["scan"] = 1;
            if (p.Ice.State == "läuft" && p.Ice.T > 0.1 && p.Bench.Scan.Current is { } c) Assert.NotNull(c.Beam);
            return false;
        });
    }
}
