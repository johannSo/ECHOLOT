using Echolot.Core.Maths;
using Echolot.Core.World;
using Echolot.Core.World.Sites;
using static Echolot.Core.Game.DiveLayout;

namespace Echolot.Core.Game;

/// <summary>
/// Port of the calculating part of src/entities/dive/ceiling.ts: how low the ice hangs. Tiles of 60 m (two kinds, the
/// models props/ice_ceiling_a and _b) lie on the large shape of <see cref="CeilingLarge"/>. Collisions, the camera and the
/// grazers go by this raster; the picture bends the tiles with the same functions.
/// </summary>
public sealed class IceUnderside
{
    /// <summary>Side of a tile in m, cells of the raster per side, radius of the shaft.</summary>
    public const double Side = 60;
    public const int Cells = 240;
    public const double ShaftR = 1.95;
    private const double Half = Side / 2;
    private const int Points = Cells + 1;

    private readonly float[][] _heights;

    /// <param name="a">Unpacked props/ice_ceiling_a.glb</param>
    /// <param name="b">Unpacked props/ice_ceiling_b.glb</param>
    /// <remarks>Works on any thread.</remarks>
    public IceUnderside(GlbFile a, GlbFile b) => _heights = [Raster(a.Mesh("ceiling")), Raster(b.Mesh("ceiling"))];

    /// <summary>Kind of the tile (0 = a, 1 = b) in the column i and row j.</summary>
    public static int Which(int i, int j) => i == 0 && j == 0 ? 1 : i == 2 && j == -15 ? 0 : Hash(i * 7 + 3, j * 13 + 5) > 0.5 ? 1 : 0;

    /// <summary>Height of the lower side of the ice (local y).</summary>
    public double HeightAt(double x, double z)
    {
        double i = MathX.Round(x / Side), j = MathX.Round(z / Side);
        var heights = _heights[Which((int)i, (int)j)];
        double u = (x - i * Side + Half) / Side * Cells, v = (z - j * Side + Half) / Side * Cells;
        var a = Math.Min(Cells - 1, Math.Max(0, (int)Math.Floor(u)));
        var b = Math.Min(Cells - 1, Math.Max(0, (int)Math.Floor(v)));
        double f = u - a, g = v - b;
        var o = b * Points + a;
        var t = (heights[o] * (1 - f) + heights[o + 1] * f) * (1 - g) + (heights[o + Points] * (1 - f) + heights[o + Points + 1] * f) * g;
        return t * TileFlat(x, z) + CeilingLarge(x, z);
    }

    /// <summary>Lower side of a tile as heights: the lowest point of the triangles at every corner of the raster.</summary>
    private static float[] Raster(MeshData mesh)
    {
        const double k = Cells / Side;
        var p = mesh.Positions;
        var index = mesh.Indices;
        var heights = new float[Points * Points];
        Array.Fill(heights, 1e9f);
        for (var t = 0; t < index.Count; t += 3)
        {
            int a = index[t] * 3, b = index[t + 1] * 3, c = index[t + 2] * 3;
            double ax = (p[a] + Half) * k, az = (p[a + 2] + Half) * k;
            double bx = (p[b] + Half) * k, bz = (p[b + 2] + Half) * k;
            double cx = (p[c] + Half) * k, cz = (p[c + 2] + Half) * k;
            double ay = p[a + 1], by = p[b + 1], cy = p[c + 1];
            var area = (bx - ax) * (cz - az) - (cx - ax) * (bz - az);
            if (Math.Abs(area) < 1e-9) continue;
            var x0 = Math.Max(0, (int)Math.Ceiling(Math.Min(ax, Math.Min(bx, cx)) - 0.01));
            var x1 = Math.Min(Cells, (int)Math.Floor(Math.Max(ax, Math.Max(bx, cx)) + 0.01));
            var z0 = Math.Max(0, (int)Math.Ceiling(Math.Min(az, Math.Min(bz, cz)) - 0.01));
            var z1 = Math.Min(Cells, (int)Math.Floor(Math.Max(az, Math.Max(bz, cz)) + 0.01));
            for (var z = z0; z <= z1; z++)
            {
                for (var x = x0; x <= x1; x++)
                {
                    var u = ((x - ax) * (cz - az) - (cx - ax) * (z - az)) / area;
                    var v = ((bx - ax) * (z - az) - (x - ax) * (bz - az)) / area;
                    if (u < -0.02 || v < -0.02 || u + v > 1.02) continue;
                    var y = ay + (by - ay) * u + (cy - ay) * v;
                    var o = z * Points + x;
                    if (y < heights[o]) heights[o] = (float)y;
                }
            }
        }
        for (var pass = 0; pass < 8; pass++) FillHoles(heights);
        return heights;
    }

    /// <summary>Corners no triangle has reached take the height of a neighbour.</summary>
    private static void FillHoles(float[] heights)
    {
        for (var i = 0; i < heights.Length; i++)
        {
            if (heights[i] <= 1e8f) continue;
            int x = i % Points, z = i / Points;
            if (x + 1 < Points && heights[i + 1] < 1e8f) heights[i] = heights[i + 1];
            else if (x > 0 && heights[i - 1] < 1e8f) heights[i] = heights[i - 1];
            else if (z + 1 < Points && heights[i + Points] < 1e8f) heights[i] = heights[i + Points];
            else if (z > 0 && heights[i - Points] < 1e8f) heights[i] = heights[i - Points];
        }
    }
}
