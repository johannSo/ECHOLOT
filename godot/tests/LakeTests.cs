using System.Runtime.InteropServices;
using System.Text.Json;
using Echolot.Core;
using Echolot.Core.Creatures;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Echolot.Core.World.Lake;
using Xunit.Abstractions;
using static Echolot.Core.Game.DiveLayout;
using static Echolot.Tests.Golden;
using SiteMesh = Echolot.Core.World.Sites.MeshData;

namespace Echolot.Tests;

/// <summary>Everything the picture of the dive is made of, against goldens/lake.json.gz (tools/goldens/lake.ts).</summary>
[Collection("Language")]
public sealed class LakeTests(ITestOutputHelper output) : IDisposable
{
    private static readonly Lazy<JsonElement> Web = new(() => Load("lake"));
    private static readonly Lazy<(GlbFile A, GlbFile B, IceUnderside Ice)> Tiles = new(() =>
    {
        GlbFile a = Model("ice_ceiling_a"), b = Model("ice_ceiling_b");
        return (a, b, new IceUnderside(a, b));
    });
    private readonly Lang _before = Loc.Lang;

    public void Dispose() => Loc.Lang = _before;

    private static GlbFile Model(string name) => new(File.ReadAllBytes(PathOf("game", "assets", "props", name + ".geometry")));

    private static uint Hash(IEnumerable<int> indices)
    {
        var h = 0x811c9dc5;
        foreach (var b in MemoryMarshal.AsBytes<int>(indices.ToArray())) h = (h ^ b) * 0x01000193;
        return h;
    }

    private static void SameTriangles(JsonElement mesh, IReadOnlyList<int> indices, string what)
    {
        Assert.True(mesh.GetProperty("indices").GetInt32() == indices.Count, $"{what}: {indices.Count} indices");
        Assert.True(mesh.GetProperty("indexHash").GetUInt32() == Hash(indices), what + " triangles");
    }

    /// <param name="mesh">What mesh() of the exporter wrote.</param>
    /// <param name="name">Attribute</param>
    /// <param name="values">What was made here.</param>
    /// <param name="stride">Numbers per point here; the first ones are compared.</param>
    /// <param name="tolerance">Relative, and absolute below 1.</param>
    private static void SameValues(JsonElement mesh, string name, IReadOnlyList<float> values, double tolerance, string what, int stride = 0)
    {
        var expected = mesh.GetProperty("attributes").GetProperty(name);
        int size = expected.GetProperty("size").GetInt32(), count = expected.GetProperty("count").GetInt32();
        if (stride == 0) stride = size;
        Assert.True(count * stride == values.Count, $"{what} {name}: {values.Count / stride} of {count} points");
        var sum = 0.0;
        for (var i = 0; i < values.Count; i++) if (i % stride < size) sum += Math.Abs(values[i]);
        foreach (var sample in expected.Items("samples"))
        {
            var i = sample[0].GetInt32();
            for (var k = 0; k < size; k++) Near(sample[k + 1].D(), values[i * stride + k], tolerance, 1, $"{what} {name} {i}.{k}");
        }
        Near(expected.D("sum"), sum, tolerance, count, $"{what} {name} sum");
    }

    // ---------- Ice ----------

    /// <summary>The shader bends the tiles; IceTile.Bend is the same calculation and is compared with what the browser version bakes.</summary>
    [Fact]
    public void Ice_TilesBendAsInTheBrowserVersion()
    {
        string[] parts = ["ceiling", "brinicles", "platelets"];
        var n = 0;
        foreach (var web in Web.Value.Items("tiles"))
        {
            int i = web.GetProperty("i").GetInt32(), j = web.GetProperty("j").GetInt32();
            var full = web.GetProperty("full").GetBoolean();
            Assert.Equal(web.GetProperty("kind").GetInt32(), IceUnderside.Which(i, j));
            var file = IceUnderside.Which(i, j) == 0 ? Tiles.Value.A : Tiles.Value.B;
            var tile = new IceTile();
            tile.Shape(i, j);
            var k = 0;
            // The browser version goes on counting from one part to the next.
            double lowest = 1e9, highest = -1e9;
            foreach (var expected in web.Items("meshes"))
            {
                var what = $"tile {i}/{j} {(full ? parts[k] : "low")}";
                var mesh = file.Mesh(full ? parts[k] : "collider");
                k++;
                var (positions, normals, routes) = (new List<float>(), new List<float>(), new List<float>());
                double low = 1e9, high = -1e9;
                for (var v = 0; v < mesh.Points; v++)
                {
                    var (p, normal, route) = tile.Bend(mesh.Position(v), new DVec3(mesh.Normals[v * 3], mesh.Normals[v * 3 + 1], mesh.Normals[v * 3 + 2]));
                    positions.AddRange([(float)p.X, (float)p.Y, (float)p.Z]);
                    normals.AddRange([(float)normal.X, (float)normal.Y, (float)normal.Z]);
                    routes.Add((float)route);
                    low = Math.Min(low, p.Y);
                    high = Math.Max(high, p.Y);
                }
                SameValues(expected, "position", positions, 2e-5, what);
                // The browser version packs normals into 16 bits and the way into 8, cutting off the rest.
                SameValues(expected, "normal", normals, 2e-4, what);
                SameValues(expected, "aRoute", routes, 4.5e-3, what);
                var ball = expected.GetProperty("ball");
                (lowest, highest) = (Math.Min(lowest, low), Math.Max(highest, high));
                Near(ball[1].D(), (lowest + highest) / 2, 1e-5, 1, what + " middle");
                // The box for the engine is made without looking at every point.
                var (from, to) = IceTile.Range(mesh);
                Assert.True(tile.Lowest + from <= low + 1e-4 && tile.Highest + to >= high - 1e-4, $"{what}: {low}…{high} outside {tile.Lowest + from}…{tile.Highest + to}");
                Assert.True(tile.Highest + to - tile.Lowest - from < high - low + 12, what + ": box far too large");
                SameTriangles(expected, i == 0 && j == 0 ? IceTile.WithHole(mesh) : mesh.Indices, what);
                n += mesh.Points;
            }
        }
        output.WriteLine($"{n} points");
    }

    [Fact]
    public void Ice_LowTilesMatchWeb()
    {
        var k = 0;
        foreach (var web in Web.Value.Items("low"))
        {
            var mesh = IceTile.Low(k++ == 0 ? Tiles.Value.A : Tiles.Value.B);
            foreach (var (name, values) in new[] { ("position", mesh.Positions), ("normal", mesh.Normals), ("uv", mesh.Uvs) }) SameValues(web, name, values, 1e-6, "low");
            SameTriangles(web, mesh.Indices, "low");
        }
    }

    [Fact]
    public void Ice_TilesFollowTheCamera()
    {
        var tiles = new IceTiles();
        var shaped = 0;
        tiles.Shaped += _ => shaped++;
        var step = 0;
        foreach (var web in Web.Value.Items("way"))
        {
            shaped = 0;
            tiles.Update(web.V("cam"), web.GetProperty("sync").GetBoolean());
            Assert.True(web.GetProperty("sync").GetBoolean() || shaped <= 4);
            foreach (var (name, slots) in new[] { ("full", tiles.Full), ("low", tiles.Coarse) })
            {
                var i = 0;
                foreach (var e in web.Items(name))
                {
                    var s = slots[i++];
                    // Before its first tile a slot stands at 1e9.
                    Assert.True((e[0].D(), e[1].D(), e[2].GetInt32(), e[3].GetInt32() == 1) == (s.I, s.J, s.Kind, s.Visible), $"step {step}, {name} {i - 1}: {e}, got {s.I} {s.J} {s.Kind} {s.Visible}");
                }
            }
            step++;
        }
        Assert.Equal(60, step);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++) tiles.Update(new DVec3(0, -8, -i * 0.01));
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void Shaft_MatchesWeb()
    {
        var web = Web.Value.GetProperty("shaft");
        var shaft = new IceShaft(Tiles.Value.Ice);
        Near(web.D("bottom"), shaft.Bottom, 1e-9);
        Near(web.D("top"), IceShaft.Top);
        var mesh = web.GetProperty("mesh");
        SameTriangles(mesh, shaft.Mesh.Indices, "shaft");
        SameValues(mesh, "position", shaft.Mesh.Positions, 2e-6, "shaft");
        SameValues(mesh, "uv", shaft.Mesh.Uvs, 1e-6, "shaft");
        SameValues(mesh, "normal", shaft.Mesh.Normals, 1e-4, "shaft");
    }

    // ---------- Lake bed ----------

    [Fact]
    public void Floor_ChunksMatchWeb()
    {
        var web = Web.Value.GetProperty("floor");
        var chunk = LakeBed.Make(1, -15);
        SameTriangles(web.GetProperty("chunk"), chunk.Mesh.Indices, "chunk");
        SameValues(web.GetProperty("chunk"), "position", chunk.Mesh.Positions, 1e-6, "chunk");
        SameValues(web.GetProperty("chunk"), "normal", chunk.Mesh.Normals, 1e-5, "chunk");
        SameValues(web.GetProperty("chunk"), "uv", chunk.Mesh.Uvs, 1e-6, "chunk");
        Near(web.GetProperty("chunk").GetProperty("ball")[1].D(), (chunk.Low + chunk.High) / 2, 1e-6);

        var bed = new LakeBed();
        foreach (var e in web.Items("seen"))
        {
            bed.Update(e.V("cam"));
            Assert.Equal(e.Items("shown").Select(k => k.GetString()), bed.Chunks.Where(c => c.Visible).Select(c => $"{c.I}/{c.J}"));
            Assert.Equal(e.GetProperty("chunks").GetInt32(), bed.Chunks.Count);
        }
    }

    [Fact]
    public void Floor_ChimneysAndBlocksMatchWeb()
    {
        var web = Web.Value.GetProperty("floor");
        var v = 0;
        foreach (var e in web.Items("spires"))
        {
            var mesh = Chimneys.Shape(v);
            SameTriangles(e, mesh.Indices, $"chimney {v}");
            SameValues(e, "position", mesh.Positions, 2e-6, $"chimney {v}");
            SameValues(e, "uv", mesh.Uvs, 1e-6, $"chimney {v}");
            SameValues(e, "color", mesh.Colors, 1e-5, $"chimney {v}", 4);
            SameValues(e, "normal", mesh.Normals, 1e-3, $"chimney {v}");
            v++;
        }
        var i = 0;
        foreach (var e in web.Items("stands"))
        {
            var s = Spires[i++];
            Near(e.V(), Chimneys.Scale(s), 1e-12);
            Near(e[3].D(), s.Turn);
        }
        using var rocks = Model("rocks_ice");
        var heaps = Chimneys.Blocks();
        i = 0;
        foreach (var e in web.Items("blocks"))
        {
            var heap = heaps[i];
            Near(e.V("at"), heap.At, 1e-12);
            Assert.Equal(Chimneys.BlocksPerHeap, heap.Places.Length);
            var source = rocks.Mesh($"rock_{heap.Rock}_lod1");
            Assert.Equal(e.GetProperty("points").GetInt32(), source.Points);
            var k = 0;
            foreach (var n in (int[])[0, 13, 29])
            {
                var m = e.GetProperty("some")[k++];
                var (at, turn, scale) = heap.Places[n];
                DVec3 Point(DVec3 p) => (p * scale).Rotate(turn) + at;
                Near(new DVec3(m[12].D(), m[13].D(), m[14].D()), at, 1e-6, 1, $"heap {i} block {n}");
                DVec3 x = new(m[0].D(), m[1].D(), m[2].D()), y = new(m[4].D(), m[5].D(), m[6].D()), z = new(m[8].D(), m[9].D(), m[10].D());
                Near(at + x * 0.3 + y * 0.5 - z, Point(new DVec3(0.3, 0.5, -1)), 1e-6, 1, $"heap {i} block {n}");
            }
            var baked = Chimneys.Bake(heap, source);
            Assert.Equal((source.Points * 30, source.Indices.Count * 30), (baked.Points, baked.Indices.Count));
            var (at13, turn13, scale13) = heap.Places[13];
            Near((source.Position(5) * scale13).Rotate(turn13) + at13, baked.Position(13 * source.Points + 5), 1e-5);
            i++;
        }
        Assert.Equal(heaps.Length, i);
    }

    // ---------- Wreck and capsule ----------

    [Fact]
    public void Reef_NestlesToTheIce()
    {
        var ice = Tiles.Value.Ice;
        var wreck = new NereusWreck(ice);
        using var file = Model("nereus_reef");
        foreach (var name in (string[])["nereus_reef", "reef_colony"])
        {
            var mesh = file.Mesh(name);
            Reef.Settle(mesh, ice, wreck);
            var web = Web.Value.GetProperty("reef").GetProperty(name);
            SameValues(web, "position", mesh.Positions, 1e-5, name);
            SameTriangles(web, mesh.Indices, name);
        }
    }

    [Fact]
    public void Capsule_BoomsMatchWeb()
    {
        using var file = Model("capsule");
        SameTriangles(Web.Value.GetProperty("arms"), CapsuleBooms.Pick(file.Mesh("capsule")), "booms");
    }

    [Fact]
    public void Snow_MatchesWeb()
    {
        var i = 0;
        foreach (var web in Web.Value.Items("snow"))
        {
            var cloud = LakeSnow.Clouds(0.7)[i++];
            SameValues(web, "position", cloud.Positions, 1e-6, "snow");
            SameValues(web, "aS", cloud.Sizes, 1e-6, "snow");
        }
        Assert.Equal(2, i);
    }

    // ---------- Animals ----------

    [Fact]
    public void Choir_MatchesWeb()
    {
        var web = Web.Value.GetProperty("choir");
        var choir = new EuropaChoir(170);
        SameTriangles(web, choir.Mesh.Indices, "choir");
        SameValues(web, "position", choir.Mesh["position"], 1e-6, "choir");
        SameValues(web, "aA", choir.A, 1e-6, "choir");
        SameValues(web, "aB", choir.B, 1e-6, "choir");
    }

    [Fact]
    public void Singer_MeshesMatchWeb()
    {
        foreach (var (name, made) in new[] { ("hi", EuropaSinger.Fine()), ("lo", EuropaSinger.Coarse()) })
        {
            var web = Web.Value.GetProperty("singer").GetProperty(name);
            foreach (var part in web.EnumerateObject())
            {
                var mesh = made[part.Name];
                SameTriangles(part.Value, mesh.Indices, $"{name} {part.Name}");
                // The normals of the skin are differences over a thousandth of its length.
                foreach (var a in part.Value.GetProperty("attributes").EnumerateObject()) SameValues(part.Value, a.Name, mesh[a.Name], a.Name == "normal" ? 1e-5 : 2e-6, $"{name} {part.Name}");
            }
            Assert.Equal(web.EnumerateObject().Count(), made.Count);
        }
    }

    [Fact]
    public void Grazers_MatchWeb()
    {
        var web = Web.Value.GetProperty("grazers");
        var ice = Tiles.Value.Ice;
        var y = web.D("y");
        var flock = new EuropaGrazers(14, 21, 3.9, 0.7, 1.5, (x, z) => ice.HeightAt(Graze.X + x, Graze.Z + z) - y + 0.02);
        Same(web.GetProperty("start"), "start");
        var context = new CreatureContext();
        var next = 0;
        foreach (var row in web.Items("rows"))
        {
            for (; next <= row.GetProperty("i").GetInt32(); next++)
            {
                double time = next * 0.1, k = next / 1500.0;
                (context.Time, context.Pulse, context.BeatPhase) = (time, Rhythm.Pulse(time), Rhythm.BeatPhase(time));
                context.PlayerPos = new DVec3(9 * (1 - k), -3 + 1.5 * k, 7 * (1 - k));
                flock.Update(0.1, context);
            }
            Same(row.GetProperty("state"), $"step {next}");
            foreach (var (name, shown) in new[] { ("hi", flock.Near), ("gut", flock.NearGuts), ("lo", flock.Far), ("gutLo", flock.FarGuts) })
            {
                var expected = row.Items(name).ToArray();
                Assert.True(expected.Length == shown.Count, $"step {next} {name}: {shown.Count} of {expected.Length}");
                for (var i = 0; i < expected.Length; i++)
                    for (var c = 0; c < 20; c++) Near(expected[i][c].D(), shown.Values[i * EuropaGrazers.Stride + c], 1e-5, 1, $"step {next} {name} {i}.{c}");
            }
        }
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 50; i++) flock.Update(0.1, context);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);

        void Same(JsonElement state, string what)
        {
            var i = 0;
            foreach (var e in state.EnumerateArray())
            {
                var a = flock.Flock[i];
                double[] got = [a.X, a.Z, a.Heading, a.TargetX, a.TargetZ, a.Size, a.Seed, a.Gait, a.Act, a.Curl, a.Rest];
                for (var c = 0; c < got.Length; c++) Near(e[c].D(), got[c], 1e-6, 1, $"{what}, animal {i}.{c}");
                i++;
            }
            Assert.Equal(flock.Flock.Length, i);
        }
    }

    // ---------- Screens of the cabin ----------

    [Theory]
    [InlineData("de")]
    [InlineData("en")]
    public void Cabin_ScreensMatchWeb(string language)
    {
        Loc.Lang = Loc.Parse(language, Lang.De);
        var web = Web.Value.GetProperty(language == "de" ? "screensDe" : "screensEn");
        var canvas = new ListeningCanvas();
        var pages = new CapsulePages(canvas);
        int texts = 0, shapes = 0, n = 0;
        foreach (var p in Web.Value.Items("panels"))
        {
            DVec3? target = p.GetProperty("target") is { ValueKind: JsonValueKind.Array } t ? t.V() : null;
            var panel = new DivePanel(p.D("depth"), p.D("x"), p.D("z"), p.D("yaw"), p.D("v"), p.D("ceil"), p.D("floor"), p.GetProperty("lamp").GetBoolean(), p.D("ping"), target);
            var echoes = p.Items("echoes").Select(e => new DiveEcho { X = e.D("x"), Z = e.D("z"), Strength = e.D("k") }).ToArray();
            for (var i = 0; i < CapsulePages.Count; i++)
            {
                var page = web[n][i];
                var where = $"{language}, state {n}, screen {i}";
                canvas.Begin();
                pages.Draw(i, panel, echoes);
                texts += DisplayTests.SameTexts(page.GetProperty("texts"), canvas, where);
                Assert.All(canvas.Texts, w => Assert.True(w.Left >= 0 && w.Right <= CapsulePages.Width, $"{where}: \"{w.Text}\" ends at {w.Right}"));
                if (!page.TryGetProperty("strokes", out var strokes)) continue;
                shapes += DisplayTests.SameShapes([.. strokes.EnumerateArray()], canvas.Strokes, 4, where + ", lines");
                shapes += DisplayTests.SameShapes([.. page.Items("fills")], canvas.Fills, 1, where + ", areas");
            }
            n++;
        }
        output.WriteLine($"{texts} texts and {shapes} shapes");
        Assert.True(n == 4 && texts > 60);
    }
}
