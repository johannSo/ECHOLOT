using System.Text.Json;
using Echolot.Core.World;
using Echolot.Core.World.Sites;
using static Echolot.Tests.Golden;

namespace Echolot.Tests;

/// <summary>Verona Rupes against the browser version (goldens/icesites.json.gz).</summary>
public class VeronaTests
{
    private static readonly JsonElement Web = IceSites.Web.GetProperty("verona");
    private static readonly VeronaPlan Plan = Build();

    private static VeronaPlan Build()
    {
        using var rocks = IceSites.Model("props/rocks_ice.glb");
        return new VeronaPlan(Places.Get("verona"), new HeightField(IceSites.Miranda), rocks);
    }

    [Fact]
    public void Place_MatchesWeb() => RockSites.SamePlace(Web, Plan);

    [Fact]
    public void Walls_MatchWeb()
    {
        foreach (var (name, ours) in ((string, List<GroundPatch>)[])[("kante", Plan.Front), ("rueckwand", Plan.Back)])
        {
            var web = IceSites.Meshes(Web, name);
            Assert.Equal(web.Length, ours.Count);
            for (var i = 0; i < web.Length; i++) IceSites.SameGround(web[i], ours[i], $"{name} {i}");
            var numbers = web[0].GetProperty("numbers");
            for (var k = 0; k < 3; k++) Near(numbers.GetProperty("uCt")[k].D(), VeronaPlan.WallTint[k], 1e-6);
            Near(numbers.GetProperty("uCl")[1].D(), VeronaPlan.LayerStrength, 1e-6);
            Near(numbers.GetProperty("uCl")[2].D(), VeronaPlan.LayerHeight, 1e-6);
        }
    }

    [Fact]
    public void GroundWithTheWalls_MatchesWeb()
    {
        foreach (var q in Web.Items("lip")) Near(q[1].D(), Plan.Lip(q[0].D()), 1e-5, 1, $"edge at {q[0]}");
        foreach (var q in Web.Items("ground")) Near(q[2].D(), Plan.Ground(q[0].D(), q[1].D()), 1e-3, 1, $"ground at {q[0]} {q[1]}");
    }

    [Fact]
    public void Blocks_MatchWeb()
    {
        var web = Web.Items("meshes").Where(m => m.S("material") == "site-rock").ToArray();
        RockTile[] ours = [.. Plan.Near, .. Plan.Far];
        Assert.Equal(web.Length, ours.Length);
        for (var i = 0; i < web.Length; i++) RockSites.SameRock(web[i], ours[i].Rock, $"blocks {i}");
        RockSites.SameNumbers(web[0], VeronaPlan.RubbleLook, "miranda");
    }

    [Fact]
    public void Dust_MatchesWeb()
    {
        var points = Web.Items("points").First();
        IceSites.SameParticles(points, "position", Plan.Dust, 4, "grains");
        RockSites.SameValues(points, "aV", Plan.DustSpeed, 2, 0, "grains", 1e-6);
        var veils = IceSites.Meshes(Web, "eisstaub")[0];
        RockSites.SameValues(veils, "aP", Plan.Dust.Start[..(VeronaPlan.Veils * 3)], 3, 0, "veils");
        RockSites.SameValues(veils, "aV", Plan.DustSpeed[..(VeronaPlan.Veils * 2)], 2, 0, "veils", 1e-6);
    }

    [Theory]
    [InlineData("to the edge")]
    [InlineData("back from the edge")]
    [InlineData("to the wall behind")]
    public void WalkOnTheLedge_ArrivesAsInTheWeb(string name) => RockSites.Walk(Web, Plan, IceSites.Miranda, name);
}
