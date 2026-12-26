using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Xunit.Abstractions;
using static Echolot.Tests.Crew.Suites;

namespace Echolot.Tests.Crew;

/// <summary>
/// The case "Figuren" of the suite "faelle": the figure of another player with a real net and real movements, measured at its skin.
/// </summary>
[Trait("Suite", "faelle")]
[Trait("Category", "Long")]
public sealed class FigureSuiteTests(ITestOutputHelper output)
{
    private static readonly Skin Suit = new("astronaut");

    /// <summary>The parts for the cabin and for the shadow lie where they lie on the whole suit.</summary>
    [Fact]
    public void Small_models_lie_where_the_suit_is()
    {
        var whole = new Skin("astronaut_lod1");
        var (seat, hard) = (new Skin("astronaut_seat").Box("suit_hard"), whole.Box("suit_hard"));
        var (shade, all) = (new Skin("astronaut_shade").Box("schatten"), whole.Box("suit_soft", "suit_hard"));
        double[] cabin = [seat.Min.X - hard.Min.X, seat.Min.Y - hard.Min.Y, seat.Max.X - hard.Max.X, seat.Max.Y - hard.Max.Y];
        var (low, high) = (shade.Min - all.Min, shade.Max - all.Max);
        output.WriteLine($"cabin {cabin.Max(Math.Abs) * 100:F1} cm beside it");
        Assert.All(cabin, d => Assert.InRange(d, -0.03, 0.03));
        Assert.All(new[] { low.X, low.Y, low.Z, high.X, high.Y, high.Z }, d => Assert.InRange(d, -0.03, 0.03));
    }

    [Fact]
    public void Feet_stick_nothing_jumps_and_whoever_lies_touches_the_ground()
    {
        var r = Beside(out var a, out var b);
        var figures = (Figures)a.Crew.Figures;
        FigurePose Figure() => figures.Pose(b.Crew.Me)!;
        double Low() => Suit.Points(Figure(), 5).Min(p => a.G.Terrain!.Altitude(p));
        var stands = Low();
        r.Must(stands is > -0.05 and < 0.03, $"stands {stands * 100:F1} cm beside the ground");
        Walk("walks", ("forward", 1));
        Walk("runs", ("forward", 1), ("boost", 1));
        Limbs("jumps", 4, () => b.Press("up"));
        Limbs("kneels", 7, () => b.C.Run(() => { _ = b.Eva().PlayClip("kneel_scan"); }));
        Limbs("falls over", 7, () => b.C.Run(() => b.Eva().Knocked = true));
        b.Hold();
        r.Run(2);
        Lie("flat", 0, 0);
        for (var k = 0; k < 4; k++)
        {
            Lie("at 12 degrees", 0.21, k);
            Lie("at 20 degrees", 0.36, k);
        }
        r.Close(output);

        // A ball that sticks stays where it is, and the figure never makes a leap.
        void Walk(string name, params (string Action, double Value)[] keys)
        {
            b.Hold(keys);
            r.Run(2.5);
            var was = new DVec3?[2];
            var slip = new List<double>();
            var (hop, deep) = (0.0, 0.0);
            DVec3? before = null;
            for (var end = r.T + 5; r.T < end;)
            {
                r.Step();
                var f = Figure();
                var world = Skin.World(f);
                foreach (var foot in Enum.GetValues<Foot>())
                {
                    DVec3? toe = f.Sticks(foot) && f.Plant(foot) > 0.9 ? world[f.Model.Node("toe_" + foot)].P + f.Pos : null;
                    if (toe is { } now && was[(int)foot] is { } then) slip.Add(now.DistanceTo(then));
                    was[(int)foot] = toe;
                }
                if (before is { } p) hop = Math.Max(hop, Math.Abs(f.Pos.DistanceTo(p) - b.Eva().Vel.Length * Round.Dt));
                before = f.Pos;
                deep = Math.Min(deep, Low());
            }
            slip.Sort();
            var most = slip.Count == 0 ? 0 : slip[(int)(slip.Count * 0.95)];
            output.WriteLine($"{name}: {b.Eva().Vel.Length:F1} m/s, sticks for {slip.Count} frames, 95 % below {most * 1000:F1} mm, leap {hop * 100:F1} cm, deepest {deep * 100:F1} cm");
            r.Must(slip.Count > 10, name + ": no foot sticks");
            r.Must(most < 0.02, $"{name}: a foot slides {most * 1000:F1} mm a frame");
            r.Must(hop < 0.12, $"{name}: leaps {hop * 100:F1} cm");
            r.Must(deep > -0.09, $"{name}: {-deep * 100:F1} cm in the ground");
        }

        // No limb leaps between two frames, measured from the feet.
        void Limbs(string name, double seconds, Action go)
        {
            b.Hold();
            r.Spot(0, 5);
            r.Run(2);
            go();
            DVec3[]? before = null;
            var (top, deep, who) = (0.0, 0.0, "");
            for (var end = r.T + seconds; r.T < end;)
            {
                r.Step();
                var f = Figure();
                var now = Skin.World(f).Select(x => x.P).ToArray();
                for (var i = 0; before is not null && i < now.Length; i++)
                {
                    if (now[i].DistanceTo(before[i]) is var d && d <= top) continue;
                    (top, who) = (d, $"{f.Model.Names[i]} at {r.T - end + seconds:F1} s");
                }
                before = now;
                deep = Math.Min(deep, Low());
            }
            output.WriteLine($"{name}: fastest limb {top * 100:F1} cm a frame ({who}), deepest {deep * 100:F1} cm");
            r.Must(top < 0.17, $"{name}: {who} leaps {top * 100:F1} cm");
            r.Must(deep > -0.12, $"{name}: {-deep * 100:F1} cm in the ground");
        }

        // Lying, flat and on slopes in four directions.
        void Lie(string name, double steep, int k)
        {
            var f = Figure();
            var (o, seen, terrain) = (f.Pos, a.Sees(b).Body!, a.G.Terrain);
            var up = o.Normalized();
            var slope = new Slope(o, DVec3.UnitY.Cross(up).Normalized().Rotate(DQuat.FromAxisAngle(up, k * 1.571 + 0.3)), steep);
            var body = new CrewBody { Pos = o, Up = up, Fwd = seen.Fwd, Face = seen.Face, Pitch = seen.Pitch, FootH = seen.FootH, Gait = seen.Gait };
            a.G.Terrain = slope;
            a.C.Run(() =>
            {
                f.Reset();
                for (var i = 0; i < 90; i++) f.Step(body, null, Round.Dt, false, true, null, 0);
            });
            var points = Suit.Points(f, 3).ToList();
            var low = points.Min(p => slope.Altitude(p));
            var back = points.Where(p => p.DistanceTo(f.Pos) > 1).Min(p => slope.Altitude(p));
            a.G.Terrain = terrain;
            output.WriteLine($"lies {name} {k}: deepest {low * 100:F1} cm, back {back * 100:F1} cm");
            r.Must(low > -0.12 && back < 0.06, $"lies {name} {k}: {low * 100:F1} and {back * 100:F1} cm");
        }
    }

    /// <summary>Two outside, 5 m from each other, and the first one has loaded the figures.</summary>
    private static Round Beside(out Mate a, out Mate b)
    {
        var r = Outside(0, 5);
        (a, b) = (r.Here[0], r.Here[1]);
        foreach (var c in r.Here) c.C.Run(() => ((Figures)c.Crew.Figures).Load(EvaTests.Model.Value, scanner: true));
        var (figures, slot) = ((Figures)a.Crew.Figures, b.Crew.Me);
        r.Must(r.Until(() => figures.Pose(slot) is not null, 10, "no figure"), "no figure");
        r.Run(1);
        return r;
    }

    private sealed class Slope(DVec3 o, DVec3 to, double steep) : ITerrain
    {
        private readonly double _base = o.Length;

        public double Altitude(in DVec3 pos) => pos.Length - _base - steep * to.Dot(pos - o);
        public DVec3 NormalAt(in DVec3 pos, double eps = 1) => pos.Normalized().AddScaled(to, -steep).Normalized();
        public double HeightAt(in DVec3 dir) => 0;
        public int Pending => 0;
        public int Drawn => 0;
        public bool NearReady => true;
        public double? SeaLevel => null;
    }
}
