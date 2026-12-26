using System.Diagnostics;
using System.Numerics;
using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Xunit.Abstractions;

namespace Echolot.Tests;

/// <summary>Keeps the heights of the tiles like the texture array would.</summary>
internal sealed class FakeStore : ITileStore
{
    public readonly float[]?[] Layers = new float[TileTree.DefaultLayers][];
    public int Tiles, Shades, MostPerFrame;
    private int _frame;

    public void NextFrame() => _frame = 0;

    public void Tile(int layer, TileData data)
    {
        Tiles++;
        MostPerFrame = Math.Max(MostPerFrame, ++_frame);
        data.Pos.CopyTo(Layers[layer] ??= new float[data.Pos.Length], 0);
    }

    public void Shade(int map, float[] data) => Shades++;
}

/// <summary>A terrain with a camera over it, without graphics.</summary>
internal sealed class TestGround : IDisposable
{
    /// <summary>Daedalus, where the story lands.</summary>
    public const double Lat = -5.8124, Lon = 179.1797;

    public readonly WorldModel World = new();
    public readonly TileTree Tree;
    public readonly FakeStore Store = new();
    public readonly ShadowSplits Splits = new();
    public TileView View;

    public TestGround(string body = "moon", int workers = 3, int layers = TileTree.DefaultLayers)
    {
        World.SetRef(body);
        Tree = new TileTree(TerrainTests.Init(body), workers, layers);
    }

    /// <summary>Camera at a height above the ground, looking down by pitch degrees and towards heading.</summary>
    public void Look(double lat, double lon, double height, double heading = 0, double pitch = -10)
    {
        var up = MathX.LatLonToDir(lat, lon);
        var (east, north) = MathX.EastNorth(up);
        double h = heading * MathX.Deg, p = pitch * MathX.Deg;
        var forward = (north * Math.Cos(h) + east * Math.Sin(h)) * Math.Cos(p) + up * Math.Sin(p);
        World.Camera = up * (Tree.R + Tree.Field.Height(up, 0.3) + height);
        View = new TileView(World.Camera, MathX.LookQuat(forward, up), 60, 16 / 9.0, 0.05, 720);
        var sun = (up * 0.4 + east).Normalized();
        Splits.Update([7, 53, 400, 1400], 1536, sun, View.Orientation, View.Fov, View.Aspect, View.Near);
    }

    public void Frame(int? budget = null, double real = 1 / 60.0)
    {
        Store.NextFrame();
        Tree.Update(World, View, Splits, Store, real, budget);
    }

    /// <summary>Runs frames until nothing is pending.</summary>
    public void Settle(double seconds = 60)
    {
        var clock = Stopwatch.StartNew();
        for (var calm = 0; calm < 3;)
        {
            Assert.True(clock.Elapsed.TotalSeconds < seconds, $"still {Tree.Pending} pending");
            Frame();
            calm = Tree.NearReady && Tree.Pending == 0 ? calm + 1 : 0;
            if (Tree.Pending > 0) Thread.Sleep(1);
        }
        Assert.Null(Tree.WorkerError);
    }

    public void Dispose() => Tree.Dispose();
}

public class TileTreeTests(ITestOutputHelper output)
{
    /// <summary>Points in a circle around the camera, with a fixed sequence.</summary>
    private static IEnumerable<DVec3> Around(TestGround g, double radius, int count)
    {
        var rng = new Rng(7);
        var up = g.World.Camera.Normalized();
        var (east, north) = MathX.EastNorth(up);
        for (var i = 0; i < count; i++)
        {
            double a = rng.Next() * 2 * Math.PI, r = Math.Sqrt(rng.Next()) * radius / g.Tree.R;
            yield return (up + east * (Math.Cos(a) * r) + north * (Math.Sin(a) * r)).Normalized();
        }
    }

    /// <summary>Radius of the drawn mesh in a direction: the triangle of the full grid that the ray from the centre hits.</summary>
    private static double MeshRadius(TestGround g, Tile t, in DVec3 dir)
    {
        var pos = g.Store.Layers[t.Layer]!;
        var (_, u, v) = CubeSphere.FromDir(dir);
        double x = (u - t.U0) / t.Size * TileData.Quads, y = (v - t.V0) / t.Size * TileData.Quads;
        int i = Math.Clamp((int)x, 0, TileData.Quads - 1), j = Math.Clamp((int)y, 0, TileData.Quads - 1);
        DVec3 P(int a, int b)
        {
            var o = ((b + 1) * TileData.PosN + a + 1) * 4;
            return t.Center + new DVec3(pos[o], pos[o + 1], pos[o + 2]);
        }
        var (a, b, c) = x - i >= y - j ? (P(i, j), P(i + 1, j), P(i + 1, j + 1)) : (P(i, j), P(i + 1, j + 1), P(i, j + 1));
        var n = (b - a).Cross(c - a);
        return n.Dot(a) / n.Dot(dir);
    }

    [Fact]
    public void Terrain_CollisionEqualsMesh()
    {
        using var g = new TestGround();
        g.Look(TestGround.Lat, TestGround.Lon, 2);
        g.Settle();
        var errors = new List<double>();
        foreach (var dir in Around(g, 15, 200))
        {
            var t = g.Tree.ShownAt(dir)!;
            Assert.InRange(t.Edge / TileData.Quads, 0.3, 0.6);
            errors.Add(Math.Abs(MeshRadius(g, t, dir) - g.Tree.R - g.Tree.HeightAt(dir)));
        }
        errors.Sort();
        output.WriteLine($"difference between mesh and collision: median {errors[100] * 1000:F2} mm, largest {errors[^1] * 1000:F2} mm");
        Assert.True(errors[^1] <= 0.02, $"{errors[^1]} m");
    }

    /// <summary>Largest difference in level between tiles that touch, over all tiles shown within a distance.</summary>
    private static int WorstStep(TestGround g, double radius)
    {
        var worst = 0;
        foreach (var dir in Around(g, radius, 400))
        {
            if (g.Tree.ShownAt(dir) is not { } t) continue;
            var step = 1e-9;
            foreach (var (u, v) in ((double, double)[])[(t.U0 - step, t.V0 + t.Size * 0.3), (t.U0 + t.Size + step, t.V0 + t.Size * 0.7), (t.U0 + t.Size * 0.6, t.V0 - step), (t.U0 + t.Size * 0.4, t.V0 + t.Size + step)])
            {
                if (g.Tree.ShownAt(CubeSphere.Dir(t.Job.Face, u, v)) is { } n) worst = Math.Max(worst, Math.Abs(n.Level - t.Level));
            }
        }
        return worst;
    }

    [Fact]
    public void Quadtree_NeighboursBalanced()
    {
        using var g = new TestGround();
        g.Look(TestGround.Lat, TestGround.Lon, 2);
        int worstLoading = 0, frames = 0;
        // Loading: a few tiles per frame, so that every state in between is seen.
        while (!(g.Tree.NearReady && g.Tree.Pending == 0) && frames < 4000)
        {
            g.Frame(4);
            if (++frames % 5 == 0) worstLoading = Math.Max(worstLoading, WorstStep(g, 3000));
            Thread.Sleep(2);
        }
        g.Settle();
        var settled = 0;
        foreach (var radius in (double[])[30, 300, 3000, 30000]) settled = Math.Max(settled, WorstStep(g, radius));
        output.WriteLine($"{frames} frames; levels apart: {worstLoading} while loading, {settled} at the end");
        Assert.True(settled <= 1, $"settled: {settled} levels apart");
        Assert.True(worstLoading <= 1, $"loading: {worstLoading} levels apart");
    }

    [Fact]
    public void Steps_StayBelowThePixelLimit()
    {
        using var g = new TestGround();
        g.Look(TestGround.Lat, TestGround.Lon, 2);
        g.Settle();
        var rows = g.Tree.Rows;
        Assert.Equal(g.Tree.Drawn, rows.Total);
        Assert.Equal(rows.Total, rows.Count.Sum());
        // Coarser meshes do most of the work: that is what keeps the picture below the budget.
        var triangles = Enumerable.Range(0, 4).Sum(k => rows.Count[k] * TileTree.Triangles(k));
        output.WriteLine($"{rows.Total} tiles, steps {string.Join(" / ", rows.Count)}, {triangles / 1000} k triangles");
        Assert.InRange(triangles, 1000, 700000);
        for (var k = 0; k < 4; k++)
        {
            for (var i = 0; i < rows.Count[k]; i++)
            {
                var row = rows.Data.AsSpan((rows.Start[k] + i) * 16, 16);
                Assert.Equal(TileTree.Steps[k], row[10]);
                Assert.InRange(row[3], 0, TileTree.DefaultLayers - 1);
                Assert.InRange(row[4], 0, 1024);
                Assert.True(row[11] > 0);
            }
        }
    }

    [Fact]
    public void Casters_AreLeftOutOfSplitsTheyDoNotReach()
    {
        using var g = new TestGround();
        foreach (var (heading, pitch) in ((double, double)[])[(0, -5), (90, -5), (180, -5), (270, -30)])
        {
            g.Look(TestGround.Lat, TestGround.Lon, 2, heading, pitch);
            g.Settle();
            var rows = g.Tree.CasterRows;
            var calls = 0;
            var drawn = new int[4];
            for (var group = 0; group < rows.Count.Length; group++)
            {
                if (rows.Count[group] == 0) continue;
                var triangles = rows.Count[group] * TileTree.Triangles(group / TileTree.CasterGroups);
                Assert.True(rows.Count[group] <= TileTree.CastersPerGroup);
                for (var k = 0; k < 4; k++)
                {
                    if (!g.Splits.ReachesSlice(k, rows.Box[group].ToBox())) continue;
                    drawn[k] += triangles;
                    calls++;
                }
            }
            output.WriteLine($"heading {heading}, pitch {pitch}: {rows.Total} casters in {rows.Count.Count(c => c > 0)} groups; triangles {string.Join(" / ", drawn.Select(x => x / 1000))} k in {calls} calls");
            Assert.True(drawn[0] > 0 && drawn[1] > 0);
            // The browser version draws 240 000 on average, most of them every second frame.
            Assert.True(drawn.Sum() < 400_000, $"{drawn.Sum()} triangles are too many for the smallest computer");
        }
    }

    [Fact]
    public void Update_DoesNotAllocate()
    {
        using var g = new TestGround();
        g.Look(TestGround.Lat, TestGround.Lon, 40);
        g.Settle();
        for (var i = 0; i < 20; i++) g.Frame();
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++) g.Frame();
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    /// <summary>At 100 m the rule asks for 1.3 m between points. Fewer layers than planned (the least a graphics card must offer is 256): coarser, but without holes.</summary>
    [Theory]
    [InlineData(1536, 1.4)]
    [InlineData(1024, 1.4)]
    [InlineData(512, 3)]
    [InlineData(256, 12)]
    public void FewLayers_LeaveNoHoles(int layers, double spacing)
    {
        using var g = new TestGround(layers: layers);
        g.Look(TestGround.Lat, TestGround.Lon, 100);
        double reached = double.MaxValue;
        var clock = Stopwatch.StartNew();
        while (reached > spacing && clock.Elapsed.TotalSeconds < 15)
        {
            g.Frame();
            if (g.Tree.ShownAt(g.World.Camera.Normalized()) is { } t) reached = t.Edge / TileData.Quads;
            Thread.Sleep(1);
        }
        var holes = 0;
        for (var i = 0; i < 300; i++)
        {
            g.Look(TestGround.Lat, TestGround.Lon + i * 1e-3, 100);
            g.Frame();
            if (!g.Tree.Complete) holes++;
            Thread.Sleep(2);
        }
        output.WriteLine($"{layers} layers: {g.Tree.LayersInUse} in use, {g.Tree.LayersNeeded} needed, {reached:F2} m between points below the camera after {clock.Elapsed.TotalSeconds - 0.6:F1} s, {holes} frames with holes");
        Assert.True(g.Tree.LayersInUse <= layers);
        Assert.Equal(0, holes);
        Assert.True(reached <= spacing, $"{reached} m");
    }

    /// <summary>Half loaded families of tiles must not wait for each other for ever, whatever the order in which the workers deliver.</summary>
    [Theory]
    [InlineData(1, 0)]
    [InlineData(2, 24)]
    [InlineData(3, 0)]
    [InlineData(3, 16)]
    [InlineData(4, 8)]
    public void FewLayers_NeverGetStuck(int workers, int pause)
    {
        using var g = new TestGround("moon", workers, 256);
        g.Look(TestGround.Lat, TestGround.Lon, 100);
        var clock = Stopwatch.StartNew();
        double reached = double.MaxValue;
        while (reached > 12 && clock.Elapsed.TotalSeconds < 20)
        {
            g.Frame();
            if (g.Tree.ShownAt(g.World.Camera.Normalized()) is { } t) reached = t.Edge / TileData.Quads;
            Thread.Sleep(pause);
        }
        output.WriteLine($"{reached:F2} m after {clock.Elapsed.TotalSeconds:F1} s");
        Assert.True(reached <= 12, $"{reached} m");
    }

    /// <summary>
    /// The remedy above is for few layers only. A jump of the camera fills even the planned number for some frames: there the
    /// tree has to behave like that of the browser version.
    /// </summary>
    [Theory]
    [InlineData(TileTree.DefaultLayers, false)]
    [InlineData(256, true)]
    public void OnlyFewLayers_DisplaceWaitingTiles(int layers, bool displaces)
    {
        using var g = new TestGround("moon", 3, layers);
        g.Look(-5.8, 179.18, 2);
        var most = 0;
        for (var jump = 0; jump < 4; jump++)
        {
            g.Look(-5.8, 179.18 - 40 * jump, 2);
            for (var i = 0; i < 150; i++)
            {
                g.Frame(null, 1 / 25.0);
                most = Math.Max(most, g.Tree.LayersInUse);
                Thread.Sleep(10);
            }
        }
        output.WriteLine($"{layers} layers: {most} in use, {g.Tree.Displaced} displaced");
        Assert.Equal(layers, most);
        Assert.Equal(displaces, g.Tree.Displaced > 0);
    }

    [Theory]
    [MemberData(nameof(TerrainTests.BodyIds), MemberType = typeof(TerrainTests))]
    public void EveryBody_LoadsAndStops(string id)
    {
        var threads = 0;
        using (var g = new TestGround(id, 2))
        {
            g.Look(10, 20, 500, pitch: -60);
            g.Settle();
            Assert.True(g.Tree.Drawn > 0);
            Assert.True(g.Store.Shades > 0 || g.Tree.WorkerError is null);
            threads = g.Tree.WorkersAlive;
            Assert.Equal(3, threads);
            g.Tree.Dispose();
            Assert.Equal(0, g.Tree.WorkersAlive);
        }
    }

    [Fact]
    public void SunLit_KnowsTheNightAndTheMountains()
    {
        using var g = new TestGround();
        g.Look(TestGround.Lat, TestGround.Lon, 2);
        var clock = Stopwatch.StartNew();
        while (g.Store.Shades < 3 && clock.Elapsed.TotalSeconds < 60)
        {
            g.Frame();
            Thread.Sleep(5);
        }
        Assert.Equal(3, g.Store.Shades);
        var up = g.World.Camera.Normalized();
        // High above every mountain the sun is free as long as it stands above the horizon plane.
        if (g.World.SunDir.Dot(up) > 0.1) Assert.Equal(1, g.Tree.Far.SunLit(up * (g.Tree.R + 20000)), 3);
        Assert.InRange(g.Tree.Far.SunLit(g.World.Camera), 0, 1);
        for (var k = 0; k < 3; k++) Assert.True(g.Tree.Far.Origin(k, g.World.Camera).Scale > 0);
    }
}

/// <summary>Takes 45 s. Leave it out of quick runs with --filter "Category!=Slow".</summary>
[Collection("Speed")]
[Trait("Category", "Slow")]
public class DescentTests(ITestOutputHelper output)
{
    private const double Seconds = 40, From = 1e5, To = 2;

    private sealed record Flight(int Frames, int Holes, int HolesAnywhere, double Coarsest, double End, Exception? Error, string Text);

    /// <summary>
    /// 100 km to 2 m in 40 s of real time with the threads of a laptop with four processors. The approach comes in from the
    /// side and slows down with the height, as a landing does: 160 m/s at 1 km, 7 m/s at the end.
    /// </summary>
    private static Flight Fly(int fps)
    {
        using var g = new TestGround(workers: 2);
        void Place(double height) => g.Look(TestGround.Lat, TestGround.Lon + 0.4 * Math.Sqrt(height / From), height, 90, -80 + 70 * (1 - Math.Log(height / To) / Math.Log(From / To)));
        Place(From);
        g.Settle();
        int frames = 0, holes = 0, anywhere = 0, notReady = 0;
        double coarsest = 0, cpu = 0, slowest = 0;
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed.TotalSeconds < Seconds)
        {
            var height = From * Math.Pow(To / From, clock.Elapsed.TotalSeconds / Seconds);
            Place(height);
            var start = Stopwatch.GetTimestamp();
            g.Frame(real: 1.0 / fps);
            var ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            cpu += ms;
            slowest = Math.Max(slowest, ms);
            frames++;
            if (g.Tree.ShownAt(g.World.Camera.Normalized()) is { } below) coarsest = Math.Max(coarsest, below.Edge / TileData.Quads / Math.Max(height, 0.5));
            else holes++;
            if (!g.Tree.Complete) anywhere++;
            if (!g.Tree.NearReady) notReady++;
            Thread.Sleep(TimeSpan.FromSeconds(Math.Max(0, frames / (double)fps - clock.Elapsed.TotalSeconds)));
        }
        var end = g.Tree.ShownAt(g.World.Camera.Normalized()) is { } last ? last.Edge / TileData.Quads : double.PositiveInfinity;
        return new Flight(frames, holes, anywhere, coarsest, end, g.Tree.WorkerError,
            $"{fps} fps: {frames} frames, {g.Store.Tiles} tiles, at most {g.Store.MostPerFrame} uploads per frame, {holes} holes below the camera, {anywhere} anywhere, "
            + $"{notReady} frames with coarser ground than wanted, spacing below the camera at most {coarsest:F2} times the height, {end:F2} m at the end, "
            + $"update {cpu / frames:F2} ms on average, {slowest:F1} ms at most");
    }

    /// <summary>Both frame rates at the same time: each needs less than two processors.</summary>
    [Fact]
    public void Terrain_NoHolesDuringDescent()
    {
        int[] rates = [60, 10];
        var flights = new Flight?[rates.Length];
        var threads = rates.Select((fps, i) => new Thread(() => flights[i] = Fly(fps))).ToArray();
        foreach (var t in threads) t.Start();
        foreach (var t in threads) t.Join();
        foreach (var f in flights) output.WriteLine(f!.Text);
        foreach (var f in flights)
        {
            Assert.Null(f!.Error);
            Assert.Equal(0, f.Holes);
            Assert.Equal(0, f.HolesAnywhere);
            Assert.True(f.End < 0.7, $"{f.End} m between points at the end");
            Assert.True(f.Coarsest < 0.7, $"{f.Coarsest} times the height between points on the way");
        }
    }
}

public class ShadowSplitTests
{
    private static ShadowSplits Make(in DVec3 sun)
    {
        var s = new ShadowSplits();
        s.Update([7, 53, 400, 1400], 2048, sun, DQuat.Identity, 60, 16 / 9.0, 0.05);
        return s;
    }

    [Fact]
    public void Sizes_MatchTheSpike()
    {
        // Table of S2 in game/spikes/RESULTS.md, there with the field of view of the game (62°).
        var s = new ShadowSplits();
        s.Update([7, 53, 400, 1400], 2048, DVec3.UnitY, DQuat.Identity, 62, 1280 / 683.0, 0.05);
        double[] radius = [9.6, 71, 539, 1856];
        for (var k = 0; k < 4; k++) Assert.InRange(s.Radius(k) / radius[k], 0.98, 1.03);
        Assert.InRange(s.Texel(0), 0.009, 0.01);
    }

    [Fact]
    public void Points_InTheViewReachTheirSplit()
    {
        // Every receiver itself, and everything between it and the sun, must be found; points beside the view must not.
        var rng = new Rng(3);
        double[] ends = [0.05, 7, 53, 400, 1400];
        for (var n = 0; n < 500; n++)
        {
            var sun = new DVec3(rng.Next() * 2 - 1, rng.Next() * 0.9 + 0.1, rng.Next() * 2 - 1).Normalized();
            var s = Make(sun);
            var k = (int)(rng.Next() * 4);
            var depth = ends[k] + (ends[k + 1] - ends[k]) * rng.Next();
            var ty = Math.Tan(30 * MathX.Deg);
            var p = new DVec3((rng.Next() * 2 - 1) * ty * 16 / 9 * depth, (rng.Next() * 2 - 1) * ty * depth, -depth);
            Assert.True(s.Reaches(k, p, 1e-6), "receiver");
            var towardsSun = p + sun * (rng.Next() * s.Radius(k));
            Assert.True(s.Reaches(k, towardsSun, 1e-6), "caster");
            var box = new OrientedBox { Center = towardsSun, AxisX = DVec3.UnitX, AxisY = DVec3.UnitY, AxisZ = DVec3.UnitZ, HalfX = 0.1, HalfY = 0.1, HalfZ = 0.1 };
            Assert.True(s.Reaches(k, box), "box");
        }
        var overhead = Make(DVec3.UnitY);
        Assert.False(overhead.Reaches(0, new DVec3(0, 0, 20), 1), "behind the camera");
        Assert.False(overhead.Reaches(3, new DVec3(0, 0, -100), 10), "nearer than the slice");
        Assert.False(overhead.Reaches(1, new DVec3(0, -200, -30), 1), "below the receivers");
    }

    [Fact]
    public void Ranges_AreNumberedWithoutGaps()
    {
        var seen = new HashSet<int>();
        for (var high = 0; high < 4; high++)
        {
            for (var low = 0; low <= high; low++)
            {
                Assert.True(seen.Add(CasterRange.Of(low, high)));
                Assert.Equal((low, high), CasterRange.Splits(CasterRange.Of(low, high)));
            }
        }
        Assert.Equal(CasterRange.Count, seen.Max() + 1);
    }
}

public class RockFieldTests(ITestOutputHelper output)
{
    private static readonly RockDetail Medium = new(1, 1.4, 170, 27);

    private static RockField Rocks(TestGround g, double height = 1.7, double heading = 0)
    {
        g.Look(TestGround.Lat + 0.03, TestGround.Lon, height, heading);
        g.Settle();
        var rocks = new RockField(g.Tree, Looks.Get("moon").Rocks!, 8, "moon", half: false);
        Settle(g, rocks);
        return rocks;
    }

    private static void Settle(TestGround g, RockField rocks)
    {
        var clock = Stopwatch.StartNew();
        for (var calm = 0; calm < 12;)
        {
            Assert.True(clock.Elapsed.TotalSeconds < 60, $"{rocks.Pending} cells pending");
            g.Frame();
            rocks.Update(g.View, g.Splits, Medium);
            calm = rocks.Pending == 0 ? calm + 1 : 0;
            Thread.Sleep(1);
        }
    }

    [Fact]
    public void Cells_AreChosenAndSorted()
    {
        using var g = new TestGround();
        var rocks = Rocks(g);
        output.WriteLine($"{rocks.Count} rocks, meshes {string.Join(" / ", rocks.Rows.Count)}, casters {rocks.CasterRows.Total}");
        Assert.InRange(rocks.Count, 50, 8568);
        Assert.Equal(rocks.Count, rocks.Rows.Count.Sum());
        var pixels = g.View.Height / (2 * Math.Tan(30 * MathX.Deg));
        for (var mesh = 0; mesh < 3; mesh++)
        {
            for (var i = 0; i < rocks.Rows.Count[mesh]; i++)
            {
                var row = rocks.Rows.Data.AsSpan((rocks.Rows.Start[mesh] + i) * 12, 12);
                var size = row[3] / Math.Sqrt(row[0] * row[0] + row[1] * row[1] + row[2] * row[2]) * pixels;
                Assert.True(size >= 1.39 && (mesh != 0 || size > 169.9) && (mesh != 1 || size is > 26.9 and < 170.1 || rocks.Rows.Count[0] == 48));
                Assert.InRange(row[8], 0, 7);
                Assert.Equal(1, Math.Sqrt(row[4] * row[4] + row[5] * row[5] + row[6] * row[6] + row[7] * row[7]), 4);
            }
        }
    }

    [Fact]
    public void Nearest_Exclude_Push()
    {
        using var g = new TestGround();
        var rocks = Rocks(g);
        var eye = g.World.Camera;
        var near = rocks.Nearest(eye, 60).ToArray();
        Assert.NotEmpty(near);
        for (var i = 1; i < near.Length; i++) Assert.True(near[i].DistanceSq >= near[i - 1].DistanceSq);
        output.WriteLine($"{near.Length} rocks within 60 m, the nearest at {Math.Sqrt(near[0].DistanceSq):F1} m");

        // Walking into a rock: pushed to its edge, the speed towards it is gone, the one along it stays.
        var rock = near.First(r => r.Top > 0.4);
        var up = rock.Pos.Normalized();
        var side = MathX.EastNorth(up).East;
        var along = up.Cross(side);
        DVec3 pos = rock.Pos + side * 0.05, vel = along * 2 - side * 3;
        rocks.Push(ref pos, ref vel, up, 0.3);
        Assert.True((pos - rock.Pos).ProjectOnPlane(up).Length >= rock.R * 0.92 + 0.3 - 1e-6);
        Assert.True(vel.Dot(side) > -0.5 && Math.Abs(vel.Dot(along) - 2) < 0.5);

        // Above its top one passes.
        DVec3 above = rock.Pos + up * rock.Top, still = above, zero = DVec3.Zero;
        rocks.Push(ref above, ref zero, up, 0.3);
        Assert.Equal(still, above);

        var circle = new RockCircle(rock.Pos, 5);
        rocks.Excluded.Add(circle);
        rocks.Refresh();
        rocks.Update(g.View, g.Splits, Medium);
        Assert.DoesNotContain(rocks.Nearest(rock.Pos, 3), r => r.Pos == rock.Pos);
    }

    [Fact]
    public void Choice_DoesNotAllocate()
    {
        using var g = new TestGround();
        var rocks = Rocks(g);
        for (var i = 0; i < 5; i++)
        {
            rocks.Refresh();
            rocks.Update(g.View, g.Splits, Medium);
            rocks.Nearest(g.World.Camera, 30);
        }
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 20; i++)
        {
            rocks.Refresh();
            rocks.Update(g.View, g.Splits, Medium);
            rocks.Nearest(g.World.Camera, 30);
        }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}

public class SurfaceRulesTests
{
    private static GameCore Game()
    {
        var g = new GameCore(new MemoryStorage(), 1);
        g.World.SetRef("moon");
        return g;
    }

    [Fact]
    public void Attempts_WaitLongerAfterEveryFailure()
    {
        var rules = new SurfaceRules();
        Assert.True(rules.MayTry("moon", 0));
        Assert.False(rules.Failed("moon", 0));
        Assert.False(rules.MayTry("moon", 2.9));
        Assert.True(rules.MayTry("moon", 3));
        Assert.True(rules.Failed("moon", 3), "the player is told once");
        Assert.False(rules.MayTry("moon", 8.9));
        Assert.True(rules.MayTry("moon", 9));
        Assert.True(rules.MayTry("mars", 4), "another body starts afresh");
        rules.Failed("mars", 0);
        rules.Loaded();
        Assert.True(rules.MayTry("mars", 0));
    }

    [Fact]
    public void Ready_WhenCompleteOrAfterALongWait()
    {
        var rules = new SurfaceRules();
        Assert.False(rules.IsReady(false, 0, 10));
        Assert.False(rules.IsReady(true, 40, 10));
        Assert.True(rules.IsReady(true, 39, 10));
        rules.Loaded();
        for (var i = 0; i < 600; i++) Assert.False(rules.IsReady(false, 100, 10));
        Assert.True(rules.IsReady(false, 100, 10));
    }

    [Fact]
    public void Focus_FollowsTheShip()
    {
        var g = Game();
        var focus = new List<DVec3>();
        double R = g.World.Ref.R;
        g.SetMode("flight");
        g.Ship.Pos = new DVec3(0, R + 1000, 0);
        g.View.Pos = g.Ship.Pos + new DVec3(5, 0, 0);
        SurfaceRules.FocusGround(g, R, focus);
        Assert.Empty(focus);
        g.Ship.Vel = new DVec3(100, 0, 0);
        SurfaceRules.FocusGround(g, R, focus);
        Assert.Equal(600, Assert.Single(focus).X, 6);
        g.View.Pos = new DVec3(500, R, 0);
        SurfaceRules.FocusGround(g, R, focus);
        Assert.Equal(2, focus.Count);
        g.Ship.Pos = new DVec3(0, R + 70000, 0);
        SurfaceRules.FocusGround(g, R, focus);
        Assert.Empty(focus);
    }

    [Fact]
    public void Tone_FadesWithHeight()
    {
        var g = Game();
        var look = Looks.Get("moon");
        double R = g.World.Ref.R;
        g.World.Camera = new DVec3(0, R + 10, 0);
        g.SurfaceId = "moon";
        SurfaceRules.ApplyTone(g, look);
        Assert.Equal((1.5, 1.24, 0.45), (g.Pipeline.SceneGain, Math.Round(g.Pipeline.Contrast, 9), g.Pipeline.KeepGrain));
        g.World.Camera = new DVec3(0, R * 4, 0);
        SurfaceRules.ApplyTone(g, look);
        Assert.Equal((1, 1.09, 0), (g.Pipeline.SceneGain, g.Pipeline.Contrast, g.Pipeline.KeepGrain));
    }

    [Fact]
    public void Splits_FitTheSituation()
    {
        var g = Game();
        var tier = QualityTier.Of(g.Settings);
        g.View.Pos = new DVec3(0, g.World.Ref.R + 100, 0);
        var ends = new double[ShadowSplits.Max];
        Assert.Equal(2, SurfaceRules.SplitEnds(g, tier, 16 / 9.0, ends)); // no ground, only the ship
        // The balls around the slices have the half extents of the browser version's cascades.
        var splits = new ShadowSplits();
        splits.Update(ends.AsSpan(0, 2), 1536, DVec3.UnitY, DQuat.Identity, g.View.Fov, 16 / 9.0, g.View.Near);
        Assert.Equal(9, splits.Radius(0), 0.02);
        Assert.Equal(72, splits.Radius(1), 0.2); // 70 there; here a multiple of the finest, see ShadowGrid
        g.View.FineShadows = 2.5; // cockpit
        SurfaceRules.SplitEnds(g, tier, 16 / 9.0, ends);
        Assert.InRange(ends[0], 1.7, 2.1);
        // Seen from outside, the ship lies inside the finest split.
        (g.View.FineShadows, g.View.FocusOn, g.View.Focus) = (12.5, true, g.View.Pos + DVec3.UnitX * 34);
        SurfaceRules.SplitEnds(g, tier, 16 / 9.0, ends);
        Assert.True(ends[0] >= 40 && ends[1] > ends[0]);
        g.Light.Sun = DVec3.Zero;
        Assert.Equal(0, SurfaceRules.SplitEnds(g, tier, 16 / 9.0, ends));
    }
}

public class MeshChunksTests
{
    [Fact]
    public void Pieces_HoldEveryTriangleOnce()
    {
        const int n = 60;
        var vertices = new Vector3[n * n];
        var indices = new List<int>();
        for (var j = 0; j < n; j++) for (var i = 0; i < n; i++) vertices[j * n + i] = new Vector3(i * 4 - 118, 0, j * 4 - 118);
        for (var j = 0; j < n - 1; j++)
        {
            for (var i = 0; i < n - 1; i++)
            {
                var a = j * n + i;
                indices.AddRange([a, a + 1, a + n, a + 1, a + n + 1, a + n]);
            }
        }
        var pieces = MeshChunks.Split(vertices, indices.ToArray(), 167);
        Assert.InRange(pieces.Count, 9, 36);
        Assert.Equal(indices.Count, pieces.Sum(p => p.Length));
        Assert.Equal(indices.Order(), pieces.SelectMany(p => p).Order());
        foreach (var piece in pieces)
        {
            var (used, own) = MeshChunks.Compact(piece);
            Assert.Equal(piece, own.Select(i => used[i]));
            Assert.Equal(used.Length, used.Distinct().Count());
            Assert.True(used.Max(i => vertices[i].X) - used.Min(i => vertices[i].X) < 167 / 3f + 9);
        }
        Assert.Empty(MeshChunks.Split(vertices.AsSpan(0, 3), [0, 1, 2], 10));
    }
}
