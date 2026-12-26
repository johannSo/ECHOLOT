using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Game.Checks;

/// <summary>
/// Draws what only the story shows in the ice: the open dome of the capsule with its lights, the rope without the capsule,
/// the lamp on the clear ice of Triton, the beating knocker, the front of light and the answer of the choir. Each has to
/// change the picture.
/// </summary>
public sealed class IceSitesShow : SitesShow
{
    protected override async Task Show()
    {
        if (await Go("conamara", 2480827.731076436) is { } camp) await Capsule(camp);
        if (await Go("triton_feld", Night("triton_feld", 2480826.8027204988)) is { } lake) await Choir(lake);
    }

    /// <summary>The next moment after this one with the sun well below the horizon.</summary>
    private double Night(string id, double jd)
    {
        var place = Places.Get(id);
        var up = MathX.LatLonToDir(place.Lat, place.Lon);
        g.SetRef(place.Body);
        for (; ; jd += 0.1)
        {
            g.World.Jd = jd;
            g.World.Update(0);
            if (g.World.SunDir.Dot(up) < -0.3) return jd;
        }
    }

    /// <summary>Lets the place go on while the rest stands still.</summary>
    private void Pass(double seconds)
    {
        const double step = 1 / 60.0;
        var sites = g.Get<ISites>("sites")!;
        for (var i = 0; i < seconds / step; i++)
        {
            g.Time += step;
            sites.Update(step);
            sites.Late(step);
        }
    }

    private async Task Capsule(ISite site)
    {
        var at = site.Anchor("capsule")!.Value;
        var up = at.Normalized();
        LookAt(at + new DVec3(2.2, 2.2, 2.4).Rotate(site.Quat), at + new DVec3(-2.3, 1.2, 0).Rotate(site.Quat), up);
        var closed = await Picture("dome closed");
        site.Call("openCapsule");
        Pass(4);
        var open = await Picture("dome open");
        Differ("open dome", open, closed);
        site.Call("capsuleGone");
        Pass(1);
        Differ("rope without the capsule", await Picture("rope"), open);
    }

    private async Task Choir(ISite site)
    {
        DVec3 knocker = site.Anchor("klopfer")!.Value, ice = site.Anchor("klareis")!.Value;
        var up = ice.Normalized();
        var middle = site.Origin + new DVec3(-92, 0, -50).Rotate(site.Quat);
        LookAt(ice + up * 3, middle, up);
        Pass(5);
        var calm = await Picture("choir calm");
        site.Call("mood", "answer");
        Pass(3);
        Differ("answer", await Picture("choir answer"), calm);
        site.Call("mood", "calm");
        Pass(6);
        site.Call("wave");
        Pass(1.6);
        Differ("front of light", await Picture("front of light"), calm);
        Pass(30);

        LookAt(knocker + new DVec3(1.2, 0.6, 2.2).Rotate(site.Quat), knocker - up * 0.4, up);
        var lamp = g.Lamps[0];
        (lamp.Position, lamp.Target) = (new DVec3(0.1, 0.1, 0).Rotate(site.Quat), knocker - up * 0.6 - _at);
        (lamp.Color, lamp.Intensity, lamp.Angle, lamp.Penumbra) = (new DVec3(1, 0.955, 0.88), 0.05, 0.52, 0.75);   // both lamps of the helmet, as bright as at this distance from the sun
        Pass(3);
        var rests = await Picture("knocker rests");
        site.Call("knocker");
        Pass(1.45);
        Differ("beating knocker", await Picture("knocker beats"), rests);
        site.Call("packKnocker");
        Pass(3);
        LookAt(ice + up * 1.7, ice + new DVec3(-6, 0, 3).Rotate(site.Quat), up);
        lamp.Target = ice + new DVec3(-5, 0, 2.5).Rotate(site.Quat) - _at;
        Pass(1);
        var lit = await Picture("lamp on the ice");
        lamp.Intensity = 0;
        Pass(1);
        Differ("lamp on the ice", lit, await Picture("ice without lamp"));
    }
}
