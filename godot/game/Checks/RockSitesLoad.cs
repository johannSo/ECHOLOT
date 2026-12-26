using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Godot;

namespace Echolot.Game.Checks;

/// <summary>
/// Candor Chasma and Ligeia Mare load, are taken down and load again (<see cref="SitesCheck"/>), with the hooks of the story;
/// the cave darkens the surroundings, veil and rafts are there up close, and a frame there allocates nothing.
/// </summary>
public sealed class RockSitesLoad : SitesCheck
{
    protected override async Task Run()
    {
        await Start("candor");
        await Twice("candor", ["landing", "overhang", "biofilm"], Cave);
        await Twice("ligeia", ["landing", "shore", "film"], Shore);
    }

    private async Task Cave(ISite site)
    {
        Stand(site, "biofilm", new DVec3(0, -1.7, 3), "biofilm");
        for (var i = 0; i < 120; i++) await Frame(Dt);
        var sky = _host.Sky.Intensity;
        GD.Print($"     in the cave: sky {Sites.OpenSky:0.000}, light from the surroundings {sky:0.000}");
        Expect(Sites.OpenSky < 0.5 && Math.Abs(sky - Sites.OpenSky) < 0.02, "it is not dark in the cave");
        Expect(Shown("MarsMat"), "no veil");
        // chunkStatic in src/render/chunk.ts divides the only large patch of ground
        var sand = _host.FindChildren("Sand*", nameof(MeshInstance3D), true, false).Count;
        Expect(sand > 1, $"the sand is in {sand} piece(s): all of it is drawn wherever one looks");
        site.Call("light", true);
        site.Call("react");
        for (var i = 0; i < 60; i++) await Frame(Dt);
        AllocatesNothing("candor");
        Stand(site, "landing", default, "overhang");
        for (var i = 0; i < 240; i++) await Frame(Dt);
        Expect(!Shown("MarsMat"), "the veil is drawn from the landing place");
    }

    private async Task Shore(ISite site)
    {
        Stand(site, "shore", default, "film");
        for (var i = 0; i < 30; i++) await Frame(Dt);
        Expect(Shown("TitanFilm"), "no rafts");
        Expect(site.Call("free", site.Anchor("shore")!.Value, 0.45) is bool, "free gives no answer");
        site.Call("measure", true);
        for (var i = 0; i < 60; i++) await Frame(Dt);
        AllocatesNothing("ligeia");
        site.Call("measure", false);
    }
}
