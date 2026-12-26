using System.Buffers.Binary;
using System.Diagnostics;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Echolot.Core.World.Sites;
using Xunit.Abstractions;
using static Echolot.Tests.Golden;

namespace Echolot.Tests;

/// <summary>What tells the grounds of the eleven bodies apart, against the browser version (looks.json, views.json).</summary>
public class GroundLookTests(ITestOutputHelper output)
{
    public static TheoryData<string> BodyIds => TerrainTests.BodyIds;

    private static JsonElement Body(string id) => Load("looks").Items("bodies").First(b => b.S("id") == id);
    private static SurfaceLook LookOf(string id) => Looks.Get(Bodies.Get(id).Style);
    private static JsonNode Manifest(string path) => JsonNode.Parse(File.ReadAllBytes(Asset(path)))!;
    private static string Asset(string path) => PathOf("game", "assets", path);
    private static GroundPictures PicturesOf(string id) => GroundPictures.Of(id, LookOf(id), Manifest("bodies/manifest.json"), Manifest("surface/manifest.json"));

    private static double[] Numbers(JsonElement e) => e.ValueKind == JsonValueKind.Number ? [e.D()] : [.. e.EnumerateArray().Select(x => x.D())];

    private static void Same(double[] expected, double[] actual, string what)
    {
        Assert.True(expected.Length == actual.Length, $"{what}: {expected.Length} numbers expected, got {actual.Length}");
        for (var i = 0; i < expected.Length; i++) Near(expected[i], actual[i], 1e-12, what: $"{what}[{i}]");
    }

    [Theory]
    [MemberData(nameof(BodyIds))]
    public void Uniforms_MatchWeb(string id)
    {
        var web = Body(id);
        var look = LookOf(id);
        var pictures = PicturesOf(id);
        Assert.Equal(web.S("relief"), pictures.Relief);
        var extras = web.GetProperty("extras");
        Same(Numbers(extras.GetProperty("means")), pictures.Means, "means");
        Same(Numbers(extras.GetProperty("tiles")), pictures.Sizes, "sizes");
        Same(Numbers(extras.GetProperty("ranges")), pictures.Ranges, "ranges");
        GroundUniform[] mine = [.. GroundLook.Shared(look, pictures.Gain), .. GroundLook.Ground(look, pictures.Sizes, pictures.Means, pictures.Ranges, TerrainTests.Init(id).SeaLevel)];
        var expected = web.GetProperty("uniforms").EnumerateObject().ToDictionary(p => p.Name, p => Numbers(p.Value));
        Assert.Equal(expected.Keys.Order(), mine.Select(u => u.Name).Order());
        foreach (var u in mine) Same(expected[u.Name], u.Value, $"{id} {u.Name}");
    }

    [Fact]
    public void WithoutGrain_TheGroundIsPlain()
    {
        var p = GroundPictures.Of("titan", LookOf("titan"), Manifest("bodies/manifest.json"), null);
        Assert.Equal((0, 0, 0), (p.Albedo.Length, p.Normal.Length, p.Orm.Length));
        Assert.Equal([GroundPictures.Neutral, GroundPictures.Neutral, GroundPictures.Neutral], p.Means);
        Assert.Equal([2, 2, 4], p.Sizes);
        Assert.Throws<InvalidDataException>(() => GroundPictures.Of("titan", LookOf("titan") with { Rock = "cheese" }, Manifest("bodies/manifest.json"), Manifest("surface/manifest.json")));
        Assert.Throws<InvalidDataException>(() => GroundPictures.Of("vulcan", LookOf("titan"), Manifest("bodies/manifest.json"), null));
    }

    [Theory]
    [MemberData(nameof(BodyIds))]
    public void LookFromAHeight_AndToneMatchWeb(string id)
    {
        var look = LookOf(id);
        var g = new GameCore(new MemoryStorage(), 1);
        g.SetRef(id);
        g.SurfaceId = id;
        var rows = 0;
        foreach (var row in Body(id).Items("heights"))
        {
            var height = row.D("height");
            // The camera of the browser version stands at radius + height, which rounds the height a little.
            var a = AerialUniforms.Of(look.Aerial, GroundLook.AerialShare(g.World.Ref.R + height - g.World.Ref.R, g.World.Ref.R));
            Same(Numbers(row.GetProperty("fern")), [a.Slope, a.Grain, a.Map, a.Cavity], $"{id} uFern in {height} m");
            Same(Numbers(row.GetProperty("fern2")), [a.Dark, a.Weight, a.Saturation], $"{id} uFern2 in {height} m");
            if (a.Weight > 0) Same(Numbers(row.GetProperty("hue")), look.Aerial!.Hue, "uFernC");
            g.World.Camera = new DVec3(0, g.World.Ref.R + height, 0);
            SurfaceRules.ApplyTone(g, look);
            Same(Numbers(row.GetProperty("tone")), [g.Pipeline.SceneGain, g.Pipeline.Contrast, g.Pipeline.KeepGrain], $"{id} tone in {height} m");
            rows++;
        }
        Assert.Equal(14, rows);
        Assert.Equal(look.Aerial is null, Body(id).GetProperty("look").GetProperty("aerial").ValueKind == JsonValueKind.Null);
    }

    [Theory]
    [MemberData(nameof(BodyIds))]
    public void Views_FromOrbitAndTheGround_CanBeSetUp(string id)
    {
        var views = Load("views").GetProperty("views");
        // The Moon has three views with names of their own.
        string[] names = id == "moon" ? ["moon_50km", "moon_1200m_down", "moon_2m_low_sun"] : [id + "_orbit", id + "_ground"];
        foreach (var name in names)
        {
            var view = views.GetProperty(name);
            Assert.Equal((id, "cinematic"), (view.S("body"), view.S("mode")));
            var g = new GameCore(new MemoryStorage(), 1);
            g.SetRef(id);
            g.World.Jd = view.D("jd");
            g.World.Update(0);
            g.View.Pos = g.World.Camera = view.GetProperty("camera").V("pos");
            var up = g.World.Camera.Normalized();
            var above = g.World.Camera.Length - g.World.Ref.R - new HeightField(TerrainTests.Init(id)).Height(up, 0.3);
            if (name.EndsWith("_ground")) Near(2, above, 1e-3, what: name + ": height of the camera above our ground");
            if (name.EndsWith("_orbit")) Assert.True(above > 0.7 * g.World.Ref.R, name);
            g.SurfaceId = id;
            Assert.True(SurfaceRules.IsNeeded(g) && SurfaceRules.IsNear(g), name + ": no ground would be loaded");
            // The air belongs to the nearest body that has some, as in Game.updateAtmos.
            var nearest = Bodies.All.Where(b => b.Atmo is not null).MinBy(b => (g.World.BodyPos(b.Id) - g.World.Camera).Length / b.R)!;
            if ((g.World.BodyPos(nearest.Id) - g.World.Camera).Length / nearest.R < 60) g.Atmos = new Atmosphere(nearest);
            Lighting.Update(g);
            SurfaceRules.ApplyTone(g, LookOf(id));
            var web = view.GetProperty("pipeline");
            Near(web.D("sceneGain"), g.Pipeline.SceneGain, 1e-9, what: name);
            Near(web.D("contrast"), g.Pipeline.Contrast, 1e-9, what: name);
            Near(web.D("keepGrain"), g.Pipeline.KeepGrain, 1e-9, what: name);
            Near(web.D("refLum"), g.Pipeline.RefLum, 1e-9, 1e-6, name);
            // Planetshine: all four numbers of uShine, not only the share
            var shine = view.GetProperty("uniforms").GetProperty("uShine");
            Near(shine[3].D(), g.Light.ShineShare, 1e-9, what: name + " uShine.w");
            if (g.Light.ShineShare > 0) Near(shine.V(), g.Light.ShineDir, 1e-9, what: name + " uShine");
        }
    }

    [Fact]
    public void Bodies_DifferWhereTheyShould()
    {
        var landable = Bodies.All.Where(b => b.Landable).ToArray();
        Assert.Equal(11, landable.Length);
        // Every body has a style with a look of its own, none falls back to "ice".
        Assert.All(landable, b => Assert.True(b.Style is not null && (b.Style == "ice" || !ReferenceEquals(Looks.Get(b.Style), Looks.Get("ice"))), b.Id));
        Assert.Equal(["titan"], landable.Where(b => TerrainTests.Init(b.Id).SeaLevel is not null).Select(b => b.Id));
        Assert.Equal(["titan"], landable.Where(b => LookOf(b.Id).Wet[0] > 0).Select(b => b.Id));
        Assert.Equal(["europa"], landable.Where(b => LookOf(b.Id).Salt > 0).Select(b => b.Id));
        Assert.Equal(["enceladus", "europa", "mars", "triton"], landable.Where(b => LookOf(b.Id).Aerial is not null).Select(b => b.Id).Order());
        Assert.Equal(["io", "mars", "miranda"], landable.Where(b => LookOf(b.Id).Strata[0] > 0).Select(b => b.Id).Order());
    }

    // ---------- Pictures ----------

    /// <summary>Width and height from the head of a WebP file.</summary>
    private static (int Width, int Height) WebpSize(string path)
    {
        var b = File.ReadAllBytes(Asset(path)).AsSpan();
        Assert.True(b[..4].SequenceEqual("RIFF"u8) && b[8..12].SequenceEqual("WEBP"u8), path + " is no WebP");
        var data = b[20..];
        switch (Encoding.ASCII.GetString(b[12..16]))
        {
            case "VP8 ":
                return (BinaryPrimitives.ReadUInt16LittleEndian(data[6..]) & 0x3fff, BinaryPrimitives.ReadUInt16LittleEndian(data[8..]) & 0x3fff);
            case "VP8L":
                var bits = BinaryPrimitives.ReadUInt32LittleEndian(data[1..]);
                return ((int)(bits & 0x3fff) + 1, (int)(bits >> 14 & 0x3fff) + 1);
            default:
                return ((data[4] | data[5] << 8 | data[6] << 16) + 1, (data[7] | data[8] << 8 | data[9] << 16) + 1);
        }
    }

    [Theory]
    [MemberData(nameof(BodyIds))]
    public void Pictures_AreThereInTheRightFormat(string id)
    {
        var p = PicturesOf(id);
        var colour = Manifest("bodies/manifest.json")[id]!["color"]!;
        var map = File.ReadAllBytes(Asset(p.Map)).AsSpan();
        Assert.True(map[1..7].SequenceEqual("KTX 20"u8), p.Map);
        uint At(ReadOnlySpan<byte> file, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(file[offset..]);
        Assert.Equal(((uint)colour["w"]!.GetValue<int>(), (uint)colour["h"]!.GetValue<int>()), (At(map, 20), At(map, 24)));
        Assert.Equal(BitOperations.Log2(At(map, 20)) + 1, (int)At(map, 40));   // all mip levels: the look from a height reads coarse ones
        Assert.Equal(1u, At(map, 44));   // Basis Universal, which Godot turns into a format of the card
        Assert.Equal(1, map[(int)At(map, 48) + 14]);   // marked as linear, or Godot unpacks it; the shader converts
        Assert.Equal((1024, 1024), WebpSize(p.Relief));
        foreach (var picture in p.Albedo.Concat(p.Normal).Concat(p.Orm)) Assert.Equal((1024, 1024), WebpSize(picture));
        Assert.Equal((1024, 512), WebpSize($"bodies/{id}/color_lo.webp"));   // distant ball
    }

    // ---------- Light inside of caves ----------

    [Fact]
    public void CaveLight_MatchesWeb()
    {
        var web = Load("looks").GetProperty("cave");
        var grid = web.Items("grid").Select(x => x.GetInt32()).ToArray();
        byte[] Bytes(string key) => [.. web.Items(key).Select(x => x.GetByte())];
        var volume = new OccVolume(Bytes("data"), (grid[0], grid[1], grid[2]), web.V("min"), web.V("max"), Numbers(web.GetProperty("matrix")), web.Q("place"));
        Same(Numbers(web.GetProperty("uOv")), volume.FromPlace, "uOv");
        Same(Numbers(web.GetProperty("uOn")), volume.FromScene, "uOn");
        Near(web.V("uO0"), volume.Min);
        Near(web.V("uO1"), volume.Size);
        Assert.Equal(Bytes("uOs"), volume.Picture(0));
        Assert.Equal(Bytes("uOg"), volume.Picture(1));
        int inside = 0, rows = 0;
        foreach (var row in web.Items("points"))
        {
            Near(row[3].D(), volume.Open(row.V()), 1e-9, what: $"open at {row}");
            if (row[3].D() < 1) inside++;
            rows++;
        }
        Assert.Equal(200, rows);
        Assert.InRange(inside, 60, 190);
    }

    // ---------- Rocks ----------

    /// <summary>Names of the nodes in a GLB that carry a mesh.</summary>
    private static string[] MeshNames(string path)
    {
        var bytes = File.ReadAllBytes(Asset(path));
        var json = JsonNode.Parse(bytes.AsSpan(20, BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(12))))!;
        return [.. json["nodes"]!.AsArray().Where(n => n!["mesh"] is not null).Select(n => n!["name"]!.GetValue<string>())];
    }

    [Theory]
    [MemberData(nameof(BodyIds))]
    public void RockSet_IsComplete(string id)
    {
        var web = Body(id).GetProperty("look").GetProperty("rocks");
        var rocks = LookOf(id).Rocks!;
        Assert.Equal(web.S("glb"), rocks.Glb);
        Same([web.D("k"), web.D("exp"), web.D("clump")], [rocks.K, rocks.Exp, rocks.Clump], id);
        Same([web.D("tint"), web.D("dust"), web.D("gain"), 0], GroundLook.Rocks(rocks).Value, id);
        var names = MeshNames(rocks.Glb);
        var coarse = names.Count(n => n.Contains("lod1"));
        Assert.True(coarse >= 7 && coarse * 2 == names.Length, string.Join(" ", names));
        // The gaps in the pictures of every set of scattered rocks are filled at import, and its mean brightness is known there.
        var known = Regex.Matches(File.ReadAllText(PathOf("game", "import", "rock_pictures.gd")), "\"(\\w+)\": \\.\\d+").Select(m => $"props/{m.Groups[1].Value}.glb");
        Assert.Contains(rocks.Glb, known);
    }

    /// <summary>As many rocks in the picture as the browser version counted in its views from the ground.</summary>
    [Theory]
    [Trait("Category", "Slow")]
    [MemberData(nameof(BodyIds))]
    public void RocksInTheView_AreAsManyAsInWeb(string id)
    {
        var view = Load("views").GetProperty("views").GetProperty(id == "moon" ? "moon_2m_low_sun" : id + "_ground");
        using var g = new TestGround(id);
        g.World.Jd = view.D("jd");
        g.World.Update(0);
        var camera = view.GetProperty("camera");
        g.World.Camera = camera.V("pos");
        g.View = new TileView(camera.V("pos"), camera.Q("quat"), camera.D("fov"), camera.D("aspect"), camera.D("near"), view.GetProperty("pipeline").D("h"));
        g.Splits.Update([7, 53, 400, 1400], 1536, g.World.SunDir, g.View.Orientation, g.View.Fov, g.View.Aspect, g.View.Near);
        g.Settle();
        var look = LookOf(id).Rocks!;
        var rocks = new RockField(g.Tree, look, MeshNames(look.Glb).Count(n => !n.Contains("lod1")), id, half: false);
        var tier = QualityTier.Of(new Settings { Quality = "mittel" });
        var clock = Stopwatch.StartNew();
        for (var calm = 0; calm < 12;)
        {
            Assert.True(clock.Elapsed.TotalSeconds < 60, $"{rocks.Pending} cells pending");
            g.Frame();
            rocks.Update(g.View, g.Splits, new RockDetail(tier.Rocks, tier.RockMin, tier.RockHi, tier.RockLo));
            calm = rocks.Pending == 0 ? calm + 1 : 0;
            Thread.Sleep(1);
        }
        var web = view.GetProperty("terrain").D("rocks");
        output.WriteLine($"{id}: {rocks.Count} rocks, browser version {web}; {g.Tree.Drawn} tiles, browser version {view.GetProperty("terrain").D("tiles")}");
        // Equal when this was written; a rock on the very edge of the picture may fall either way on another processor.
        Near(web, rocks.Count, 0.01, what: id);
    }
}
