using Echolot.Core.Maths;
using static Echolot.Core.Game.DiveLayout;

namespace Echolot.Core.World.Lake;

/// <summary>
/// Port of the clouds in the class Snow of src/entities/dive/snow.ts: marine snow as two clouds repeated around the camera,
/// one close and dense, one far and loose.
/// </summary>
public static class LakeSnow
{
    /// <param name="Box">Side of the cube that repeats (m).</param>
    /// <param name="Positions">Three numbers per flake, 0…Box.</param>
    /// <param name="Sizes">Size (m) and a random number per flake.</param>
    public sealed record Cloud(double Box, float[] Positions, float[] Sizes)
    {
        public int Count => Positions.Length / 3;
    }

    /// <summary>Share of the flakes per quality level.</summary>
    public static double Density(string quality) => quality switch { "hoch" => 1, "mittel" => 0.7, _ => 0.4 };

    public static Cloud[] Clouds(double density) => [Make(density * 2600, 9, 0.0032), Make(density * 5200, 34, 0.0085)];

    private static Cloud Make(double count, int box, double size)
    {
        var n = (int)MathX.Round(count);
        var positions = new float[n * 3];
        var sizes = new float[n * 2];
        for (var i = 0; i < n; i++)
        {
            for (var k = 0; k < 3; k++) positions[i * 3 + k] = (float)(Hash(i, 1 + k + box) * box);
            var h = Hash(i, 4 + box);
            sizes[i * 2] = (float)(size * (0.45 + 0.7 * h + 3.2 * Math.Max(0, h - 0.93) * 14));
            sizes[i * 2 + 1] = (float)Hash(i, 5 + box);
        }
        return new Cloud(box, positions, sizes);
    }
}
