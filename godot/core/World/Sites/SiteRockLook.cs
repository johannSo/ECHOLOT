namespace Echolot.Core.World.Sites;

/// <summary>
/// RockMatOpts of src/entities/sites/common.ts: how the rocks of a place look between their own pictures and the colour of
/// the ground. Null = as the scattered rocks of the body, or its ground.
/// </summary>
public sealed record SiteRockLook
{
    /// <summary>Mean linear brightness of the picture.</summary>
    public double Mean { get; init; } = 0.2;
    /// <summary>0 = colour of the picture, 1 = colour of the ground.</summary>
    public double? Tint { get; init; }
    public double? Dust { get; init; }
    public double? Gain { get; init; }
    /// <summary>Dust at the foot up to this height in m.</summary>
    public double Foot { get; init; } = 0.35;
    public double Bump { get; init; } = 1;
    /// <summary>Light scattered inside, for ice.</summary>
    public double? Scatter { get; init; }
    public double? Rough { get; init; }
    public double? Specular { get; init; }
    public double[] Color { get; init; } = [1, 1, 1];
    /// <summary>Against visible repetition: strength of the layers and their vertical scale in 1/m. Null = without.</summary>
    public (double Strength, double Scale)? Layers { get; init; }
    /// <summary>A place where water seeps out: middle in the axes of the place, and radius.</summary>
    public (double X, double Y, double Z, double Radius)? Wet { get; init; }

    /// <summary>Port of the numbers in rockMaterial.</summary>
    public GroundUniform[] Uniforms(SurfaceLook ground)
    {
        var rocks = ground.Rocks;
        var layers = Layers ?? (0, 1);
        var wet = Wet ?? (0, 0, 0, 1);
        return
        [
            new("uR", Tint ?? rocks?.Tint ?? 0.6, Dust ?? rocks?.Dust ?? 0.5, Gain ?? rocks?.Gain ?? 1, Foot),
            new("uR2", Mean, Bump, Scatter ?? ground.Sss * 0.7, 0),
            new("uSf", ground.Lunar * 0.75, Rough ?? ground.Rough, Specular ?? ground.Spec, 0),
            new("uCl", Color),
            new("uSt", layers.Strength, layers.Scale),
            new("uWet", wet.X, wet.Y, wet.Z, wet.Radius),
        ];
    }
}
