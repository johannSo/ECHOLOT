using System.Text.Json;
using Echolot.Core.Creatures;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Echolot.Core.World.Sites;
using static Echolot.Tests.Golden;

namespace Echolot.Tests;

/// <summary>Damascus Sulcus against the browser version (goldens/icesites.json.gz).</summary>
public class DamascusTests
{
    private static readonly JsonElement Web = IceSites.Web.GetProperty("damascus");
    private static readonly DamascusPlan Plan = Build();

    private static DamascusPlan Build()
    {
        using var model = IceSites.Model("props/enc_crevice.glb");
        return new DamascusPlan(Places.Get("damascus"), new HeightField(IceSites.Enceladus), model);
    }

    [Fact]
    public void Place_MatchesWeb() => RockSites.SamePlace(Web, Plan);

    [Fact]
    public void WallsAndFrost_MatchWeb()
    {
        foreach (var (name, ours) in ((string, CreviceMesh)[])[("wall", Plan.Wall), ("frost", Plan.Frost)])
        {
            var web = IceSites.Meshes(Web, name)[0];
            RockSites.Same(web, ours.Mesh.Positions, ours.Mesh.Indices, name);
            RockSites.SameValues(web, "normal", ours.Mesh.Normals, 3, 0, name, 1e-3);
            RockSites.SameValues(web, "aO", ours.Look, 2, 0, name, 1e-3);
            if (name == "wall") RockSites.SameValues(web, "aF", ours.Look, 2, 1, name, 1e-3);
        }
    }

    [Fact]
    public void SnowAround_MatchesWeb()
    {
        var web = IceSites.Meshes(Web, "schneedecke");
        Assert.Equal(web.Length, Plan.Snow.Count);
        for (var i = 0; i < web.Length; i++) IceSites.SameGround(web[i], Plan.Snow[i], $"snow {i}");
        for (var k = 0; k < 3; k++) Near(web[0].GetProperty("numbers").GetProperty("uCt")[k].D(), DamascusPlan.SnowTint[k], 1e-6);
    }

    [Fact]
    public void Boulders_MatchWeb()
    {
        var web = IceSites.Meshes(Web, "boulders")[0];
        IceSites.SameIce(web, Plan.Boulders, "boulders");
        IceSites.SameNumbers(web, Plan.BoulderLook);
    }

    [Fact]
    public void VapourAndCrystals_MatchWeb()
    {
        var cards = IceSites.Meshes(Web, "vapour")[0];
        IceSites.SameParticles(cards, "aP", Plan.Vapour, 4, "vapour");
        var points = Web.Items("points").First();
        IceSites.SameParticles(points, "position", Plan.Crystals, 3, "crystals");
    }

    [Fact]
    public void Fans_MatchWeb()
    {
        using var fans = Plan.MakeFans();
        var web = Web.Items("fans").ToArray();
        Assert.Equal(web.Length, fans.Fans.Length);
        for (var i = 0; i < web.Length; i++)
        {
            var f = fans.Fans[i];
            var m = web[i].Items("matrix").Select(e => e.GetDouble()).ToArray();
            var (x, y, z) = f.Turn.ToBasis();
            Near(new DVec3(m[0], m[1], m[2]), x * f.Size, 1e-5, 1, $"fan {i} x");
            Near(new DVec3(m[4], m[5], m[6]), y * f.Size, 1e-5, 1, $"fan {i} y");
            Near(new DVec3(m[8], m[9], m[10]), z * f.Size, 1e-5, 1, $"fan {i} z");
            Near(new DVec3(m[12], m[13], m[14]), f.Pos, 1e-4, 1, $"fan {i} place");
            Near(web[i].V("normal"), f.Normal, 1e-5, 1, $"fan {i} normal");
            var rhythm = web[i].GetProperty("rhythm");
            Near(rhythm.V(), f.Rhythm, 1e-5, 1, $"fan {i} rhythm");
            Near(rhythm[3].D(), f.Size, 1e-9);
            Assert.Equal(web[i].GetProperty("variant").GetInt32(), f.Variant);
        }
        var large = Web.Items("large").ToArray();
        for (var i = 0; i < Plan.Large.Length; i++) Near(large[i].V(), Plan.Large[i], 1e-3, 1, $"large fan {i}");
        Assert.Equal(JsonValueKind.Null, large[Plan.Large.Length].ValueKind);
    }

    [Fact]
    public void LightAndBeat_MatchWeb()
    {
        using var tree = new TileTree(IceSites.Enceladus, 1);
        using var fans = Plan.MakeFans();
        var built = fans.Fans.ToArray();
        var (g, eva) = RockSites.World(Plan, tree);
        g.SetMode("eva");
        g.Pipeline.RefLum = IceSites.Light;
        var life = new DamascusLife(g);
        DVec3 look = Web.V("look"), sky = Web.V("sky"), crack = Plan.Anchors["crack"], view = Plan.Anchors["fans"];
        var notes = Web.Items("notes").ToArray();
        var order = Web.Items("order").ToArray();
        var at = 0;
        Play(6, crack, view);
        life.Pulse(2);
        Play(5, view, view);
        life.Pulse(0);
        Play(3, view, crack);
        Play(1, new DVec3(0, 24000, 0), new DVec3(0, 30000, 0));
        Assert.Equal(notes.Length, at);

        void Play(double seconds, DVec3 from, DVec3 to)
        {
            var n = (int)MathX.Round(seconds / IceSites.Frame);
            for (var i = 1; i <= n; i++)
            {
                var eye = from.Lerp(to, i / (seconds / IceSites.Frame)) + DVec3.UnitY * 1.7;
                g.Time += IceSites.Frame;
                g.Light.AmbientSky = sky;
                RockSites.Stand(g, eva, Plan, eye, look, false);
                life.Late(IceSites.Frame, Plan, fans);
                if (i % 15 != 0) continue;
                var note = notes[at];
                var what = $"{note.S("what")} {at}";
                Near(note.V("sky"), g.Light.AmbientSky, 1e-9, 1, what + " sky");
                Near(note.D("light"), life.Light, 1e-7, 1, what + " light");
                Near(note.D("glow"), life.Glow, 1e-6, 1, what + " glow");
                Near(note.D("boost"), life.Boost, 1e-9, 1, what + " boost");
                Assert.Equal(note.GetProperty("visible").GetBoolean(), life.FansVisible);
                Near(note.D("intensity"), fans.Intensity, 1e-9, 1, what + " intensity");
                Near(note.D("fanGlow"), fans.Glow, 1e-9, 1, what + " glow of the fans");
                Near(note.D("beat"), fans.Beat, 1e-9, 1, what + " beat");
                Assert.Equal(order[at].EnumerateArray().Select(e => e.GetInt32()), fans.Fans.Select(f => Array.IndexOf(built, f)));
                at++;
            }
        }
    }

    [Theory]
    [InlineData("into the crevice")]
    [InlineData("out of the crevice")]
    public void WalkToTheFans_ArrivesAsInTheWeb(string name) => RockSites.Walk(Web, Plan, IceSites.Enceladus, name);
}
