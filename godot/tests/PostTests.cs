using System.Text.Json.Nodes;
using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Core.Story.Missions;
using Echolot.Core.Ui;
using Echolot.Core.World;
using Xunit.Abstractions;
using static Echolot.Tests.ActionKit;

namespace Echolot.Tests;

/// <summary>
/// Port of tests/action_posts.ts: choice of the place, preview, reception, saving. Its test of the markers that dodge each
/// other is UiTests.TagStack_MatchesWeb.
/// </summary>
[Collection("Language")]
public class PostTests(ITestOutputHelper output)
{
    private sealed class Yard(StoryBench bench)
    {
        public readonly StoryBench Bench = bench;
        public readonly GameCore G = bench.G;
        public readonly Posts P = bench.G.Get<Posts>("posts")!;
        public readonly Eva Eva = bench.Eva;
        public StorySystem Story => Bench.Story;
        public Receiver Receiver => G.Get<Receiver>("receiver")!;
        public Dictionary<string, MarkerDef> Markers => Bench.Ui.Markers;

        public DVec3 Off(double east, double north) => ActionKit.Off(Bench, east, north);
        public void Go(double seconds) => Bench.Tick(seconds);
        public void Pose(double east, double north, double heading = 0) => Eva.SetPose(Off(east, north), heading);

        public PostSession Place(Func<DVec3?> best, double accept = 4, int voices = 1, string id = "mars", string kind = "posten", bool tone = false) =>
            P.Place(new PostOrder(id, id, kind, best, new PostSound(voices, tone), accept));

        /// <summary>Puts the figure so many metres in front of a point, looking at it.</summary>
        public void WalkTo(DVec3 p, double back = 0)
        {
            var up = p.Normalized();
            var d = Eva.Pos - p;
            d = d.AddScaled(up, -d.Dot(up)).Normalized();
            Eva.SetPose(p.AddScaled(d, back));
            var f = p - Eva.Pos;
            f = f.AddScaled(up, -f.Dot(up));
            if (f.LengthSq > 1e-4) Eva.Face = Eva.Fwd = f.Normalized();
        }

        public void Hold(double seconds = 1.6)
        {
            Bench.Tick(seconds, () =>
            {
                G.Input.Virtual["interact"] = 1;
                return false;
            });
            G.Input.Virtual["interact"] = 0;
            Go(0.8);
        }

        /// <summary>A post that stands there already.</summary>
        public void Standing(DVec3 p)
        {
            var (lat, lon) = MathX.DirToLatLon(p);
            Story.Flags["posts"] = new JsonObject { ["mars"] = new JsonObject { ["body"] = "mars", ["lat"] = lat, ["lon"] = lon, ["h"] = 0.0 } };
        }

        /// <summary>Level ground with a slope to the east from x0 on.</summary>
        public void Slope(double tan, double x0 = 0)
        {
            var east = MathX.EastNorth(G.Ship.Pos.Normalized()).East;
            var r = G.World.Ref.R;
            G.Terrain = new ShapedGround(r, p => Math.Max(0, p.Normalized().Dot(east) * r - x0) * tan);
        }
    }

    private static Yard Foot(double east, double north, string place = "candor") => new(OnFoot(place, east, north));

    private static double Flat(in DVec3 a, in DVec3 b)
    {
        var up = b.Normalized();
        var d = a - b;
        return d.AddScaled(up, -d.Dot(up)).Length;
    }

    /// <summary>The real height field of a world.</summary>
    private sealed class RealGround(string id) : ITerrain
    {
        private readonly HeightField _field = new(TerrainTests.Init(id));
        public int Asked;
        public int Pending => 0;
        public int Drawn => 99;
        public bool NearReady => true;
        public double? SeaLevel => _field.SeaLevel;

        public double HeightAt(in DVec3 dir)
        {
            Asked++;
            return _field.Height(dir / dir.Length, 0.3);
        }

        public double Altitude(in DVec3 pos) => pos.Length - _field.R - HeightAt(pos);

        public DVec3 NormalAt(in DVec3 pos, double eps)
        {
            var up = pos.Normalized();
            var (east, north) = MathX.EastNorth(up);
            return up.AddScaled(east, -(H(eps, 0) - H(-eps, 0)) / (2 * eps)).AddScaled(north, -(H(0, eps) - H(0, -eps)) / (2 * eps)).Normalized();

            double H(double a, double b) => HeightAt((up * _field.R).AddScaled(east, a).AddScaled(north, b));
        }
    }

    /// <summary>Slope and height on the circle of feet, calculated without the code of the game.</summary>
    private static (double Tan, double Low, double Float) Lie(ITerrain terrain, in DVec3 p, double radius, double r = 0.6)
    {
        var up = p.Normalized();
        var (east, north) = MathX.EastNorth(up);
        double gx = 0, gy = 0, sum = 0, low = 1e9;
        for (var i = 0; i < 24; i++)
        {
            var a = i * Math.PI / 12;
            var h = terrain.HeightAt(p.AddScaled(east, Math.Cos(a) * r).AddScaled(north, Math.Sin(a) * r));
            gx += h * Math.Cos(a);
            gy += h * Math.Sin(a);
            sum += h;
            low = Math.Min(low, h);
        }
        return (MathX.Hypot(gx, gy) / (12 * r), low, p.Length - radius - sum / 24);
    }

    [Fact(DisplayName = "Schiffsabstand und Neigung")]
    public void DistanceToTheShipAndSlope()
    {
        var y = Foot(0, 9);
        y.Slope(0);
        var b = y.Off(0, 30);
        var s = y.Place(() => b, 100);
        y.Pose(0, 9);
        y.Go(0.5);
        Assert.Equal("Zu nah am Schiff", s.Word);
        y.Pose(0, 20);
        y.Go(0.5);
        Assert.Null(s.Word);
        Assert.InRange(Flat(s.Pos, y.Eva.Pos), 2, 4.5);
        foreach (var (tan, word) in new[] { (0.15, (string?)null), (0.3, "Zu steil") })
        {
            y.Slope(tan, 10);
            y.Pose(30, 0);
            y.Go(0.6);
            Assert.Equal(word, s.Word);
            var tilt = Math.Acos(Math.Min(1, DVec3.UnitY.Rotate(s.Quat).Dot(s.Pos.Normalized())));
            Assert.True(Math.Abs(tilt - Math.Atan(tan)) <= 0.02, $"the preview does not lie on the slope: {tilt}");
        }
    }

    [Fact(DisplayName = "Zu nah am Schiff: keine Vorschau, Grund beim Horcher; danach sendet der Posten")]
    public void TooCloseToTheShipThereIsNoPreview()
    {
        var y = Foot(0, 9);
        y.Slope(0);
        var b = y.Off(0, 30);
        var s = y.Place(() => b);
        y.Go(0.5);
        Assert.Equal("Zu nah am Schiff", s.Word);
        Assert.True(s.Close);
        Assert.False(y.P.PreviewShown);
        Assert.False(y.Markers.ContainsKey("post_wort"));
        y.Pose(0, 16);
        y.Go(0.6);
        Assert.False(s.Close);
        Assert.True(y.P.PreviewShown);
        Assert.True(y.Markers.ContainsKey("post_wort"), $"outside the reason is missing: {s.Word}");
        Assert.Null(y.P.Sending);
        y.WalkTo(b, 3);
        y.Go(0.6);
        y.Hold();
        Assert.True(y.P.Has("mars"));
        Assert.Equal("Horchposten sendet", y.P.Sending);
        y.Pose(0, 90);
        y.Go(0.2);
        Assert.Null(y.P.Sending);
    }

    [Fact(DisplayName = "Antenne klappt zusammen, nichts dehnt sich")]
    public void TheAntennaFoldsWithoutStretching()
    {
        Check("arm", t =>
        {
            var r = 0.09 + 0.89 * t;
            return new DVec3(r * Math.Sqrt(0.5), 1.76 - (r - 0.07) * 0.74 / 0.91, r * Math.Sqrt(0.5));
        }, 0.13);
        Check("strut", t =>
        {
            var r = 0.05 + 0.35 * t;
            return new DVec3(0, 0.62 - (r - 0.03) * 1.594, -r);
        }, 0.3);
        // Mast and plate stay.
        Assert.Equal(new DVec3(0.026, 1.2, 0), PostShape.Fold(new DVec3(0.026, 1.2, 0), 1, 1));
        Assert.Equal(new DVec3(0.2, 0.01, 0), PostShape.Fold(new DVec3(0.2, 0.01, 0), 1, 1));

        static void Check(string name, Func<double, DVec3> point, double far)
        {
            var from = PostShape.Fold(point(0), 1, 1);
            var to = PostShape.Fold(point(1), 1, 1);
            Assert.True(Math.Abs(from.DistanceTo(to) - point(0).DistanceTo(point(1))) <= 1e-3, $"{name} stretches");
            Assert.True(MathX.Hypot(to.X, to.Z) <= far, $"{name} sticks out {MathX.Hypot(to.X, to.Z)}");
        }
    }

    [Fact(DisplayName = "Horcheranzeige geht ohne Quelle von selbst aus und kommt wieder")]
    public void TheListenerHidesWithoutASource()
    {
        var y = Foot(0, 60);
        var r = y.Receiver;
        r.Source = r.Ambient = null;
        r.Toggle(true);
        y.Go(3);
        Assert.True(r.Shown);
        y.Go(5);
        Assert.True(!r.Shown && r.On);
        r.Source = new SoundSource { Pos = () => y.Off(0, 90), Voices = 1, Strength = 1 };
        y.Go(0.2);
        Assert.True(r.Shown);
        y.Go(9);
        Assert.True(r.Shown);
        r.Source = null;
        y.Go(12);
        Assert.False(r.Shown);
        r.Toggle(false);
        r.Toggle(true);
        Assert.True(r.Shown);
    }

    [Fact(DisplayName = "Entfernung im Satz: Komma")]
    public void DistanceInASentenceHasAComma()
    {
        Assert.Equal("4,8 m", MathX.FormatDistance(4.83));
        Assert.Equal("48 m", MathX.FormatDistance(48.3));
    }

    [Fact(DisplayName = "Empfang steigt zum besten Platz")]
    public void ReceptionRisesTowardsTheBestPlace()
    {
        var y = Foot(0, 60);
        y.Slope(0);
        var b = y.Off(3, 24);
        y.Receiver.Toggle(true);
        var s = y.Place(() => b, voices: 2);
        var levels = new List<double>();
        var early = double.PositiveInfinity;
        for (double n = 60; n > 24.5; n -= 0.5)
        {
            y.Pose(0, n, Math.PI);
            y.Go(0.24);
            levels.Add(s.Level);
            if (s.Word is null) early = Math.Min(early, 60 - n);
            Assert.True(s.Word is null or "Zu leise", s.Word);
        }
        for (var i = 1; i < levels.Count; i++) Assert.True(levels[i] >= levels[i - 1] - 1e-6, $"falls at {60 - i / 2.0}: {levels[i - 1]} → {levels[i]}");
        Assert.InRange(levels[0], 0.05, 0.15);
        Assert.True(levels[^1] >= 0.8);
        Assert.Null(s.Word);
        Assert.InRange(36 - early, 3, 8);
        y.Go(2);
        Assert.True(y.Receiver.Source?.Omni == true && y.Receiver.Level > 0.7 && !y.Receiver.Tone, $"Listener {y.Receiver.Level}");
    }

    [Fact(DisplayName = "Trägerton auf dem Mond, Abbruch räumt auf")]
    public void CarrierToneOnTheMoonAndGivingUpCleansUp()
    {
        var y = Foot(0, 25, "daedalus");
        y.Receiver.Toggle(true);
        var b = y.Off(0, 28);
        var s = y.Place(() => b, id: "moon", kind: "antenne", tone: true);
        y.Go(2);
        Assert.True(y.Receiver.Tone && y.Receiver.Level >= 0.5, $"no tone {y.Receiver.Level}");
        s.Cancel();
        var count = y.P.Count;
        y.Go(0.2);
        Assert.Null(y.Receiver.Source);
        Assert.Null(y.P.Placing);
        Assert.Equal(0, count);
        Assert.False(y.Markers.ContainsKey("post_wort"));
    }

    [Fact(DisplayName = "Aufstellen, speichern, laden, wegfliegen")]
    public void SetUpSaveLoadFlyAway()
    {
        var y = Foot(0, 40);
        var g = y.G;
        var kinds = new List<string>();
        g.Events.On<PostEvent>("post", e => kinds.Add(e.Kind));
        y.Story.Running = true;
        y.Story.Mission = MissionList.All.First(m => m.Id == "m3");
        var b = y.P.Spot(g.Ship.Pos, 3)!.Value;
        var s = y.Place(() => b);
        y.WalkTo(b, 12);
        y.Go(0.5);
        y.Hold();
        Assert.False(y.P.Has("mars"), "accepted from too far away");
        y.WalkTo(b, 3);
        y.Go(0.6);
        Assert.Null(s.Word);
        var near = y.Eva.Colliders.Count;
        y.Hold(0.8);
        Assert.False(y.P.Has("mars"), "held too short");
        y.Hold();
        Assert.True(s.Done && y.P.Has("mars") && y.P.Placing is null, "not placed");
        Assert.Equal(["start", "placed"], kinds);
        var p = y.P.At("mars")!.Value;
        Assert.True(Flat(p, b) <= 4.1, $"place {Flat(p, b)}");
        Assert.Equal(near + 1, y.Eva.Colliders.Count);
        Assert.Equal(1, y.P.Count);

        var save = JsonNode.Parse(g.Storage.Get(SaveGame.Key)!)!;
        Assert.Equal("mars", (string?)save["flags"]!["posts"]!["mars"]!["body"]);
        y.Go(3);
        // The figure walks against it.
        y.WalkTo(p, 2);
        g.Input.Virtual["forward"] = 1;
        y.Go(3);
        g.Input.Virtual["forward"] = 0;
        Assert.True(Flat(y.Eva.Pos, p) >= 0.5, $"walked through the post {Flat(y.Eva.Pos, p)}");

        y.Story.Flags = (JsonObject)save["flags"]!.DeepClone();
        g.SetMode("flight");
        g.Ship.Landed = false;
        At(y.Bench, "moon", 5, 5);
        g.SetMode("flight");
        g.Ship.Landed = false;
        y.Go(0.6);
        Assert.Null(y.P.At("mars"));
        Assert.Equal(near, y.Eva.Colliders.Count);
        var place = Places.Get("candor");
        At(y.Bench, "mars", place.Lat, place.Lon, 0, 30);
        y.Go(1.2);
        Assert.True(y.P.At("mars")!.Value.DistanceTo(p) <= 0.02, "moved");
        Assert.Equal(near + 1, y.Eva.Colliders.Count);
    }

    [Fact(DisplayName = "Zurücknehmen nur im freien Erkunden")]
    public void TakenDownOnlyInFreeExploration()
    {
        var y = Foot(0, 30);
        y.Standing(y.Off(0, 32));
        y.Go(1);
        y.Pose(0, 30);
        y.Go(0.3);
        y.Hold();
        Assert.True(y.P.Has("mars"), "taken down during the story");
        y.Story.Done = true;
        y.Story.Running = false;
        y.Hold();
        Assert.False(y.P.Has("mars"), "not taken down");
        Assert.Equal("mars", y.P.Placing?.Id);
        y.Go(3);
        Assert.Empty(y.P.Views);
    }

    [Fact(DisplayName = "Hindernisse am Schauplatz und Eisfläche")]
    public void ObstaclesOfThePlaceAndIce()
    {
        var y = Foot(0, 30);
        y.Slope(0);
        var c = y.Off(0, 33);
        var s = y.Place(() => y.Off(0, 60), 100);
        var box = Block(1, 2, 1, Surface.Metal);
        y.Eva.Colliders.Add(box);
        y.Pose(0, 30);
        y.Go(0.6);
        Assert.False(s.Word is null && Flat(s.Pos, c) < 1, "stands in the box");
        var spot = y.P.Spot(y.Off(0, 60), 1, 15, 35);
        Assert.True(spot is { } q && Flat(q, c) >= 1, "spot in the box");
        y.Eva.Colliders.Remove(box);
        y.Eva.Colliders.Add(Block(12, 0.6, 0.1, Surface.Ice));
        y.Pose(0, 30);
        y.Go(0.6);
        var height = s.Pos.Length - y.G.World.Ref.R;
        Assert.True(s.Word is null && Math.Abs(height - 0.4) < 0.02, $"ice: {s.Word}, height {height}");

        Collider Block(double w, double h, double up, Surface surface) =>
            new(new MeshParts().Box(DVec3.Zero, w, h, w).Build(), c.AddScaled(c.Normalized(), up), DQuat.FromUnitVectors(DVec3.UnitY, c.Normalized()), surface);
    }

    [Fact(DisplayName = "Schiff landet auf dem Posten")]
    public void TheShipLandsOnThePost()
    {
        var y = Foot(0, 30);
        y.Standing(y.Off(3, 4));
        y.Go(1);
        y.G.Events.Emit("touchdown", new Touchdown(1, false));
        var p = y.P.At("mars")!.Value;
        Assert.InRange(Flat(p, y.G.Ship.Pos), 14, 21);
        var side = (p - y.G.Ship.Pos).Normalized().Dot((y.Off(3, 4) - y.G.Ship.Pos).Normalized());
        y.Go(1);
        Assert.True(side > 0.3, $"wrong side {side}");
        Assert.True(y.P.View("mars")!.Pos.DistanceTo(p) < 0.01);
    }

    [Fact(DisplayName = "Freies Erkunden bis 11")]
    public void FreeExplorationUpToEleven()
    {
        var y = new Yard(Game());
        y.Story.Done = true;
        y.Story.Running = false;
        y.Story.Flags = [];
        foreach (var id in new[] { "moon", "mars", "titan", "mars" }) y.P.Grant(id);
        Assert.Equal(3, y.P.Count);
        Assert.Equal(11, y.P.Total);
        Assert.DoesNotContain("null", y.Story.Flags.ToJsonString());
        var n = 3;
        foreach (var id in new[] { "mercury", "io", "europa", "ganymede", "callisto", "enceladus", "miranda", "triton" })
        {
            At(y.Bench, id, 8, 40, 0, 12);
            y.G.Events.Emit("eva:exit");
            y.Go(0.2);
            Assert.True(y.P.Placing is not null, $"{id}: no offer");
            var mark = y.Markers["post_frei"];
            Assert.Equal($"Horchposten {n + 1} von 11", mark.Text);
            var goal = mark.Pos()!.Value;
            Assert.InRange(Flat(goal, y.G.Ship.Pos), 14, 36);
            y.WalkTo(goal, 3);
            y.Go(0.8);
            Assert.True(y.P.Placing!.Word is null, $"{id}: {y.P.Placing!.Word}");
            y.Hold();
            Assert.Equal(++n, y.P.Count);
            Assert.False(y.Markers.ContainsKey("post_frei"), $"{id}: the marker stayed");
            y.Go(2.2);
            y.Eva.Active = false;
            y.G.SetMode("flight");
        }
        Assert.Contains(y.Bench.UiCalls, q => q.Name == "title" && ((string)q.Data![0]!).StartsWith("Elf"));
    }

    [Fact(DisplayName = "Einsteigen verwirft das Angebot, Aussteigen erneuert es")]
    public void BoardingEndsTheOffer()
    {
        var y = Foot(0, 12);
        y.Story.Done = true;
        y.Story.Running = false;
        y.G.Events.Emit("eva:exit");
        y.Go(0.2);
        Assert.NotNull(y.P.Placing);
        y.G.Events.Emit("eva:enter");
        Assert.Null(y.P.Placing);
        Assert.False(y.Markers.ContainsKey("post_frei"));
        y.G.Events.Emit("eva:exit");
        Assert.NotNull(y.P.Placing);
    }

    [Fact(DisplayName = "spot(): alle Welten, echtes Gelände")]
    public void SpotOnAllWorldsWithRealTerrain()
    {
        var bad = new List<string>();
        double far = 0, worst = 0;
        var calls = 0;
        var y = new Yard(Game());
        var g = y.G;
        var worlds = Bodies.All.Where(b => b.Landable).Select(b => b.Id).ToList();
        var cases = Places.All.Select(p => (Name: p.Id, p.Body, p.Lat, p.Lon, IsPlace: true))
            .Concat(worlds.SelectMany((b, i) => Enumerable.Range(0, 5).Select(k => (Name: $"{b}_{k}", Body: b, Lat: -55.0 + 27 * k + i, Lon: 37.0 * k * i + 20 * k, IsPlace: false))))
            .Where(c => worlds.Contains(c.Body)).OrderBy(c => c.Body, StringComparer.Ordinal).ToList();
        RealGround? ground = null;
        var current = "";
        foreach (var (name, body, lat, lon, isPlace) in cases)
        {
            if (body != current)
            {
                g.SetMode("flight");
                g.Terrain = null;
                g.SurfaceId = null;
                At(y.Bench, body, lat, lon);
                g.Terrain = ground = new RealGround(body);
                current = body;
            }
            var r = g.World.Ref.R;
            var up = MathX.LatLonToDir(lat, lon);
            var sea = ground!.SeaLevel;
            if (ground.HeightAt(up) < sea + 1) continue;
            g.Ship.Pos = up * (r + ground.HeightAt(up) + 2.95);
            g.Ship.Landed = true;
            var asked = ground.Asked;
            var found = y.P.Spot(g.Ship.Pos, 3);
            calls = Math.Max(calls, ground.Asked - asked);
            if (found is not { } p)
            {
                bad.Add($"{name}: nothing");
                continue;
            }
            var lie = Lie(ground, p, r);
            var d = Flat(p, g.Ship.Pos);
            far = Math.Max(far, d);
            worst = Math.Max(worst, lie.Tan);
            if (d < 14.9 || (d > 35.1 && isPlace)) bad.Add($"{name}: {d:F1} m");
            if (lie.Tan > (isPlace ? 0.15 : 0.36)) bad.Add($"{name}: slope {lie.Tan:F2}");
            if (Math.Abs(lie.Float) > 0.12) bad.Add($"{name}: floats {lie.Float:F2}");
            if (lie.Low < sea + 0.3) bad.Add($"{name}: in methane");
            asked = ground.Asked;
            if (y.P.Spot(g.Ship.Pos, 3) != p || ground.Asked != asked) bad.Add($"{name}: not remembered");
            y.P.ForgetSpots();
            if (y.P.Spot(g.Ship.Pos, 3)!.Value.DistanceTo(p) > 1e-6) bad.Add($"{name}: not the same");
        }
        output.WriteLine($"{cases.Count} places, farthest {far:F1} m, steepest {worst:F2}, longest search {calls} heights");
        Assert.Empty(bad);
    }

    [Fact(DisplayName = "Titan: nicht ins Methan")]
    public void NeverInMethaneOnTitan()
    {
        var y = Foot(0, 20, "ligeia");
        var ground = new RealGround("titan");
        y.G.Terrain = ground;
        var sea = ground.SeaLevel!.Value;
        var r = y.G.World.Ref.R;
        DVec3? shore = null;
        for (double d = 20; d < 400 && shore is null; d += 5)
        for (double a = 0; a < 6.28 && shore is null; a += 0.1)
        {
            var p = y.Off(Math.Cos(a) * d, Math.Sin(a) * d);
            if (p.Length - r < sea - 0.1 && p.Length - r > sea - 0.3) shore = p;
        }
        Assert.NotNull(shore);
        var s = y.Place(() => shore, 50, id: "titan", kind: "mast");
        var word = "";
        for (double h = 0; h < 6.2 && word != "Im Methan"; h += 0.6)
        {
            y.Eva.SetPose(shore.Value, h);
            y.Go(0.5);
            word = s.Word ?? "good";
            Assert.False(word == "good" && s.Pos.Length - r < sea + 0.3, "stands in methane");
        }
        Assert.Equal("Im Methan", word);
    }
}
