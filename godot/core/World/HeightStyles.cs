namespace Echolot.Core.World;

// Port of CFG in src/world/height.ts.

/// <summary>Procedural detail of a kind of surface.</summary>
/// <param name="Amp100">Amplitude at a wavelength of 100 m.</param>
/// <param name="Hurst">Growth of the amplitude with the wavelength.</param>
/// <param name="L0">Longest wavelength in m.</param>
/// <param name="Craters">Probability of craters per cell.</param>
/// <param name="DepthRatio">Depth to diameter of fresh craters.</param>
/// <param name="Fresh">Exponent of the age distribution.</param>
/// <param name="ComplexFrom">Diameter from which craters have a flat floor and a central peak.</param>
/// <param name="Rays">Probability of ray craters.</param>
/// <param name="Secondary">Probability of secondary craters.</param>
/// <param name="Mottle">Albedo mottling.</param>
/// <param name="CraterAlbedo">Brightness of fresh craters.</param>
/// <param name="MinCrater">Smallest cell size in m.</param>
/// <param name="Fine">Factor of the waves below about 400 m: battered ground is smooth between the craters.</param>
internal sealed record HeightStyle(
    double Amp100, double Hurst, double L0, double Craters, double DepthRatio, double Fresh, double ComplexFrom,
    double Rays, double Secondary, double Mottle, double CraterAlbedo, double MinCrater, double Fine = 1)
{
    public static HeightStyle Get(string style) => All.GetValueOrDefault(style) ?? All["ice"];

    private static readonly Dictionary<string, HeightStyle> All = new()
    {
        ["moon"] = new(1.6, 0.9, 5200, 0.62, 0.2, 2.6, 15000, 0.3, 0.7, 0.1, 1, 2.6, 0.45),
        ["mercury"] = new(1.7, 0.9, 5200, 0.6, 0.19, 2.4, 10000, 0.34, 0.8, 0.12, 1, 2.6, 0.45),
        ["callisto"] = new(1.5, 0.9, 6000, 0.34, 0.15, 2.6, 3000, 0.12, 0.3, 0.18, 0.9, 9, 0.6),
        ["ganymede"] = new(1.8, 0.9, 6000, 0.24, 0.17, 2.2, 3000, 0.24, 0.4, 0.14, 1, 5, 0.6),
        ["mars"] = new(1.5, 0.92, 5200, 0.2, 0.17, 2.6, 7000, 0.05, 0.2, 0.17, 0.35, 5, 0.5),
        ["io"] = new(0.8, 0.85, 6000, 0, 0, 1, 1e9, 0, 0, 0.22, 0, 5),
        ["europa"] = new(1.0, 0.8, 5000, 0.02, 0.15, 1.4, 3000, 0.05, 0.25, 0.1, 0.5, 14),
        ["titan"] = new(0.9, 0.98, 6000, 0, 0, 1, 1e9, 0, 0, 0.16, 0, 5),
        ["enceladus"] = new(1.3, 0.86, 1700, 0.16, 0.17, 1.8, 1e9, 0, 0, 0.06, 0.15, 14),
        ["miranda"] = new(2.2, 0.94, 1700, 0.42, 0.18, 2, 1e9, 0.12, 0.2, 0.1, 0.6, 5, 0.6),
        ["triton"] = new(0.75, 0.88, 4000, 0.05, 0.15, 1.6, 4000, 0, 0, 0.13, 0.3, 14, 0.55),
        ["ice"] = new(1.8, 0.92, 2500, 0.5, 0.18, 2, 8000, 0.2, 0.2, 0.1, 0.6, 5, 0.6),
    };
}
