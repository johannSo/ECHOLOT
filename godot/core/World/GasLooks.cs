namespace Echolot.Core.World;

/// <summary>
/// Look of a world of clouds. The globe (distant) and the volume (inside the clouds) read the same numbers, so that nothing
/// jumps during the descent. Three scales of structure: about 18000, 4000 and 800 km on Jupiter.
/// </summary>
public sealed record GasLook
{
    public required string Id { get; init; }
    /// <summary>Tiles around the equator, one per scale.</summary>
    public required double[] N { get; init; }
    /// <summary>Width of a tile by its height.</summary>
    public required double[] A { get; init; }
    public required double[] Amp { get; init; }
    /// <summary>The structure follows the eddies of the map.</summary>
    public double Shear { get; init; }
    /// <summary>Exponent of Minnaert's law: how dark the edge of the disc is.</summary>
    public double MinK { get; init; }
    /// <summary>Tint of low and of high clouds.</summary>
    public required double[] Lo { get; init; }
    public required double[] Hi { get; init; }
    public double Relief { get; init; }
    public double Jets { get; init; }
    public double Saturation { get; init; }
    /// <summary>Correction of the colours of the map.</summary>
    public required double[] Gain { get; init; }
    /// <summary>Light on the night side.</summary>
    public double Night { get; init; }
    /// <summary>Height of the visible clouds above the radius of the body in m.</summary>
    public double Deck { get; init; }
    /// <summary>Map for the distance, and a sharp one for close up (only Jupiter has one).</summary>
    public string Map { get; init; } = "color.webp";
    public string? FineMap { get; init; }
}

/// <summary>Port of the tables GAS, DECK, LO and HI in src/render/gas.ts.</summary>
public static class GasLooks
{
    public static readonly IReadOnlyList<GasLook> All =
    [
        new()
        {
            Id = "jupiter", N = [24, 112, 549], A = [2, 1.5, 1], Amp = [0.05, 0.14, 0.26], Shear = 2.2, MinK = 0.94, Lo = [0.62, 0.46, 0.34], Hi = [1.10, 1.09, 1.08],
            Relief = 0.9, Jets = 17, Saturation = 1.24, Gain = [1, 0.985, 0.97], Night = 1e-5, Map = "color_2k.webp", FineMap = "color.ktx2",
        },
        new()
        {
            Id = "saturn", N = [18, 84, 457], A = [3.4, 2.4, 1.2], Amp = [0.045, 0.06, 0.09], Shear = 1.2, MinK = 0.90, Lo = [0.72, 0.60, 0.44], Hi = [1.05, 1.04, 1.03],
            Relief = 0.25, Jets = 11, Saturation = 1.18, Gain = [1, 1, 1], Night = 1.3e-3,
        },
        new()
        {
            Id = "uranus", N = [10, 40, 199], A = [4, 3, 1.5], Amp = [0.012, 0.016, 0.05], Shear = 0.4, MinK = 0.86, Lo = [0.8, 0.9, 0.92], Hi = [1.03, 1.02, 1.02],
            Relief = 0.08, Jets = 4, Saturation = 2.3, Gain = [1.08, 1.0, 0.99], Night = 1e-4,
        },
        new()
        {
            Id = "neptune", N = [10, 44, 193], A = [3.4, 2.6, 1.3], Amp = [0.025, 0.035, 0.07], Shear = 0.7, MinK = 0.97, Lo = [0.84, 0.91, 0.96], Hi = [1.05, 1.03, 1.02],
            Relief = 0.14, Jets = 5, Saturation = 2.0, Gain = [0.99, 0.955, 1.10], Night = 1e-4,
        },
        new()
        {
            Id = "venus", N = [7, 34, 170], A = [2.6, 2.4, 1.6], Amp = [0.02, 0.03, 0.06], Shear = 1.0, MinK = 0.92, Lo = [0.93, 0.86, 0.68], Hi = [1.02, 1.02, 1.03],
            Relief = 0.10, Jets = 2, Saturation = 1.35, Gain = [1.04, 1, 0.92], Night = 2e-5, Deck = 66e3,
        },
    ];

    private static readonly Dictionary<string, GasLook> ById = All.ToDictionary(l => l.Id);

    public static GasLook Get(string id) => ById[id];
    public static GasLook? Find(string id) => ById.GetValueOrDefault(id);
}
