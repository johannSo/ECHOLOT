namespace Echolot.Core.World;

/// <summary>A layer of cloud by its German name, as in the browser version, which shows it nowhere. Heights in m.</summary>
public sealed record CloudLayer(string Name, double From, double To);

/// <summary>Numbers of the clouds of one world as a volume (VolLook in src/render/clouds.ts). Heights above the ellipsoid in m.</summary>
public sealed record CloudLook
{
    public required string Id { get; init; }
    /// <summary>The deep deck, which nothing shines through; base of the clouds; upper end of everything.</summary>
    public required double Floor { get; init; }
    public required double Base { get; init; }
    public required double Top { get; init; }
    /// <summary>Lowest and highest mean top of the clouds, and how much higher towers rise.</summary>
    public required double H0 { get; init; }
    public required double H1 { get; init; }
    public required double Tower { get; init; }
    /// <summary>Extinction in 1/m, depth of the soft edge, how far coarse and fine noise move the skin.</summary>
    public required double Ext { get; init; }
    public required double Soft { get; init; }
    public required double D1 { get; init; }
    public required double D2 { get; init; }
    /// <summary>Periods: coarse and fine noise, cells.</summary>
    public required double P1 { get; init; }
    public required double P2 { get; init; }
    public required double Pc { get; init; }
    /// <summary>How far the ray goes.</summary>
    public required double Far { get; init; }
    /// <summary>Below In0 the volume is complete, above In1 there is only the globe.</summary>
    public required double In0 { get; init; }
    public required double In1 { get; init; }
    public required double[] Hi { get; init; }
    public required double[] Lo { get; init; }
    public required double[] Deep { get; init; }
    /// <summary>Colour of the high haze.</summary>
    public required double[] Air { get; init; }
    /// <summary>Haze in the gaps in 1/m.</summary>
    public required double Haze { get; init; }
    /// <summary>Cover and height of the cirrus.</summary>
    public required double Cir { get; init; }
    public required double CirH { get; init; }
    public required double Cover { get; init; }
    /// <summary>Relief of the eddies in m, share of anvils 0…1.</summary>
    public required double Rel { get; init; }
    public required double Anv { get; init; }
    public required CloudLayer[] Layers { get; init; }
}

/// <summary>Port of the table VOL in src/render/clouds.ts.</summary>
public static class CloudLooks
{
    /// <summary>An array, not an interface: going through it allocates nothing.</summary>
    public static readonly CloudLook[] All =
    [
        new()
        {
            Id = "jupiter", Floor = -46e3, Base = -18e3, Top = 46e3, H0 = -19e3, H1 = 7e3, Tower = 27e3,
            Ext = 1.1e-3, Soft = 2600, D1 = 15e3, D2 = 5200, P1 = 86e3, P2 = 15.5e3, Pc = 210e3, Rel = 5200,
            Far = 850e3, In0 = 110e3, In1 = 400e3, Haze = 5e-6, Cir = 0.16, CirH = 40e3, Cover = 0.44, Anv = 1,
            Hi = [1.07, 0.98, 0.83], Lo = [0.82, 0.55, 0.35], Deep = [0.42, 0.25, 0.14], Air = [1.04, 0.93, 0.78],
            Layers = [new("Dunst", 20e3, 60e3), new("Ammoniakeis-Wolken", -20e3, 13e3), new("Ammoniumhydrogensulfid-Deck", -46e3, -36e3)],
        },
        new()
        {
            Id = "saturn", Floor = -58e3, Base = -34e3, Top = 44e3, H0 = -22e3, H1 = 10e3, Tower = 22e3,
            Ext = 5e-4, Soft = 6000, D1 = 17e3, D2 = 4200, P1 = 118e3, P2 = 21e3, Pc = 330e3, Rel = 4200,
            Far = 900e3, In0 = 120e3, In1 = 420e3, Haze = 1.1e-5, Cir = 0.22, CirH = 38e3, Cover = 0.53, Anv = 0.5,
            Hi = [1.05, 1.0, 0.92], Lo = [0.86, 0.72, 0.52], Deep = [0.55, 0.40, 0.24], Air = [1.02, 0.98, 0.86],
            Layers = [new("Troposphärendunst", 10e3, 60e3), new("Ammoniakeis-Wolken", -34e3, 10e3)],
        },
        new()
        {
            Id = "uranus", Floor = -44e3, Base = -30e3, Top = 30e3, H0 = -16e3, H1 = 4e3, Tower = 7e3,
            Ext = 4e-4, Soft = 6000, D1 = 11e3, D2 = 3000, P1 = 105e3, P2 = 19e3, Pc = 300e3, Rel = 2200,
            Far = 520e3, In0 = 100e3, In1 = 360e3, Haze = 1.3e-5, Cir = 0.12, CirH = 26e3, Cover = 0.58, Anv = 0,
            Hi = [1.02, 1.03, 1.03], Lo = [0.84, 0.95, 0.97], Deep = [0.30, 0.52, 0.58], Air = [0.70, 1.0, 1.12],
            Layers = [new("Methandunst", 0, 40e3), new("Methaneis-Wolken", -30e3, 4e3)],
        },
        new()
        {
            Id = "neptune", Floor = -46e3, Base = -26e3, Top = 48e3, H0 = -20e3, H1 = 5e3, Tower = 18e3,
            Ext = 6e-4, Soft = 3800, D1 = 13e3, D2 = 3400, P1 = 92e3, P2 = 17e3, Pc = 240e3, Rel = 3600,
            Far = 520e3, In0 = 100e3, In1 = 360e3, Haze = 9e-6, Cir = 0.55, CirH = 42e3, Cover = 0.48, Anv = 0.35,
            Hi = [1.08, 1.06, 1.05], Lo = [0.80, 0.93, 1.0], Deep = [0.20, 0.40, 0.52], Air = [0.74, 0.97, 1.16],
            Layers = [new("Methan-Zirren", 36e3, 48e3), new("Methaneis-Wolken", -26e3, 5e3)],
        },
        new()
        {
            Id = "venus", Floor = 30e3, Base = 47.5e3, Top = 88e3, H0 = 47.5e3, H1 = 66e3, Tower = 0,
            Ext = 1.5e-3, Soft = 1, D1 = 1, D2 = 1, P1 = 23e3, P2 = 5.3e3, Pc = 74e3, Rel = 0,
            Far = 420e3, In0 = 150e3, In1 = 420e3, Haze = 2e-5, Cir = 0, CirH = 0, Cover = 0.5, Anv = 0,
            Hi = [1.0, 0.87, 0.65], Lo = [1.0, 0.73, 0.42], Deep = [0.80, 0.55, 0.27], Air = [1, 1, 1],
            Layers = [new("Oberer Dunst", 70e3, 90e3), new("Obere Wolken", 56.5e3, 70e3), new("Mittlere Wolken", 50.5e3, 56.5e3), new("Untere Wolken", 47.5e3, 50.5e3)],
        },
    ];

    /// <summary>Null: this world has no clouds as a volume.</summary>
    public static CloudLook? Find(string id)
    {
        foreach (var look in All) if (look.Id == id) return look;
        return null;
    }

    /// <summary>Name of the layer at a height, or null.</summary>
    public static string? LayerAt(string id, double altitude)
    {
        if (Find(id) is not { } look) return null;
        foreach (var layer in look.Layers) if (altitude >= layer.From && altitude < layer.To) return layer.Name;
        return null;
    }
}
