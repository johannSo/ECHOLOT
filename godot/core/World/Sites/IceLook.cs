namespace Echolot.Core.World.Sites;

/// <summary>Port of IceLook in src/entities/sites/icekit.ts: how the broken ice of a place looks. Colours are linear.</summary>
public sealed record IceLook
{
    public double[] Old { get; init; } = [0.78, 0.82, 0.86];
    public double[] Fresh { get; init; } = [0.50, 0.69, 0.84];
    public double[] Frost { get; init; } = [0.86, 0.88, 0.9];
    /// <summary>Colour at the foot and in veins.</summary>
    public double[] Stain { get; init; } = [0.42, 0.25, 0.16];
    /// <summary>Height of the stained foot in m, strength of the veins, frost on level faces 0…1, level bands 0…1.</summary>
    public double[] Amounts { get; init; } = [0.6, 0.4, 0.8, 0.2];
    public double Rough { get; init; } = 0.42;
    public double Specular { get; init; } = 0.9;
    /// <summary>Light scattered inside.</summary>
    public double Scatter { get; init; } = 0.5;
    /// <summary>Glow of the edges.</summary>
    public double Edge { get; init; } = 1;
    public double Glint { get; init; } = 0.8;
    /// <summary>In a crevice: height of its edge in the axes of the place, and loss of light from the sky per metre below it.</summary>
    public (double Edge, double Loss) Pit { get; init; } = (-1e6, 0);

    /// <summary>The numbers of iceMaterial.</summary>
    public GroundUniform[] Uniforms() =>
    [
        new("uOld", Old),
        new("uFresh", Fresh),
        new("uFrost", Frost),
        new("uStain", Stain),
        new("uK", Amounts),
        new("uS", Rough, Specular, Scatter, Edge),
        new("uGl", Glint),
        new("uPit", Pit.Edge, Pit.Loss),
    ];
}
