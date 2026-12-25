using System.Text.Json.Nodes;
using Echolot.Core.Maths;

namespace Echolot.Core.World;

/// <summary>
/// Port of loadExtras in src/render/terrain.ts and of the file names in Game.detail: which pictures the ground of a body
/// needs, and the numbers the two manifests give for them. All paths lie below assets/.
/// </summary>
public sealed record GroundPictures
{
    /// <summary>Mean linear brightness of the neutral grain, for the case that its pictures are missing.</summary>
    public const double Neutral = 0.2122;

    public required string Map { get; init; }
    /// <summary>Linear albedo = map · Gain.</summary>
    public required double Gain { get; init; }
    public required string Relief { get; init; }
    /// <summary>The three layers of the grain: first ground, second ground, bare rock. Empty without grain.</summary>
    public required string[] Albedo { get; init; }
    public required string[] Normal { get; init; }
    /// <summary>Occlusion, roughness and, in blue, the height.</summary>
    public required string[] Orm { get; init; }
    /// <summary>Mean brightness, edge in m and height in m of the three layers.</summary>
    public required double[] Means { get; init; }
    public required double[] Sizes { get; init; }
    public required double[] Ranges { get; init; }

    /// <param name="body">Id of the body.</param>
    /// <param name="look">Its ground.</param>
    /// <param name="bodies">bodies/manifest.json.</param>
    /// <param name="surfaces">surface/manifest.json; null = ground without grain.</param>
    public static GroundPictures Of(string body, SurfaceLook look, JsonNode bodies, JsonNode? surfaces)
    {
        var colour = (bodies[body] ?? bodies["bodies"]?[body])?["color"] ?? throw new InvalidDataException("no map of " + body);
        var file = colour["file"]!.GetValue<string>();
        var sets = surfaces?["sets"] ?? surfaces;
        string[] names = sets is null ? [] : [look.Base, look.Second, look.Rock];
        double[] wanted = [look.BaseSize, look.SecondSize, look.RockSize];
        double[] means = [Neutral, Neutral, Neutral], sizes = [2, 2, 4], ranges = [0.03, 0.03, 0.1];
        for (var i = 0; i < names.Length; i++)
        {
            var set = sets![names[i]] ?? throw new InvalidDataException("no surface " + names[i]);
            means[i] = Number(set, "albedoMeanLinear", 0.214);
            sizes[i] = wanted[i] > 0 ? wanted[i] : Number(set, "tileMeters", sizes[i]);
            ranges[i] = Number(set, "heightRangeMeters", ranges[i]);
        }
        string[] Files(string kind) => Array.ConvertAll(names, n => PathOf(sets![n]!, n, kind));
        return new GroundPictures
        {
            Map = "bodies/" + (file.Contains('/') ? file : body + "/" + file),
            Gain = Number(colour, "albedoScale", 1),
            Relief = $"terrain/relief_{look.Relief}.webp",
            Albedo = Files("albedo"),
            Normal = Files("normal"),
            Orm = Files("orm"),
            Means = means,
            Sizes = sizes,
            Ranges = ranges,
        };
    }

    private static double Number(JsonNode set, string key, double other) => set[key]?.GetValue<double>() ?? other;

    private static string PathOf(JsonNode set, string name, string kind)
    {
        var file = set[kind]?.GetValue<string>() ?? $"{name}_{kind}.webp";
        return file.Contains('/') ? file : "surface/" + file;
    }
}

/// <summary>A number of a shader: one to four components.</summary>
public readonly record struct GroundUniform(string Name, params double[] Value);

/// <summary>
/// Port of setLook and of the uniforms in the constructor of src/render/terrain.ts: how the look of a ground is packed into
/// the numbers of its shaders (shaders/terrain.gdshaderinc). No body has a shader of its own; everything that tells one
/// ground from another is in here.
/// </summary>
public static class GroundLook
{
    /// <summary>uSea of a body without a sea.</summary>
    public const double NoSea = -1e9;

    /// <summary>Ground coordinates wrap after this many m.</summary>
    private const double Wrap = 1024;

    /// <summary>What rocks and places share with the ground, beside the map (uMap) itself.</summary>
    public static GroundUniform[] Shared(SurfaceLook l, double mapGain) =>
    [
        new("uMapGain", mapGain),
        new("uL1", l.Lunar, l.Rough, l.Spec, l.Bump),
        new("uL2", l.SecondBias, l.RockSlope, l.Sss, l.Saturation),
        new("uTint", l.Tint[0], l.Tint[1], l.Tint[2], l.TintMix),
        new("uBright", l.Bright),
        new("uDark", l.Dark),
        new("uCast", l.Cast),
    ];

    /// <summary>What only the ground itself and patches of it need, beside the pictures of its grain (uDetA, uDetN, uRelief).</summary>
    public static GroundUniform[] Ground(SurfaceLook l, double[] sizes, double[] means, double[] ranges, double? seaLevel) =>
    [
        new("uSizes", Array.ConvertAll(sizes, Fitting)),
        new("uMeans", means),
        new("uRange", ranges),
        new("uSea", seaLevel ?? NoSea),
        new("uL3", l.ReliefK, l.Glint, l.Contrast * 0.55, FinestOctave(l.Relief)),
        new("uTintA", l.TintA),
        new("uTintB", l.TintB),
        new("uSkyTint", l.SkyTint),
        new("uStrata", l.Strata),
        new("uSalt", l.Salt),
        new("uWet", l.Wet[0], l.Wet[1], l.ReliefA, l.Far),
    ];

    /// <summary>uR of the scattered rocks: tint towards the ground, dust on top, brightness.</summary>
    public static GroundUniform Rocks(RockLook l) => new("uR", l.Tint, l.Dust, l.Gain, 0);

    /// <summary>Grain repeats a whole number of times on the 1024 m after which the coordinates wrap.</summary>
    public static double Fitting(double size) => Wrap / Math.Max(1, Math.Round(Wrap / size, MidpointRounding.AwayFromZero));

    /// <summary>Finest octave the relief picture is used for, as log2 of m: finer ones would double the drawing of the grain.</summary>
    private static double FinestOctave(string relief) => relief switch
    {
        "crater" => 1,
        "rock" => 1.6,
        _ => 2.6,
    };

    /// <summary>Share 0…1 of the look from a height: from 250 m to 5 km it comes, near orbit height it goes.</summary>
    public static double AerialShare(double height, double radius) =>
        MathX.Smoothstep(250, 5000, height) * (1 - MathX.Smoothstep(0.6 * radius, 1.4 * radius, height));
}

/// <summary>uFern and uFern2: slope, grain of the relief, contrast of the map − 1, cavity; depth of dark units, weight, saturation − 1.</summary>
public readonly record struct AerialUniforms(double Slope, double Grain, double Map, double Cavity, double Dark, double Weight, double Saturation)
{
    /// <summary>On the ground, and on bodies without a look from a height.</summary>
    public static readonly AerialUniforms None = new(0, 1, 0, 0, 0, 0, 0);

    public static AerialUniforms Of(AerialLook? a, double share) => a is null || share <= 0
        ? None
        : new(share * a.N, 1 + share * (a.Grain - 1), share * (a.Map - 1), share * a.Cav, share * a.Dark, share, a.Sat - 1);
}
