namespace Echolot.Core.World;

/// <summary>
/// Meshes of globes, rings and auroras from src/render. Three numbers per point, which are no places: the vertex shaders
/// make places of them, relative to the camera and therefore exact at every distance.
/// </summary>
public static class BodyMeshes
{
    private const int GlobeRings = 96, GlobeSegments = 256, RingSegments = 720;
    private const int AuroraSegments = 1400, AuroraBands = 3, AuroraSteps = 5;

    /// <summary>capGeometry in globe.ts: ring 0…1 (point below the camera to horizon), cosine, sine. step 4: for small discs.</summary>
    public static (float[] Points, int[] Indices) Globe(int step = 1)
    {
        int rings = GlobeRings / step, segments = GlobeSegments / (step > 1 ? 2 : 1), row = segments + 1;
        var points = new float[(rings + 1) * row * 3];
        var o = 0;
        for (var i = 0; i <= rings; i++)
        {
            for (var j = 0; j <= segments; j++)
            {
                var a = (double)(j % segments) / segments * Math.PI * 2;
                points[o++] = (float)((double)i / rings);
                points[o++] = (float)Math.Cos(a);
                points[o++] = (float)Math.Sin(a);
            }
        }
        var indices = new int[rings * segments * 6];
        o = 0;
        for (var i = 0; i < rings; i++)
        {
            for (var j = 0; j < segments; j++)
            {
                int a = i * row + j, b = a + row;
                foreach (var k in (ReadOnlySpan<int>)[a, b, a + 1, a + 1, b, b + 1]) indices[o++] = k;
            }
        }
        return (points, indices);
    }

    /// <summary>geom in rings.ts: 0 = inner, 1 = outer edge, cosine, sine.</summary>
    public static (float[] Points, int[] Indices) Ring()
    {
        var points = new float[(RingSegments + 1) * 6];
        var indices = new int[RingSegments * 6];
        for (var i = 0; i <= RingSegments; i++)
        {
            var a = (double)(i % RingSegments) / RingSegments * Math.PI * 2;
            float c = (float)Math.Cos(a), s = (float)Math.Sin(a);
            foreach (var (k, value) in (ReadOnlySpan<(int, float)>)[(0, 0), (1, c), (2, s), (3, 1), (4, c), (5, s)]) points[i * 6 + k] = value;
            if (i == RingSegments) break;
            var from = i * 2;
            var o = i * 6;
            foreach (var k in (ReadOnlySpan<int>)[from, from + 1, from + 2, from + 2, from + 1, from + 3]) indices[o++] = k;
        }
        return (points, indices);
    }

    /// <summary>geom in aurora.ts: angle around the oval, height 0…1 (denser below), curtain 0 to 2.</summary>
    public static (float[] Points, int[] Indices) Aurora()
    {
        const int row = AuroraSteps + 1;
        var points = new float[AuroraBands * (AuroraSegments + 1) * row * 3];
        var indices = new int[AuroraBands * AuroraSegments * AuroraSteps * 6];
        int p = 0, o = 0;
        for (var band = 0; band < AuroraBands; band++)
        {
            for (var i = 0; i <= AuroraSegments; i++)
            {
                for (var j = 0; j <= AuroraSteps; j++)
                {
                    points[p++] = (float)((double)i / AuroraSegments * Math.PI * 2);
                    points[p++] = (float)Math.Pow((double)j / AuroraSteps, 1.5);
                    points[p++] = band;
                    if (i == AuroraSegments || j == AuroraSteps) continue;
                    var q = band * (AuroraSegments + 1) * row + i * row + j;
                    foreach (var k in (ReadOnlySpan<int>)[q, q + row, q + 1, q + 1, q + row, q + row + 1]) indices[o++] = k;
                }
            }
        }
        return (points, indices);
    }
}
