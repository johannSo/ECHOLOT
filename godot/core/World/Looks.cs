namespace Echolot.Core.World;

// Port of src/world/looks.ts; the fields are described at SurfaceLook in src/render/terrain.ts. The numbers live in Data/looks.json.

/// <summary>Scattered rocks: model below assets/, blocks over 1 m per m², exponent, clumping, tint towards the ground, brightness, dust cover.</summary>
public sealed record RockLook(string Glb, double K, double Exp, double Clump, double Tint, double Gain, double Dust);

/// <summary>Look from a few km up to orbit; has no effect on the ground.</summary>
public sealed record AerialLook(double N, double Grain, double Map, double Cav, double Dark, double Sat, double[] Hue);

public sealed record SurfaceLook
{
    public required string Base { get; init; }
    public required string Second { get; init; }
    public required string Rock { get; init; }
    public double BaseSize { get; init; }
    public double SecondSize { get; init; }
    public double RockSize { get; init; }
    public double Lunar { get; init; }
    public double Rough { get; init; }
    public double Spec { get; init; }
    public required double[] Tint { get; init; }
    public double TintMix { get; init; }
    public double SecondBias { get; init; }
    public double RockSlope { get; init; }
    public double Bump { get; init; }
    public double Sss { get; init; }
    public double Saturation { get; init; }
    /// <summary>"crater", "ice" or "rock".</summary>
    public required string Relief { get; init; }
    public double ReliefK { get; init; }
    public required double[] Bright { get; init; }
    public required double[] Dark { get; init; }
    public double Glint { get; init; }
    public required double[] Wet { get; init; }
    public double Contrast { get; init; }
    public double ReliefA { get; init; }
    public double Far { get; init; }
    public RockLook? Rocks { get; init; }
    public required double[] TintA { get; init; }
    public required double[] TintB { get; init; }
    public required double[] Tone { get; init; }
    public required double[] SkyTint { get; init; }
    public required double[] Strata { get; init; }
    public required double[] Cast { get; init; }
    public AerialLook? Aerial { get; init; }
    public double Salt { get; init; }
}

public static class Looks
{
    private static readonly Dictionary<string, SurfaceLook> ByStyle = WorldData.Read<Dictionary<string, SurfaceLook>>("looks.json");

    public static SurfaceLook Get(string? style) => ByStyle.GetValueOrDefault(style ?? "ice") ?? ByStyle["ice"];
}
