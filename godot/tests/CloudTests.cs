using System.IO.Compression;
using System.Text.Json;
using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Tests;

/// <summary>Clouds as a volume against src/render/clouds.ts (godot/goldens/clouds.json.gz).</summary>
public class CloudTests
{
    internal static readonly JsonElement Data = Golden.Load("clouds");
    /// <summary>The tests cannot read WebP: both sides make these pictures from the same random numbers.</summary>
    private static readonly Lazy<CloudTiles> Tiles = new(() => new CloudTiles(Tile(1), 1024, 3, Tile(2), 1024, 3, Noise()));

    /// <summary>Random numbers on a grid with straight lines in between, whole numbers only (tile in tools/goldens/clouds.ts).</summary>
    private static byte[] Tile(uint seed)
    {
        const int n = 1024, cells = 32, k = n / cells;
        var random = new Rng(seed);
        var grid = new byte[cells * cells * 3];
        for (var i = 0; i < grid.Length; i++) grid[i] = (byte)(random.Next() * 256);
        var data = new byte[n * n * 3];
        for (var y = 0; y < n; y++)
        {
            for (var x = 0; x < n; x++)
            {
                for (var c = 0; c < 3; c++)
                {
                    int i = x / k, j = y / k, fx = x % k, fy = y % k;
                    var sum = At(i, j) * (k - fx) * (k - fy) + At(i + 1, j) * fx * (k - fy) + At(i, j + 1) * (k - fx) * fy + At(i + 1, j + 1) * fx * fy;
                    data[(y * n + x) * 3 + c] = (byte)(sum / (k * k));

                    int At(int p, int q) => grid[(q % cells * cells + p % cells) * 3 + c];
                }
            }
        }
        return data;
    }

    private static byte[] Noise()
    {
        using var zipped = new GZipStream(File.OpenRead(Path.Combine(Golden.Root, "public", "assets", "gas", "noise128.bin.gz")), CompressionMode.Decompress);
        using var raw = new MemoryStream();
        zipped.CopyTo(raw);
        return raw.ToArray();
    }

    private sealed class Globe(string id) : IGasView
    {
        public string Id => id;
        public GasLook Look => GasLooks.Get(id);
        public double Height => 0;
        public bool HideGlobe { get; set; }
        public bool HasMap { get; set; } = true;
        public double RingDepth(double r) => 0;
    }

    private sealed class Gas : IGas
    {
        private readonly Dictionary<string, Globe> _views = GasLooks.All.ToDictionary(l => l.Id, l => new Globe(l.Id));
        public string Name => "gas";
        public IGasView? View(string id) => _views.GetValueOrDefault(id);
    }

    internal sealed class Game
    {
        public readonly GameCore G = new(new MemoryStorage(), 12345);
        public readonly Clouds Clouds;
        public readonly List<LightningEvent> Lightning = [];
        public double Seconds;

        public Game(string body)
        {
            G.Warn = (what, e) => throw new InvalidOperationException(what, e);
            G.SetRef(body);
            G.SetMode("flight");
            G.Add(new Gas());
            Clouds = G.Add(new Clouds(G, () => GameTask.FromResult(Tiles.Value), () => Seconds));
            G.Events.On<LightningEvent>("lightning", Lightning.Add);
        }

        /// <summary>The pictures are there from the beginning, as in the recordings.</summary>
        public Game WithTiles()
        {
            Clouds.Field.Tiles = Tiles.Value;
            return this;
        }

        public IGasView? Globe => G.Get<IGas>("gas")!.View(G.World.Ref.Id);

        /// <summary>light() of the exporter.</summary>
        public void Light(in DVec3 sun, double strength)
        {
            var l = G.Light;
            l.SunDir = sun;
            l.SunRaw = new DVec3(strength, strength * 0.985, strength * 0.955);
            l.Sun = new DVec3(l.SunRaw.X * 0.8, l.SunRaw.Y * 0.75, l.SunRaw.Z * 0.6);
            l.AmbientSky = new DVec3(strength * 0.02, strength * 0.03, strength * 0.04);
            l.AmbientGround = new DVec3(strength * 0.05, strength * 0.04, strength * 0.03);
        }

        public void Look(in DVec3 p, in DQuat turn)
        {
            G.World.Camera = p;
            G.View.Pos = p;
            G.View.Quat = turn;
        }
    }

    [Fact]
    public void Looks_MatchWeb()
    {
        var expected = Data.GetProperty("looks");
        Assert.Equal(expected.EnumerateObject().Count(), CloudLooks.All.Length);
        foreach (var look in CloudLooks.All)
        {
            var row = expected.GetProperty(look.Id);
            var numbers = new (string, double)[]
            {
                ("floor", look.Floor), ("base", look.Base), ("top", look.Top), ("h0", look.H0), ("h1", look.H1), ("tower", look.Tower), ("ext", look.Ext),
                ("soft", look.Soft), ("d1", look.D1), ("d2", look.D2), ("p1", look.P1), ("p2", look.P2), ("pc", look.Pc), ("far", look.Far), ("in0", look.In0),
                ("in1", look.In1), ("haze", look.Haze), ("cir", look.Cir), ("cirH", look.CirH), ("cover", look.Cover), ("rel", look.Rel), ("anv", look.Anv),
            };
            foreach (var (name, value) in numbers) Assert.Equal(row.D(name), value);
            foreach (var (name, value) in new[] { ("hi", look.Hi), ("lo", look.Lo), ("deep", look.Deep), ("air", look.Air) })
                Assert.Equal(row.Items(name).Select(x => x.D()), value);
            var layers = row.Items("layers").ToArray();
            Assert.Equal(layers.Select(l => (l.S("name"), l.D("from"), l.D("to"))), look.Layers.Select(l => (l.Name, l.From, l.To)));
            Assert.Equal(layers[0].S("name"), CloudLooks.LayerAt(look.Id, layers[0].D("from")));
        }
    }

    [Fact]
    public void Density_MatchesWeb()
    {
        var field = new CloudField { Tiles = Tiles.Value };
        var partly = 0;
        var points = Data.Items("density").ToArray();
        Assert.Equal(500, points.Length);
        foreach (var row in points)
        {
            field.Seconds = row.D("time");
            field.Wind = row.D("wind");
            field.ClearingR = row.D("r");
            field.ClearingPos = row.V("at");
            var d = field.Density(row.V("p"), Bodies.Get(row.S("id")));
            Golden.Near(row.D("d"), d, 1e-7, what: $"{row.S("id")} at {row.D("h"):0} m");
            if (d is > 0 and < 1) partly++;
        }
        Assert.True(partly > 200, $"{partly} points inside a soft edge");
    }

    [Fact]
    public void Streaks_MatchWeb()
    {
        var field = new CloudField { Tiles = Tiles.Value };
        IVenusStreaks streaks = field.Streaks;
        foreach (var row in Data.Items("streaks"))
        {
            var p = row.V("p");
            var near = row.Items("near").Select(x => x.V()).ToArray();
            var found = field.Streaks.Nearest(p, 3);
            Assert.Equal(near.Length, found.Count);
            for (var i = 0; i < near.Length; i++) Golden.Near(near[i], found[i], 1e-12, what: "nearest");
            Assert.Equal(found[0], streaks.Nearest(p));
            Golden.Near(row.V("along"), streaks.Along(near[0], row.D("metres")), 1e-12, what: "along");
            DVec3[] places = [p, near[0], row.V("beside"), row.V("along")];
            var strength = row.Items("strength").Select(x => x.D()).ToArray();
            for (var i = 0; i < places.Length; i++) Golden.Near(strength[i], streaks.Strength(places[i]), 1e-9, what: "strength");
            Assert.True(strength[1] > 0.9, "a target lies in the middle of a streak");
        }
    }

    /// <summary>Where the volume begins, light inside, brightness, particles, and every number the shaders get.</summary>
    [Fact]
    public void Late_MatchesWeb()
    {
        var drawn = 0;
        foreach (var run in Data.Items("late"))
        {
            var id = run.S("id");
            var game = new Game(id).WithTiles();
            var (g, clouds) = (game.G, game.Clouds);
            var quality = run.S("quality");
            g.Settings.Quality = quality;
            g.SetMode(run.S("mode"));
            g.View.Fov = run.D("fov");
            var numbers = new CloudNumbers(g, clouds);
            if (id == "jupiter")
            {
                clouds.Field.ClearingR = 9000;
                clouds.Field.ClearingPos = MathX.LatLonToDir(12, 40) * (Bodies.Get("jupiter").R + 4e3);
            }
            var i = 0;
            foreach (var row in run.Items("rows"))
            {
                var what = $"{id} {quality} {run.S("mode")} {i++}: ";
                game.Look(row.V("p"), row.Q("quat"));
                game.Seconds = row.D("time");
                game.Light(row.V("sunDir"), 0.4);
                clouds.Late(row.D("dt"));
                CompareState(row, game, what);
                if (!clouds.Enabled) continue;
                drawn++;
                var size = row.Items("size").Select(x => x.GetInt32()).ToArray();
                var divisor = CloudNumbers.Divisor(quality);
                var march = CloudNumbers.Size(1280, 720, divisor);
                var sum = CloudNumbers.Size(1280, 720, divisor / 2.0);
                Assert.Equal((size[0], size[1], size[2], size[3]), (march.W, march.H, sum.W, sum.H));
                numbers.Update(16 / 9.0, march, sum.H, id == "jupiter" ? 8192 : 2048, game.Seconds);
                Assert.Equal(row.D("warmth"), numbers.Warmth);
                var passes = row.Items("passes").ToArray();
                CompareMarch(passes[0], numbers, what);
                CompareRest(passes, numbers, what);
            }
            if (run.GetProperty("defines").GetArrayLength() == 0) continue;
            var defines = run.GetProperty("defines")[0];
            Assert.Equal((defines.D("STEPS"), defines.D("LSTEPS")), CloudNumbers.Steps(id, quality));
        }
        Assert.True(drawn > 90, $"{drawn} pictures");
    }

    private static void CompareState(JsonElement row, Game game, string what)
    {
        var (g, clouds) = (game.G, game.Clouds);
        Golden.Near(row.D("bias"), g.Pipeline.ExposureBias, 1e-12, what: what + "bias");
        Assert.Equal(row.GetProperty("id").GetString(), clouds.Id);
        Assert.Equal(row.GetProperty("enabled").GetBoolean(), clouds.Enabled);
        Golden.Near(row.D("fade"), clouds.Fade, 1e-9, what: what + "fade");
        Golden.Near(row.D("here"), clouds.Here, 1e-7, what: what + "here");
        Golden.Near(row.D("visibility"), clouds.Visibility, 1e-6, what: what + "visibility");
        Golden.Near(row.D("streakHere"), clouds.StreakHere, 1e-9, what: what + "streak");
        Golden.Near(row.D("wind"), clouds.Field.Wind, 1e-12, what: what + "wind");
        var light = row.Items("light").ToArray();
        Golden.Near(light[0].V(), g.Light.Sun, 1e-7, what: what + "sunlight");
        Golden.Near(light[1].V(), g.Light.AmbientSky, 1e-7, what: what + "light from above");
        Golden.Near(light[2].V(), g.Light.AmbientGround, 1e-7, what: what + "light from below");
        if (row.GetProperty("hide").ValueKind != JsonValueKind.Null) Assert.Equal(row.GetProperty("hide").GetBoolean(), game.Globe!.HideGlobe);
        if (clouds.Enabled)
        {
            Golden.Near(row.V("sun"), clouds.Sun, 1e-9, what: what + "sun");
            Golden.Near(row.V("sky"), clouds.Sky, 1e-9, what: what + "sky");
            Golden.Near(row.V("up"), clouds.Up, 1e-12, what: what + "up");
            Golden.Near(row.V("east"), clouds.East, 1e-12, what: what + "east");
            Golden.Near(row.V("north"), clouds.North, 1e-12, what: what + "north");
        }
        var flurry = row.GetProperty("flurry");
        Assert.Equal(flurry.ValueKind != JsonValueKind.Null, clouds.Flurry.Visible);
        if (!clouds.Flurry.Visible) return;
        Golden.Near(flurry.V("uOff"), clouds.Flurry.Offset, 1e-6, what: what + "uOff");
        Golden.Near(flurry.V("uVel"), clouds.Flurry.Streak, 1e-6, what: what + "uVel");
        Golden.Near(flurry.D("uK"), clouds.Flurry.Light, 1e-6, what: what + "uK");
        Golden.Near(flurry.V("uCol"), clouds.Flurry.Colour, 1e-12, what: what + "uCol");
    }

    /// <summary>One uniform against part of a row of the buffer, which holds single precision.</summary>
    private static void Same(JsonElement pass, string uniform, CloudNumbers numbers, CloudNumbers.Row row, int first, string what)
    {
        var expected = pass.GetProperty(uniform);
        var actual = numbers.Rows[(int)row];
        if (expected.ValueKind == JsonValueKind.Number)
        {
            Golden.Near(expected.D(), actual[first], 1e-6, 1e-12, what + uniform);
            return;
        }
        var values = expected.EnumerateArray().Select(x => x.D()).ToArray();
        // Zero next to large numbers is only as exact as those.
        var scale = values.Max(Math.Abs);
        for (var i = 0; i < values.Length; i++) Golden.Near(values[i], actual[first + i], 1e-6, Math.Max(scale, 1e-12), $"{what}{uniform}[{i}]");
    }

    private static void CompareMarch(JsonElement pass, CloudNumbers n, string what)
    {
        (string, CloudNumbers.Row, int)[] all =
        [
            ("uH", CloudNumbers.Row.H, 0), ("uH2", CloudNumbers.Row.H2, 0), ("uD", CloudNumbers.Row.D, 0), ("uK3", CloudNumbers.Row.K3, 0),
            ("uC1", CloudNumbers.Row.C1, 0), ("uH0", CloudNumbers.Row.C1, 3), ("uC2", CloudNumbers.Row.C2, 0), ("uRl", CloudNumbers.Row.C2, 3),
            ("uUv0", CloudNumbers.Row.Uv, 0), ("uSh", CloudNumbers.Row.Uv, 2), ("uJ", CloudNumbers.Row.J, 0), ("uLodK", CloudNumbers.Row.LodK, 0),
            ("uUp", CloudNumbers.Row.Up, 0), ("uFar", CloudNumbers.Row.Up, 3), ("uE1", CloudNumbers.Row.East, 0), ("uFade", CloudNumbers.Row.East, 3),
            ("uN1", CloudNumbers.Row.North, 0), ("uFrame", CloudNumbers.Row.North, 3), ("uSunC", CloudNumbers.Row.Sun, 0), ("uCir", CloudNumbers.Row.Sun, 3),
            ("uSky", CloudNumbers.Row.Sky, 0), ("uCirH", CloudNumbers.Row.Sky, 3), ("uHi", CloudNumbers.Row.Hi, 0), ("uAnv", CloudNumbers.Row.Hi, 3),
            ("uLo", CloudNumbers.Row.Lo, 0), ("uGS", CloudNumbers.Row.Lo, 3), ("uDeep", CloudNumbers.Row.Deep, 0), ("uMapL", CloudNumbers.Row.Deep, 3),
            ("uAir", CloudNumbers.Row.Air, 0), ("uPix", CloudNumbers.Row.Air, 3), ("uRay", CloudNumbers.Row.Rayleigh, 0), ("uShear", CloudNumbers.Row.Rayleigh, 3),
            ("uMie", CloudNumbers.Row.Mie, 0), ("uJets", CloudNumbers.Row.Mie, 3), ("uMieA", CloudNumbers.Row.MieAbs, 0), ("uT", CloudNumbers.Row.MieAbs, 3),
            ("uHaze", CloudNumbers.Row.Haze, 0), ("uTN", CloudNumbers.Row.TileN, 0), ("uTA", CloudNumbers.Row.TileA, 0), ("uAmp", CloudNumbers.Row.Amp, 0),
            ("uGLo", CloudNumbers.Row.GasLo, 0), ("uGHi", CloudNumbers.Row.GasHi, 0), ("uGT", CloudNumbers.Row.GasGain, 0), ("uEN", CloudNumbers.Row.Streak, 0),
            ("uJit", CloudNumbers.Row.Jitter, 0), ("uRes", CloudNumbers.Row.Jitter, 2), ("uClr", CloudNumbers.Row.Clearing, 0),
        ];
        foreach (var (uniform, row, first) in all) Same(pass, uniform, n, row, first, what);
        var flashes = pass.GetProperty("uFl");
        for (var i = 0; i < 4; i++)
        {
            Golden.Near(flashes[0][i].D(), n.Rows[(int)CloudNumbers.Row.Flash0][i], 1e-6, what: what + "uFl 0");
            Golden.Near(flashes[1][i].D(), n.Rows[(int)CloudNumbers.Row.Flash1][i], 1e-6, what: what + "uFl 1");
        }
    }

    private static void CompareRest(JsonElement[] passes, CloudNumbers n, string what)
    {
        var (resolve, composite, over) = (passes[1], passes[2], passes[3]);
        Golden.Near(resolve.D("uBlend"), n.Blend, 1e-12, what: what + "uBlend");
        if (n.Blend < 1)
        {
            // Of a matrix stored column by column only the rows for x, y and w are needed.
            var m = resolve.Items("uPrev").Select(x => x.D()).ToArray();
            foreach (var (row, at) in new[] { (CloudNumbers.Row.PrevX, 0), (CloudNumbers.Row.PrevY, 1), (CloudNumbers.Row.PrevW, 3) })
                for (var i = 0; i < 3; i++) Golden.Near(m[i * 4 + at], n.Rows[(int)row][i], 1e-6, what: what + "uPrev");
            Same(resolve, "uDelta", n, CloudNumbers.Row.Delta, 0, what);
        }
        Same(composite, "uSig", n, CloudNumbers.Row.Haze2, 0, what);
        Same(composite, "uObj", n, CloudNumbers.Row.Haze2, 1, what);
        // Jupiter's lower haze in front of the animals is taken inside drawOverlay, which the recording replaces.
        Golden.Near(n.OverlayHaze, n.Rows[(int)CloudNumbers.Row.Haze2].Z, 1e-6, 1e-12, what + "haze of overlays");
        Assert.True(n.OverlayHaze <= over.D("uSig") * (1 + 1e-6));
        Same(over, "uFarZ", n, CloudNumbers.Row.Haze2, 3, what);
    }

    [Fact]
    public void Lightning_MatchesWeb()
    {
        // The recording goes on with the same random numbers from run to run.
        var random = new Rng(12345);
        foreach (var run in Data.Items("storm"))
        {
            var game = new Game(run.S("id")).WithTiles();
            game.G.Rng = random;
            game.Clouds.Storm = run.D("storm");
            game.Look(run.V("p"), run.Q("quat"));
            game.Seconds = 50;
            var rows = run.Items("rows").ToArray();
            for (var i = 0; i < 900; i++)
            {
                game.Light(run.V("sunDir"), 0.4);
                game.Clouds.Late(0.05);
                if (i % 9 != 0) continue;
                for (var k = 0; k < 2; k++)
                {
                    var e = rows[i / 9][k].EnumerateArray().Select(x => x.D()).ToArray();
                    var f = game.Clouds.Flashes[k];
                    var what = $"{run.S("id")} {i} flash {k} ";
                    Golden.Near(e[0], f.W, 1e-9, what: what + "strength");
                    Golden.Near(e[1], f.T, 1e-9, what: what + "time");
                    Golden.Near(e[2], f.Amp, 1e-9, what: what + "peak");
                    Golden.Near(e[3], f.Seed, 1e-12, what: what + "seed");
                    Golden.Near(new DVec3(e[4], e[5], e[6]), f.Pos, 1e-12, what: what + "place");
                }
            }
            var events = run.Items("events").Select(e => e.GetProperty("data")).ToArray();
            Assert.True(events.Length >= 3);
            Assert.Equal(events.Length, game.Lightning.Count);
            for (var i = 0; i < events.Length; i++)
            {
                Golden.Near(events[i].D("distance"), game.Lightning[i].Distance, 1e-8, what: "distance");
                Golden.Near(events[i].D("power"), game.Lightning[i].Power, 1e-12, what: "power");
            }
        }
    }

    [Fact]
    public void Clouds_LoadOnTheWayDown_AndWaitForTheMap()
    {
        var game = new Game("jupiter");
        var (g, clouds) = (game.G, game.Clouds);
        var dir = MathX.LatLonToDir(3, 5);
        game.Look(dir * (Bodies.Get("jupiter").R + 4e6), DQuat.Identity);
        clouds.Late(0.02);
        g.Tasks.Run();
        Assert.Null(clouds.Field.Tiles);
        game.Look(dir * (Bodies.Get("jupiter").R + 2e6), DQuat.Identity);
        clouds.Late(0.02);
        g.Tasks.Run();
        Assert.NotNull(clouds.Field.Tiles);
        Assert.False(clouds.Enabled);
        ((Globe)game.Globe!).HasMap = false;
        game.Look(dir * (Bodies.Get("jupiter").R + 2e4), DQuat.Identity);
        clouds.Late(0.02);
        Assert.False(clouds.Enabled);
        ((Globe)game.Globe!).HasMap = true;
        clouds.Late(0.02);
        Assert.True(clouds.Enabled);
        Assert.Equal("jupiter", clouds.Id);
        Assert.True(clouds.Fresh);
    }

    [Fact]
    public void Clouds_AllocateNothingPerFrame()
    {
        var game = new Game("jupiter").WithTiles();
        var numbers = new CloudNumbers(game.G, game.Clouds);
        game.Look(MathX.LatLonToDir(3, 5) * (Bodies.Get("jupiter").R + 2e4), DQuat.Identity);
        game.Light(DVec3.UnitX, 0.4);
        for (var i = 0; i < 20; i++) Frame();
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 50; i++) Frame();
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);

        void Frame()
        {
            game.Clouds.Late(0.001);
            numbers.Update(1.7, (320, 180), 360, 8192, 1);
        }
    }
}
