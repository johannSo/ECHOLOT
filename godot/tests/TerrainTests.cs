using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Xunit.Abstractions;
using static Echolot.Tests.Golden;

namespace Echolot.Tests;

public class TerrainTests(ITestOutputHelper output)
{
    private static readonly ConcurrentDictionary<string, Lazy<HeightInit>> Inits = new();

    /// <summary>Reads the assets of the browser version, whose height files are packed.</summary>
    public static HeightInit Init(string id) => Inits.GetOrAdd(id, key => new(() => HeightInit.Load(key, Open))).Value;

    private static byte[] Open(string path)
    {
        var bytes = File.ReadAllBytes(Path.Combine(Root, "public", "assets", path));
        if (bytes is not [0x1f, 0x8b, ..]) return bytes;
        using var unpacked = new MemoryStream();
        using (var zipped = new GZipStream(new MemoryStream(bytes), CompressionMode.Decompress)) zipped.CopyTo(unpacked);
        return unpacked.ToArray();
    }

    public static TheoryData<string> BodyIds => [.. Bodies.All.Where(b => b.Landable).Select(b => b.Id)];

    private static JsonElement Body(string file, string id) => Load(file).Items("bodies").First(b => b.S("id") == id);

    [Fact]
    public void Helpers_MatchWeb()
    {
        var helpers = Load("height").GetProperty("helpers");
        foreach (var r in helpers.Items("hash3"))
            Assert.Equal(r[4].GetUInt32(), Hash.Hash3(r[0].GetInt32(), r[1].GetInt32(), r[2].GetInt32(), r[3].GetInt32()));
        foreach (var r in helpers.Items("noise3")) Near(r[4].D(), Noise.Sample(r[0].D(), r[1].D(), r[2].D(), r[3].GetInt32()));
        foreach (var r in helpers.Items("cubeDir"))
        {
            var d = CubeSphere.Dir(r.GetProperty("f").GetInt32(), r.D("u"), r.D("v"));
            Near(r.V("dir"), d);
            var (face, u, v) = CubeSphere.FromDir(d);
            Assert.Equal(r.GetProperty("f").GetInt32(), face);
            Near(r.D("u"), u);
            Near(r.D("v"), v);
        }
    }

    [Theory]
    [MemberData(nameof(BodyIds))]
    public void Height_MatchesWeb(string id)
    {
        var init = Init(id);
        var body = Body("height", id);
        var expected = body.GetProperty("init");
        Assert.Equal(expected.GetProperty("global").D("sum"), init.Global.Data.Sum(x => (long)x));
        Assert.Equal(expected.GetProperty("pads").GetArrayLength(), init.Pads.Count);
        Assert.Equal(expected.GetProperty("seaLevel").ValueKind == JsonValueKind.Number, init.SeaLevel is not null);
        var field = new HeightField(init);
        double worst = 0;
        double[] spacings = [0.3, 5, 100];
        foreach (var r in body.Items("rows"))
        {
            var d = r.V();
            for (var s = 0; s < 3; s++)
            {
                var h = field.Height(d, spacings[s]);
                worst = Math.Max(worst, Math.Abs(h - r[3 + s * 4].D()));
                Near(r[4 + s * 4].D(), field.Alb, 1e-6, what: "alb");
                Near(r[5 + s * 4].D(), field.Rock, 1e-6, what: "rock");
                Near(r[6 + s * 4].D(), field.Pad, 1e-6, what: "pad");
            }
        }
        output.WriteLine($"{id}: largest difference {worst:E2} m");
        Assert.True(worst <= 1e-6, $"{worst} m");
    }

    [Theory]
    [MemberData(nameof(BodyIds))]
    public void Tile_MatchesWeb(string id)
    {
        var builder = new TileBuilder(new HeightField(Init(id)));
        var tile = new TileData();
        foreach (var e in Body("tiles", id).Items("tiles"))
        {
            builder.Build(new TileJob(e.GetProperty("f").GetInt32(), e.GetProperty("level").GetInt32(), e.GetProperty("ix").GetInt32(), e.GetProperty("iy").GetInt32()), tile);
            var name = $"{id} {e.S("name")}";
            double worst = 0, worstNormal = 0;
            var i = 0;
            // A float resolves about 1e-7 of the size of the tile.
            var allowed = Math.Max(1e-3, e.D("br") * 2e-7);
            foreach (var x in e.Items("pos")) worst = Math.Max(worst, Math.Abs(x.D() - tile.Pos[i++]));
            Assert.Equal(tile.Pos.Length, i);
            i = 0;
            foreach (var x in e.Items("nrmHalf"))
            {
                // Every second normal in both directions.
                int k = i / 4, side = TileData.NrmN / 2 + 1, a = k % side * 2, b = k / side * 2;
                var expected = (double)BitConverter.UInt16BitsToHalf(x.GetUInt16());
                worstNormal = Math.Max(worstNormal, Math.Abs(expected - (double)tile.Nrm[(b * TileData.NrmN + a) * 4 + i % 4]));
                i++;
            }
            output.WriteLine($"{name}: positions {worst:E2} m (allowed {allowed:E2}), normals {worstNormal:E2}");
            Assert.True(worst <= allowed, $"{name}: {worst} m");
            Assert.True(worstNormal <= 0.002, $"{name}: normals {worstNormal}");
            Near(e.V("center"), tile.Center, 1e-9);
            Near(e.D("hmin"), tile.MinHeight, 1e-6);
            Near(e.D("hmax"), tile.MaxHeight, 1e-6);
            Near(e.D("br"), tile.Radius, 1e-6);
            for (var q = 0; q < 6; q++) Near(e.GetProperty("box")[q].D(), tile.Box[q], 1e-6, 1000);
            for (var q = 0; q < 3; q++) Near(e.GetProperty("err")[q].D(), tile.Error[q], 1e-4, 1);
        }
    }

    [Theory]
    [MemberData(nameof(BodyIds))]
    public void Rocks_MatchWeb(string id)
    {
        var field = new HeightField(Init(id));
        var rocks = new List<Rock>();
        foreach (var e in Body("tiles", id).Items("rocks"))
        {
            var j = e.GetProperty("job");
            int I(string key) => j.GetProperty(key).GetInt32();
            RockScatter.Fill(field, new RockJob(I("f"), I("level"), I("ix"), I("iy"), I("cls"), j.D("k"), j.D("exp"), j.D("clump"), I("variants"), I("seed")), rocks);
            Assert.Equal(e.GetProperty("count").GetInt32(), rocks.Count);
            var i = 0;
            foreach (var r in e.Items("first"))
            {
                var rock = rocks[i++];
                Assert.True((r.V() - rock.Pos).Length <= 1e-5, $"{(r.V() - rock.Pos).Length} m");
                Near(r[3].D(), rock.D, 1e-9);
                Near(new DVec3(r[4].D(), r[5].D(), r[6].D()), rock.Normal, 1e-5);
                Near(r[7].D(), rock.Angle, 1e-9);
                Assert.Equal(r[8].GetInt32(), rock.Variant);
                Near(r[9].D(), rock.Sink, 1e-9);
                Near(r[10].D(), rock.Alb, 1e-6);
                Near(r[11].D(), rock.Random, 1e-9);
            }
        }
    }

    [Theory]
    [InlineData("moon")]
    [InlineData("mars")]
    public void FarShadows_MatchWeb(string id)
    {
        var builder = new ShadeBuilder(new HeightField(Init(id)));
        foreach (var e in Body("tiles", id).Items("shade"))
        {
            var j = e.GetProperty("job");
            var result = builder.Build(new ShadeJob(j.GetProperty("k").GetInt32(), j.GetProperty("n").GetInt32(), j.D("half"), j.V("u"), j.V("e"), j.V("nn"), j.V("sun")))!;
            var i = 0;
            double worst = 0;
            foreach (var x in e.Items("data")) worst = Math.Max(worst, Math.Abs(x.D() - result.Data[i++]));
            Assert.Equal(result.Data.Length, i);
            Assert.True(worst <= 0.01, $"{worst} m");
        }
    }

    [Fact]
    public void Height_ThreadSafe()
    {
        var init = Init("moon");
        var rows = Body("height", "moon").Items("rows").Select(r => r.V()).ToArray();
        double[] Run()
        {
            var field = new HeightField(init);
            return [.. rows.Select(d => field.Height(d, 0.3))];
        }
        var alone = Run();
        var results = new double[4][];
        var threads = Enumerable.Range(0, 4).Select(i => new Thread(() => results[i] = Run())).ToArray();
        foreach (var t in threads) t.Start();
        foreach (var t in threads) t.Join();
        Assert.All(results, r => Assert.Equal(alone, r));
    }

    [Fact]
    public void Height_DoesNotDependOnTheCallBefore()
    {
        var init = Init("moon");
        HeightField used = new(init);
        foreach (var r in Body("height", "moon").Items("rows").Take(200))
        {
            used.Height(r.V(), 100);
            Assert.Equal(new HeightField(init).Height(r.V(), 5), used.Height(r.V(), 5));
        }
    }

    [Fact]
    public void Height_DoesNotAllocate()
    {
        var field = new HeightField(Init("moon"));
        var dirs = Body("height", "moon").Items("rows").Select(r => r.V()).ToArray();
        field.Height(dirs[0]);
        var before = GC.GetAllocatedBytesForCurrentThread();
        foreach (var d in dirs) field.Height(d);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void Workers_DeliverEverythingAndStop()
    {
        var init = Init("moon");
        var (face, u, v) = CubeSphere.FromDir(MathX.LatLonToDir(-5.8124, 179.1797));
        using var workers = new TileWorkers(init, 3);
        const int level = 12, n = 1 << level;
        int ix = (int)((u + 1) / 2 * n), iy = (int)((v + 1) / 2 * n);
        for (var i = 0; i < 12; i++) workers.Request(new TileJob(face, level, ix + i % 4, iy + i / 4));
        workers.Request(new RockJob(face, 15, ix * 8, iy * 8, 2, 2.6e-3, 2.45, 1, 8, 1));
        var up = MathX.LatLonToDir(-5.8124, 179.1797);
        var (east, north) = MathX.EastNorth(up);
        workers.Request(new ShadeJob(0, 32, 6000, up, east, north, (up + east).Normalized()));
        var expected = new TileData();
        var builder = new TileBuilder(new HeightField(init));
        int tiles = 0, rocks = 0, shades = 0;
        var clock = Stopwatch.StartNew();
        while (tiles + rocks + shades < 14 && clock.Elapsed.TotalSeconds < 30)
        {
            if (workers.TryTake(out TileData tile))
            {
                tiles++;
                builder.Build(tile.Job, expected);
                Assert.Equal(expected.Pos, tile.Pos);
                Assert.Equal(expected.Nrm, tile.Nrm);
                workers.Recycle(tile);
            }
            if (workers.TryTake(out RockData _)) rocks++;
            if (workers.TryTake(out ShadeData _)) shades++;
        }
        Assert.Null(workers.Error);
        Assert.Equal((12, 1, 1), (tiles, rocks, shades));
        Assert.Equal(0, workers.InFlight);
    }
}

/// <summary>Timing must not share the processor with other tests.</summary>
[CollectionDefinition("Speed", DisableParallelization = true)]
public class SpeedCollection;

[Collection("Speed")]
public class TerrainSpeedTests(ITestOutputHelper output)
{
    [Fact]
    public void Tile_Under8ms()
    {
        var field = new HeightField(TerrainTests.Init("moon"));
        var builder = new TileBuilder(field);
        var tile = new TileData();
        var (face, u, v) = CubeSphere.FromDir(MathX.LatLonToDir(-5.8124, 179.1797));
        foreach (var level in (int[])[3, 10, 13, 16])
        {
            var n = 1 << level;
            void Build(int i) => builder.Build(new TileJob(face, level, Math.Min(n - 1, (int)((u + 1) / 2 * n) + i % 8), Math.Min(n - 1, (int)((v + 1) / 2 * n) + i / 8)), tile);
            // The runtime optimises hot code only after a while; in the game that is over during loading.
            for (var i = 0; i < 60; i++) Build(i);
            var times = new List<double>();
            for (var i = 0; i < 60; i++)
            {
                var start = Stopwatch.GetTimestamp();
                Build(i);
                times.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            }
            times.Sort();
            output.WriteLine($"level {level}: median {times[30]:F2} ms, lower quartile {times[15]:F2} ms, fastest {times[0]:F2} ms");
            // The lower quartile, because other programs may share the processor.
            Assert.True(times[15] < 8, $"level {level}: {times[15]:F2} ms");
        }
    }
}
