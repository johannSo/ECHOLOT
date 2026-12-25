using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Core.Story;

/// <summary>
/// Port of src/story/poi.ts: targets for the beam at real places, within reach from orbit. Coordinates: IAU/USGS Gazetteer
/// of Planetary Nomenclature, landing sites: NSSDCA.
/// </summary>
public static class Poi
{
    /// <summary>Latitude and longitude (east) in degrees, radius and range in km. The id is the one of the logbook.</summary>
    private sealed record Target(string Id, string Body, LText Name, double Lat, double Lon, double Radius, double Range);

    private static readonly Target[] Targets =
    [
        new("ort_apollo11", "moon", new("Tranquility Base", "Tranquility Base"), 0.674, 23.473, 25, 1600),
        new("ort_tycho", "moon", new("Krater Tycho", "Tycho crater"), -43.3, 348.6, 45, 2600),
        new("ort_daedalus", "moon", new("Krater Daedalus", "Daedalus crater"), -5.9, 179.4, 48, 2600),
        new("ort_caloris", "mercury", new("Caloris-Becken", "Caloris Basin"), 31.5, 162.7, 700, 6000),
        new("ort_olympus", "mars", new("Olympus Mons", "Olympus Mons"), 18.65, 226.2, 300, 5500),
        new("ort_valles", "mars", new("Valles Marineris", "Valles Marineris"), -13.9, 300.8, 500, 5500),
        new("ort_jezero", "mars", new("Krater Jezero", "Jezero crater"), 18.4, 77.7, 45, 2400),
        new("ort_loki", "io", new("Loki Patera", "Loki Patera"), 13, 51.2, 110, 3600),
        new("ort_pele", "io", new("Vulkan Pele", "Pele volcano"), -18.7, 104.7, 150, 3600),
        new("ort_osiris", "ganymede", new("Krater Osiris", "Osiris crater"), -38, 193.6, 100, 4000),
        new("ort_valhalla", "callisto", new("Valhalla-Becken", "Valhalla Basin"), 14.7, 304, 500, 5000),
        new("ort_pwyll", "europa", new("Krater Pwyll", "Pwyll crater"), -25.2, 88.6, 40, 2600),
        new("ort_huygens", "titan", new("Landestelle Huygens", "Huygens landing site"), -10.6, 167.7, 60, 1500),
        new("ort_verona", "miranda", new("Verona Rupes", "Verona Rupes"), -18.3, 347.8, 25, 900),
    ];

    public static void Add(GameCore g)
    {
        if (g.Get<Scan>("scan") is not { } scan) return;
        var log = g.Get<Logbook>("log");
        foreach (var t in Targets)
        {
            if (log is not null && log.Entry(t.Id) is null)
            {
                g.Warn($"POI ohne Eintrag: {t.Id}", null);
                continue;
            }
            var pos = MathX.LatLonToDir(t.Lat, t.Lon) * Bodies.Get(t.Body).R;
            scan.Add(new ScanPoint
            {
                Id = t.Id, Label = t.Name.ToString, Log = t.Id, Radius = t.Radius * 1e3, Range = () => t.Range * 1e3, Time = 1.8,
                Pos = () => g.World.Ref.Id == t.Body ? pos : null,
                Enabled = () => g.Mode == "flight" && !g.Ship.Landed,
            });
        }
        // Ring B of Saturn, on the side of the viewer.
        scan.Add(new ScanPoint
        {
            Id = "ort_ringe", Label = () => Loc.L("Saturnringe", "Saturn's rings"), Log = "ort_ringe", Radius = 1.5e7, Range = () => 9e8, Time = 2,
            Pos = () =>
            {
                if (g.World.Ref.Id != "saturn") return null;
                var ring = g.View.Pos with { Y = 0 };
                return ring.LengthSq < 1 ? null : ring.WithLength(1.05e8);
            },
            Enabled = () => g.Mode == "flight",
        });
    }
}
