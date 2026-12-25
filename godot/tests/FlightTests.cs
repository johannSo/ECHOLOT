using System.Text.Json;
using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Core.World;
using Xunit.Abstractions;
using static Echolot.Tests.Golden;

namespace Echolot.Tests;

/// <summary>Flight, cruise and guide against goldens/flight.json, on the real Moon.</summary>
public class FlightTests(ITestOutputHelper output)
{
    private const double Dt = 1 / 60.0;
    private static readonly string[] Recorded = ["gear", "decouple", "autoland", "touchdown", "bump", "crash", "liftoff"];

    // ---------- Stand-ins ----------

    /// <summary>The ground without graphics: heightAt, altitude and normalAt of src/render/terrain.ts.</summary>
    private sealed class FieldTerrain(HeightInit init) : ITerrain
    {
        private readonly HeightField _field = new(init);

        public int Pending => 0;
        public int Drawn => 99;
        public bool NearReady => true;
        public double? SeaLevel => init.SeaLevel;

        public double HeightAt(in DVec3 dir)
        {
            var l = dir.Length;
            return _field.Height(dir.X / l, dir.Y / l, dir.Z / l);
        }

        public double Altitude(in DVec3 pos) => pos.Length - init.R - HeightAt(pos);

        public DVec3 NormalAt(in DVec3 pos, double eps)
        {
            var up = pos / pos.Length;
            var e = new DVec3(up.Z, 0, -up.X);
            if (e.LengthSq < 1e-9) e = DVec3.UnitX;
            e = e.Normalized();
            var n = up.Cross(e);
            var k = eps / init.R;
            var dx = (Shifted(k, 0) - Shifted(-k, 0)) / (2 * eps);
            var dy = (Shifted(0, k) - Shifted(0, -k)) / (2 * eps);
            return up.AddScaled(e, -dx).AddScaled(n, -dy).Normalized();

            double Shifted(double a, double b) => HeightAt(up.AddScaled(e, a).AddScaled(n, b));
        }
    }

    /// <summary>Gentle waves, without memory: the height function of the game keeps craters in a cache of its own.</summary>
    private sealed class Waves(double radius) : ITerrain
    {
        public int Pending => 0;
        public int Drawn => 99;
        public bool NearReady => true;
        public double? SeaLevel => null;
        public double HeightAt(in DVec3 dir) => 40 * Math.Sin(dir.X / dir.Length * radius / 9000) * Math.Cos(dir.Z / dir.Length * radius / 7000);
        public double Altitude(in DVec3 pos) => pos.Length - radius - HeightAt(pos);
        public DVec3 NormalAt(in DVec3 pos, double eps) => pos.Normalized();
    }

    private sealed class FakeStory : IStoryGoal
    {
        public string Name => "story";
        public Goal Goal { get; set; } = new() { Kind = "wait" };
        public Goal ActiveGoal => Goal;
        public bool Recovering { get; set; }
        public bool Done { get; set; }
        public bool Cine { get; set; }
        public bool Choosing { get; set; }
    }

    private sealed class FakeIce : IIce
    {
        public string Name => "ice";
        public string State { get; set; } = "aus";
        public bool Shield => false;
        public int Assists;
        public void Assist() => Assists++;
    }

    private sealed class FakeEva : IEva
    {
        public string Name => "eva";
        public DVec3 Pos { get; set; }
        public bool Active => true;
        public DVec3 Eye => Pos;
        public bool Grounded => true;
        public double JumpT => -1;
        public bool Lamp { get; set; }
        public bool LampAuto { get; set; }
        public string? Clip => null;
        public GameTask PlayClip(string name) => GameTask.Completed;
        public bool Locked { get; set; }
        public WalkGoal? Goal { get; set; }
        public DVec3 Hatch;
        public int LadderCuts;
        public DVec3 HatchPos() => Hatch;

        public GameTask<bool> GoTo(in DVec3 pos, bool run, double stop)
        {
            Goal?.Done.Resolve(false);
            Goal = new WalkGoal { Pos = pos, Run = run, Stop = stop };
            return Goal.Done;
        }

        public GameTask ToLadder()
        {
            LadderCuts++;
            return GameTask.Completed;
        }
    }

    private sealed class FakeUi : IUi
    {
        public readonly List<string> Notes = [];
        public string Name => "ui";
        public bool MenuOpen { get; set; }
        public void Notify(string text, string kind) => Notes.Add(text);
        public void Subtitle(string who, string text, double seconds) { }
        public void Objective(string? text, string? hint) { }
        public void Prompt(string id, string? text, PromptOpts? opts) { }
        public void Marker(string id, MarkerDef? marker) { }
        public GameTask Title(string big, string? small, double seconds) => GameTask.Completed;
        public GameTask<string> Choice(string question, IReadOnlyList<ChoiceOption> options) => GameTask.FromResult("");
        public GameTask Fade(double to, double seconds, DVec3? color) => GameTask.Completed;
        public void Letterbox(bool on) { }
        public void Hud(bool visible) { }
        public GameTask Credits() => GameTask.Completed;
        public void OpenMap() { }
        public void OpenLog(string? id) { }
    }

    private sealed class Bench
    {
        public readonly GameCore G = new(new MemoryStorage(), 12345);
        public readonly Cruise Cruise;
        public readonly Guide Guide;
        public readonly Flight Flight;
        public readonly FakeStory Story = new();
        public readonly FakeUi Ui = new();
        public readonly List<(double T, string Name, object? Data)> Events = [];
        public ShipState Ship => G.Ship;

        public Bench(bool moon = true, bool guide = false)
        {
            Cruise = G.Add(new Cruise(G));
            Guide = new Guide(G);
            if (guide) G.Add(Guide);
            Flight = G.Add(new Flight(G));
            if (guide)
            {
                G.Add(Ui);
                G.Add(Story);
            }
            if (moon)
            {
                G.Terrain = new FieldTerrain(TerrainTests.Init("moon"));
                G.SurfaceId = "moon";
                G.SurfaceReady = true;
                G.SetRef("moon");
            }
            G.SetMode("flight");
        }

        public void Listen(params string[] names)
        {
            foreach (var name in names) G.Events.On(name, data => Events.Add((G.Time, name, data)));
        }

        public int Count(string name) => Events.Count(e => e.Name == name);

        public void Run(double seconds, double dt = Dt, Action? each = null)
        {
            for (var i = 0; i < Math.Round(seconds / dt); i++)
            {
                G.Step(dt);
                each?.Invoke();
            }
        }

        public DVec3 Up => Ship.Pos.Normalized();
        public DVec3 Nose => new DVec3(0, 0, -1).Rotate(Ship.Quat);

        /// <summary>A point on the ground (or above it), metres ahead of the ship.</summary>
        public DVec3 PointAhead(double ahead, double height)
        {
            var flat = Nose.AddScaled(Up, -Nose.Dot(Up)).Normalized();
            var dir = (Ship.Pos + flat * ahead).Normalized();
            return dir * (G.World.Ref.R + (G.Ground?.HeightAt(dir) ?? 0) + height);
        }
    }

    private static DVec3 PlaceDir(string id, double lat = 0, double lon = 0) => MathX.LatLonToDir(Places.Get(id).Lat + lat, Places.Get(id).Lon + lon);

    // ---------- Comparison ----------

    /// <summary>Collects the largest difference per quantity.</summary>
    private sealed class Worst
    {
        private readonly Dictionary<string, (double Value, double T)> _worst = [];

        public void Add(string name, double difference, double t)
        {
            if (double.IsNaN(difference)) difference = double.PositiveInfinity;
            if (!_worst.TryGetValue(name, out var w) || difference > w.Value) _worst[name] = (difference, t);
        }

        public double this[string name] => _worst[name].Value;
        public override string ToString() => string.Join(", ", _worst.Select(w => $"{w.Key} {w.Value.Value:E1} (t = {w.Value.T:0.0})"));
    }

    private static double Difference(in DQuat a, in DQuat b)
    {
        double x = a.X - b.X, y = a.Y - b.Y, z = a.Z - b.Z, w = a.W - b.W;
        return Math.Sqrt(x * x + y * y + z * z + w * w);
    }

    private static void Compare(JsonElement e, ShipState s, Worst worst, double t)
    {
        worst.Add("position m", (e.V("pos") - s.Pos).Length, t);
        worst.Add("velocity m/s", (e.V("vel") - s.Vel).Length, t);
        worst.Add("attitude", Difference(e.Q("quat"), s.Quat), t);
        worst.Add("rate", (e.V("rate") - s.Rate).Length, t);
        worst.Add("rcs", (e.V("rcs") - s.Rcs).Length, t);
        foreach (var (name, value) in new[]
                 {
                     ("throttle", s.Throttle), ("thrMain", s.ThrMain), ("thrLift", s.ThrLift), ("gear", s.Gear), ("fuel", s.Fuel),
                     ("alt", s.Alt), ("radarAlt", s.RadarAlt),
                 })
            worst.Add(name, Math.Abs(e.D(name) - value), t);
        Assert.Equal(e.GetProperty("landed").GetBoolean(), s.Landed);
        Assert.Equal(e.GetProperty("decoupled").GetBoolean(), s.Decoupled);
    }

    private static void AssertClose(Worst worst)
    {
        Assert.True(worst["position m"] <= 1e-5, worst.ToString());
        Assert.True(worst["velocity m/s"] <= 1e-5, worst.ToString());
        foreach (var name in new[] { "attitude", "rate", "rcs", "throttle", "thrMain", "thrLift", "gear", "fuel" })
            Assert.True(worst[name] <= 1e-6, $"{name}: {worst}");
        Assert.True(worst["alt"] <= 1e-5 && worst["radarAlt"] <= 1e-5, worst.ToString());
    }

    private static void SameEvents(JsonElement expected, List<(double T, string Name, object? Data)> actual)
    {
        var all = expected.EnumerateArray().ToArray();
        Assert.Equal(all.Select(e => e.S("name")), actual.Select(e => e.Name));
        for (var i = 0; i < all.Length; i++)
        {
            Near(all[i].D("t"), actual[i].T, 1e-9, what: actual[i].Name);
            var data = JsonSerializer.SerializeToElement(actual[i].Data, GameJson.Options);
            SameJson(all[i].GetProperty("data"), data, actual[i].Name);
        }
    }

    private static void SameJson(JsonElement expected, JsonElement actual, string what)
    {
        Assert.True(expected.ValueKind == actual.ValueKind, $"{what}: expected {expected}, got {actual}");
        if (expected.ValueKind == JsonValueKind.Number) Near(expected.D(), actual.D(), 1e-7, what: what);
        else if (expected.ValueKind == JsonValueKind.Object)
        {
            Assert.Equal(expected.EnumerateObject().Select(p => p.Name), actual.EnumerateObject().Select(p => p.Name));
            foreach (var p in expected.EnumerateObject()) SameJson(p.Value, actual.GetProperty(p.Name), $"{what}.{p.Name}");
        }
        else Assert.Equal(expected.ToString(), actual.ToString());
    }

    // ---------- Flight ----------

    [Fact]
    public void Flight_MatchesWeb()
    {
        var golden = Load("flight").GetProperty("scripted");
        var b = new Bench();
        b.Listen(Recorded);
        var start = golden.GetProperty("start");
        b.Flight.Place(MathX.LatLonToDir(start.D("lat"), start.D("lon")), start.D("alt"), start.D("heading"));
        var script = golden.Items("script").ToArray();
        var samples = golden.Items("samples").ToArray();
        var worst = new Worst();
        Compare(samples[0], b.Ship, worst, 0);
        var next = 0;
        for (var i = 0; i < 3600; i++)
        {
            while (next < script.Length && i >= Math.Round(script[next].D("t") * 60))
            {
                var step = script[next++];
                b.G.Input.Virtual.Clear();
                foreach (var part in new[] { "hold", "aim" })
                    if (step.TryGetProperty(part, out var held))
                        foreach (var p in held.EnumerateObject()) b.G.Input.Virtual[p.Name] = p.Value.D();
                if (step.TryGetProperty("press", out var press))
                    foreach (var p in press.EnumerateArray()) b.G.Input.Press(p.GetString()!);
            }
            b.G.Step(Dt);
            if ((i + 1) % 30 == 0) Compare(samples[(i + 1) / 30], b.Ship, worst, (i + 1) * Dt);
        }
        output.WriteLine(worst.ToString());
        AssertClose(worst);
        SameEvents(golden.GetProperty("events"), b.Events);
    }

    [Fact]
    public void Autoland_TouchesDownBelow2ms()
    {
        var golden = Load("flight").GetProperty("autoland");
        var b = new Bench();
        b.Listen(Recorded);
        var start = golden.GetProperty("start");
        var target = golden.V("target");
        b.Flight.Place(MathX.LatLonToDir(start.D("lat"), start.D("lon")), start.D("alt"), start.D("heading"));
        Assert.True(b.Flight.StartAuto(target));
        var samples = golden.Items("samples").ToArray();
        var worst = new Worst();
        Compare(samples[0], b.Ship, worst, 0);
        var i = 0;
        while (!b.Ship.Landed && i < 24000)
        {
            b.G.Step(Dt);
            if (++i % 30 == 0) Compare(samples[i / 30], b.Ship, worst, i * Dt);
        }
        Assert.True(b.Ship.Landed);
        Compare(golden.GetProperty("final"), b.Ship, worst, i * Dt);
        output.WriteLine($"{i * Dt:0.00} s: {worst}");
        Near(golden.D("seconds"), i * Dt, 1e-12);
        AssertClose(worst);
        SameEvents(golden.GetProperty("events"), b.Events);
        var touchdown = (Touchdown)b.Events.Single(e => e.Name == "touchdown").Data!;
        Assert.InRange(touchdown.V, 0, 2);
        Assert.False(touchdown.Hard);
        var miss = b.Up.DistanceTo(target.Normalized()) * b.G.World.Ref.R;
        Near(golden.D("missMetres"), miss, 1e-4);
    }

    [Fact]
    public void Autoland_WithoutTarget_FindsLevelGround()
    {
        var b = new Bench();
        b.Listen(Recorded);
        // Uneven ground beside the crater.
        b.Flight.Place(PlaceDir("daedalus", 0.9, 1.3), 500);
        b.G.Input.Press("autoland");
        b.G.Step(Dt);
        Assert.NotNull(b.Flight.Auto);
        b.Run(90);
        Assert.True(b.Ship.Landed);
        Assert.Null(b.Flight.Auto);
        var touchdown = (Touchdown)b.Events.Single(e => e.Name == "touchdown").Data!;
        Assert.InRange(touchdown.V, 0, 2);
        Assert.Equal(0, b.Count("crash"));
    }

    public static TheoryData<string> Descents => ["soft", "gear up", "boost", "nose down", "free fall", "fast and flat", "autoland", "take off and land"];

    [Theory]
    [MemberData(nameof(Descents))]
    public void Flight_At10Fps_DoesNotPassGround(string descent)
    {
        double deepest = 0, lowest = double.PositiveInfinity;
        foreach (var (lat, lon) in new[] { (0.0, 0.0), (0.02, -0.03), (0.9, 1.3), (-1.1, 0.4) })
        {
            var b = new Bench();
            b.Listen(Recorded);
            var v = b.G.Input.Virtual;
            b.Flight.Place(PlaceDir("daedalus", lat, lon), descent switch { "free fall" => 1500, "fast and flat" => 60, _ => 300 }, 0.7);
            b.Ship.Gear = b.Ship.GearTarget = descent == "gear up" ? 0 : 1;
            switch (descent)
            {
                case "soft" or "gear up": v["down"] = 1; break;
                case "boost": v["down"] = v["boost"] = 1; break;
                case "nose down":
                    b.Ship.Gear = b.Ship.GearTarget = 0;
                    b.Ship.Quat = MathX.LookQuat(-b.Up, b.Nose);
                    v["forward"] = v["boost"] = 1;
                    break;
                case "free fall": b.Ship.Decoupled = true; break;
                case "fast and flat":
                    b.Ship.Gear = b.Ship.GearTarget = 0;
                    b.Ship.Quat *= DQuat.FromAxisAngle(DVec3.UnitX, -0.15);
                    v["forward"] = v["boost"] = 1;
                    v["down"] = 0.5;
                    break;
                case "autoland": b.Flight.StartAuto(null); break;
                case "take off and land": v["down"] = 1; break;
            }
            var landed = false;
            b.Run(60, 0.1, () =>
            {
                if (b.Ship.Landed) landed = true;
                if (descent == "take off and land" && b.Ship.Landed)
                {
                    v.Clear();
                    b.Flight.LiftOff();
                }
                else if (descent == "take off and land" && landed) v["down"] = 1;
                var terrain = b.G.Terrain!;
                lowest = Math.Min(lowest, terrain.Altitude(b.Ship.Pos));
                foreach (var foot in b.Ship.Feet)
                {
                    var p = foot;
                    if (b.Ship.Gear < 0.5) p.Y = b.Ship.FootY * 0.55;
                    deepest = Math.Min(deepest, terrain.Altitude(p.Rotate(b.Ship.Quat) + b.Ship.Pos));
                }
            });
            Assert.True(b.Events.Any(e => e.Name is "touchdown" or "bump" or "crash"), "never reached the ground");
            output.WriteLine($"{lat}/{lon}: {string.Join(", ", b.Events.GroupBy(e => e.Name).Select(e => $"{e.Count()} {e.Key}"))}, deepest foot {deepest:0.000} m, lowest centre {lowest:0.00} m");
        }
        Assert.True(lowest > 0, $"centre {lowest} m");
        // Landed on four legs, single feet sink a little into uneven ground.
        Assert.True(deepest > -0.2, $"foot {deepest} m");
    }

    [Fact]
    public void Flight_OnlyChangesWarningsWithTheState()
    {
        var b = new Bench();
        b.Flight.Place(PlaceDir("daedalus"), 100);
        b.Ship.Fuel = 0.1;
        b.G.Input.Virtual["down"] = 1;
        b.Run(2);
        Assert.Equal(["TREIBSTOFF", "FAHRWERK"], b.Ship.Warnings);
        b.Ship.Vel = b.Up * -80;
        b.G.Step(Dt);
        Assert.Contains("SINKRATE", b.Ship.Warnings);
    }

    [Fact]
    public void Flight_FreeLook_TurnsHeadInsteadOfShip()
    {
        var b = new Bench();
        b.Flight.Place(PlaceDir("daedalus"), 2000);
        var i = b.G.Input;
        i.SetLocked(true);
        i.MouseButton(2, true);
        i.MouseMoved(100, 0);
        b.G.Step(Dt);
        Assert.InRange(b.Flight.Head.Yaw, -0.2, -0.18);
        Assert.Equal(0, b.Ship.Rate.Length);
        i.MouseButton(2, false);
        i.MouseMoved(100, 0);
        b.G.Step(Dt);
        Assert.True(b.Ship.Rate.Y < -0.01);
    }

    [Fact]
    public void Flight_ChangesReferenceBodyAtTheSphereOfInfluence()
    {
        var b = new Bench(moon: false);
        b.Listen("ref");
        var moon = b.G.World.BodyPos("moon");
        b.Ship.Pos = moon - moon.Normalized() * 3e7;
        b.G.Step(Dt);
        Assert.Equal("moon", b.G.World.Ref.Id);
        Near(3e7, b.Ship.Pos.Length, 1e-6);
        b.Ship.Pos = b.Up * 9e7;
        b.G.Step(Dt);
        Assert.Equal("earth", b.G.World.Ref.Id);
    }

    [Fact]
    public void Air_MatchesWeb()
    {
        double worst = 0;
        foreach (var body in Load("atmosphere").Items("bodies"))
        {
            var air = new Atmosphere(Bodies.Get(body.S("id")));
            foreach (var r in body.Items("air"))
            {
                Near(r[1].D(), air.Density(r[0].D()), 1e-13);
                Near(r[2].D(), air.Pressure(r[0].D()), 1e-13);
                worst = Math.Max(worst, Math.Abs(r[1].D() - air.Density(r[0].D())));
            }
        }
        output.WriteLine($"density {worst:E1}");
    }

    // ---------- Cruise ----------

    [Theory]
    [InlineData("toMoon")]
    [InlineData("toDaedalus")]
    public void Cruise_EarthToMoon_SameDuration(string name)
    {
        var golden = Load("flight").GetProperty("cruise").GetProperty(name);
        var target = golden.GetProperty("target");
        var place = target.TryGetProperty("place", out var p) ? p.GetString() : null;
        var b = new Bench(moon: false);
        var g = b.G;
        var start = golden.GetProperty("start");
        b.Flight.Place(MathX.LatLonToDir(start.D("lat"), start.D("lon")), start.D("alt"), start.D("heading"));
        b.Listen("cruiseStart", "cruiseEnd", "mode");
        g.Events.On<RefChange>("ref", e =>
        {
            b.Events.Add((g.Time, "ref", e));
            g.SurfaceReady = true;
            g.SurfaceId = e.To;
        });
        var estimate = b.Cruise.Estimate("moon");
        Near(golden.GetProperty("estimate").D("days"), estimate.Days, 1e-12);
        Near(golden.GetProperty("estimate").D("dist"), estimate.Dist, 1e-12);
        Near(golden.D("daysTo"), b.Cruise.DaysTo("moon", place), 1e-9);
        var worst = new Worst();
        Compare(start.GetProperty("state"), b.Ship, worst, 0);
        Assert.True(b.Cruise.Start(new TravelTarget("moon", place)));
        Near(golden.D("days"), b.Cruise.Days, 1e-9);
        Near(golden.D("distance"), b.Cruise.Distance, 1e-9);
        Assert.Equal(golden.D("duration"), b.Cruise.Duration);

        var samples = golden.Items("samples").ToArray();
        CompareCruise(samples[0], b, worst, 0);
        var i = 0;
        while (b.Cruise.Active && i < 12000)
        {
            g.Step(Dt);
            if (++i % 30 == 0) CompareCruise(samples[i / 30], b, worst, i * Dt);
        }
        CompareCruise(golden.GetProperty("final"), b, worst, i * Dt);
        output.WriteLine(worst.ToString());
        Near(golden.D("seconds"), i * Dt, 1e-12);
        // Doubles resolve 3e-5 m at the distance of the sun, where both ends of the way are computed.
        Assert.True(worst["position m"] <= 0.01, worst.ToString());
        Assert.True(worst["orientation"] <= 1e-9, worst.ToString());
        Assert.True(worst["progress"] <= 1e-12 && worst["jd"] <= 1e-8 && worst["remaining m"] <= 0.01, worst.ToString());
        Assert.True(worst["speed"] <= 1e-6 && worst["warp, relative"] <= 1e-6, worst.ToString());
        SameEvents(golden.GetProperty("events"), b.Events);
    }

    private static void CompareCruise(JsonElement e, Bench b, Worst worst, double t)
    {
        Assert.Equal(e.S("ref"), b.G.World.Ref.Id);
        worst.Add("position m", (e.V("pos") - b.Ship.Pos).Length, t);
        worst.Add("orientation", Difference(e.Q("quat"), b.Ship.Quat), t);
        worst.Add("progress", Math.Abs(e.D("progress") - b.Cruise.Progress), t);
        worst.Add("jd", Math.Abs(e.D("jd") - b.G.World.Jd), t);
        worst.Add("remaining m", Math.Abs(e.D("remaining") - b.Cruise.Remaining), t);
        worst.Add("speed", Math.Abs(e.D("speed") - b.Cruise.Speed), t);
        worst.Add("warp, relative", Math.Abs(e.D("warp") / b.Cruise.Warp - 1), t);
    }

    [Fact]
    public void Cruise_WaitsForTheGround_AtMost8Seconds()
    {
        double Seconds(double groundAfter)
        {
            var b = new Bench(moon: false);
            b.Cruise.Now = () => b.G.Time * 1000;
            b.Flight.Place(MathX.LatLonToDir(10, -120), 4e5);
            Assert.True(b.Cruise.Start(new TravelTarget("moon")));
            while (b.Cruise.Active && b.G.Time < 100)
            {
                b.G.Step(Dt);
                if (b.G.Time < groundAfter) continue;
                b.G.SurfaceReady = true;
                b.G.SurfaceId = "moon";
            }
            return b.G.Time;
        }
        Near(22, Seconds(0), 0.001);
        // Stretched from 19.8 s on: 3 s of waiting count as 0.45 s.
        Assert.InRange(Seconds(22.8), 24.4, 24.7);
        // 8 s of waiting, then the rest at full speed.
        Assert.InRange(Seconds(1000), 28.7, 28.9);
    }

    [Fact]
    public void Cruise_StartsOnlyInFreeFlight()
    {
        var b = new Bench();
        b.Flight.Place(PlaceDir("daedalus"), 1000);
        Assert.False(b.Cruise.Start(new TravelTarget("moon")));
        b.Ship.Landed = true;
        Assert.False(b.Cruise.Start(new TravelTarget("mars")));
        b.Ship.Landed = false;
        b.G.SetMode("eva");
        Assert.False(b.Cruise.Start(new TravelTarget("mars")));
        b.G.SetMode("flight");
        Assert.True(b.Cruise.Start(new TravelTarget("mars")));
        Assert.False(b.Cruise.Start(new TravelTarget("venus")));
    }

    // ---------- Guide ----------

    private static readonly Goal Nothing = new() { Kind = "wait" };

    private static Bench GuideBench(double alt)
    {
        var b = new Bench(guide: true);
        b.Listen([.. Recorded, "guide"]);
        b.Flight.Place(PlaceDir("daedalus", 0.02, -0.03), alt, 0.7);
        return b;
    }

    [Fact]
    public void Guide_Pilot_FliesToThePoint()
    {
        var b = GuideBench(800);
        var goal = b.PointAhead(6000, 900);
        // A quarter turn to the side, so that it has to turn first.
        b.Ship.Quat *= DQuat.FromAxisAngle(DVec3.UnitY, 1.5);
        b.Story.Goal = new Goal { Kind = "fly", Pos = () => goal, R = 200 };
        b.G.Step(Dt);
        Assert.Equal("pilot", b.Guide.Offer);
        Assert.Equal("W  vorwärts   ·   T  Automatik", b.Guide.Hint("W  vorwärts"));
        b.G.Input.Press("cruise");
        b.G.Step(Dt);
        Assert.True(b.Guide.Auto && b.Guide.Used);
        Assert.Equal("Die Automatik steuert   ·   Jede Steuertaste übernimmt", b.Guide.Hint("W  vorwärts"));
        var seconds = 0.0;
        while (b.Guide.Auto && seconds < 90)
        {
            b.G.Step(Dt);
            seconds += Dt;
        }
        output.WriteLine($"arrived after {seconds:0.0} s, {b.Guide.Dist:0} m away");
        // It hands over as soon as it is near.
        Assert.InRange(b.Guide.Dist, 0, 300);
        Assert.Null(b.Guide.Offer);
        Assert.Equal(new object?[] { true, false }, b.Events.Where(e => e.Name == "guide").Select(e => e.Data));
    }

    [Fact]
    public void Guide_Land_HandsOverToTheAutopilot()
    {
        var b = GuideBench(1500);
        var goal = b.PointAhead(4000, 0);
        b.Story.Goal = new Goal { Kind = "land", Pos = () => goal, Place = "daedalus" };
        // The story gives the autopilot the landing place, as in the game.
        b.G.Events.On<bool>("autoland", on =>
        {
            if (on && b.Flight.Auto is { Target: null } auto) auto.Target = goal;
        });
        b.G.Step(Dt);
        Assert.Equal("land", b.Guide.Offer);
        // The key B stands in the line of the objective already.
        Assert.Equal("B", b.Guide.Hint("B"));
        b.G.Input.Press("cruise");
        b.G.Step(Dt);
        Assert.False(b.Guide.Auto);
        Assert.NotNull(b.Flight.Auto);
        Assert.Null(b.Guide.Offer);
        b.Run(120, Dt);
        Assert.True(b.Ship.Landed);
        Assert.InRange(b.Ship.Pos.DistanceTo(goal), 0, 20);
        Assert.Equal(0, b.Count("crash") + b.Count("bump"));
    }

    [Fact]
    public void Guide_Alt_ClimbsIntoTheRange()
    {
        var b = GuideBench(200);
        b.Story.Goal = new Goal { Kind = "alt", Min = 8000, Max = 12000 };
        b.G.Step(Dt);
        Assert.Equal("alt", b.Guide.Offer);
        Near(9800, b.Guide.Climb, 1e-3);
        b.G.Input.Press("cruise");
        var lowest = double.PositiveInfinity;
        b.Run(120, Dt, () => lowest = Math.Min(lowest, b.Ship.RadarAlt));
        output.WriteLine($"height {b.Ship.Alt:0} m, lowest {lowest:0} m");
        Assert.True(b.Guide.Auto);
        Assert.InRange(b.Ship.Alt, 9000, 11000);
        Assert.True(lowest > 150);
    }

    [Fact]
    public void Guide_Alt_SinksInCloudWorlds()
    {
        var b = new Bench(moon: false, guide: true);
        b.G.SetRef("venus");
        b.G.Atmos = new Atmosphere(Bodies.Get("venus"));
        b.Flight.Place(MathX.LatLonToDir(5, 20), 75000);
        b.Story.Goal = new Goal { Kind = "alt", Min = 53000, Max = 57000 };
        b.G.Input.Press("cruise");
        b.Run(120);
        output.WriteLine($"height {b.Ship.Alt:0} m, {b.Ship.Pressure:0} Pa, {b.Ship.OutsideTemp:0} K");
        Assert.True(b.Guide.Auto);
        Assert.InRange(b.Ship.Alt, 53000, 57000);
        Assert.True(b.Ship.Pressure > 1000);
    }

    [Theory]
    [InlineData("forward")]
    [InlineData("brake")]
    public void Guide_AnyControlKeyTakesOver(string key)
    {
        var b = GuideBench(800);
        var goal = b.PointAhead(6000, 900);
        b.Story.Goal = new Goal { Kind = "fly", Pos = () => goal, R = 200 };
        b.G.Input.Press("cruise");
        b.Run(1);
        Assert.True(b.Guide.Auto);
        b.G.Input.Virtual[key] = 1;
        b.G.Step(Dt);
        Assert.False(b.Guide.Auto);
    }

    [Fact]
    public void Guide_OffersNothing_WithoutAGoalOrWhileBlocked()
    {
        var b = GuideBench(800);
        var goal = b.PointAhead(6000, 900);
        var fly = new Goal { Kind = "fly", Pos = () => goal, R = 200 };
        void Expect(string? offer)
        {
            b.G.Step(Dt);
            Assert.Equal(offer, b.Guide.Offer);
        }
        b.Story.Goal = Nothing;
        Expect(null);
        b.Story.Goal = fly;
        Expect("pilot");
        b.Story.Cine = true;
        Expect(null);
        b.Story.Cine = false;
        b.Story.Choosing = true;
        Expect(null);
        b.Story.Choosing = false;
        b.Flight.Locked = true;
        Expect(null);
        b.Flight.Locked = false;
        b.Story.Recovering = true;
        Expect(null);
        b.Story.Recovering = false;
        // Changing the goal ends the autopilot.
        b.G.Input.Press("cruise");
        Expect("pilot");
        Assert.True(b.Guide.Auto);
        b.Story.Goal = new Goal { Kind = "fly", Pos = () => goal, R = 200 };
        b.G.Step(Dt);
        Assert.False(b.Guide.Auto);
        // Not at the place: no position, no offer.
        b.Story.Goal = new Goal { Kind = "fly", Pos = () => null, R = 200 };
        Expect(null);
    }

    [Fact]
    public void Guide_InTheIce_AimsAndDoesNotLand()
    {
        var b = GuideBench(800);
        var ice = b.G.Add(new FakeIce { State = "läuft" });
        b.G.Input.Press("cruise");
        b.G.Step(Dt);
        Assert.Equal("aim", b.Guide.Offer);
        Assert.Equal(1, ice.Assists);
        b.G.Input.Press("autoland");
        b.G.Step(Dt);
        Assert.Null(b.Flight.Auto);
        Assert.Equal(["Landen erst, wenn der Fänger voll ist"], b.Ui.Notes);
    }

    [Fact]
    public void Guide_TellsWhoeverGetsLost()
    {
        var b = GuideBench(800);
        var goal = b.PointAhead(-5000, 800);
        b.Story.Goal = new Goal { Kind = "fly", Pos = () => goal, R = 200 };
        b.Run(15);
        Assert.Empty(b.Ui.Notes);
        b.Run(10);
        Assert.Equal(["Das Ziel liegt 5,0 km hinter dir.   T  Automatik"], b.Ui.Notes);
        b.Run(10);
        Assert.Single(b.Ui.Notes);
    }

    [Fact]
    public void Guide_OnFoot_WalksAroundTheShipAndCutsToTheLadder()
    {
        var b = GuideBench(800);
        var eva = b.G.Add(new FakeEva());
        b.Ship.Landed = true;
        DVec3 At(double x, double z) => new DVec3(x, -3, z).Rotate(b.Ship.Quat) + b.Ship.Pos;
        eva.Pos = At(-9, 0);
        eva.Hatch = At(-60, 0);
        b.G.SetMode("eva");
        var goal = At(40, 2);
        b.Story.Goal = new Goal { Kind = "walk", Pos = () => goal, R = 2 };
        b.G.Input.Press("cruise");
        b.Run(0.1);
        Assert.True(b.Guide.Auto);
        // The ship is in the way: first to the corner at the front or back.
        var corner = (eva.Goal!.Pos - b.Ship.Pos).Rotate(b.Ship.Quat.Inverse());
        Near(-7.2, corner.X, 1e-6);
        Near(13, Math.Abs(corner.Z), 1e-6);
        var walk = eva.Goal;
        b.Guide.Stop();
        Assert.Null(eva.Goal);
        Assert.False(walk.Done.Value);

        b.Story.Goal = new Goal { Kind = "enter" };
        b.G.Step(Dt);
        Assert.Equal("home", b.Guide.Offer);
        b.G.Input.Press("cruise");
        b.G.Step(Dt);
        Assert.Equal(1, eva.LadderCuts);
        Assert.False(b.Guide.Auto);
        Assert.Equal("home", b.Guide.Offer);
    }

    // ---------- Systems on board ----------

    [Fact]
    public void ShipSystems_FollowTheEngines()
    {
        var b = new Bench();
        var systems = new ShipSystems(b.G);
        b.Flight.Place(PlaceDir("daedalus"), 20000);
        systems.Update(Dt, 1, false);
        double before = systems.Load, cold = systems.NozzleT;
        b.G.Input.Virtual["forward"] = 1;
        // While it still accelerates.
        b.Run(0.5, Dt, () => systems.Update(Dt, 1, true));
        output.WriteLine($"thrust {systems.Thrust[1]:0.00}, chamber {systems.Chamber[1]:0} bar, nozzle {systems.NozzleT:0} K, skin {systems.HullT:0} K, load {systems.Load:0.0} kW, bus {systems.BusA:0.00} V");
        Assert.True(b.Ship.ThrMain > 0.5);
        Assert.InRange(systems.Thrust[1], b.Ship.ThrMain * 0.6, b.Ship.ThrMain * 1.2);
        // The outer engines follow later than the middle one, all three with pressure.
        Assert.True(systems.Chamber[1] > 60 && systems.Chamber[0] > 18);
        Assert.True(systems.NozzleT > cold && systems.Load > before);
        Assert.Equal(b.Ship.Fuel, systems.Lox);
        // An hour at rest: the cabin stays comfortable.
        b.Ship.ThrMain = b.Ship.ThrLift = 0;
        for (var i = 0; i < 36000; i++) systems.Update(0.1, 1, false);
        Assert.InRange(systems.CabinT, 19, 24);
        Assert.InRange(systems.CabinP, 1.0, 1.02);
        Assert.InRange(systems.Co2, 0.1, 0.6);
        Assert.InRange(systems.PpO2, 20.5, 21.5);
    }

    // ---------- Memory ----------

    [Theory]
    [InlineData("cockpit")]
    [InlineData("chase")]
    [InlineData("low")]
    [InlineData("landed")]
    [InlineData("autoland")]
    [InlineData("guide")]
    [InlineData("alt")]
    [InlineData("clouds")]
    [InlineData("cruise")]
    public void Update_AllocatesNothing(string what)
    {
        var clouds = what == "clouds";
        var b = new Bench(moon: !clouds, guide: true);
        var g = b.G;
        var systems = new ShipSystems(g);
        if (clouds)
        {
            g.SetRef("venus");
            g.Atmos = new Atmosphere(Bodies.Get("venus"));
        }
        else
        {
            g.Terrain = new Waves(g.World.Ref.R);
        }
        b.Flight.Place(clouds ? DVec3.UnitX : PlaceDir("daedalus"), clouds ? 70000 : what == "low" ? 60 : 2500, 0.3);
        b.Ship.Fuel = 0.1;
        var goal = b.PointAhead(50000, 3000);
        b.Story.Goal = what is "alt" or "clouds"
            ? new Goal { Kind = "alt", Min = clouds ? 50000 : 40000, Max = clouds ? 55000 : 60000 }
            : new Goal { Kind = "fly", Pos = () => goal, R = 200 };
        switch (what)
        {
            case "chase": b.Flight.Cam = "chase"; break;
            case "low": g.Input.Virtual["down"] = 0.05; break;
            case "landed": b.Flight.Place(PlaceDir("daedalus"), 3); b.Flight.Settle(); break;
            case "autoland": b.Flight.StartAuto(goal); break;
            case "guide" or "alt" or "clouds": g.Input.Press("cruise"); break;
            case "cruise": b.Cruise.Start(new TravelTarget("mars", "candor"), 60); break;
        }
        void Frame()
        {
            g.Step(Dt);
            systems.Update(Dt, 1, true);
            b.Guide.Hint("W");
        }
        for (var i = 0; i < 90; i++) Frame();
        var events = 0;
        g.Events.Tap = (_, _) => events++;
        // Only the cheapest of several windows counts: the runtime itself may allocate once while it optimises.
        var least = long.MaxValue;
        for (var window = 0; window < 4; window++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 60; i++) Frame();
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Assert.Equal(0, events);
        Assert.Equal(0, least);
        if (what is "guide" or "alt" or "clouds") Assert.True(b.Guide.Auto);
        if (what == "autoland") Assert.NotNull(b.Flight.Auto);
        if (what == "cruise") Assert.True(b.Cruise.Active);
    }
}
