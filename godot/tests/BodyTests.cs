using System.Runtime.InteropServices;
using System.Text.Json;
using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using static Echolot.Tests.Golden;

namespace Echolot.Tests;

/// <summary>What the views of gas worlds, rings and auroras compute on the processor, against src/render (bodies.json).</summary>
public class BodyTests
{
    private static readonly JsonElement Data = Load("bodies");

    private static void Same(JsonElement expected, IReadOnlyList<double> actual, string what)
    {
        Assert.Equal(expected.GetArrayLength(), actual.Count);
        for (var i = 0; i < actual.Count; i++) Near(expected[i].D(), actual[i], what: $"{what}[{i}]");
    }

    // ---- Gas ----

    [Fact]
    public void GasLooks_MatchWeb()
    {
        var looks = Data.GetProperty("looks").EnumerateObject().ToArray();
        Assert.Equal(looks.Select(l => l.Name), GasLooks.All.Select(l => l.Id));
        foreach (var (e, look) in looks.Select(l => l.Value).Zip(GasLooks.All))
        {
            Same(e.GetProperty("n"), look.N, look.Id + ".n");
            Same(e.GetProperty("a"), look.A, look.Id + ".a");
            Same(e.GetProperty("amp"), look.Amp, look.Id + ".amp");
            Same(e.GetProperty("lo"), look.Lo, look.Id + ".lo");
            Same(e.GetProperty("hi"), look.Hi, look.Id + ".hi");
            Same(e.GetProperty("gain"), look.Gain, look.Id + ".gain");
            Assert.Equal(e.D("shear"), look.Shear);
            Assert.Equal(e.D("minK"), look.MinK);
            Assert.Equal(e.D("relief"), look.Relief);
            Assert.Equal(e.D("jets"), look.Jets);
            Assert.Equal(e.D("sat"), look.Saturation);
            Assert.Equal(e.D("night"), look.Night);
            Assert.Equal(Data.GetProperty("deck").TryGetProperty(look.Id, out var deck) ? deck.D() : 0, look.Deck);
        }
    }

    /// <summary>The same place of the same tile in the globe and in the volume, or the clouds would jump during the descent.</summary>
    [Fact]
    public void GasField_MatchesWeb()
    {
        var rows = Data.Items("field").ToArray();
        Assert.Equal(60, rows.Length);
        foreach (var e in rows)
        {
            var look = GasLooks.Get(e.S("id"));
            double u = e.D("u"), v = e.D("v"), bright = e.D("brightness") * 2, drift = GasField.Drift(e.D("time"));
            var shift = GasField.Shift(look, v, bright);
            Near(e.GetProperty("shift")[0].D(), shift.X, what: "shift x");
            Near(e.GetProperty("shift")[1].D(), shift.Y, what: "shift y");
            foreach (var i in (int[])[1, 2])
            {
                var q = GasField.Tile(look, i, u, v, bright, drift);
                Near(e.GetProperty("q" + i)[0].D(), q.X, what: $"q{i} x");
                Near(e.GetProperty("q" + i)[1].D(), q.Y, what: $"q{i} y");
            }
        }
    }

    /// <summary>What a view hands to its shader: share of the volume, thin air above the clouds, light of the rings, shadows of the moons.</summary>
    [Fact]
    public void GasViews_MatchWeb()
    {
        var shadows = 0;
        Span<DVec3> at = stackalloc DVec3[GasField.MaxMoons];
        foreach (var e in Data.Items("views"))
        {
            var look = GasLooks.Get(e.S("id"));
            var world = new WorldModel { Jd = WorldModel.JdStart + e.D("days") };
            world.SetRef(look.Id);
            world.Camera = e.V("camera");
            world.Update(0);
            var body = world.Ref;
            var air = body.Atmo!;
            var h = e.D("h");
            var volume = GasField.VolumeShare(air.HR, h);
            Assert.Equal(e.GetProperty("visible").GetBoolean(), h >= 1);
            Near(e.D("strength"), GasField.AirStrength(look, volume), what: look.Id + " strength");
            Near(e.D("uAir"), GasField.ThinAir(look, volume), what: look.Id + " uAir");
            for (var i = 0; i < 3; i++) Near(e.GetProperty("uRayT")[i].D(), air.Rayleigh[i] * air.HR, what: "uRayT");
            Near(e.D("uNight"), GasField.NightLight(look, e.D("gain")), scale: 1e-9, what: "uNight");
            Near(e.D("uT"), GasField.Drift(e.D("time")), what: "uT");
            var moons = GasField.MoonsOf(look.Id);
            GasField.PlaceMoons(world, look.Id, moons, at);
            for (var i = 0; i < GasField.MaxMoons; i++)
            {
                var m = e.GetProperty("moons")[i];
                // Places without a moon hold a ball of 1 m there, which no pixel shows; here their radius is 0.
                Assert.Equal(m[3].D(), i < moons.Count ? moons[i].R : 1);
                if (i >= moons.Count) continue;
                Near(m.V(), at[i], 1e-9, what: moons[i].Id);
                shadows++;
            }
        }
        Assert.Equal(6 * (4 + 4 + 4 + 1), shadows);   // Jupiter, Saturn, Uranus, Neptune
    }

    // ---- Rings ----

    private static RingProfile Profile(string id)
    {
        if (id != "saturn") return RingProfile.Of(id)!;
        var tau = MemoryMarshal.Cast<byte, float>(File.ReadAllBytes(PathOf("game", "assets", "bodies", "saturn", "rings_tau.f32.bin"))).ToArray();
        return RingProfile.Saturn(tau, Png.Rgba(PathOf("game", "assets", "bodies", "saturn", "rings.png")));
    }

    [Fact]
    public void RingProfiles_MatchWeb()
    {
        foreach (var e in Data.Items("rings"))
        {
            var id = e.S("id");
            var p = Profile(id);
            Assert.Equal((e.D("r0"), e.D("r1"), e.D("n")), (p.R0, p.R1, p.N));
            var level = p.Level(0);
            var different = 0;
            foreach (var row in e.Items("samples"))
            {
                var i = row[0].GetInt32();
                for (var c = 0; c < 4; c++)
                {
                    var off = Math.Abs(row[c + 1].GetInt32() - level[i * 4 + c]);
                    Assert.True(off <= 1, $"{id} {i}/{c}: {row[c + 1]} and {level[i * 4 + c]}");
                    different += off;
                }
            }
            // The last bit of pow and exp may differ between the languages.
            Assert.True(different <= 3, $"{id}: {different} values differ in their last bit");
            double total = 0;
            for (var i = 0; i < p.N; i++) total += p.Depth(i);
            Near(e.D("total"), total, 1e-6, 1e-9, id);
            foreach (var row in e.Items("depth")) Near(row[1].D(), p.TauAt(row[0].D()), 1e-3, 1e-7, $"{id} at {row[0]}");
        }
    }

    [Fact]
    public void RingProfile_IsThickInTheBRing()
    {
        var saturn = Profile("saturn");
        Assert.InRange(saturn.TauAt(105e6), 0.8, 10);   // B ring
        Assert.InRange(saturn.TauAt(119.5e6), 0, 0.3);   // Cassini division
        Assert.Equal(0, saturn.TauAt(60e6));
        Assert.Equal(0, saturn.TauAt(141e6));
        Assert.Null(RingProfile.Of("venus"));
    }

    [Fact]
    public void RingProfile_LevelsHalveTheMean()
    {
        var p = Profile("saturn");
        Assert.Equal(13, p.Levels);
        for (var l = 0; l + 1 < p.Levels; l++) Assert.Equal(p.Level(l).Length, 2 * p.Level(l + 1).Length);
        double mean = 0;
        for (var i = 0; i < p.N; i++) mean += p.Depth(i) / p.N;
        Near(mean, (double)BitConverter.UInt16BitsToHalf(p.Level(12)[3]), 2e-2, what: "mean depth");
        Assert.Equal(Enumerable.Range(0, p.Levels).Sum(l => p.Level(l).Length) * 2, p.Bytes().Length);
    }

    // ---- Meshes ----

    private static void SameMesh(JsonElement expected, string attribute, float[] values, int[] indices, params int[] parts)
    {
        var e = expected.GetProperty("attributes").GetProperty(attribute);
        int size = e.GetProperty("size").GetInt32(), stride = values.Length / e.GetProperty("count").GetInt32();
        Assert.Equal(0, values.Length % stride);
        Assert.Equal(e.GetProperty("count").GetInt32(), values.Length / stride);
        double sum = 0;
        for (var i = 0; i < values.Length; i += stride) foreach (var c in parts) sum += Math.Abs(values[i + c]);
        Near(e.D("sum"), sum, 1e-6, what: attribute + " sum");
        foreach (var row in e.Items("samples"))
            for (var c = 0; c < parts.Length; c++) Near(row[c + 1].D(), values[row[0].GetInt32() * stride + parts[c]], 1e-6, what: $"{attribute} {row[0]}/{c}");
        Assert.True(size >= parts.Length);
        Assert.Equal(expected.GetProperty("indices").GetInt32(), indices.Length);
        var hash = 0x811c9dc5u;
        foreach (var b in MemoryMarshal.AsBytes(indices.AsSpan())) hash = unchecked((hash ^ b) * 0x01000193);
        Assert.Equal(expected.GetProperty("indexHash").GetUInt32(), hash);
    }

    [Fact]
    public void RingMesh_MatchesWeb()
    {
        var (points, indices) = BodyMeshes.Ring();
        SameMesh(Data.GetProperty("ringMesh"), "position", points, indices, 0, 1, 2);
    }

    [Fact]
    public void GlobeMesh_MatchesWeb()
    {
        var (points, indices) = BodyMeshes.Globe();
        SameMesh(Data.GetProperty("globeMesh"), "position", points, indices, 0, 1, 2);
        var (coarse, few) = BodyMeshes.Globe(4);
        Assert.Equal((25 * 129 * 3, 24 * 128 * 6), (coarse.Length, few.Length));
    }

    [Fact]
    public void AuroraMesh_MatchesWeb()
    {
        var (points, indices) = BodyMeshes.Aurora();
        SameMesh(Data.GetProperty("aurora").GetProperty("mesh"), "position", points, indices, 0, 1);
        // Here the band is the third number of a point, there an attribute of its own.
        SameMesh(Data.GetProperty("aurora").GetProperty("mesh"), "aBand", points, indices, 2);
    }

    // ---- Aurora ----

    [Fact]
    public void AuroraOvals_MatchWeb()
    {
        var e = Data.GetProperty("aurora");
        foreach (var (row, oval) in e.Items("poles").Zip(AuroraOval.Both))
        {
            Near(row.V("pole"), oval.Pole, what: "pole");
            Near(row.V("p1"), oval.Side, what: "side");
            Near(row.V("p2"), oval.Other, what: "other");
        }
        foreach (var row in e.Items("seen"))
        {
            var camera = row.V("camera");
            Assert.Equal(row.GetProperty("north").GetBoolean(), AuroraOval.Both[0].Visible(camera, camera.Length));
            Assert.Equal(row.GetProperty("south").GetBoolean(), AuroraOval.Both[1].Visible(camera, camera.Length));
        }
        Near(e.D("k"), AuroraOval.Brightness(e.D("sun")), what: "brightness");
    }

    // ---- Distant globe and terrain ----

    /// <summary>
    /// Where the terrain takes over from the distant ball, the tone near the ground has not begun yet (the look from a height
    /// ends at 1.4 radii, TileTree.Aerial); the engine check GlobeMeetsTerrain compares the colours themselves.
    /// </summary>
    [Fact]
    public void TerrainTakesOver_BeforeAnyTone()
    {
        foreach (var body in Bodies.All.Where(b => b.Landable && b.Style is not null))
        {
            var g = new GameCore(new MemoryStorage(), 1);
            g.World.SetRef(body.Id);
            g.SurfaceId = body.Id;
            g.World.Camera = DVec3.UnitX * (body.R * SurfaceRules.Reach * 0.999);
            Assert.True(SurfaceRules.IsNear(g));
            SurfaceRules.ApplyTone(g, Looks.Get(body.Style));
            Assert.Equal((1.0, 1.09, 0.0), (g.Pipeline.SceneGain, g.Pipeline.Contrast, g.Pipeline.KeepGrain));
        }
    }

    /// <summary>
    /// Both parts of the change from thin air in the shader of the globe to the stage of the air add up to one at every height,
    /// and nothing moves faster than a tenth per 30 scale heights.
    /// </summary>
    [Fact]
    public void GasFade_HasNoStep()
    {
        foreach (var look in GasLooks.All)
        {
            var hR = Bodies.Get(look.Id).Atmo!.HR;
            Assert.Equal(1, GasField.VolumeShare(hR, 200 * hR));
            Assert.Equal(0, GasField.VolumeShare(hR, 480 * hR));
            var before = 1.0;
            for (var h = 190 * hR; h < 490 * hR; h += hR)
            {
                var k = GasField.VolumeShare(hR, h);
                Assert.InRange(before - k, 0, 0.0055);
                before = k;
                if (look.Id == "venus") Assert.Equal((1.0, 0.0), (GasField.AirStrength(look, k), GasField.ThinAir(look, k)));
                else Assert.Equal(1, GasField.AirStrength(look, k) + GasField.ThinAir(look, k), 1e-12);
            }
        }
    }
}

/// <summary>Reads the one kind of PNG the tests need: 8 bits, RGBA, not interlaced.</summary>
internal static class Png
{
    public static byte[] Rgba(string path)
    {
        var file = File.ReadAllBytes(path);
        int At(int i) => System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(i));
        int width = At(16), height = At(20), row = width * 4;
        Assert.Equal((8, 6, 0), (file[24], file[25], file[28]));
        using var parts = new MemoryStream();
        for (var i = 8; i < file.Length; i += At(i) + 12)
            if (file.AsSpan(i + 4, 4).SequenceEqual("IDAT"u8)) parts.Write(file, i + 8, At(i));
        parts.Position = 0;
        using var raw = new MemoryStream();
        using (var z = new System.IO.Compression.ZLibStream(parts, System.IO.Compression.CompressionMode.Decompress)) z.CopyTo(raw);
        var from = raw.ToArray();
        var to = new byte[row * height];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < row; x++)
            {
                int left = x >= 4 ? to[y * row + x - 4] : 0, up = y > 0 ? to[(y - 1) * row + x] : 0, corner = x >= 4 && y > 0 ? to[(y - 1) * row + x - 4] : 0;
                int p = left + up - corner, a = Math.Abs(p - left), b = Math.Abs(p - up), c = Math.Abs(p - corner);
                var guess = from[y * (row + 1)] switch { 0 => 0, 1 => left, 2 => up, 3 => (left + up) >> 1, _ => a <= b && a <= c ? left : b <= c ? up : corner };
                to[y * row + x] = (byte)(from[y * (row + 1) + 1 + x] + guess);
            }
        }
        return to;
    }
}
