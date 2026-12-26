namespace Echolot.Core.Game;

/// <summary>Meshes of src/render/ring.ts: strips on the ground, shells of the rolling wall, grains. The shaders make places of them.</summary>
public static class DustRingMesh
{
    /// <summary>Grains of the rolling ring, and of each of the four blows.</summary>
    public const int RingGrains = 1300, BlowGrains = 130, AllGrains = RingGrains + 4 * BlowGrains;
    private const int Segments = 168;

    /// <summary>Shells of the wall: distance behind the front in m, height in m, density.</summary>
    private static readonly (double Behind, double Height, double Density)[] Shells =
        [(0, 0.15, 0.6), (0.05, 0.19, 0.9), (0.12, 0.2, 0.85), (0.2, 0.185, 0.65), (0.3, 0.16, 0.42), (0.42, 0.12, 0.22)];

    /// <summary>Strips on the ground: distance behind the front (negative = ahead), dust lying there, shadow of the wall.</summary>
    private static readonly (double Behind, double Veil, double Shade)[] Strips =
        [(-0.3, 0, 0), (-0.06, 0.05, 0.34), (0.15, 0.3, 0.42), (0.45, 0.62, 0.34), (0.9, 0.5, 0.13), (1.7, 0.25, 0.04), (3.4, 0, 0)];

    /// <summary>
    /// Points: share of the circle, 0 below or 1 above, 0. Shells: distance behind the front, height, density, 1; for the
    /// strips distance, veil, shade, 0. The strips come first and the outer shells last, since nothing sorts them.
    /// </summary>
    public static (float[] Points, float[] Shells, int[] Indices) Wall()
    {
        const int row = Segments + 1;
        List<float> points = [], shells = [];
        List<int> indices = [];

        void Row(double top, double a, double b, double c, double kind)
        {
            for (var i = 0; i <= Segments; i++)
            {
                points.AddRange([(float)((double)i / Segments), (float)top, 0]);
                shells.AddRange([(float)a, (float)b, (float)c, (float)kind]);
            }
        }

        void Connect(int from)
        {
            for (var i = 0; i < Segments; i++)
            {
                int a = from + i, c = a + row;
                indices.AddRange([a, c, a + 1, a + 1, c, c + 1]);
            }
        }

        foreach (var (behind, veil, shade) in Strips) Row(0, behind, veil, shade, 0);
        for (var j = 0; j + 1 < Strips.Length; j++) Connect(j * row);
        for (var s = Shells.Length - 1; s >= 0; s--)
        {
            var from = points.Count / 3;
            var (behind, height, density) = Shells[s];
            Row(0, behind, height, density, 1);
            Row(1, behind, height, density, 1);
            Connect(from);
        }
        return ([.. points], [.. shells], [.. indices]);
    }

    /// <summary>Four random numbers per grain, and what throws it: 0 the rolling ring, 1 to 4 a blow. Always the same grains.</summary>
    public static (float[] Random, float[] Kinds) Grains()
    {
        var random = new float[AllGrains * 4];
        var kinds = new float[AllGrains];
        long s = 4711;
        for (var i = 0; i < AllGrains; i++)
        {
            for (var k = 0; k < 4; k++)
            {
                s = s * 16807 % 2147483647;
                random[i * 4 + k] = (float)(s / 2147483647.0);
            }
            kinds[i] = i < RingGrains ? 0 : 1 + (i - RingGrains) / BlowGrains;
        }
        return (random, kinds);
    }
}
