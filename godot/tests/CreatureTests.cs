using System.Runtime.InteropServices;
using System.Text.Json;
using Echolot.Core.Creatures;
using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Tests;

/// <summary>Meshes and poses of the creatures against src/entities/creatures (godot/goldens/creatures.json.gz).</summary>
public class CreatureTests
{
    private static readonly JsonElement Data = Golden.Load("creatures");
    /// <summary>Everything is single precision in the end.</summary>
    private const double Single = 1e-6;

    private static uint Hash(int[] indices)
    {
        var h = 0x811c9dc5;
        foreach (var b in MemoryMarshal.AsBytes<int>(indices)) h = (h ^ b) * 0x01000193;
        return h;
    }

    private static void CompareValues(JsonElement expected, float[] values, string what)
    {
        var size = expected.GetProperty("size").GetInt32();
        Assert.Equal(expected.GetProperty("count").GetInt32() * size, values.Length);
        double sum = 0;
        foreach (var x in values) sum += Math.Abs(x);
        Golden.Near(expected.D("sum"), sum, Single, what: what + " sum");
        foreach (var sample in expected.Items("samples"))
        {
            var i = sample[0].GetInt32();
            for (var c = 0; c < size; c++) Golden.Near(sample[c + 1].D(), values[i * size + c], Single, what: $"{what} {i}.{c}");
        }
    }

    private static void CompareMesh(JsonElement expected, MeshData actual, string what, params string[] attributes)
    {
        foreach (var name in attributes) CompareValues(expected.GetProperty("attributes").GetProperty(name), actual[name], $"{what} {name}");
        Assert.Equal(expected.GetProperty("indices").GetInt32(), actual.Indices.Length);
        Assert.Equal(expected.GetProperty("indexHash").GetUInt32(), Hash(actual.Indices));
        var groups = expected.Items("groups").ToArray();
        if (groups.Length == 0) return;
        Assert.Equal(groups.Select(g => g.GetProperty("start").GetInt32() + g.GetProperty("count").GetInt32()), actual.Surfaces);
    }

    [Fact]
    public void Filaments_MatchWeb()
    {
        foreach (var row in Data.Items("threads"))
        {
            var threads = new Filaments(new FilamentOptions
            {
                Count = row.GetProperty("count").GetInt32(), Box = row.D("box"), Tangles = row.GetProperty("tangles").GetInt32(), Droplets = row.GetProperty("droplets").GetInt32(),
            });
            var meshes = row.Items("meshes").ToArray();
            CompareMesh(meshes[0], threads.Ribbon, "ribbon", "position");
            var attributes = meshes[0].GetProperty("attributes");
            CompareValues(attributes.GetProperty("aA"), threads.A, "aA");
            CompareValues(attributes.GetProperty("aB"), threads.B, "aB");
            CompareValues(attributes.GetProperty("aC"), threads.C, "aC");
            CompareValues(meshes[1].GetProperty("attributes").GetProperty("position"), threads.DropletPlaces, "droplets");
        }
    }

    private static void CompareHerd(JsonElement[] expected, Floater[] herd)
    {
        Assert.Equal(expected.Length, herd.Length);
        for (var i = 0; i < herd.Length; i++)
        {
            var (e, f) = (expected[i], herd[i]);
            Golden.Near(e.V("position"), f.Position, 1e-9, what: $"animal {i}");
            Golden.Near(e.D("diameter"), f.Diameter, 1e-9, what: $"diameter {i}");
            Assert.Equal((e.D("yaw"), e.D("seed"), e.D("ribs"), e.D("delay")), (f.Yaw, f.Seed, f.Ribs, f.Delay));
            Golden.Near(e.D("age"), f.Age, 1e-9, what: $"age {i}");
        }
    }

    [Fact]
    public void Floaters_MatchWeb()
    {
        var game = new CloudTests.Game("jupiter");
        Floaters? made = null;
        var life = new CloudLife(game.G, null, o => GameTask.FromResult(made = new Floaters(o)));
        game.G.View.Pos = MathX.LatLonToDir(0, 0) * (game.G.World.Ref.R + 5e4);
        life.Jupiter.Update(0.01);
        CompareHerd([.. Data.Items("herd")], made!.Herd);
        CompareHerd([.. Data.Items("free")], new Floaters(new FloaterOptions { Seed = 4, Count = 7, Sinkers = 40 }).Herd);
        var meshes = Data.GetProperty("meshes");
        CompareMesh(meshes.GetProperty("hi"), made.FineSkin, "fine skin", "position");
        CompareMesh(meshes.GetProperty("lo"), made.CoarseSkin, "coarse skin", "position");
        CompareMesh(meshes.GetProperty("arms"), made.Strands, "strands", "position", "aA");
        CompareMesh(meshes.GetProperty("sink"), made.Sinker, "sinker", "position", "normal");
        CompareValues(meshes.GetProperty("sink").GetProperty("attributes").GetProperty("aS"), made.SinkerRows, "sinkers");

        foreach (var row in Data.Items("rows"))
        {
            var t = row.D("time");
            var player = row.V("player");
            var mood = row.S("mood") switch { "silent" => CreatureMood.Silent, "answer" => CreatureMood.Answer, _ => CreatureMood.Calm };
            made.Update(0.05, new CreatureContext { Time = t, Pulse = Rhythm.Pulse(t), BeatPhase = Rhythm.BeatPhase(t), PlayerPos = player, Mood = mood });
            var u = row.GetProperty("u");
            Assert.Equal((u.D("uTime"), u.D("uVoice")), (made.Time, made.Voice));
            Golden.Near(u.D("uBeat"), made.Beat, 1e-12, what: "uBeat");
            var instances = row.Items("meshes").ToArray();
            FloaterRows[] actual = [made.FineRows, made.CoarseRows, made.ArmRows];
            for (var i = 0; i < 3; i++) CompareRows(instances[i], actual[i], $"{t} mesh {i}");
            Golden.Near(instances[0].D("radius"), made.Reach, 1e-9, what: "reach");
        }
    }

    private static void CompareRows(JsonElement expected, FloaterRows rows, string what)
    {
        Assert.Equal(expected.GetProperty("count").GetInt32(), rows.Count);
        var matrices = expected.Items("matrices").Select(x => x.D()).ToArray();
        var inst = expected.Items("inst").Select(x => x.D()).ToArray();
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows.Values.AsSpan(i * FloaterRows.Stride, FloaterRows.Stride);
            // three.js keeps the matrix column by column, a MultiMesh row by row.
            for (var line = 0; line < 3; line++)
                for (var column = 0; column < 4; column++) Golden.Near(matrices[i * 16 + column * 4 + line], row[line * 4 + column], Single, 100, $"{what} animal {i} matrix");
            for (var k = 0; k < 4; k++) Golden.Near(inst[i * 4 + k], row[12 + k], Single, what: $"{what} animal {i} number {k}");
        }
    }

    [Fact]
    public void Creatures_AllocateNothingPerFrame()
    {
        var floaters = new Floaters(new FloaterOptions());
        var threads = new Filaments(new FilamentOptions());
        var context = new CreatureContext();
        floaters.Update(0.01, context);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 50; i++)
        {
            context.Time += 0.016;
            context.PlayerPos = new DVec3(i * 100, 0, 0);
            floaters.Update(0.016, context);
            threads.Update(0.016, context);
        }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    private static string GameFile(string path) => Golden.PathOf("game", path);

    /// <summary>The numbers in shaders/pulse.gdshaderinc (pulseGLSL writes them with five decimals) are those of Rhythm.</summary>
    [Fact]
    public void PulseShader_HasTheVoicesOfRhythm()
    {
        var found = System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(GameFile("shaders/pulse.gdshaderinc")), @"crVoice\(s, vec4\(([^)]*)\)\)");
        Assert.Equal(Rhythm.Voices.Length, found.Count);
        for (var i = 0; i < found.Count; i++)
        {
            var v = Rhythm.Voices[i];
            var numbers = found[i].Groups[1].Value.Split(',').Select(x => double.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            double[] expected = [v.At, v.Gain * v.Norm, 1 / v.Attack, 1 / v.Release];
            for (var k = 0; k < 4; k++) Assert.Equal(expected[k], numbers[k], 0.5001e-5);
        }
    }

    /// <summary>What loadGeometries hands to the fans and the grazers: all meshes, in the axes of the model, normals of length 1.</summary>
    [Theory]
    [InlineData("enc_fan", "fan0 net0 fan1 net1")]
    [InlineData("eur_grazer_hi", "body gut")]
    [InlineData("eur_grazer_lo", "body gut")]
    public void CreatureModels_KeepPlaceAndRig(string name, string nodes)
    {
        var bytes = File.ReadAllBytes(GameFile($"assets/creatures/{name}.glb"));
        var model = CreatureModel.Read(bytes);
        Assert.Equal(nodes.Split(' ').Order(), model.Keys.Order());
        using var file = new Core.World.GlbFile(bytes);
        foreach (var node in file.Root.GetProperty("nodes").EnumerateArray())
        {
            var what = node.GetProperty("name").GetString()!;
            var mesh = model[what];
            var points = mesh["position"].Length / 3;
            Assert.Equal(points * 3, mesh["normal"].Length);
            Assert.Equal(points, mesh.Indices.Max() + 1);
            Assert.True(mesh.Attributes.ContainsKey(what.StartsWith("net") ? "uv" : "rig"), what);
            foreach (var (_, (size, values)) in mesh.Attributes) Assert.Equal(points * size, values.Length);
            var surface = file.Root.GetProperty("meshes")[node.GetProperty("mesh").GetInt32()].GetProperty("primitives")[0];
            var accessor = file.Root.GetProperty("accessors")[surface.GetProperty("attributes").GetProperty("POSITION").GetInt32()];
            for (var axis = 0; axis < 3; axis++)
            {
                double at = node.GetProperty("translation")[axis].GetDouble(), scale = node.GetProperty("scale")[axis].GetDouble();
                var values = mesh["position"].Where((_, i) => i % 3 == axis).ToArray();
                Assert.Equal(accessor.GetProperty("min")[axis].GetDouble() * scale + at, values.Min(), 1e-5);
                Assert.Equal(accessor.GetProperty("max")[axis].GetDouble() * scale + at, values.Max(), 1e-5);
            }
        }
    }
}
