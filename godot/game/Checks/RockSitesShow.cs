using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Checks;

/// <summary>
/// Draws the rust veil in the light of a lamp, the rafts on the methane, and the sea in the storm, each once with and once
/// without: the driver takes the shaders, and each thing changes the picture. Small pictures, since only presence is tested.
/// ECHOLOT_OUT=folder saves them. Needs a graphics card.
/// </summary>
public sealed class RockSitesShow : SitesShow
{
    protected override async Task Show()
    {
        var candor = await Go("candor", 2480825.324168621);
        if (candor is not null) await Veil(candor);
        var ligeia = await Go("ligeia", 2480827.7183028907);
        if (ligeia is not null) await Sea(ligeia, g.Get<Storm>("storm")!);
    }

    private async Task Veil(ISite site)
    {
        var film = site.Anchor("biofilm")!.Value;
        var up = film.Normalized();
        LookAt(film + new DVec3(0.6, 0.1, 2.6).Rotate(site.Quat), film, up);
        var lamp = g.Lamps[0];
        (lamp.Position, lamp.Target) = (new DVec3(0.1, 0.1, 0).Rotate(site.Quat), film - _at);
        (lamp.Color, lamp.Intensity, lamp.Angle, lamp.Penumbra) = (new DVec3(1, 0.95, 0.88), 400, 0.45, 0.6);
        await Compare("veil", "MarsMat");
        lamp.Intensity = 0;
    }

    private async Task Sea(ISite site, Storm storm)
    {
        DVec3 shore = site.Anchor("shore")!.Value, film = site.Anchor("film")!.Value;
        var up = shore.Normalized();
        LookAt(film + (shore - film).Normalized() * 8 + up * 1.7, film, up);
        await Compare("rafts", "TitanFilm");

        LookAt(shore + up * 1.7, film, up);
        await Compare("sea", "LigeiaMare");
        var calm = await Picture("sea at rest");
        storm.Begin(shore, 9);
        g.SetMode("eva");
        for (var after = 0.0; after < 13; after += 0.05) storm.Update(0.05);
        g.SetMode("cinematic");
        Differ("sea in the storm", await Picture("sea in the storm"), calm);
    }
}
