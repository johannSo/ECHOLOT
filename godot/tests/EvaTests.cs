using System.Text.Json;
using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Core.World;
using Xunit.Abstractions;
using static Echolot.Tests.Golden;

namespace Echolot.Tests;

/// <summary>Walking and the figure against goldens/eva.json.gz and goldens/astronaut.json.gz, and the search tree they stand on.</summary>
public class EvaTests(ITestOutputHelper output)
{
    private const double Dt = 1 / 60.0;

    // ---------- Stand-ins ----------

    /// <summary>The ground of the reference data (see "terrain" in eva.json.gz).</summary>
    internal sealed class Ground : ITerrain
    {
        private readonly HeightField _field;
        private readonly double _radius;

        public Ground(string body, double lat, double lon, bool flat)
        {
            var b = Bodies.Get(body);
            _radius = b.R;
            IReadOnlyList<Pad> pads = flat ? [new Pad { Lat = lat, Lon = lon, R0 = 4000, R1 = 4400, Rough = 0 }] : [];
            _field = new HeightField(new HeightInit(body, b.Style!, b.R, new HeightGrid(4, 2, 1, 0, new short[8]), [], pads, null));
        }

        public int Pending => 0;
        public int Drawn => 99;
        public bool NearReady => true;
        public double? SeaLevel { get; init; }

        public double HeightAt(in DVec3 p)
        {
            var l = p.Length;
            return _field.Height(p.X / l, p.Y / l, p.Z / l);
        }

        public double Altitude(in DVec3 p) => p.Length - _radius - HeightAt(p);

        public DVec3 NormalAt(in DVec3 p, double eps = 0.5)
        {
            var up = p.Normalized();
            var e = new DVec3(up.Z, 0, -up.X).Normalized();
            var n = up.Cross(e);
            var at = p;
            return up.AddScaled(e, -(H(eps, 0) - H(-eps, 0)) / 2 / eps).AddScaled(n, -(H(0, eps) - H(0, -eps)) / 2 / eps).Normalized();

            double H(double x, double y) => HeightAt(at.AddScaled(e, x).AddScaled(n, y));
        }
    }

    private sealed class FakeStory : IStoryGoal
    {
        public string Name => "story";
        public Goal Goal { get; set; } = new() { Kind = "wait" };
        public Goal ActiveGoal => Goal;
        public bool Recovering => false;
        public bool Done => false;
        public bool Cine => false;
        public bool Choosing => false;
        public string? Step { get; set; }
    }

    private sealed class FakeInteract : IInteract
    {
        public string Name => "interact";
        public readonly Dictionary<string, Interactable> Targets = [];
        public void Add(Interactable target) => Targets[target.Id] = target;
    }

    private sealed class Bench
    {
        public readonly GameCore G = new(new MemoryStorage(), 12345);
        public readonly Eva Eva;
        public readonly AstronautPose Figure;
        public readonly List<string> Events = [];
        public DVec3 Start;

        public Bench(string body, double lat = 12, double lon = 40, bool flat = true, bool figure = false, Action<GameCore>? systems = null, string mode = "eva")
        {
            G.SetRef(body);
            G.Terrain = new Ground(body, lat, lon, flat);
            G.SurfaceId = body;
            G.SurfaceReady = true;
            if (G.World.Ref.Atmo is not null) G.Atmos = new Atmosphere(G.World.Ref);
            systems?.Invoke(G);
            Eva = G.Add(new Eva(G));
            Figure = new AstronautPose(G);
            if (figure) G.Add(Figure);
            foreach (var s in G.Systems) s.Init();
            if (figure) Figure.Load(Model.Value);
            Start = MathX.LatLonToDir(lat, lon) * G.World.Ref.R;
            if (mode == "eva")
            {
                Eva.Active = true;
                G.SetMode(mode);
                Eva.SetPose(Start, 0);
            }
            else G.SetMode(mode);
            G.Warn = (what, e) => Assert.Fail($"{what}: {e}");
        }

        /// <summary>Only the suit, as in the exporter.</summary>
        public void Update(int frames = 1, double dt = Dt)
        {
            for (var i = 0; i < frames; i++)
            {
                Eva.Update(dt);
                G.Input.EndFrame();
            }
        }

        public void Run(double seconds, double dt = Dt, Action? each = null)
        {
            for (var i = 0; i < Math.Round(seconds / dt); i++)
            {
                G.Step(dt);
                each?.Invoke();
            }
        }

        /// <summary>Puts the ship down near the start.</summary>
        public void Land(double north = 0)
        {
            var (_, n) = MathX.EastNorth(Start.Normalized());
            var up = Start.AddScaled(n, north).Normalized();
            var s = G.Ship;
            s.Pos = up * (G.World.Ref.R + G.Terrain!.HeightAt(up) - s.FootY);
            s.Quat = MathX.LookQuat(MathX.EastNorth(up).North, up);
            s.Vel = DVec3.Zero;
            s.Gear = s.GearTarget = 1;
            s.Landed = true;
        }

        public void Record(params string[] names)
        {
            foreach (var name in names) G.Events.On(name, p => Events.Add(p switch
            {
                null => name,
                ModeChange m => $"{name} {m.From}>{m.To}",
                StepEvent e => $"{name} {e.Kind} {e.Foot}",
                OxygenEvent o => $"{name} {o.Level}",
                _ => $"{name} {p}",
            }));
        }
    }

    internal static readonly Lazy<FigureModel> Model = new(() =>
    {
        var folder = PathOf("game", "assets", "astronaut");
        Assert.True(File.Exists(Path.Combine(folder, "astronaut.glb")), "godot/game/assets is missing, run node godot/tools/assets.mjs");
        return new FigureModel(File.ReadAllBytes(Path.Combine(folder, "astronaut.glb")), File.ReadAllBytes(Path.Combine(folder, "clips.json")));
    });

    private sealed class Worst
    {
        private readonly Dictionary<string, (double Value, string At)> _worst = [];

        public void Add(string name, double difference, string at)
        {
            if (double.IsNaN(difference)) difference = double.PositiveInfinity;
            if (!_worst.TryGetValue(name, out var w) || difference > w.Value) _worst[name] = (difference, at);
        }

        public double this[string name] => _worst[name].Value;
        public override string ToString() => string.Join("\n", _worst.Select(w => $"{w.Key}: {w.Value.Value:E1} ({w.Value.At})"));

        public void Below(double limit, params string[] names)
        {
            foreach (var name in names) Assert.True(this[name] <= limit, $"{name} above {limit}:\n{this}");
        }
    }

    private static double Difference(in DQuat a, in DQuat b)
    {
        double x = a.X - b.X, y = a.Y - b.Y, z = a.Z - b.Z, w = a.W - b.W;
        return Math.Sqrt(x * x + y * y + z * z + w * w);
    }

    // ---------- Search tree ----------

    /// <summary>What the tree must find, tried on every triangle.</summary>
    private sealed class Soup(float[] vertices, int[] indices)
    {
        public readonly TriBvh Tree = new(vertices, indices);
        public int Count => indices.Length / 3;
        public Triangle At(int i) => new(Corner(i * 3), Corner(i * 3 + 1), Corner(i * 3 + 2));
        private DVec3 Corner(int i) => new(vertices[indices[i] * 3], vertices[indices[i] * 3 + 1], vertices[indices[i] * 3 + 2]);
    }

    private static Soup RandomSoup(Rng rng, int triangles)
    {
        var vertices = new List<float>();
        var indices = new List<int>();
        for (var i = 0; i < triangles; i++)
        {
            DVec3 a = Point(rng, 10), b = a + Point(rng, 1.5), c = a + Point(rng, 1.5);
            // Every tenth one is a line or a point.
            if (i % 20 == 0) c = b;
            if (i % 20 == 10) b = c = a;
            foreach (var v in new[] { a, b, c })
            {
                indices.Add(vertices.Count / 3);
                vertices.AddRange([(float)v.X, (float)v.Y, (float)v.Z]);
            }
        }
        return new Soup([.. vertices], [.. indices]);
    }

    private static Soup Box()
    {
        // Eight shared corners, 3 × 2 × 1.
        var vertices = new float[24];
        for (var i = 0; i < 8; i++) (vertices[i * 3], vertices[i * 3 + 1], vertices[i * 3 + 2]) = ((i & 1) * 3 - 1.5f, (i >> 1 & 1) * 2 - 1f, (i >> 2 & 1) - 0.5f);
        return new Soup(vertices, [0, 2, 1, 1, 2, 3, 4, 5, 6, 5, 7, 6, 0, 1, 4, 1, 5, 4, 2, 6, 3, 3, 6, 7, 0, 4, 2, 2, 4, 6, 1, 3, 5, 3, 7, 5]);
    }

    private static DVec3 Point(Rng rng, double size) => new((rng.Next() - 0.5) * 2 * size, (rng.Next() - 0.5) * 2 * size, (rng.Next() - 0.5) * 2 * size);

    /// <summary>Möller–Trumbore, written independently of the tree.</summary>
    private static double RayTriangle(in DVec3 origin, in DVec3 d, in Triangle t)
    {
        DVec3 e1 = t.B - t.A, e2 = t.C - t.A, p = d.Cross(e2);
        var det = e1.Dot(p);
        if (Math.Abs(det) < 1e-14) return double.PositiveInfinity;
        var s = origin - t.A;
        var u = s.Dot(p) / det;
        var q = s.Cross(e1);
        double v = d.Dot(q) / det, l = e2.Dot(q) / det;
        return u < 0 || v < 0 || u + v > 1 || l < 0 ? double.PositiveInfinity : l;
    }

    /// <summary>Collects the triangles nearer to a segment than Radius.</summary>
    private struct Near : ITriShape
    {
        public DVec3 Start, End;
        public double Radius, Sum;
        public int Found, Seen, StopAfter;

        public readonly bool TouchesBox(in DVec3 min, in DVec3 max)
        {
            for (var i = 0; i < 3; i++)
                if (Math.Min(Start[i], End[i]) - Radius > max[i] || Math.Max(Start[i], End[i]) + Radius < min[i]) return false;
            return true;
        }

        public bool TouchesTriangle(in Triangle triangle)
        {
            Seen++;
            var d = triangle.ClosestToSegment(Start, End, out var a, out var b);
            Assert.True(Math.Abs(d - a.DistanceTo(b)) < 1e-12);
            if (d >= Radius) return false;
            Found++;
            Sum += d;
            return Found == StopAfter;
        }
    }

    [Theory]
    [InlineData("soup")]
    [InlineData("box")]
    public void Bvh_MatchesBruteForce(string shape)
    {
        var rng = new Rng(7);
        var soup = shape == "box" ? Box() : RandomSoup(rng, 3000);
        var size = shape == "box" ? 2.5 : 11;
        int hits = 0, seen = 0, found = 0;
        for (var i = 0; i < 1000; i++)
        {
            // Rays, a third of them along an axis.
            var origin = Point(rng, size);
            var direction = i % 3 == 0 ? new DVec3[] { DVec3.UnitX, -DVec3.UnitY, DVec3.UnitZ }[i / 3 % 3] : Point(rng, 1).Normalized();
            var far = i % 4 == 0 ? 2 : 100;
            var best = double.PositiveInfinity;
            for (var t = 0; t < soup.Count; t++) best = Math.Min(best, RayTriangle(origin, direction, soup.At(t)));
            if (best > far) best = double.PositiveInfinity;
            var hit = soup.Tree.RaycastFirst(origin, direction, 0, far, out var r);
            Assert.True(hit == double.IsFinite(best), $"ray {i}: {best} {r.Distance}");
            if (hit)
            {
                hits++;
                Near(best, r.Distance, 1e-9, what: $"ray {i}");
                Near(origin + direction * best, r.Point, 1e-9);
                Near(best, RayTriangle(origin, direction, soup.At(r.Triangle)), 1e-9, what: $"triangle of ray {i}");
                Near(soup.At(r.Triangle).Normal(), r.Normal);
            }

            // Points.
            var point = Point(rng, size * 1.2);
            best = double.PositiveInfinity;
            for (var t = 0; t < soup.Count; t++) best = Math.Min(best, point.DistanceTo(soup.At(t).ClosestToPoint(point)));
            Assert.True(soup.Tree.ClosestPoint(point, 1e9, out r));
            Near(best, r.Distance, 1e-12, what: $"point {i}");
            Near(best, point.DistanceTo(r.Point), 1e-12);
            Assert.Equal(best <= 0.4, soup.Tree.ClosestPoint(point, 0.4, out _));

            // Segments with a radius.
            Near all = new() { Start = point, End = point + Point(rng, 1), Radius = 0.1 + rng.Next() }, tree;
            tree = all;
            for (var t = 0; t < soup.Count; t++) all.TouchesTriangle(soup.At(t));
            Assert.False(soup.Tree.ShapeCast(ref tree));
            Assert.Equal(all.Found, tree.Found);
            Near(all.Sum, tree.Sum, 1e-12);
            seen += tree.Seen;
            found += all.Found;
            if (all.Found == 0) continue;
            tree = all with { Found = 0, StopAfter = 1 };
            Assert.True(soup.Tree.ShapeCast(ref tree));
        }
        output.WriteLine($"{hits} rays hit, {found} triangles near segments, {seen / 1000.0:0.0} of {soup.Count} looked at per segment");
        Assert.InRange(hits, 100, 999);
        Assert.True(found > 200);
        if (shape == "soup") Assert.True(seen < 1000 * soup.Count / 10);
    }

    [Fact]
    public void Bvh_ClosestToSegment_IsNearest()
    {
        var rng = new Rng(3);
        for (var i = 0; i < 1000; i++)
        {
            DVec3 a = Point(rng, 1), b = i % 10 == 0 ? a : Point(rng, 1), c = i % 15 == 0 ? b : Point(rng, 1), start = Point(rng, 1.5), end = i % 7 == 0 ? start : Point(rng, 1.5);
            var triangle = new Triangle(a, b, c);
            var d = triangle.ClosestToSegment(start, end, out _, out _);
            // The distance along the segment is convex: golden section finds its minimum.
            double low = 0, high = 1;
            for (var n = 0; n < 60; n++)
            {
                double m1 = low + (high - low) * 0.382, m2 = low + (high - low) * 0.618;
                if (At(m1) < At(m2)) high = m2;
                else low = m1;
            }
            Assert.True(Math.Abs(At((low + high) / 2) - d) < 1e-6, $"{i}: {At((low + high) / 2)} {d}");

            double At(double t)
            {
                var p = start.Lerp(end, t);
                return p.DistanceTo(triangle.ClosestToPoint(p));
            }
        }
    }

    [Fact]
    public void Bvh_EmptyAndDegenerate()
    {
        var empty = new TriBvh([], []);
        Assert.False(empty.RaycastFirst(DVec3.Zero, DVec3.UnitX, 0, 9, out _));
        Assert.False(empty.ClosestPoint(DVec3.Zero, 9, out _));
        // Fifty times the same point: cannot be split.
        var point = new TriBvh([1, 2, 3], new int[150]);
        Assert.False(point.RaycastFirst(new(1, 2, 0), DVec3.UnitZ, 0, 9, out _));
        Assert.True(point.ClosestPoint(DVec3.Zero, 9, out var hit));
        Near(Math.Sqrt(14), hit.Distance);
        Assert.Equal(DVec3.Zero, hit.Normal);
    }

    [Fact]
    public void Bvh_QueriesDoNotAllocate()
    {
        var soup = RandomSoup(new Rng(1), 500);
        var shape = new Counter();
        Query();
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++) Query();
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);

        void Query()
        {
            soup.Tree.RaycastFirst(new(-20, 0, 0), DVec3.UnitX, 0, 100, out _);
            soup.Tree.ClosestPoint(DVec3.One, 100, out _);
            soup.Tree.ShapeCast(ref shape);
        }
    }

    private struct Counter : ITriShape
    {
        public int Seen;
        public readonly bool TouchesBox(in DVec3 min, in DVec3 max) => true;
        public bool TouchesTriangle(in Triangle triangle) => ++Seen < 0;
    }

    // ---------- Walking ----------

    private static void Compare(JsonElement e, Eva eva, Worst worst, string at)
    {
        Assert.True(e.S("state") == eva.State.ToString().ToLowerInvariant(), $"{at}: {e.S("state")}, not {eva.State}");
        worst.Add("position m", (e.V("pos") - eva.Pos).Length, at);
        worst.Add("velocity m/s", (e.V("vel") - eva.Vel).Length, at);
        if (!e.TryGetProperty("gait", out var gait)) return;
        worst.Add("body", Difference(e.Q("quat"), eva.Quat), at);
        worst.Add("view", (e.V("fwd") - eva.Fwd).Length, at);
        worst.Add("pitch", Math.Abs(e.D("pitch") - eva.Pitch), at);
        worst.Add("gas", Math.Abs(e.D("gas") - eva.Gas), at);
        worst.Add("oxygen", Math.Abs(e.D("o2") - eva.O2), at);
        var G = eva.Gait;
        foreach (var (name, value) in new[] { ("phase", G.Phase), ("right", G.Right), ("rate", G.Rate), ("lope", G.Lope), ("move", G.Move), ("speed", G.Speed), ("stride", G.Stride), ("rise", G.Rise) })
            worst.Add("gait " + name, Math.Abs(gait.D(name) - value), at);
    }

    public static TheoryData<int> Walks => [.. Enumerable.Range(0, 12)];

    [Theory]
    [MemberData(nameof(Walks))]
    public void Eva_MatchesWeb(int index)
    {
        var golden = Load("eva");
        var walk = golden.GetProperty("walks")[index];
        var b = new Bench(walk.S("body"), walk.D("lat"), walk.D("lon"), walk.GetProperty("flat").GetBoolean());
        b.Eva.Surface = Surface.Regolith;
        var worst = new Worst();
        var steps = walk.Items("steps").ToArray();
        int frame = 0, step = 0;
        b.G.Events.On<StepEvent>("step", e =>
        {
            Assert.True(step < steps.Length, $"extra step in frame {frame}");
            var expected = steps[step++];
            Assert.Equal((expected[0].GetInt32(), expected[1].GetString(), expected[2].GetString()), (frame, e.Kind.ToString().ToLowerInvariant(), e.Foot.ToString()));
            worst.Add("step power", Math.Abs(expected[3].D() - e.Power), $"frame {frame}");
            worst.Add("step place m", (new DVec3(expected[4].D(), expected[5].D(), expected[6].D()) - e.Pos).Length, $"frame {frame}");
        });
        var samples = walk.Items("samples").ToArray();
        Compare(samples[0], b.Eva, worst, "start");
        var script = golden.GetProperty("scripts").Items(walk.S("script")).ToArray();
        var next = 0;
        double lookX = 0, lookY = 0;
        for (frame = 1; frame <= (samples.Length - 1) * 30; frame++)
        {
            while (next < script.Length && frame - 1 >= Math.Round(script[next].D("t") * 60))
            {
                var now = script[next++];
                b.G.Input.Virtual.Clear();
                if (now.TryGetProperty("hold", out var hold)) foreach (var p in hold.EnumerateObject()) b.G.Input.Virtual[p.Name] = p.Value.D();
                if (now.TryGetProperty("press", out var press)) foreach (var p in press.EnumerateArray()) b.G.Input.Press(p.GetString()!);
                (lookX, lookY) = now.TryGetProperty("look", out var look) ? (look.D("x"), look.D("y")) : (0, 0);
            }
            b.G.Input.MouseDX = lookX * Dt / 0.0021;
            b.G.Input.MouseDY = lookY * Dt / 0.0021;
            b.Update();
            if (frame % 30 == 0) Compare(samples[frame / 30], b.Eva, worst, $"t = {frame * Dt:0.0}");
        }
        output.WriteLine($"{walk.S("body")} {walk.S("script")}, {steps.Length} steps\n{worst}");
        Assert.Equal(steps.Length, step);
        worst.Below(1e-6, "position m", "velocity m/s", "body", "view", "pitch", "gas", "oxygen", "step power", "step place m");
        worst.Below(1e-6, "gait phase", "gait right", "gait rate", "gait lope", "gait move", "gait speed", "gait stride", "gait rise");
    }

    public static TheoryData<int> Boxes => [.. Enumerable.Range(0, 15)];

    [Theory]
    [MemberData(nameof(Boxes))]
    public void Eva_BoxesMatchWeb(int index)
    {
        var golden = Load("eva").GetProperty("boxes")[index];
        var b = new Bench(golden.S("body"), golden.D("lat"), golden.D("lon"));
        b.Eva.Surface = Surface.Regolith;
        b.Update(30);
        var worst = new Worst();
        worst.Add("start m", (golden.V("start") - b.Eva.Pos).Length, "start");
        var box = golden.GetProperty("box");
        var size = box.V("size");
        b.Eva.Colliders.Add(new Collider(new MeshParts().Box(DVec3.Zero, size.X, size.Y, size.Z).Build(), box.V("center"), box.Q("quat")));
        b.G.Input.Virtual["forward"] = 1;
        var start = b.Eva.Pos;
        var highest = 0.0;
        var samples = golden.Items("samples").ToArray();
        for (var i = 1; i <= samples.Length * 30; i++)
        {
            b.Update();
            highest = Math.Max(highest, b.Eva.Pos.Length - start.Length);
            if (i % 30 == 0) Compare(samples[i / 30 - 1], b.Eva, worst, $"t = {i * Dt:0.0}");
        }
        worst.Add("highest m", Math.Abs(golden.D("highest") - highest), "all");
        worst.Add("way m", Math.Abs(golden.D("distance") - b.Eva.Pos.DistanceTo(start)), "all");
        output.WriteLine($"{golden.S("body")} {golden.D("height")} m\n{worst}");
        worst.Below(1e-6, "start m", "position m", "velocity m/s", "highest m", "way m");
        // Steps up to 0.36 m are climbed, higher ones stop the figure; on Enceladus it hops, also over half a metre.
        Assert.Equal(golden.D("height") < (golden.S("body") == "enceladus" ? 1 : 0.36), b.Eva.Pos.DistanceTo(start) > 4);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    public void Eva_AtTheShip_MatchesWeb(int index)
    {
        var all = Load("evaship");
        var golden = index < 0 ? all.GetProperty("sequence") : all.GetProperty("walks")[index];
        var figure = index > 1;
        Footprints prints = null!;
        var b = new Bench(golden.S("body"), flat: golden.GetProperty("flat").GetBoolean(), mode: golden.S("mode"));
        if (figure)
        {
            b.G.Add(b.Figure);
            b.Figure.Init();
            b.Figure.Load(Model.Value);
        }
        prints = b.G.Add(new Footprints(b.G));
        prints.Init();
        var eva = b.Eva;
        eva.Surface = Surface.Regolith;
        var ship = b.G.Ship;
        ship.Landed = true;
        ship.Pos = golden.GetProperty("ship").V("pos");
        ship.Quat = golden.GetProperty("ship").Q("quat");
        var frame = 0;
        List<(int, string, string)> events = [];
        foreach (var name in new[] { "hatch", "mode", "eva:exit", "eva:enter", "lights", "step" })
        {
            b.G.Events.On(name, p => events.Add((frame, name, p switch
            {
                StepEvent e => $"{e.Kind.ToString().ToLowerInvariant()} {e.Foot}",
                ModeChange m => $"{m.From}>{m.To}",
                _ => p?.ToString() ?? "",
            })));
        }
        var samples = golden.Items("samples").ToArray();
        var worst = new Worst();
        if (index < 0)
        {
            eva.SetPose(b.Start, 0);
            _ = eva.Exit();
        }
        else
        {
            eva.SetPose(b.Start, golden.D("heading"));
            if (golden.GetProperty("third").GetBoolean()) eva.View = "third";
            b.G.Input.Virtual["forward"] = 1;
            b.G.Input.Virtual["boost"] = golden.D("run");
            b.G.Input.Press("lights");
            b.G.Input.Press("visor");
        }
        for (var i = 0; i < samples.Length * 10; i++)
        {
            if (index < 0 && i == 480)
            {
                eva.Gas = 0.5;
                _ = eva.Enter();
            }
            if (index >= 0)
            {
                if (i == 200) b.G.Input.Press("up");
                b.G.Input.MouseDX = golden.D("look") * Dt / 0.0021;
                b.G.Input.MouseDY = 0.02 * Dt / 0.0021;
            }
            frame++;
            b.G.Step(Dt);
            if (frame % 10 != 0) continue;
            var e = samples[frame / 10 - 1];
            var at = $"frame {frame}";
            Compare(e, eva, worst, at);
            var v = b.G.View;
            worst.Add("eye m", (e.V("eye") - eva.Eye).Length, at);
            // Before the exit nobody writes the view in the exporter.
            if (e.TryGetProperty("near", out var near))
            {
                Assert.Equal(near.D(), v.Near);
                worst.Add("camera m", (e.V("view") - v.Pos).Length, at);
                worst.Add("camera turn", Difference(e.Q("viewQuat"), v.Quat), at);
            }
            Assert.Equal(e.GetProperty("focus").ValueKind != JsonValueKind.Null, v.FocusOn);
            if (v.FocusOn) worst.Add("focus m", (e.V("focus") - v.Focus).Length, at);
            var numbers = e.GetProperty("numbers");
            double[] values = [eva.Dip, eva.VisOff, eva.Tilt, eva.Turn, eva.Exertion, eva.HeadLagX, eva.HeadLagY, eva.O2, eva.BreathPhase, eva.VisorFog, eva.VisorGold, b.G.Pipeline.Fade, ship.Hatch, b.G.Lamps[0].Intensity];
            for (var n = 0; n < values.Length; n++) worst.Add("numbers", Math.Abs(numbers[n].D() - values[n]), $"{at}, number {n}");
            var lamps = e.GetProperty("lamps");
            if (b.G.Lamps[0].Intensity > 0)
                for (var l = 0; l < 2; l++) worst.Add("lamps m", (lamps[l * 2].V() - b.G.Lamps[l].Position).Length + (lamps[l * 2 + 1].V() - b.G.Lamps[l].Target).Length, at);
            if (!figure) continue;
            Assert.Equal(e.GetProperty("spots").ValueKind != JsonValueKind.Null, b.Figure.SpotsVisible);
            for (var n = 0; n < 3 && b.Figure.SpotsVisible; n++)
            {
                var spot = e.GetProperty("spots")[n];
                var mine = b.Figure.Spots[n];
                worst.Add("shadow", (spot.V() - mine.Pos).Length + Math.Abs(spot[3].D() - mine.Strength) + (new DVec3(spot[4].D(), spot[5].D(), spot[6].D()) - mine.Normal).Length, at);
            }
        }
        var expected = golden.GetProperty("events").EnumerateArray().Select(e => (e[0].GetInt32(), e[1].GetString()!, e[2].ValueKind == JsonValueKind.Null ? "" : e[2].ToString()));
        Assert.Equal(expected, events);

        var p = golden.GetProperty("prints");
        Assert.Equal(p.D("count"), prints.Count);
        worst.Add("print anchor m", (p.V("anchor") - prints.PrintAnchor).Length, "end");
        worst.Add("dust anchor m", (p.V("dustAnchor") - prints.DustAnchor).Length, "end");
        SameSums(p.GetProperty("sums"), prints.Prints, "prints");
        SameSums(p.GetProperty("dust"), prints.Dust, "dust");
        output.WriteLine($"{golden.S("body")} {golden.S("mode")}, {events.Count} events, {prints.Count} prints\n{worst}");
        // Looser at the hull: the browser calculates with 4 × 4 matrices that hold positions of millions of metres, here
        // everything is relative to the ship. Both ignore pushes below 1e-5 m, which lets such last digits grow. With the
        // matrices of the browser the difference was exactly 0 in seven of the eight walks, 7e-7 m/s in the other one.
        var limit = index < 0 ? 1e-6 : 5e-4;
        worst.Below(limit, "position m", "velocity m/s", "camera m", "eye m", "numbers", "print anchor m", "dust anchor m", "prints", "dust");
        worst.Below(1e-6, "camera turn");
        if (index >= 0) worst.Below(limit, "lamps m");
        if (figure) worst.Below(limit, "shadow");

        void SameSums(JsonElement groups, InstanceRing ring, string what)
        {
            var sums = new double[ring.Stride];
            for (var i = 0; i < ring.Data.Length; i++) if (ring.Data[i] != -1000) sums[i % ring.Stride] += ring.Data[i];
            var n = 0;
            foreach (var group in groups.EnumerateArray())
                foreach (var sum in group.EnumerateArray())
                {
                    // Relative: these are sums over up to 4000 rows of floats.
                    worst.Add(what, Math.Abs(sum.D() - sums[n]) / Math.Max(100, Math.Abs(sum.D())), $"column {n}");
                    n++;
                }
            Assert.Equal(ring.Stride, n);
        }
    }

    /// <summary>Same vertices, and the same order of the triangles as in the tree of three-mesh-bvh.</summary>
    [Fact]
    public void ShipBody_MatchesWeb()
    {
        var golden = Load("evaship").GetProperty("shipBody");
        var ship = MeshParts.Ship();
        Assert.Equal(golden.Items("vertices").Select(v => v.GetSingle()), ship.Vertices.ToArray());
        Assert.Equal(golden.Items("indices").Select(i => i.GetInt32()), ship.Indices.ToArray());
    }

    /// <summary>
    /// A cylinder that is an obstacle by itself has a tree for each of its three groups. Expected: the index of
    /// new CylinderGeometry(.25, .25, .7, 8).translate(0, .35, 0) after new MeshBVH(geometry), three-mesh-bvh 0.10.1.
    /// </summary>
    [Fact]
    public void LoneCylinder_HasTheOrderOfTheWeb()
    {
        int[] web =
        [
            16, 17, 8, 7, 16, 8, 15, 16, 7, 6, 15, 7, 14, 15, 6, 5, 14, 6, 13, 14, 5, 4, 13, 5, 12, 13, 4, 3, 12, 4, 11, 12, 3, 2, 11, 3, 10, 11, 2, 1, 10, 2, 9, 10, 1, 0, 9, 1,
            26, 27, 18, 27, 28, 19, 28, 29, 20, 29, 30, 21, 30, 31, 22, 31, 32, 23, 32, 33, 24, 33, 34, 25, 44, 43, 35, 45, 44, 36, 46, 45, 37, 47, 46, 38, 48, 47, 39, 49, 48, 40, 50, 49, 41, 51, 50, 42,
        ];
        Assert.Equal(web, new MeshParts().Cylinder(new DVec3(0, 0.35, 0), DQuat.Identity, 0.25, 0.25, 0.7, 8).BuildAlone().Indices.ToArray());
    }

    [Theory]
    [InlineData("moon")]
    [InlineData("mars")]
    [InlineData("miranda")]
    [InlineData("enceladus")]
    [InlineData("titan")]
    public void Eva_At10Fps_StaysOnGround(string body)
    {
        var b = new Bench(body, -6.3, -70, false);
        b.G.Input.Virtual["forward"] = b.G.Input.Virtual["boost"] = 1;
        double lowest = 1, highest = 0;
        for (var i = 0; i < 900; i++)
        {
            if (i % 70 == 69) b.G.Input.Press("up");
            b.G.Input.MouseDX = Math.Sin(i * 0.05) * 20;
            b.Update(1, 0.1);
            var altitude = b.G.Terrain!.Altitude(b.Eva.Pos);
            lowest = Math.Min(lowest, altitude);
            if (b.Eva.Grounded) highest = Math.Max(highest, altitude);
        }
        output.WriteLine($"{body}: {b.Eva.Pos.DistanceTo(b.Start):0} m walked, altitude {lowest:E1} … {highest:E1} m on the ground");
        Assert.True(b.Eva.Pos.DistanceTo(b.Start) > 20);
        Assert.True(lowest > -0.01, $"{lowest} m");
        Assert.True(highest < 0.01, $"{highest} m");
    }

    [Fact]
    public void Eva_At10Fps_DoesNotPassWalls()
    {
        var b = new Bench("moon");
        var up = b.Eva.Up;
        // A thin wall five metres ahead.
        b.Eva.Colliders.Add(new Collider(new MeshParts().Box(DVec3.Zero, 20, 6, 0.1).Build(), b.Eva.Pos.AddScaled(b.Eva.Fwd, 5), MathX.LookQuat(b.Eva.Fwd, up)));
        var (start, ahead) = (b.Eva.Pos, b.Eva.Fwd);
        b.G.Input.Virtual["forward"] = b.G.Input.Virtual["boost"] = 1;
        b.Update(100, 0.1);
        Assert.InRange((b.Eva.Pos - start).Dot(ahead), 4, 5 - 0.05 - 0.36 + 0.02);
    }

    [Fact]
    public void Eva_WadesOnlyKneeDeep()
    {
        var b = new Bench("titan", -6.3, -70, false);
        var h = b.G.Terrain!.HeightAt(b.Eva.Pos);
        b.G.Terrain = new Ground("titan", -6.3, -70, false) { SeaLevel = h + 0.1 };
        b.G.Input.Virtual["forward"] = b.G.Input.Virtual["boost"] = 1;
        var deepest = 0.0;
        for (var i = 0; i < 6000; i++)
        {
            b.G.Input.MouseDX = 0.8;
            b.Update();
            if (b.Eva.Grounded) deepest = Math.Max(deepest, h + 0.1 - (b.Eva.Pos.Length - b.G.World.Ref.R));
        }
        output.WriteLine($"{deepest:0.000} m deep");
        Assert.InRange(deepest, 0.05, 0.36);
    }

    // ---------- Getting in and out, sequences ----------

    [Fact]
    public void ExitAndEnter_InOrder()
    {
        var interact = new FakeInteract();
        var b = new Bench("moon", systems: g =>
        {
            g.Add(interact);
            g.Add(new Flight(g));
        }, mode: "flight");
        b.Land();
        b.Record("hatch", "mode", "eva:exit", "eva:enter", "step");
        var flight = b.G.Get<Flight>("flight")!;
        Assert.Equal(["ship_hatch", "ship_recall", "ship_exit"], interact.Targets.Keys);
        Assert.True(interact.Targets["ship_exit"].Enabled!());
        Assert.False(interact.Targets["ship_hatch"].Enabled!());

        interact.Targets["ship_exit"].Use();
        // The first part of the sequence runs at once, as in JavaScript.
        Assert.Equal(["hatch True"], b.Events);
        Assert.True(flight.Locked && b.Eva.Locked);
        b.Run(0.88);
        Assert.InRange(b.G.Pipeline.Fade, 0.01, 0.05);
        Assert.Equal("flight", b.G.Mode);
        b.Run(0.7);
        Assert.Equal("eva", b.G.Mode);
        Assert.Equal(EvaState.Ladder, b.Eva.State);
        Assert.Equal(1, b.G.Ship.Hatch);
        var before = b.Eva.Pos.Length;
        b.Run(2);
        Assert.Equal(EvaState.Ladder, b.Eva.State);
        Assert.True(b.Eva.Pos.Length < before - 0.5);
        b.Run(1.85);
        Assert.Equal(EvaState.Ground, b.Eva.State);
        Assert.True(b.Eva.Locked);
        b.Run(0.5);
        Assert.False(b.Eva.Locked || flight.Locked);
        Assert.Equal(["hatch True", "mode flight>eva", "step Ladder L", "step Ladder R", "step Ladder L", "step Ladder R", "step Ladder L", "step Ladder R", "step Land L", "eva:exit"], b.Events);
        Assert.Equal(1, b.G.Pipeline.Fade);
        Assert.InRange(b.G.Terrain!.Altitude(b.Eva.Pos), -1e-6, 1e-6);
        Assert.InRange(b.Eva.Pos.DistanceTo(b.Eva.HatchPos()), 0, 3);
        Assert.False(interact.Targets["ship_exit"].Enabled!());
        Assert.True(interact.Targets["ship_hatch"].Enabled!());

        b.Events.Clear();
        b.Eva.O2 = b.Eva.Gas = 0.5;
        interact.Targets["ship_hatch"].Use();
        // A second press changes nothing.
        interact.Targets["ship_hatch"].Use();
        b.Run(3);
        Assert.Equal(["hatch False", "mode eva>flight", "eva:enter"], b.Events);
        Assert.Equal(("flight", false, 1.0, 1.0, 1.0), (b.G.Mode, b.Eva.Active, b.Eva.O2, b.Eva.Gas, b.G.Pipeline.Fade));
        b.Run(4);
        Assert.Equal(0, b.G.Ship.Hatch);
    }

    [Fact]
    public void Exit_OnTriton_KeepsTheLampOff()
    {
        foreach (var step in new[] { "m9", "m8" })
        {
            var b = new Bench("triton", systems: g => g.Add(new FakeStory { Step = step }), mode: "flight");
            b.Land();
            b.G.Light.Sun = b.G.Light.AmbientSky = DVec3.Zero;
            _ = b.Eva.Exit();
            b.Run(9);
            Assert.Equal(step == "m8", b.Eva.Lamp);
            Assert.Equal(step == "m8", b.G.Lamps[0].Intensity > 0);
        }
    }

    [Fact]
    public void Oxygen_WarnsAndBringsBack()
    {
        var b = new Bench("moon");
        b.Land(60);
        b.Record("eva:o2", "eva:rescue", "eva:enter", "mode");
        b.Eva.O2 = 0.2502;
        b.Run(5);
        Assert.Equal(["eva:o2 1"], b.Events);
        b.Eva.O2 = 0.1201;
        b.Run(5);
        b.Eva.O2 = 0.0002;
        b.Run(1);
        Assert.Equal(["eva:o2 1", "eva:o2 2", "eva:o2 3", "eva:rescue"], b.Events);
        Assert.True(b.Eva.Locked);
        b.Run(6);
        Assert.Equal(["eva:enter"], b.Events[^1..]);
        Assert.Equal(("flight", 1.0, false), (b.G.Mode, b.Eva.O2, b.Eva.Locked));
    }

    [Fact]
    public void Oxygen_RefillsAtTheShip()
    {
        var b = new Bench("moon");
        b.Land();
        b.Eva.SetPose(b.Eva.HatchPos());
        b.Eva.O2 = 0.5;
        b.Run(3);
        Near(0.75, b.Eva.O2, 1e-9);
    }

    [Fact]
    public void PlayClip_BlocksTheControls()
    {
        var b = new Bench("moon");
        var clip = b.Eva.PlayClip("interact");
        Assert.Equal("interact", b.Eva.Clip);
        b.G.Input.Virtual["forward"] = 1;
        b.Run(1.7);
        Assert.False(clip.IsDone);
        Assert.True(b.Eva.Speed < 1e-3);
        b.Run(0.2);
        Assert.True(clip.IsDone);
        Assert.False(b.Eva.Locked);
        Assert.Null(b.Eva.Clip);
    }

    [Fact]
    public void Knock_ThrowsAndEndsTheWalk()
    {
        var b = new Bench("moon");
        var walk = b.Eva.GoTo(b.Eva.Pos.AddScaled(b.Eva.Fwd, 20));
        b.Run(1);
        Assert.True(b.Eva.Knock(b.Eva.Up * 2));
        Assert.False(walk.Value);
        Assert.Equal(EvaState.Air, b.Eva.State);
        b.Run(1);
        Assert.InRange(b.Eva.FootH, 0.5, 1.5);
        b.Run(3);
        Assert.True(b.Eva.Grounded);
    }

    [Fact]
    public void OnRef_ConvertsEverything()
    {
        var b = new Bench("moon");
        b.Run(1);
        _ = b.Eva.GoTo(b.Eva.Pos.AddScaled(b.Eva.Fwd, 30));
        var (pos, quat, up, fwd, goal) = (b.Eva.Pos, b.Eva.Quat, b.Eva.Up, b.Eva.Fwd, b.Eva.Goal!.Pos);
        var (there, turn) = b.G.World.Converted(pos, "earth");
        b.G.SetRef("earth");
        Near(there, b.Eva.Pos);
        Near(up.Rotate(turn), b.Eva.Up);
        b.G.SetRef("moon");
        Near(pos, b.Eva.Pos, 1e-9);
        Near(quat, b.Eva.Quat, 1e-12);
        Near(fwd, b.Eva.Fwd);
        Near(goal, b.Eva.Goal!.Pos, 1e-9);
    }

    // ---------- Walking by itself ----------

    [Fact]
    public void GoTo_ReachesTheGoal()
    {
        var b = new Bench("mars", -6.3, -70, false);
        var goal = b.Eva.Pos.AddScaled(b.Eva.Fwd, -12).AddScaled(b.Eva.Fwd.Cross(b.Eva.Up), 9);
        var first = b.Eva.GoTo(goal, true);
        b.Run(0.5);
        var second = b.Eva.GoTo(goal, true, 1.5);
        // The older walk is given up.
        Assert.False(first.Value);
        b.Run(20);
        Assert.True(second.Value);
        Assert.Null(b.Eva.Goal);
        var d = goal - b.Eva.Pos;
        Assert.InRange(d.AddScaled(b.Eva.Up, -d.Dot(b.Eva.Up)).Length, 0, 1.6);
    }

    private static Bench GuideBench(out Guide guide, out FakeStory story)
    {
        Guide made = null!;
        FakeStory told = new();
        var b = new Bench("moon", systems: g =>
        {
            made = g.Add(new Guide(g));
            g.Add(new Flight(g));
            g.Add(told);
        });
        (guide, story) = (made, told);
        return b;
    }

    [Fact]
    public void Guide_WalksAroundTheShip()
    {
        var b = GuideBench(out var guide, out var story);
        b.Land(40);
        // Beyond the ship, seen from the start.
        var goal = b.Start.AddScaled(b.Eva.Fwd, 75);
        goal = goal.WithLength(b.G.World.Ref.R + b.G.Terrain!.HeightAt(goal));
        story.Goal = new Goal { Kind = "walk", Pos = () => goal, R = 3, Close = true };
        b.Run(0.1);
        Assert.Equal("walk", guide.Offer);
        b.Record("guide");
        b.G.Input.Press("cruise");
        b.Run(0.1);
        Assert.True(guide.Auto);
        Assert.NotNull(b.Eva.Goal);
        double nearest = 100, fastest = 0;
        for (var i = 0; i < 100 && guide.Auto; i++)
        {
            b.Run(1, each: () =>
            {
                var p = (b.Eva.Pos - b.G.Ship.Pos).Rotate(b.G.Ship.Quat.Inverse());
                nearest = Math.Min(nearest, Math.Max(Math.Abs(p.X) / 5.2, Math.Abs(p.Z) / 11));
                fastest = Math.Max(fastest, b.Eva.Speed);
            });
        }
        output.WriteLine($"{b.G.Time:0.0} s, up to {fastest:0.00} m/s, {nearest:0.00} of the way around the hull");
        Assert.Equal(["guide True", "guide False"], b.Events);
        Assert.InRange(b.Eva.Pos.DistanceTo(goal), 0, 3.4);
        Assert.True(nearest > 0.95);
        // Momentum on the long way: faster than a run by hand.
        Assert.True(fastest > Eva.Speeds(1.62).Run * 1.1);
    }

    [Fact]
    public void Guide_Home_CutsToTheLadder()
    {
        var b = GuideBench(out var guide, out var story);
        b.Land(60);
        story.Goal = new Goal { Kind = "enter" };
        b.Run(0.1);
        Assert.Equal("home", guide.Offer);
        b.Record("eva:ladder");
        b.G.Input.Press("cruise");
        b.Run(0.3);
        Assert.True(b.Eva.Locked);
        Assert.Null(guide.Offer);
        b.Run(2);
        Assert.Equal(["eva:ladder"], b.Events);
        Assert.False(b.Eva.Locked);
        Assert.Equal(1, b.G.Pipeline.Fade);
        Assert.InRange(b.Eva.Pos.DistanceTo(b.Eva.HatchPos()), 0, 3);
        // Looks at the ladder.
        Assert.True((b.Eva.HatchPos() - b.Eva.Pos).Normalized().Dot(b.Eva.Fwd) > 0.7);
        Assert.Null(guide.Offer);
    }

    // ---------- Camera ----------

    [Fact]
    public void Camera_StaysAboveGroundAndOutOfWalls()
    {
        var b = new Bench("moon", -5, 170, false, figure: true);
        b.G.Input.Press("view");
        b.G.Input.Virtual["forward"] = 1;
        var lowest = 9.0;
        b.Run(20, each: () =>
        {
            b.G.Input.Locked = true;
            b.G.Input.MouseMoved(4, Math.Sin(b.G.Time) * 6);
            lowest = Math.Min(lowest, b.G.Terrain!.Altitude(b.G.View.Pos));
        });
        Assert.Equal("third", b.Eva.View);
        Assert.False(b.Eva.VisorOn);
        Assert.True(lowest > 0.25, $"{lowest} m");
        b.G.Input.Virtual.Clear();
        b.Run(2);
        var away = b.G.View.Pos.DistanceTo(b.Eva.Pos);
        // A wall right behind the figure pushes the camera forward.
        var back = -b.Eva.Fwd;
        b.Eva.Colliders.Add(new Collider(new MeshParts().Box(DVec3.Zero, 20, 20, 0.2).Build(), b.Eva.Pos.AddScaled(back, 1.5), MathX.LookQuat(b.Eva.Fwd, b.Eva.Up)));
        b.Run(2);
        Assert.True(b.G.View.Pos.DistanceTo(b.Eva.Pos) < away);
        Assert.True((b.G.View.Pos - b.Eva.Pos).Dot(back) < 1.4);
    }

    // ---------- Figure ----------

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(9)]
    [InlineData(10)]
    [InlineData(11)]
    public void Feet_SlideUnder2cm(int index)
    {
        var golden = Load("astronaut").GetProperty("figures")[index];
        var run = golden.D("run");
        var b = new Bench(golden.S("body"), golden.D("lat"), golden.D("lon"), golden.GetProperty("flat").GetBoolean(), figure: true);
        b.Eva.Surface = Surface.Regolith;
        // The order of the exporter: the figure is loaded after the suit was put down.
        b.Update(60);
        b.G.Input.Virtual["forward"] = 1;
        b.G.Input.Virtual["boost"] = run;
        b.Update(240);
        var worst = new Worst();
        var frames = golden.Items("frames").ToArray();
        DVec3?[] held = [null, null];
        double slide = 0;
        var stands = 0;
        for (var i = 1; i <= 600; i++)
        {
            b.Update();
            foreach (var foot in new[] { Foot.L, Foot.R })
            {
                // How far the ball of the foot moves over the ground while the foot carries weight.
                if (!(b.Figure.Plant(foot) > 0.8 && b.Eva.Grounded))
                {
                    held[(int)foot] = null;
                    continue;
                }
                var toe = b.Figure.ToePos(foot).Rotate(b.Eva.Quat) + b.Eva.Pos;
                if (held[(int)foot] is not { } first)
                {
                    held[(int)foot] = toe;
                    stands++;
                    continue;
                }
                var d = toe - first;
                slide = Math.Max(slide, d.AddScaled(b.Eva.Up, -d.Dot(b.Eva.Up)).Length);
            }
            if (i % 6 != 0) continue;
            var e = frames[i / 6 - 1];
            var at = $"frame {e.D("frame")}";
            Assert.Equal(e.GetProperty("grounded").GetBoolean(), b.Eva.Grounded);
            worst.Add("position m", (e.V("pos") - b.Eva.Pos).Length, at);
            worst.Add("pelvis m", Math.Abs(e.D("pelvis") - b.Figure.Pelvis), at);
            worst.Add("head m", (e.V("head") - b.Figure.HeadDelta).Length, at);
            foreach (var foot in new[] { Foot.L, Foot.R })
            {
                var f = e.GetProperty("feet")[(int)foot];
                worst.Add("foot m", (f.V("foot") - b.Figure.FootPos(foot)).Length, at);
                worst.Add("toe m", (f.V("toe") - b.Figure.ToePos(foot)).Length, at);
                worst.Add("plant", Math.Abs(f.D("plant") - b.Figure.Plant(foot)), at);
            }
            foreach (var w in e.GetProperty("weights").EnumerateObject()) worst.Add("weights", Math.Abs(w.Value.D() - b.Figure.Weight(w.Name)), at);
        }
        output.WriteLine($"{golden.S("body")} flat {golden.GetProperty("flat")} run {run}: {slide * 1000:0.0} mm in {stands} stands\n{worst}");
        worst.Below(1e-6, "position m", "pelvis m", "head m", "foot m", "toe m", "plant", "weights");
        Assert.True(stands > 0);
        // Slightly more in two cases, just as in the browser version (the poses are equal): on Titan the stretched leg pulls
        // the foot along in the last frame of a stand, on uneven Mars the sole tilts with a steep slope.
        Assert.True(slide < (index is 6 or 9 ? 0.023 : 0.02), $"{slide} m");
    }

    [Fact]
    public void Figure_EveryClipPlays()
    {
        var b = new Bench("moon", figure: true);
        Near(7.3, b.Eva.Active ? b.Figure.Duration("kneel_scan")!.Value : 0, 1e-9);
        Assert.Null(b.Figure.Duration("nothing"));
        foreach (var name in new[] { "interact", "kneel_scan", "look_down", "look_up", "nothing" })
        {
            var done = b.Eva.PlayClip(name);
            b.Run(1.2);
            Assert.False(done.IsDone);
            Assert.All(b.Figure.NodeQuat, q => Assert.InRange(q.Length, 0.999, 1.001));
            b.Run((b.Figure.Duration(name) ?? 1.5) - 1.1);
            Assert.True(done.IsDone);
        }
        b.Run(1);
        Assert.InRange(b.Figure.Weight("idle"), 0.99, 1);
        b.Figure.Stage = new FigureStage("sit", b.Start, DQuat.Identity);
        b.Run(1);
        Assert.Equal(b.Start, b.Figure.RootPos);
        // Sitting, the knees are bent.
        Assert.True(b.Figure.NodeQuat[b.Figure.Model.Node("shin_L")].AngleTo(DQuat.Identity) > 0.8);
    }

    [Fact]
    public void Figure_HoldsCargoAndScanner()
    {
        var b = new Bench("moon", figure: true, systems: g => g.Add(new FakeScan()));
        b.Figure.HasScanner = true;
        b.Figure.Cargo = new Cargo(0.2);
        b.Run(2);
        Assert.True(b.Figure.ScannerVisible && b.Figure.CargoVisible);
        Assert.InRange(b.Figure.CargoPos.X, -0.5, -0.3);
        Assert.InRange(b.Figure.CargoPos.Y, 0.7, 0.9);
        b.G.Input.Press("view");
        b.G.Input.Press("lights");
        b.Run(1);
        // The light now comes from the helmet of the figure.
        var lamp = b.G.Lamps[0].Position + b.G.World.Camera - b.Eva.Pos;
        Assert.InRange(lamp.Dot(b.Eva.Up), 1.5, 2);
        Assert.InRange(lamp.Dot(b.Eva.Fwd.Cross(b.Eva.Up)), -0.3, 0);
    }

    private sealed class FakeScan : IScan
    {
        public string Name => "scan";
        public bool Active => true;
    }

    // ---------- Prints and dust ----------

    [Fact]
    public void Footprints_FollowTheSteps()
    {
        Footprints prints = null!;
        var b = new Bench("moon", systems: g => prints = g.Add(new Footprints(g)));
        var steps = 0;
        b.G.Events.On<StepEvent>("step", e => steps += e.Kind is StepKind.Walk or StepKind.Lope or StepKind.Land ? 1 : 0);
        b.G.Input.Virtual["forward"] = 1;
        b.Run(10);
        Assert.True(steps > 10);
        Assert.Equal(steps, prints.Count);
        Assert.True(prints.PrintsVisible && prints.DustVisible);
        for (var i = 0; i < prints.Count; i++)
        {
            var row = prints.Prints.Row(i);
            var pos = prints.PrintAnchor + new DVec3(row[0], row[1], row[2]);
            Assert.InRange(b.G.Terrain!.Altitude(pos), -1e-3, 1e-3);
            Near(1, new DVec3(row[3], row[4], row[5]).Length, 1e-6);
            Assert.Equal(Math.Sign(row[9]), Math.Sign(row[12]));
        }
        // More than fit in the ring: the oldest are replaced.
        for (var i = 0; i < 500; i++) prints.Add(b.Eva.Pos, b.Eva.Fwd, b.Eva.Up, true, 1);
        Assert.Equal(Footprints.MaxPrints, prints.Count);

        // No prints on metal, none on the bare ice of Europa, but dust.
        var before = prints.Count;
        prints.Clear();
        prints.OnStep(new StepEvent { Kind = StepKind.Walk, Surface = Surface.Metal, Pos = b.Eva.Pos, Dir = b.Eva.Fwd });
        Assert.Equal(0, prints.Count);
        Assert.True(before > 0);
        var ice = new Bench("europa", systems: g => prints = g.Add(new Footprints(g)));
        ice.G.Input.Virtual["forward"] = 1;
        ice.Run(5);
        Assert.Equal(0, prints.Count);
        Assert.True(prints.DustVisible);
    }

    // ---------- Cost ----------

    [Theory]
    [InlineData("moon", false)]
    [InlineData("moon", true)]
    [InlineData("enceladus", false)]
    public void Frame_DoesNotAllocate(string body, bool third)
    {
        var b = new Bench(body, figure: true, systems: g => g.Add(new Footprints(g)));
        b.Land(8);
        if (third) b.G.Input.Press("view");
        b.G.Input.Press("lights");
        b.G.Input.Virtual["forward"] = b.G.Input.Virtual["boost"] = 1;
        b.Run(3);
        var least = long.MaxValue;
        for (var window = 0; window < 4; window++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 90; i++) b.G.Step(Dt);
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Assert.Equal(0, least);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        for (var i = 0; i < 600; i++) b.G.Step(Dt);
        output.WriteLine($"{watch.Elapsed.TotalMilliseconds / 600:0.000} ms per frame");
    }
}
