using System.Diagnostics;
using System.Text.Json.Nodes;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Core.World;
using Xunit.Abstractions;
using static Echolot.Tests.ActionKit;

namespace Echolot.Tests;

/// <summary>Port of tests/action_storm.ts: clock, anchors, fall, places on the real shore of Titan.</summary>
[Collection("Language")]
public class StormTests(ITestOutputHelper output)
{
    private static readonly Lazy<RealGround> Titan = new(() => new RealGround("titan"));

    /// <summary>On foot at the shore of Ligeia Mare, on the real height field. It writes down what "storm" says and when.</summary>
    private sealed class Shore
    {
        public readonly StoryBench Bench;
        public readonly GameCore G;
        public readonly Storm S;
        public readonly DVec3 Mast;
        public readonly List<(string Kind, int? N, double At)> Events = [];
        private double _t;

        public Shore(string? resist = null)
        {
            Bench = OnFoot("ligeia");
            G = Bench.G;
            G.Terrain = Titan.Value;
            var p = Places.Get("ligeia");
            At(Bench, "titan", p.Lat, p.Lon);
            if (resist is not null) G.Settings.Resist = resist;
            G.Events.On<StormEvent>("storm", e => Events.Add((e.Kind, e.N, _t)));
            S = G.Get<Storm>("storm")!;
            Mast = Off(34, 14);
        }

        public Eva Eva => Bench.Eva;
        public JsonObject Flags => Bench.Story.Flags;
        public DVec3 Off(double east, double north) => ActionKit.Off(Bench, east, north);
        public double When(string kind) => Events.Where(e => e.Kind == kind).Select(e => e.At).DefaultIfEmpty(-1).First();
        public int Count(string kind) => Events.Count(e => e.Kind == kind);

        public void Run(double seconds, Action? each = null) => Bench.Tick(seconds, () =>
        {
            _t += Dt;
            each?.Invoke();
            return false;
        });
    }

    [Fact(DisplayName = "Uhr: 40 s, 12 s Durchzug")]
    public void Clock()
    {
        var y = new Shore();
        y.S.Begin(y.Mast);
        Assert.Equal("zieht auf", y.S.Phase);
        Assert.Equal(40, y.S.Left);
        Assert.Equal(3, y.S.Anchors.Count);
        y.Run(20);
        Assert.InRange(y.S.Left, 19.8, 20.2);
        y.Run(34);
        Assert.InRange(y.When("front"), 39.8, 40.2);
        Assert.InRange(y.When("over"), 51.8, 52.2);
        Assert.Equal("vorbei", y.S.Phase);
    }

    [Fact(DisplayName = "Drei Anker rechtzeitig: Mast steht")]
    public void ThreeAnchorsInTime_TheMastStands()
    {
        var y = new Shore();
        y.S.Begin(y.Mast);
        for (var i = 0; i < 3; i++)
        {
            y.Run(12);
            Assert.True(y.S.Set(i));
        }
        Assert.False(y.S.Set(2));
        double lean = 0;
        y.Run(22, () => lean = Math.Max(lean, 2 * Math.Acos(Math.Min(1, Math.Abs(y.S.MastTurn.W)))));
        Assert.Equal(0, y.Count("fall") + y.Count("creak"));
        Assert.True(y.S is { Done: true, Fallen: false, Loose: null });
        Assert.InRange(lean, 0.002, 0.03);
    }

    [Fact(DisplayName = "Zwei Anker: Sturz, aufrichten, ein Anker, fertig")]
    public void TwoAnchors_Fall_Raise_OneAnchor_Done()
    {
        var y = new Shore();
        var s = y.S;
        s.Begin(y.Mast);
        s.Set(0);
        s.Set(2);
        y.Run(52.5);
        double fall = y.When("fall"), creak = y.When("creak");
        var up = y.Mast.Normalized();
        var mast = up.Rotate(s.MastTurn);
        var side = mast.AddScaled(up, -mast.Dot(up)).Normalized();
        Assert.True(creak > 40 && creak < fall, $"creak {creak}");
        Assert.InRange(fall, 42.5, 45);
        Assert.InRange(y.When("impact") - fall, 2.2, 7);
        Assert.InRange(s.Lean, 1.2, 1.9);
        foreach (var i in (int[])[0, 2]) Assert.True((s.Anchors[i] - y.Mast).Normalized().Dot(side) > -0.05, "falls against tight ropes");
        Assert.True(s is { Phase: "vorbei", Fallen: true, Loose: 1, Done: false });
        Assert.False(s.Set(1));
        Assert.True(s.Raise());
        Assert.True(s is { Fallen: false, Loose: 1, Done: false });
        y.Run(3);
        Assert.Equal(0, s.Lean);
        s.Set(1);
        y.Run(0.2);
        Assert.True(s.Done);
        Assert.Equal(1, y.Count("fall"));
        Assert.True(y.Eva.O2 > 0.9);
    }

    [Theory(DisplayName = "Gestürzter Mast liegt auf dem Boden, nicht darin")]
    [InlineData(34, 14)]
    [InlineData(28, 20)]
    [InlineData(40, 8)]
    public void FallenMast_LiesOnTheGround(double east, double north)
    {
        var y = new Shore();
        var m = y.Off(east, north);
        y.S.Begin(m);
        y.Run(60);
        Assert.True(y.S.Fallen);
        var up = m.Normalized();
        var axis = up.Rotate(y.S.MastTurn);
        double[] at = [0.5, 1, 1.7, 2.6, 3.5, 4.4];
        var above = at.Select(l =>
        {
            var p = m.AddScaled(up, y.S.Lift()).AddScaled(axis, l);
            return p.Length - y.G.World.Ref.R - y.G.Terrain!.HeightAt(p);
        }).ToArray();
        output.WriteLine(string.Join(" ", above.Select(h => $"{h:F2}")));
        Assert.True(above.Skip(1).Min() >= 0.12 && above[0] >= 0.1, "in the ground");
        Assert.True(above.Min() <= 0.24, "in the air");
        Assert.Equal(0, Storm.Lift(0));
    }

    [Fact(DisplayName = "Aufrichten noch im Sturm: fällt nicht noch einmal")]
    public void RaisedDuringTheStorm_DoesNotFallAgain()
    {
        var y = new Shore();
        y.S.Begin(y.Mast);
        y.Run(46);
        Assert.True(y.S.Fallen);
        y.Run(3);
        y.S.Raise();
        y.Run(20);
        Assert.Equal(1, y.Count("fall"));
        Assert.Equal(0, y.S.Loose);
        Assert.True(y.S.Fixed[1] && y.S.Fixed[2]);
        Assert.True(y.S.Set(0) && y.S.Done);
    }

    [Fact(DisplayName = "Untätig: geht weiter, niemand zu Schaden")]
    public void DoingNothing_HurtsNobody()
    {
        var y = new Shore();
        var p = y.Eva.Pos;
        y.S.Begin(y.Mast);
        y.Run(75);
        var way = y.Eva.Pos.DistanceTo(p);
        output.WriteLine($"pushed {way:F2} m");
        Assert.True(y.S is { Phase: "vorbei", Fallen: true, Loose: not null });
        Assert.True(y.When("over") > 0);
        Assert.InRange(way, 0.1, 6);
        Assert.True(y.Eva.O2 > 0.9 && y.Eva.Grounded);
    }

    [Fact(DisplayName = "An Bord ruht die Uhr")]
    public void AboardTheClockRests()
    {
        var y = new Shore();
        var s = y.S;
        s.Begin(y.Mast);
        y.Run(10);
        var a = s.Left;
        y.G.SetMode("flight");
        y.Run(20);
        var b = s.Left;
        y.G.SetMode("eva");
        y.Run(5);
        Assert.InRange(a - b, -0.05, 0.05);
        Assert.InRange(b - s.Left - 5, -0.1, 0.1);
        y.Run(27);
        Assert.Equal("da", s.Phase);
        y.G.SetMode("flight");
        y.Run(20);
        Assert.Equal("da", s.Phase);
        Assert.False(s.Fallen);
    }

    [Fact(DisplayName = "ruhig: Mast fällt nie, kein Schub")]
    public void Calm_NoFall_NoPush()
    {
        var y = new Shore("ruhig");
        y.Run(1);
        var p = y.Eva.Pos;
        y.S.Begin(y.Mast);
        y.Run(60);
        Assert.Equal(0, y.Count("fall"));
        Assert.True(y.Count("front") > 0 && y.Count("over") > 0);
        Assert.True(y.S.Done);
        Assert.True(y.Eva.Pos.DistanceTo(p) < 0.05);
    }

    [Fact(DisplayName = "Neu laden mitten im Sturm: gleiche Anker, volle Zeit")]
    public void LoadedInTheStorm_SameAnchors_FullTime()
    {
        var a = new Shore();
        a.S.Begin(a.Mast);
        a.S.Set(1);
        a.Run(30);
        var saved = a.Flags["storm"]!.ToJsonString();
        var places = a.S.Anchors.ToArray();
        var b = new Shore();
        b.Flags["storm"] = JsonNode.Parse(saved);
        b.Run(2);
        Assert.Equal(3, b.S.Anchors.Count);
        b.S.Begin(b.Mast);
        Assert.Equal(40, b.S.Left);
        Assert.Equal("zieht auf", b.S.Phase);
        Assert.DoesNotContain(true, b.S.Fixed);
        for (var i = 0; i < 3; i++) Assert.True(b.S.Anchors[i].DistanceTo(places[i]) < 0.01);
    }

    [Fact(DisplayName = "Ende: Anker bleiben, auch nach Abflug und Rückkehr")]
    public void AfterTheEnd_TheAnchorsStay()
    {
        var y = new Shore();
        y.S.Begin(y.Mast);
        y.Run(20);
        y.S.End();
        y.Run(1);
        Assert.Equal(3, y.S.Anchors.Count);
        Assert.Equal("aus", y.S.Phase);
        Assert.DoesNotContain(false, y.S.Fixed);
        var places = y.S.Anchors.ToArray();
        y.S.OnRef("titan", "titan");
        Assert.Empty(y.S.Anchors);
        y.Run(2.5);
        Assert.Equal(3, y.S.Anchors.Count);
        for (var i = 0; i < 3; i++) Assert.True(y.S.Anchors[i].DistanceTo(places[i]) < 0.01);
    }

    [Fact(DisplayName = "Drei Anker früh: die Front lässt nicht warten")]
    public void ThreeAnchorsEarly_TheFrontHurries()
    {
        var y = new Shore();
        y.S.Begin(y.Mast);
        y.Run(14);
        double fastest = 0, last = y.S.Left;
        for (var i = 0; i < 3; i++) y.S.Set(i);
        y.Run(24, () =>
        {
            fastest = Math.Max(fastest, (last - y.S.Left) * 30);
            last = y.S.Left;
        });
        output.WriteLine($"front {y.When("front") - 14:F1} s after the third anchor, clock at most {fastest:F2} times as fast");
        Assert.InRange(y.When("front") - 14, 6, 10);
        Assert.True(fastest < 7.2);
        Assert.InRange(y.When("over") - y.When("front"), 11.7, 12.3);
        Assert.Equal(0, y.Count("fall"));
    }

    [Fact(DisplayName = "Schiff landet auf dem Mast: Anker ziehen mit um")]
    public void ShipLandsOnTheMast_TheAnchorsMoveToo()
    {
        var y = new Shore();
        var (g, s) = (y.G, y.S);
        var posts = g.Get<Posts>("posts")!;
        var (lat, lon) = MathX.DirToLatLon(y.Mast);
        y.Flags["posts"] = new JsonObject { ["titan"] = Record(lat, lon, "mast") };
        s.Begin(posts.At("titan")!.Value);
        s.Set(0);
        y.Run(20);
        var before = posts.At("titan")!.Value;
        Crush();
        Around("in the storm");
        Assert.True(posts.At("titan")!.Value.DistanceTo(before) > 10, "the mast is in the ship");
        Assert.Equal(40, s.Left);
        Assert.Equal("zieht auf", s.Phase);
        Assert.DoesNotContain(true, s.Fixed);
        Assert.Equal(2, y.Count("start"));

        s.End();
        y.Run(1);
        Crush();
        Around("afterwards");
        Assert.Equal("aus", s.Phase);
        Assert.DoesNotContain(false, s.Fixed);
        Assert.Equal(1, y.Flags["storm"]!["o"].Number());

        s.OnRef("titan", "titan");
        posts.OnRef("titan", "titan");
        y.Run(2.5);
        Around("back again");

        void Crush()
        {
            var at = posts.At("titan")!.Value;
            g.Ship.Pos = at.WithLength(at.Length + 2.95);
            g.Events.Emit("touchdown", new Touchdown(0.5, false));
        }

        void Around(string when)
        {
            var m = posts.At("titan")!.Value;
            Assert.True(s.Mast.DistanceTo(m) < 0.01, when + ": ropes beside the mast");
            Assert.Equal(3, s.Anchors.Count);
            Assert.All(s.Anchors, a => Assert.True(Math.Abs(a.DistanceTo(m) - 12) < 1.7 && a.DistanceTo(g.Ship.Pos) > 9, when));
        }
    }

    private static JsonObject Record(double lat, double lon, string kind) =>
        new() { ["body"] = "titan", ["lat"] = lat, ["lon"] = lon, ["h"] = 0.0, ["k"] = kind };

    [Fact(DisplayName = "Nur ein Mast hat Seile")]
    public void OnlyAMastHasRopes()
    {
        var y = new Shore();
        var (lat, lon) = MathX.DirToLatLon(y.Mast);
        y.Flags["posts"] = new JsonObject { ["titan"] = Record(lat, lon, "posten") };
        y.Run(2.5);
        Assert.Empty(y.S.Anchors);
        y.Flags["posts"]!["titan"] = Record(lat, lon, "mast");
        y.Run(2.5);
        Assert.Equal(3, y.S.Anchors.Count);
    }

    [Fact(DisplayName = "Ankerplätze am ganzen Ufer")]
    public void AnchorSpots_AlongTheWholeShore()
    {
        var y = new Shore();
        var g = y.G;
        var t = g.Terrain!;
        var r = g.World.Ref.R;
        var sea = t.SeaLevel!.Value;
        var n = 0;
        double steepest = 1, wet = 9, gap = 360, ship = 99, off = 0, ms = 0;
        var bad = new List<string>();
        for (var e = -110; e <= 175; e += 15)
        {
            for (var k = -115; k <= 80; k += 15)
            {
                var m = y.Off(e, k);
                var up = m.Normalized();
                if (!Dry(e, k) || m.Length - r < sea + 0.3 || m.DistanceTo(g.Ship.Pos) < 14 || t.NormalAt(m, 0.5).Dot(up) < 0.985) continue;
                n++;
                var clock = Stopwatch.StartNew();
                var spots = StormGround.AnchorSpots(g, m, Storm.WindFrom(g, m));
                ms = Math.Max(ms, clock.Elapsed.TotalMilliseconds);
                var (east, north) = MathX.EastNorth(up);
                var az = spots.Select(a => Math.Atan2((a - m).Dot(east), (a - m).Dot(north)) * 180 / Math.PI).Order().ToArray();
                gap = new[] { gap, az[1] - az[0], az[2] - az[1], 360 + az[0] - az[2] }.Min();
                foreach (var a in spots)
                {
                    double h = a.Length - r, d = Math.Abs(a.DistanceTo(m) - StormRules.Ring), s = t.NormalAt(a, 0.7).Dot(a.Normalized()), far = a.DistanceTo(g.Ship.Pos);
                    (steepest, wet, ship, off) = (Math.Min(steepest, s), Math.Min(wet, h - sea), Math.Min(ship, far), Math.Max(off, d));
                    if (h < sea + 0.08 || s < 0.9 || far < 9.4 || d > 1.6) bad.Add($"{e}/{k}");
                }
            }
        }
        output.WriteLine($"{n} masts, steepest anchor {Math.Acos(steepest) * 180 / Math.PI:F1}°, lowest {wet:F2} m above the methane, least angle {gap:F0}°, ship {ship:F1} m, off by {off:F2} m, at most {ms:F0} ms");
        Assert.True(n > 60, $"only {n} places");
        Assert.Empty(bad);
        Assert.True(gap >= 55);

        bool Dry(double e, double k)
        {
            for (var i = 0; i < 16; i++) if (t.HeightAt(y.Off(e + 14 * Math.Cos(i * 0.393), k + 14 * Math.Sin(i * 0.393))) <= sea + 0.05) return false;
            return true;
        }
    }

    [Fact(DisplayName = "Wind kommt vom Meer")]
    public void WindComesFromTheSea()
    {
        var y = new Shore();
        var a = y.Off(34, 14);
        Assert.True(Storm.WindFrom(y.G, a).Dot((y.Off(74, 54) - a).Normalized()) < -0.7);
    }

    /// <summary>Not in the browser version's tests: what the picture gets.</summary>
    [Fact]
    public void Ropes_RunFromTheMastToTheAnchors()
    {
        var y = new Shore();
        var s = y.S;
        s.Begin(y.Mast);
        y.Run(5);
        var rig = s.Rig!;
        for (var i = 0; i < 3; i++) s.Set(i);
        y.Run(2);
        var up = y.Mast.Normalized();
        for (var w = 0; w < 3; w++)
        {
            var first = w * (MastRig.Segments + 1);
            Assert.InRange(rig.Points[first].Dot(up), 4.3, 4.5);
            Assert.True(rig.Points[first + MastRig.Segments].DistanceTo(rig.AnchorPos[w]) < 0.45);
            Assert.True(rig.AnchorPos[w].DistanceTo(s.Anchors[w] - y.Mast) < 0.01);
        }
        while (s.Phase == "zieht auf") y.Run(Dt);
        y.Run(4);
        Assert.True(s.Look is { Enabled: true, K: > 0.9 });
        Assert.InRange(s.Look.Dark, 0.5, 1);
        s.OnRef("titan", "mars");
        Assert.Null(s.Rig);
        Assert.False(s.Look.Enabled);
    }
}
