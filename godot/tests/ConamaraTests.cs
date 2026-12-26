using System.Text.Json;
using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Echolot.Core.World.Sites;
using static Echolot.Tests.Golden;

namespace Echolot.Tests;

/// <summary>What the tests of the four ice sites share.</summary>
public static class IceSites
{
    public static readonly JsonElement Web = Load("icesites");
    public static readonly HeightInit Europa = TerrainTests.Init("europa"), Enceladus = TerrainTests.Init("enceladus"),
        Miranda = TerrainTests.Init("miranda"), Triton = TerrainTests.Init("triton");
    public static readonly double Frame = Web.D("frame"), Light = Web.D("light");

    public static GlbFile Model(string path) => new(File.ReadAllBytes(PathOf("game", "assets", path)));

    public static JsonElement[] Meshes(JsonElement site, string name) => [.. site.Items("meshes").Where(m => m.S("name") == name)];

    /// <summary>Broken ice with its edges.</summary>
    public static void SameIce(JsonElement web, IceMesh ice, string what)
    {
        RockSites.Same(web, ice.Mesh.Positions, ice.Mesh.Indices, what);
        RockSites.SameValues(web, "normal", ice.Mesh.Normals, 3, 0, what, 1e-3);
        RockSites.SameValues(web, "aE", ice.Edges, 4, 0, what, 1e-3);
    }

    /// <summary>The numbers of the material of the ice.</summary>
    public static void SameNumbers(JsonElement web, IceLook look)
    {
        foreach (var u in look.Uniforms())
        {
            var expected = web.GetProperty("numbers").Items(u.Name).Select(e => e.GetDouble()).ToArray();
            Assert.Equal(expected.Length, u.Value.Length);
            for (var i = 0; i < expected.Length; i++) Near(expected[i], u.Value[i], 1e-3, 1, $"{u.Name}.{i}");
        }
    }

    /// <summary>A piece of ground of a wall, with the dust on it.</summary>
    public static void SameGround(JsonElement web, GroundPatch patch, string what)
    {
        RockSites.Same(web, patch.Mesh.Positions, patch.Mesh.Indices, what);
        RockSites.SameValues(web, "normal", patch.Mesh.Normals, 3, 0, what, 1e-3);
        RockSites.SameValues(web, "aDet", patch.Grain, 4, 0, what, 1e-3);
        float[] wide = [.. Enumerable.Range(0, patch.Mesh.Points).SelectMany(i => new[] { patch.Grain[i * 4 + 3], patch.Look[i * 4] })];
        RockSites.SameValues(web, "aDet2", wide, 2, 0, what, 1e-3);
        RockSites.SameValues(web, "aG", patch.Look, 4, 1, what, 1e-3);
        RockSites.SameValues(web, "aK", patch.Mesh.Uvs, 2, 0, what, 1e-3);
    }

    /// <summary>Start and random numbers of cards or points.</summary>
    public static void SameParticles(JsonElement web, string start, Particles ours, int numbers, string what)
    {
        Assert.Equal(web.GetProperty("sums").GetProperty("aS").GetArrayLength(), numbers);
        RockSites.SameValues(web, start, ours.Start, 3, 0, what);
        RockSites.SameValues(web, "aS", ours.Random, 4, 0, what, 1e-6);
    }

    /// <summary>Place and turn of something against a matrix of the web.</summary>
    public static void SameStand(JsonElement matrix, in DVec3 pos, in DQuat turn, string what)
    {
        var m = matrix.EnumerateArray().Select(e => e.GetDouble()).ToArray();
        var (x, y, z) = turn.ToBasis();
        Near(new DVec3(m[0], m[1], m[2]), x, 1e-5, 1, what + " x");
        Near(new DVec3(m[4], m[5], m[6]), y, 1e-5, 1, what + " y");
        Near(new DVec3(m[8], m[9], m[10]), z, 1e-5, 1, what + " z");
        Near(new DVec3(m[12], m[13], m[14]), pos, 1e-3, 1, what + " place");
    }
}

/// <summary>Conamara Chaos against the browser version (goldens/icesites.json.gz).</summary>
public class ConamaraTests
{
    private static readonly JsonElement Web = IceSites.Web.GetProperty("conamara");
    private static readonly ConamaraPlan Plan = Build();

    private static ConamaraPlan Build()
    {
        using GlbFile camp = IceSites.Model("props/lot_camp.glb"), capsule = IceSites.Model("props/capsule.glb");
        return new ConamaraPlan(Places.Get("conamara"), new HeightField(IceSites.Europa), camp, capsule);
    }

    [Fact]
    public void Place_MatchesWeb()
    {
        Assert.True(Plan.Origin.DistanceTo(Web.V("origin")) < 1e-3, $"origin {Plan.Origin}");
        Near(Web.Q("quat"), Plan.Quat, 1e-12, "quat");
        RockSites.SameAnchorsAndCircles(Web, Plan);
        // The web lists the capsule twice: where it was built, and where it was registered again when it was shown.
        RockSites.SameSolids([.. Web.Items("colliders").Where((_, i) => i != 1)], Plan);
        Assert.Same(Plan.Solids[^1], Plan.Capsule);
    }

    [Fact]
    public void Things_StandAsInTheWeb()
    {
        string[] names = ["shelter", "crate_a", "crate_b", "reel", "rtg", "dish", "crate_a"];
        Assert.Equal(names, Plan.Things.Select(t => t.Node));
        var crates = 0;
        foreach (var thing in Plan.Things)
        {
            var web = IceSites.Meshes(Web, thing.Node)[thing.Node == "crate_a" ? crates++ : 0];
            IceSites.SameStand(web.GetProperty("matrix"), thing.Pos, thing.Turn, thing.Node);
        }
    }

    [Fact]
    public void Cables_MatchWeb()
    {
        var web = Web.Items("meshes").Where(m => m.S("name") == "" && m.GetProperty("points").GetInt32() != 24).ToArray();
        MeshData[] ours = [Plan.Rope, .. Plan.Cables];
        Assert.Equal(web.Length, ours.Length);
        for (var i = 0; i < web.Length; i++)
        {
            RockSites.Same(web[i], ours[i].Positions, ours[i].Indices, $"cable {i}");
            RockSites.SameValues(web[i], "normal", ours[i].Normals, 3, 0, $"cable {i}", 1e-3);
            RockSites.SameValues(web[i], "uv", ours[i].Uvs, 2, 0, $"cable {i}", 1e-5);
        }
    }

    [Fact]
    public void Ice_MatchesWeb()
    {
        foreach (var (name, ice) in ((string, IceMesh)[])[("schollen", Plan.Near), ("schollen_fern", Plan.Far), ("splitter", Plan.Chips)])
            IceSites.SameIce(IceSites.Meshes(Web, name)[0], ice, name);
        IceSites.SameNumbers(IceSites.Meshes(Web, "schollen")[0], ConamaraPlan.Look);
    }

    [Fact]
    public void CapsuleOpensAndLeaves_AsInTheWeb()
    {
        var g = new GameCore(new MemoryStorage(), 1);
        g.Pipeline.RefLum = IceSites.Light;
        var life = new ConamaraLife(g);
        life.Start();
        var before = "closed";
        foreach (var note in Web.Items("notes"))
        {
            var what = note.S("what");
            if (what != before)
            {
                if (what == "open") life.OpenCapsule();
                else life.SetGone(what == "gone");
            }
            before = what;
            for (var i = 0; i < 15; i++) life.Update(IceSites.Frame);
            Near(note.D("dome"), life.Dome, 1e-9, 1, $"{what} dome");
            Assert.Equal(note.GetProperty("capsule").GetBoolean(), !life.Gone);
            Assert.Equal(note.GetProperty("rope").GetBoolean(), life.Gone);
            Assert.Equal(note.GetProperty("solid").GetBoolean(), !life.Gone);
            Near(note.GetProperty("gates")[1].D(), life.Gate, 1e-12, 1, $"{what} gates");
            // First the screens, then the lenses, as the model has them.
            Near(note.GetProperty("lights")[0].D(), life.Screens, 1e-9, 1, $"{what} screens");
            Near(note.GetProperty("lights")[1].D(), life.Lenses, 1e-9, 1, $"{what} lenses");
        }
    }

    [Theory]
    [InlineData("to the capsule")]
    [InlineData("back from the capsule")]
    [InlineData("to the crack")]
    [InlineData("back from the crack")]
    public void WalkThroughTheCamp_ArrivesAsInTheWeb(string name) => RockSites.Walk(Web, Plan, IceSites.Europa, name);
}

/// <summary>What stands there only for a crew: a capsule for everybody. Against goldens/conamaracrew.json.gz.</summary>
public class ConamaraCrewTests
{
    private static readonly JsonElement Web = Load("conamaracrew");
    private static readonly ConamaraPlan Alone = Build(false), Plan = Build(true);

    private static ConamaraPlan Build(bool crew)
    {
        using GlbFile camp = IceSites.Model("props/lot_camp.glb"), capsule = IceSites.Model("props/capsule.glb");
        return new ConamaraPlan(Places.Get("conamara"), new HeightField(IceSites.Europa), camp, capsule, crew);
    }

    [Fact]
    public void Row_StandsAsInTheWeb()
    {
        RockSites.SameAnchorsAndCircles(Web, Plan);
        var solids = Web.Items("solids").ToArray();
        Assert.Equal(3, solids.Length);
        for (var i = 0; i < solids.Length; i++)
        {
            var ours = Plan.Row[i].Solid;
            Assert.Contains(ours, Plan.Solids);
            Assert.Equal(solids[i].GetProperty("triangles").GetInt32(), ours.Mesh.Count);
            RockSites.SameValues(solids[i], "position", ours.Mesh.Vertices.ToArray(), 3, 0, "capsule " + (i + 1));
        }
        Assert.Same(Plan.Solids[^1], Plan.Capsule);
    }

    [Fact]
    public void Alone_ThereIsOnlyTheOneInTheDerrick()
    {
        Assert.Empty(Alone.Row);
        Assert.Equal(4, Alone.Anchors.Count);
        Assert.Equal(Plan.Solids.Count - 3, Alone.Solids.Count);
        Assert.Null(Alone.Seat(1));
    }

    [Fact]
    public void Seats_AreWhereTheWebHasThem()
    {
        var seats = Web.Items("seats").ToArray();
        for (var i = 0; i < seats.Length; i++)
        {
            var ours = Plan.Seat(i);
            if (seats[i].ValueKind == JsonValueKind.Null)
            {
                Assert.Null(ours);
                continue;
            }
            Assert.True(ours!.Pos.DistanceTo(seats[i].V("pos")) < 1e-3, $"seat {i}: {ours.Pos}");
            Assert.True(ours.Look.DistanceTo(seats[i].V("look")) < 1e-3, $"seat {i} looks to {ours.Look}");
        }
        Assert.Null(Plan.Seat(-1));
    }

    [Fact]
    public void EverybodyClosesTheirOwnDome_AsInTheWeb()
    {
        var g = new GameCore(new MemoryStorage(), 1);
        _ = new Crew.FakeCrew(g);
        var life = new ConamaraLife(g);
        life.Start();
        var before = "alone";
        foreach (var note in Web.Items("notes"))
        {
            var what = note.S("what");
            if (what != before) Do(what);
            before = what;
            for (var i = 0; i < 5; i++) life.Update(Web.D("frame"));
            var domes = note.Items("domes").ToArray();
            for (var i = 0; i < 4; i++) Near(domes[i].D(), life.Domes[i], 1e-9, 1, $"{what}: dome {i}");
            var shown = note.Items("shown").ToArray();
            for (var i = 0; i < 3; i++) Assert.Equal(shown[i].GetBoolean(), life.Stands(i + 1));
        }

        void Do(string what)
        {
            if (what == "open")
            {
                life.Spare(2);
                life.OpenCapsule();
            }
            else if (what.StartsWith("shut")) life.Shut(what[^1] - '0');
            else life.SetGone(what == "gone");
        }
    }

    [Fact]
    public void Alone_NoDomeCloses()
    {
        var life = new ConamaraLife(new GameCore(new MemoryStorage(), 1));
        life.Start();
        life.OpenCapsule();
        life.Shut(0);
        life.Shut(17);
        for (var i = 0; i < 300; i++) life.Update(1 / 60.0);
        Near(1.25, life.Dome, 1e-9);
    }
}
