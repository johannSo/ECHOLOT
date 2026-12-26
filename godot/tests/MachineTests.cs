using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Xunit.Abstractions;
using static Echolot.Tests.ActionKit;

namespace Echolot.Tests;

/// <summary>Port of tests/action_machines.ts: timing, ring, beam, damage, mercy, area and save game of the prospectors.</summary>
public class MachineTests(ITestOutputHelper output)
{
    private const double Dt = 1 / 60.0;
    private const double Cycle = MachineRules.Drive + MachineRules.Anchor + MachineRules.Hammer + MachineRules.Listen;
    private static readonly (string Body, double Lat, double Lon)[] Worlds = [("moon", -5.8, 179.2), ("mars", -5.97, -69.44), ("callisto", 12, 40), ("ganymede", -20, 100)];

    /// <summary>A machine so many metres east and north of the ship, and its events with their time.</summary>
    private sealed class Yard
    {
        public readonly StoryBench Bench;
        public readonly GameCore G;
        public readonly Machines M;
        public readonly Prospector X;
        public readonly Eva Eva;
        public readonly List<(double T, string Kind)> Log = [];
        private double _t;

        public Yard(StoryBench bench, double east = 30, double north = 0, Func<MachineOrder, MachineOrder>? change = null)
        {
            Bench = bench;
            G = bench.G;
            M = G.Get<Machines>("machines")!;
            Eva = bench.Eva;
            var p = Off(bench, east, north);
            var order = new MachineOrder("m", G.World.Ref.Id, 3, At: () => p);
            X = M.Spawn(change?.Invoke(order) ?? order);
            G.Events.On<MachineEvent>("machine", e => Log.Add((_t, e.Kind)));
        }

        public bool Go(double seconds, Func<bool>? each = null, double dt = Dt) => Bench.Tick(seconds, () =>
        {
            _t += dt;
            return each?.Invoke() == true;
        }, dt);

        /// <summary>Puts the player so many metres in front of the machine (east).</summary>
        public void Stand(double d, double angle = 0)
        {
            var (east, north) = MathX.EastNorth(X.Pos.Normalized());
            Eva.SetPose(X.Pos.AddScaled(east, d * Math.Cos(angle)).AddScaled(north, d * Math.Sin(angle)), 0);
        }

        public int Count(string kind) => Log.Count(q => q.Kind == kind);
        public void Look() => LookAt(Bench, X.Horn);
        public void Hold(string action, bool on) => G.Input.Virtual[action] = on ? 1 : 0;

        /// <summary>Aims all the time, beams while it listens, jumps when it is time.</summary>
        public void Duel()
        {
            Look();
            Hold("scan", X.Phase == MachinePhase.Listen);
            if (M.Dodge) G.Input.Press("up");
        }
    }

    private static Yard Machine(double east = 30, double north = 0, Func<MachineOrder, MachineOrder>? change = null) => new(OnFoot("candor"), east, north, change);
    private static MachineOrder Fixed(MachineOrder o) => o with { Fixed = true };

    private static StoryBench Move(StoryBench b, string body, double lat, double lon)
    {
        b.Eva.Active = false;
        b.G.SetMode("flight");
        return At(b, body, lat, lon);
    }

    private static StoryBench World((string Body, double Lat, double Lon) w) => Move(OnFoot("candor"), w.Body, w.Lat, w.Lon);

    private static Func<double> Plan(int n)
    {
        double s = n * 7919 + 13;
        return () => (s = s * 16807 % 2147483647) / 2147483647;
    }

    private static void Near(double wanted, double got, double by, string what) => Assert.True(Math.Abs(wanted - got) <= by, $"{what}: {got}, expected {wanted}");

    /// <summary>Average player: reacts late, aims loosely, sometimes jumps at the wrong time.</summary>
    private static Action Human(Yard y, int seed)
    {
        const double react = 0.35, jump = 0.7, aimError = 0.05;
        var r = Plan(seed);
        var v = y.G.Input.Virtual;
        var eva = y.Eva;
        var x = y.X;
        MachinePhase? seen = null;
        double since = 0, willJump = 0, jx = 0, jy = 0, wobble = 0;
        var jumped = false;
        return () =>
        {
            var phase = x.Phase;
            if (phase != seen)
            {
                seen = phase;
                since = 0;
                if (phase == MachinePhase.Hammer)
                {
                    jumped = false;
                    willJump = r() < jump ? 0.75 + 0.35 * r() : 0;
                }
            }
            since += Dt;
            var know = since > react ? phase : (MachinePhase?)null;
            v["scan"] = v["forward"] = v["back"] = v["up"] = v["boost"] = 0;
            if ((wobble += Dt) > 0.25)
            {
                wobble = 0;
                jx = (r() - 0.5) * 2 * aimError;
                jy = (r() - 0.5) * 2 * aimError;
            }
            var target = x.Horn;
            var d = target.DistanceTo(eva.Eye);
            var up = eva.Up;
            var side = (target - eva.Eye).Normalized().Cross(up);
            var want = (target.AddScaled(side, jx * d).AddScaled(up, jy * d) - eva.Eye).Normalized();
            var s = want.Dot(up);
            var flat = want.AddScaled(up, -s).Normalized();
            var fwd = eva.Fwd.Lerp(flat, 0.16);
            eva.Fwd = fwd.AddScaled(up, -fwd.Dot(up)).Normalized();
            eva.Pitch += (Math.Asin(s) - eva.Pitch) * 0.16;
            if (know != MachinePhase.Listen)
            {
                if (d > 6) v["forward"] = 1;
                else if (d < 4) v["back"] = 1;
            }
            if (d > 12) v["boost"] = 1;
            if (!jumped && willJump > 0 && phase == MachinePhase.Hammer && since > willJump)
            {
                jumped = true;
                y.G.Input.Press("up");
                v["up"] = 0;
            }
            if (know == MachinePhase.Listen && d < 8) v["scan"] = 1;
        };
    }

    [Fact(DisplayName = "Takt eines Durchgangs")]
    public void TimingOfARound()
    {
        var y = Machine();
        y.G.Settings.Resist = "ruhig";
        y.Go(0.2);
        y.Stand(9);
        y.M.Wake("m");
        y.Go(Cycle * 2 + 1.2);
        var woke = y.Log.First(q => q.Kind == "wake").T;
        const double start = MachineRules.Start + MachineRules.Drive, by = 0.05;
        Near(start, At("anchor"), by, "anchor");
        Near(start + 1.3, At("blow"), by, "blow 1");
        Near(start + 1.95, At("blow", 2), by, "blow 3");
        Near(start + 1.95, At("ring"), by, "ring");
        Near(start + 2, At("listen"), by, "listen");
        Near(start + 4, At("close"), by, "close");
        Near(Cycle, At("anchor", 1) - At("anchor"), by, "round");
        Assert.Contains(y.Log, q => q.Kind == "drive");
        return;

        double At(string kind, int i = 0) => y.Log.Where(q => q.Kind == kind).ElementAt(i).T - woke;
    }

    [Fact(DisplayName = "Ring trifft Stehende, Springer nicht (vier Welten)")]
    public void RingHitsWhoeverStands()
    {
        var bad = new List<string>();
        foreach (var w in Worlds)
        foreach (var d in new[] { 2.5, 5, 8, 9.6 })
        foreach (var jump in new[] { false, true })
        {
            var y = new Yard(World(w), 30, 0, Fixed);
            y.Go(0.1);
            y.Stand(d);
            y.M.Wake("m");
            var jumps = 0;
            double high = 0;
            y.Go(7.4, () =>
            {
                if (jump && y.M.Dodge && jumps == 0)
                {
                    jumps++;
                    y.G.Input.Press("up");
                }
                high = Math.Max(high, y.Eva.FootH);
                return false;
            });
            var struck = y.Count("struck");
            if (struck != (jump ? 0 : 1) || (jump && jumps == 0)) bad.Add($"{w.Body} {d} m jump {jump}: struck {struck}, jumps {jumps}, height {high:F2}");
        }
        Assert.Empty(bad);
    }

    [Fact(DisplayName = "dodge ist überall im Fenster richtig")]
    public void DodgeIsRightInTheWholeWindow()
    {
        var bad = new List<string>();
        foreach (var w in Worlds)
        foreach (var late in new[] { false, true })
        {
            var y = new Yard(World(w), 30, 0, Fixed);
            y.Go(0.1);
            y.Stand(6);
            double length = 0, run = 0;
            y.M.Wake("m");
            y.Go(7, () =>
            {
                if (y.M.Dodge) length += Dt;
                return false;
            });
            var before = y.Count("struck");
            y.Stand(6);
            var done = false;
            y.Log.Clear();
            y.Go(Cycle, () =>
            {
                if (!y.M.Dodge) return false;
                run += Dt;
                if (done || (late && run <= length - 0.035)) return false;
                done = true;
                y.G.Input.Press("up");
                return false;
            });
            var struck = y.Count("struck");
            if (before != 1 || struck > 0 || length < 0.2 || !done) bad.Add($"{w.Body} late {late}: window {length:F2} s, struck {struck}, before {before}");
        }
        Assert.Empty(bad);
    }

    [Fact(DisplayName = "außer Reichweite passiert nichts")]
    public void OutOfReachNothingHappens()
    {
        var y = Machine(40, 0, Fixed);
        y.Go(0.1);
        y.Stand(10.6);
        y.M.Wake("m");
        y.Go(7.3);
        Assert.Equal(0, y.Count("struck"));
        Assert.True(y.Count("ring") > 0);
    }

    [Fact(DisplayName = "Treffer: Rückstoß, Sauerstoff, Gnadenpause")]
    public void AHitKnocksBackAndCostsOxygen()
    {
        var y = Machine(40, 0, Fixed);
        y.Go(0.1);
        y.Stand(5);
        y.M.Wake("m");
        var before = y.Eva.O2;
        y.Go(7);
        var after = y.Eva.O2;
        var way = y.Eva.Pos.DistanceTo(y.X.Pos);
        for (var i = 0; i < 2; i++)
        {
            y.Stand(5);
            y.Go(Cycle);
        }
        y.Stand(5);
        y.Log.Clear();
        y.Go(Cycle * 2 + 1);
        var listen = y.Log.First(q => q.Kind == "listen").T;
        var close = y.Log.First(q => q.Kind == "close" && q.T > listen).T;
        Near(0.15, before - after, 0.02, "oxygen");
        Assert.InRange(way, 6, 9);
        Assert.True(y.X.Struck >= 3, $"struck {y.X.Struck}");
        Near(3, close - listen, 0.05, "listening");
    }

    [Fact(DisplayName = "drei Horchpausen gewinnen")]
    public void ThreeListeningsWin()
    {
        var y = Machine(40);
        y.Go(0.1);
        y.Stand(7);
        y.M.Wake("m");
        y.Bench.Story.Done = true;
        var saves = 0;
        y.G.Events.On("save", _ => saves++);
        y.Go(40, () =>
        {
            y.Duel();
            return y.X.Off;
        });
        y.Hold("scan", false);
        var seconds = y.Log[^1].T - y.Log[0].T;
        y.Go(3);
        var record = y.Bench.Story.Flags["machines"]!["m"]!;
        Assert.True(y.X is { Off: true, Phase: MachinePhase.Off, Awake: false });
        Assert.Equal(3, y.Count("hit"));
        Assert.Equal("off", y.Log[^1].Kind);
        Assert.Equal(3, saves);
        Assert.True((bool)record["off"]!);
        Assert.Equal(3, (double)record["hits"]!);
        Assert.True(seconds < 24, $"{seconds:F1} s");
        Assert.False(y.Bench.Scan.Fight);
        Assert.True(y.M.Heat < 0.35, $"heat {y.M.Heat}");
    }

    [Fact(DisplayName = "Dauerstrahl gewinnt nicht")]
    public void ConstantBeamDoesNotWin()
    {
        var y = Machine(40, 0, Fixed);
        y.Go(0.1);
        y.Stand(7);
        y.M.Wake("m");
        y.Go(45, () =>
        {
            y.Look();
            y.Hold("scan", true);
            y.Eva.O2 = 1;
            return false;
        });
        Assert.Equal(0, y.X.Hits);
        Assert.Equal(1, y.Count("jam"));
        Assert.True(y.Bench.Scan.Jammed);
    }

    [Fact(DisplayName = "Loslassen löst die Sperre")]
    public void LettingGoEndsTheJam()
    {
        var y = Machine(40, 0, Fixed);
        y.G.Settings.Resist = "ruhig";
        y.Go(0.1);
        y.Stand(7);
        y.M.Wake("m");
        y.Go(14, () =>
        {
            y.Look();
            y.Hold("scan", !y.Bench.Scan.Jammed);
            return y.X.Hits > 0;
        });
        Assert.True(y.Count("jam") > 0);
        Assert.Equal(1, y.X.Hits);
    }

    [Fact(DisplayName = "Mond: zwei Treffer, steht fest, wacht allein auf")]
    public void OnTheMoonItStandsStill()
    {
        var y = new Yard(World(Worlds[0]), 60, 0, o => o with { Fixed = true, Need = 2, Near = 12 });
        y.Go(0.5);
        var p = y.X.Pos;
        y.Go(3);
        var slept = !y.X.Awake;
        y.Stand(7);
        double yaw = 0;
        y.Go(30, () =>
        {
            yaw = Math.Max(yaw, Math.Abs(y.X.HornYaw));
            y.Duel();
            return y.X.Off;
        });
        Assert.True(slept, "did not sleep");
        Assert.True(y.X is { Off: true, Hits: 2 });
        Assert.True(y.X.Pos.DistanceTo(p) < 0.01, "has driven");
        Assert.True(yaw > 0.05, "the horn does not turn");
        Assert.True(y.Count("wake") > 0);
    }

    [Fact(DisplayName = "Auslauf und Schiff")]
    public void KeepsToItsAreaAndAwayFromTheShip()
    {
        var y = Machine(26, 0, o => o with { Leash = 10 });
        y.G.Settings.Resist = "ruhig";
        y.Go(0.1);
        var home = y.X.Pos;
        y.M.Wake("m");
        double far = 0, ship = 99, v = 0, a = 0;
        y.Go(90, () =>
        {
            a += 1 / 30.0;
            y.Eva.SetPose(a < 40 ? Off(y.Bench, 9, 0) : Off(y.Bench, 26 + 16 * Math.Cos(a / 20), 16 * Math.Sin(a / 20)), 0);
            far = Math.Max(far, y.X.Pos.DistanceTo(home));
            ship = Math.Min(ship, y.X.Pos.DistanceTo(y.G.Ship.Pos));
            v = Math.Max(v, y.X.V);
            return false;
        }, 1 / 30.0);
        Assert.InRange(far, 5, 10.6);
        Assert.True(ship > 13.4, $"at the ship {ship:F1}");
        Near(0.9, v, 0.03, "speed");
    }

    [Fact(DisplayName = "Platz: Abstand zum Schiff, flach, trocken")]
    public void PlaceIsFlatDryAndAwayFromTheShip()
    {
        var b = OnFoot("candor");
        var g = b.G;
        var r = g.World.Ref.R;
        var plain = g.Terrain!;
        var up = g.Ship.Pos.Normalized();
        var (east, north) = MathX.EastNorth(up);
        var atShip = Off(b, 0, 0);
        g.Terrain = new ShapedGround(r, Steep, SteepNormal, Steep(atShip) - 1);
        var y = new Yard(b, 28);
        var second = new Yard(b, 3, 0, o => o with { Id = "n" }).X;
        y.Go(0.1);
        var x = y.X;
        var flat = SteepNormal(x.Pos, 1).Dot(x.Pos.Normalized());
        var along = (x.Pos - g.Ship.Pos).Dot(east);
        g.Settings.Resist = "ruhig";
        y.M.Wake("m");
        var tilt = 1.0;
        y.Go(40, () =>
        {
            y.Eva.SetPose(Off(b, 60, 5), 0);
            Assert.True(double.IsFinite(x.Pos.X + x.Quat.X + x.Horn.X), "NaN");
            tilt = Math.Min(tilt, SteepNormal(x.Pos, 1).Dot(x.Up));
            return false;
        }, 1 / 30.0);
        Assert.True(flat > 0.98, $"steep {flat:F3}");
        Assert.True(along < 23, $"in the slope {along}");
        Assert.True(second.Pos.DistanceTo(g.Ship.Pos) >= 14, $"ship {second.Pos.DistanceTo(g.Ship.Pos)}");
        Assert.True(tilt > 0.9, $"drives into the slope {tilt:F2}");
        return;

        double Steep(DVec3 p)
        {
            var d = (p.Normalized() - up) * r;
            return plain.HeightAt(p) + 0.9 * Math.Max(0, d.Dot(east) - 22) - 6 * Math.Max(0, Math.Abs(d.Dot(north)) - 30) / 30;
        }

        DVec3 SteepNormal(DVec3 p, double e)
        {
            var n = p.Normalized();
            var (be, bn) = MathX.EastNorth(n);
            return n.AddScaled(be, -(H(e, 0) - H(-e, 0)) / (2 * e)).AddScaled(bn, -(H(0, e) - H(0, -e)) / (2 * e)).Normalized();

            double H(double ex, double ny) => Steep(n.AddScaled(be, ex / r).AddScaled(bn, ny / r));
        }
    }

    [Fact(DisplayName = "neigt sich mit dem Hang (8 Grad)")]
    public void TiltsWithTheSlope()
    {
        var b = OnFoot("candor");
        var g = b.G;
        var r = g.World.Ref.R;
        var up = g.Ship.Pos.Normalized();
        var east = MathX.EastNorth(up).East;
        var k = Math.Tan(8 / 57.2958);
        var h0 = g.Terrain!.HeightAt(g.Ship.Pos);
        var normal = up.AddScaled(east, -k).Normalized();
        g.Terrain = new ShapedGround(r, p => h0 + k * ((p.Normalized() - up) * r).Dot(east), (_, _) => normal);
        var y = new Yard(b, 40);
        g.Settings.Resist = "ruhig";
        y.Go(0.1);
        y.M.Wake("m");
        double worst = 0, path = 0, gap = 0, n = 0;
        var last = y.X.Pos;
        y.Go(30, () =>
        {
            n += 1 / 30.0;
            y.Eva.SetPose(Off(b, 40 + 9 * Math.Cos(n / 5), 9 * Math.Sin(n / 5)), 0);
            path += y.X.Pos.DistanceTo(last);
            last = y.X.Pos;
            if (n > 1) worst = Math.Max(worst, DVec3.UnitY.Rotate(y.X.Quat).AngleTo(normal) * 57.2958);
            gap = Math.Max(gap, Math.Abs(y.X.Pos.Length - r - g.Terrain!.HeightAt(y.X.Pos)));
            return false;
        }, 1 / 30.0);
        output.WriteLine($"largest difference {worst:F2} degrees, way {path:F1} m, height {gap:F3} m");
        Assert.True(worst < 2, $"tilt differs by {worst:F1}");
        Assert.True(path > 3, $"hardly drives {path:F1}");
        Assert.True(gap < 0.05, $"floats {gap:F3}");
    }

    private sealed class OneRock(RockHit rock) : IRocks
    {
        public string Name => "rocks";
        public void Push(ref DVec3 pos, ref DVec3 vel, in DVec3 up, double radius) { }
        public IReadOnlyList<RockHit> Nearest(in DVec3 pos, double radius) => rock.Pos.DistanceTo(pos) < rock.R + radius ? [rock] : [];
    }

    [Fact(DisplayName = "Hindernis wird umfahren, nie festgefahren")]
    public void DrivesAroundAnObstacle()
    {
        var b = OnFoot("candor");
        var rock = Off(b, 45, 0);
        b.G.Add(new OneRock(new RockHit(rock, 2.2, 1.5, 0)));
        var y = new Yard(b, 52);
        b.G.Settings.Resist = "ruhig";
        y.Go(0.1);
        y.M.Wake("m");
        var min = 99.0;
        y.Go(90, () =>
        {
            y.Eva.SetPose(Off(b, 38, 0), 0);
            min = Math.Min(min, y.X.Pos.DistanceTo(rock));
            return false;
        }, 1 / 30.0);
        var d = y.X.Pos.DistanceTo(Off(b, 38, 0));
        Assert.True(min > 2.2, $"inside the rock {min:F2}");
        Assert.True(d < 5, $"does not get past {d:F1}");
    }

    [Fact(DisplayName = "schiebt die Figur sanft, steckt nicht in ihr")]
    public void PushesTheFigureGently()
    {
        var y = Machine(40);
        y.Go(0.1);
        y.Stand(0.4);
        double v = 0;
        var p = y.Eva.Pos;
        y.Go(1.5, () =>
        {
            v = Math.Max(v, y.Eva.Pos.DistanceTo(p) / Dt);
            p = y.Eva.Pos;
            return false;
        });
        Assert.InRange(y.Eva.Pos.DistanceTo(y.X.Pos), 0.95, 2);
        Assert.True(v < 14, $"jerk {v:F1}");
    }

    private static JsonObject Reload(JsonObject flags) => (JsonObject)JsonNode.Parse(flags.ToJsonString())!;

    [Fact(DisplayName = "Spielstand mitten im Gefecht")]
    public void SaveGameInTheMiddleOfTheFight()
    {
        var a = Machine(40);
        a.Go(0.1);
        a.Stand(7);
        a.M.Wake("m");
        a.Go(40, () =>
        {
            a.Duel();
            return a.X.Hits == 2;
        });
        var p = a.X.Pos;

        var second = OnFoot("candor");
        second.Story.Flags = Reload(a.Bench.Story.Flags);
        var b = new Yard(second, 40);
        b.Go(0.1);
        Assert.Equal(2, b.X.Hits);
        Assert.True(b.X.Pos.DistanceTo(p) < 0.02, $"place {b.X.Pos.DistanceTo(p):F3}");
        Assert.False(b.X.Awake, "loaded awake");
        b.M.Wake("m");
        b.Stand(7);
        b.Go(14, () =>
        {
            b.Duel();
            return b.X.Off;
        });
        Assert.True(b.X is { Off: true, Hits: 3 }, "not finished");

        var third = OnFoot("candor");
        third.Story.Flags = Reload(second.Story.Flags);
        var c = new Yard(third, 40);
        c.Go(0.2);
        c.M.Wake("m");
        c.Go(0.5);
        Assert.True(c.X is { Off: true, Awake: false }, "off does not stay off");
        third.Story.Flags = [];
        c.Go(0.1);
        Assert.Null(c.M.Get("m"));
        var d = new Yard(third, 40);
        d.Go(0.1);
        Assert.True(d.X is { Hits: 0, Off: false }, "the new game is not fresh");
    }

    [Fact(DisplayName = "ruht im Schiff und im Menü")]
    public void RestsInTheShipAndInTheMenu()
    {
        var y = Machine();
        y.G.Settings.Resist = "ruhig";
        y.Go(0.1);
        y.Stand(8);
        y.M.Wake("m");
        y.Go(4.2);
        Assert.Equal(MachinePhase.Hammer, y.X.Phase);
        y.Bench.Ui.MenuOpen = true;
        y.Go(3);
        Assert.Equal(MachinePhase.Hammer, y.X.Phase);
        y.Bench.Ui.MenuOpen = false;
        y.G.SetMode("flight");
        y.Log.Clear();
        var p = y.X.Pos;
        y.Go(20);
        Assert.Empty(y.Log);
        Assert.True(y.X.Pos.DistanceTo(p) < 0.01 && !y.X.Open, "goes on");
        y.G.SetMode("eva");
        y.Stand(8);
        y.Go(Cycle + 1);
        Assert.True(y.Count("ring") > 0, "does not wake up again");
    }

    [Fact(DisplayName = "anderer Körper und zurück")]
    public void AnotherWorldAndBack()
    {
        var y = Machine();
        y.Go(0.1);
        var p = y.X.Pos;
        y.M.Wake("m");
        Move(y.Bench, "moon", 10, 10);
        y.Go(1);
        var heat = y.M.Heat;
        Move(y.Bench, "mars", -5.9741, -69.4416);
        y.Go(0.2);
        Assert.True(y.X.Pos.DistanceTo(p) < 0.02, $"place {y.X.Pos.DistanceTo(p)}");
        Assert.True(y.X.Awake, "fallen asleep");
        Assert.True(heat < 0.2, $"heat {heat}");
    }

    [Fact(DisplayName = "ruhig: kein Schaden")]
    public void CalmMeansNoDamage()
    {
        var y = Machine(40, 0, Fixed);
        y.G.Settings.Resist = "ruhig";
        y.Go(0.1);
        y.Stand(5);
        var o2 = y.Eva.O2;
        var p = y.Eva.Pos;
        y.M.Wake("m");
        y.Go(20);
        Assert.True(o2 - y.Eva.O2 < 0.03);
        Assert.True(y.Eva.Pos.DistanceTo(p) < 0.05);
        Assert.Equal(0, y.Count("struck"));
        Assert.Equal(3, y.Count("ring"));
    }

    [Fact(DisplayName = "Untätiger Spieler verliert keinen Fortschritt")]
    public void AnIdlePlayerLosesNoProgress()
    {
        var y = Machine();
        var rescue = 0;
        y.G.Events.On("eva:rescue", _ => rescue++);
        y.Go(0.1);
        y.X.Hits = 1;
        y.Stand(6);
        y.M.Wake("m");
        y.Go(100, null, 1 / 30.0);
        Assert.Equal(1, y.X.Hits);
        Assert.Equal(1, rescue);
        Assert.Equal("flight", y.G.Mode);
        Assert.True(y.Count("struck") >= 5, "hardly hit");
    }

    [Fact(DisplayName = "Hinweis „Jetzt springen“: wer ihm folgt, wird nie getroffen")]
    public void WhoeverFollowsTheHintIsNeverHit()
    {
        // Four worlds, every distance, 0.15 to 0.55 s of reaction, standing and walking towards the machine; the hint comes
        // once for every ring and does not jump back.
        var bad = new List<string>();
        foreach (var w in Worlds)
        foreach (var d in new[] { 3, 4.5, 6, 8, 9.5 })
        foreach (var react in new[] { 0.15, 0.35, 0.55 })
        foreach (var walk in new[] { false, true })
        {
            if (walk && d < 6) continue;
            var y = new Yard(World(w), 30, 0, Fixed);
            y.Go(0.1);
            y.Stand(d + (walk ? 7 : 0));
            y.M.Wake("m");
            var since = -1.0;
            var jumped = false;
            var order = "";
            y.Go(7, () =>
            {
                if (walk)
                {
                    y.Look();
                    y.Hold("forward", y.X.Pos.DistanceTo(y.Eva.Pos) > 2);
                }
                var s = !y.Bench.Ui.Prompts.ContainsKey("machine") ? '-' : y.Bench.Ui.PromptOptions["machine"]?.Hot == true ? 'J' : 'b';
                if (!order.EndsWith(s)) order += s;
                if (s == 'J' && since < 0) since = 0;
                if (since >= 0 && (since += Dt) > react && !jumped)
                {
                    jumped = true;
                    y.G.Input.Press("up");
                }
                return false;
            });
            var struck = y.Count("struck");
            if (struck > 0 || !jumped || !Regex.IsMatch(order, "^-b?J-$")) bad.Add($"{w.Body} {d} m walk {walk} {react} s: struck {struck}, order {order}");
        }
        Assert.Empty(bad);
    }

    [Fact(DisplayName = "immer nur eine Anweisung, Taste nur, wenn sie wirkt")]
    public void OnlyOneInstructionAtATime()
    {
        var y = Machine(40, 0, Fixed);
        var ui = y.Bench.Ui;
        var bad = new HashSet<string>();
        int both = 0, open = 0;
        y.Go(0.1);
        y.Stand(6);
        y.M.Wake("m");
        y.Go(7, () =>
        {
            y.Look();
            var scan = ui.Prompts.GetValueOrDefault("scan");
            var machine = ui.Prompts.GetValueOrDefault("machine");
            var key = scan is not null && !string.IsNullOrEmpty(ui.PromptOptions["scan"]?.Key);
            both = !string.IsNullOrEmpty(scan) && !string.IsNullOrEmpty(machine) ? both + 1 : 0;
            if (both > 2) bad.Add($"{scan} + {machine}");
            if (key && !y.X.Open) bad.Add($"key during {y.X.Phase}");
            if (key) open++;
            if (y.M.Dodge) y.G.Input.Press("up");
            return false;
        });
        Assert.Empty(bad);
        Assert.True(open > 20, $"the key of the beam is missing: {open}");
        var gauge = ui.Markers["schuerfer_ziel"].Gauge!();
        Assert.Equal(3, gauge.Of);
        Assert.Equal(0, gauge.N);
    }

    [Fact(DisplayName = "zurückweichen statt springen gewinnt auch")]
    public void SteppingBackWinsToo()
    {
        // Walks out of reach while it anchors, and comes back after a reaction time.
        var bad = new List<string>();
        foreach (var w in Worlds[..2])
        foreach (var react in new[] { 0.2, 0.4 })
        {
            var y = new Yard(World(w), 40);
            y.Go(0.1);
            y.Stand(8);
            y.M.Wake("m");
            double quiet = 0;
            y.Go(90, () =>
            {
                var x = y.X;
                Walk(false);
                y.Hold("scan", false);
                var calm = x is { Phase: MachinePhase.Listen, Ring: < 0 };
                quiet = calm ? quiet + Dt : 0;
                var d = y.Eva.Pos.DistanceTo(x.Pos);
                var away = x.Phase is MachinePhase.Anchor or MachinePhase.Hammer || x is { Phase: MachinePhase.Listen, Ring: >= 0 }
                    || (x.Phase == MachinePhase.Drive && d < 7.5);
                if (away && d < 11.2)
                {
                    LookAt(y.Bench, y.Eva.Pos * 2 - x.Pos);
                    Walk(true);
                }
                else
                {
                    y.Look();
                    if (!away && quiet > react)
                    {
                        if (x.Horn.DistanceTo(y.Eva.Eye) > 7.6) Walk(true);
                        y.Hold("scan", true);
                    }
                }
                return x.Off || y.G.Mode != "eva";

                void Walk(bool on)
                {
                    y.Hold("forward", on);
                    y.Hold("boost", on);
                }
            });
            var struck = y.Count("struck");
            if (!y.X.Off || struck > 1) bad.Add($"{w.Body} {react} s: off {y.X.Off}, hits {y.X.Hits}, struck {struck}");
        }
        Assert.Empty(bad);
    }

    [Fact(DisplayName = "Gamepad: RT springt, Kampf ist zu gewinnen")]
    public void TheFightCanBeWonWithAGamepad()
    {
        var b = OnFoot("candor");
        var pad = b.G.Input.Pad;
        pad.Connected = true;
        var eva = b.Eva;
        double high = 0;
        Go(0.3);
        pad.Buttons[7] = 0.2;
        Go(0.5);
        var light = high;
        pad.Buttons[7] = 1;
        Go(0.7);
        pad.Buttons[7] = 0;
        b.Tick(2, null, Dt);
        // Held down: one jump, not many.
        pad.Buttons[7] = 1;
        var jumps = 0;
        var up = false;
        b.Tick(9, () =>
        {
            if (!eva.Grounded && !up) jumps++;
            up = !eva.Grounded;
            return false;
        }, Dt);
        pad.Buttons[7] = 0;
        b.Tick(1, null, Dt);

        var y = new Yard(b, 40);
        y.Go(0.1);
        y.Stand(6);
        y.M.Wake("m");
        y.Go(60, () =>
        {
            y.Look();
            pad.Buttons[2] = y.X.Phase == MachinePhase.Listen ? 1 : 0;
            pad.Buttons[7] = y.M.Dodge ? 1 : 0;
            pad.Axes[1] = y.X.Phase != MachinePhase.Listen && eva.Pos.DistanceTo(y.X.Pos) > 6 ? -1 : 0;
            return y.X.Off;
        });
        Assert.True(light < 0.01, "light pressure jumps");
        Assert.True(high > 0.25, $"height {high:F2}");
        Assert.Equal(1, jumps);
        Assert.True(y.X.Off, $"not won {y.X.Hits}");
        Assert.Equal(0, y.Count("struck"));
        return;

        void Go(double seconds) => b.Tick(seconds, () =>
        {
            high = Math.Max(high, eva.FootH);
            return false;
        }, Dt);
    }

    [Fact(DisplayName = "wartet mit dem ersten Schlag, bis die Erklärung vorbei ist")]
    public void WaitsUntilTheExplanationIsOver()
    {
        var talk = true;
        var y = Machine(40, 0, o => o with { Wait = () => talk });
        y.Go(0.1);
        y.Stand(7);
        var p = y.X.Pos;
        y.M.Wake("m");
        y.Go(12);
        Assert.True(y.X.Awake && y.Log.Count == 1 && y.X.Pos.DistanceTo(p) < 0.01, $"moves before: {string.Join(", ", y.Log)}");
        var yaw = Math.Abs(y.X.HornYaw);
        talk = false;
        y.Go(MachineRules.Start + MachineRules.Drive + 0.1);
        Assert.Equal(MachinePhase.Anchor, y.X.Phase);
        Assert.True(yaw > 0.02, "does not listen to the player");
    }

    [Fact(DisplayName = "schlafende Maschine antwortet auf den Messstrahl")]
    public void ASleepingMachineAnswersTheBeam()
    {
        var y = Machine(40);
        y.Go(0.1);
        y.Stand(6);
        Beam();
        var first = Notes().Count;
        Beam();
        y.M.Wake("m");
        y.Go(0.2);
        Assert.True(first > 0);
        Assert.Equal(1, Notes().Count(q => q.Contains("Nordkolk")));
        Assert.Equal(0, y.Count("hit"));
        Assert.Equal(0, y.X.Hits);
        Assert.Contains("tech_schuerfer", y.G.Get<Core.Story.Logbook>("log")!.List);
        return;

        List<string> Notes() => [.. y.Bench.UiCalls.Where(q => q.Name == "notify").Select(q => (string)q.Data![0]!)];

        void Beam()
        {
            y.Go(3, () =>
            {
                LookAt(y.Bench, y.X.Pos.AddScaled(y.X.Up, 0.9));
                y.Hold("scan", true);
                return false;
            });
            y.Hold("scan", false);
        }
    }

    [Fact(DisplayName = "durchschnittlicher Spieler: Mitte zwischen 40 und 90 s")]
    public void AnAveragePlayerNeedsAboutAMinute()
    {
        var times = new List<double>();
        var struck = new List<int>();
        var lost = 0;
        for (var i = 0; i < 12; i++)
        {
            var y = Machine(40);
            y.Go(0.1);
            y.Stand(14, i);
            var step = Human(y, i + 1);
            y.M.Wake("m");
            y.Go(200, () =>
            {
                step();
                return y.X.Off || y.G.Mode != "eva";
            });
            if (!y.X.Off) lost++;
            else times.Add(y.Log[^1].T - y.Log[0].T);
            struck.Add(y.X.Struck);
        }
        times.Sort();
        var sum = $"middle {times[times.Count / 2]:F0} s, {string.Join(", ", times.Select(q => $"{q:F0}"))}; struck {string.Join(", ", struck)}; lost {lost}";
        output.WriteLine(sum);
        Assert.True(lost <= 1 && times[times.Count / 2] is >= 40 and <= 90, sum);
    }

    /// <summary>Not in the browser version's tests. Without a machine this runs in every frame of the game.</summary>
    [Fact]
    public void Update_AllocatesNothingWhileNothingHappens()
    {
        Assert.Equal(1, FreeFrames(Game(), "machines", 5));
        var y = Machine();
        y.Stand(8);
        y.M.Wake("m");
        Assert.InRange(FreeFrames(y.Bench, "machines", 30, y.Look), 0.95, 1);
    }
}
