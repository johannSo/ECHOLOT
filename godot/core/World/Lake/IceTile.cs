using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World.Sites;
using static Echolot.Core.Game.DiveLayout;

namespace Echolot.Core.World.Lake;

/// <summary>
/// Port of Ceiling.bake in src/entities/dive/ceiling.ts: how a tile of ice is laid on the large shape of the ceiling. The
/// browser version bends every point of the model on the processor; here the shader does it (lake_ice.gdshaderinc) and reads
/// the same coarse grid from a texture. <see cref="Bend"/> is that shader in C#, for the tests.
/// </summary>
public sealed class IceTile
{
    /// <summary>Points of the grid per side, one more than the tile needs on either side, and metres between them.</summary>
    public const int Points = 33;
    public const double Spacing = 2;
    /// <summary>Tiles overlap a little.</summary>
    public const double Overlap = 1.003;
    private const double Half = IceUnderside.Side / 2;

    /// <summary>The large shape (m), and how near the way of the story is (0…1).</summary>
    public readonly float[] Heights = new float[Points * Points], Routes = new float[Points * Points];
    /// <summary>Middle of the tile.</summary>
    public double X { get; private set; }
    public double Z { get; private set; }
    /// <summary>At the wreck the relief of the tile is flattened.</summary>
    public bool AtWreck { get; private set; }
    /// <summary>Lowest and highest value of the large shape.</summary>
    public double Lowest { get; private set; }
    public double Highest { get; private set; }

    public void Shape(int i, int j)
    {
        (X, Z) = (i * IceUnderside.Side, j * IceUnderside.Side);
        AtWreck = MathX.Hypot(X - Nereus.X, Z - Nereus.Z) < 60;
        (Lowest, Highest) = (1e9, -1e9);
        for (var b = 0; b < Points; b++)
        {
            for (var a = 0; a < Points; a++)
            {
                double x = X - Half + (a - 1) * Spacing, z = Z - Half + (b - 1) * Spacing;
                var o = b * Points + a;
                Heights[o] = (float)CeilingLarge(x, z);
                var far = NearRoute(x, z).D / 15;
                Routes[o] = (float)Math.Exp(-(far * far));
                Lowest = Math.Min(Lowest, Heights[o]);
                Highest = Math.Max(Highest, Heights[o]);
            }
        }
    }

    private static double Sample(float[] field, double x, double z)
    {
        double u = (x + Half) / Spacing + 1, v = (z + Half) / Spacing + 1;
        var a = Math.Min(Points - 2, Math.Max(0, (int)Math.Floor(u)));
        var b = Math.Min(Points - 2, Math.Max(0, (int)Math.Floor(v)));
        double f = u - a, g = v - b;
        var o = b * Points + a;
        return (field[o] * (1 - f) + field[o + 1] * f) * (1 - g) + (field[o + Points] * (1 - f) + field[o + Points + 1] * f) * g;
    }

    /// <summary>A point of the model and its normal on the tile, relative to the middle of the tile, and how near the way is.</summary>
    public (DVec3 Position, DVec3 Normal, double Route) Bend(in DVec3 p, in DVec3 n)
    {
        var flat = AtWreck ? TileFlat(p.X + X, p.Z + Z) : 1;
        var slopeX = (Sample(Heights, p.X + 0.7, p.Z) - Sample(Heights, p.X - 0.7, p.Z)) / 1.4;
        var slopeZ = (Sample(Heights, p.X, p.Z + 0.7) - Sample(Heights, p.X, p.Z - 0.7)) / 1.4;
        var y = p.Y * flat + Sample(Heights, p.X, p.Z);
        var up = n.Y / flat;
        var normal = new DVec3(n.X - slopeX * up, up, n.Z - slopeZ * up).Normalized();
        return (new DVec3(p.X * Overlap, y, p.Z * Overlap), normal, Sample(Routes, p.X, p.Z));
    }

    /// <summary>
    /// Four corners of every cell in a row (height at a|b, a+1|b, a|b+1, a+1|b+1; then the same for the way), so that the
    /// shader reads one texel for one place. First all cells of the heights, then all of the way.
    /// </summary>
    public void Pack(Span<float> texels)
    {
        const int cells = Points - 1;
        for (var layer = 0; layer < 2; layer++)
        {
            var field = layer == 0 ? Heights : Routes;
            for (var b = 0; b < cells; b++)
            {
                for (var a = 0; a < cells; a++)
                {
                    var o = b * Points + a;
                    var to = texels.Slice((layer * cells * cells + b * cells + a) * 4, 4);
                    (to[0], to[1], to[2], to[3]) = (field[o], field[o + 1], field[o + Points], field[o + Points + 1]);
                }
            }
        }
    }

    // ---------- Models ----------

    /// <summary>Lowest and highest point of a model; 0 is always between them.</summary>
    public static (double From, double To) Range(MeshData mesh)
    {
        double from = 0, to = 0;
        for (var i = 1; i < mesh.Positions.Count; i += 3)
        {
            from = Math.Min(from, mesh.Positions[i]);
            to = Math.Max(to, mesh.Positions[i]);
        }
        return (from, to);
    }

    /// <summary>The triangles without those above the shaft: the tile at 0/0 has a real hole.</summary>
    public static List<int> WithHole(MeshData mesh)
    {
        const double radius = IceUnderside.ShaftR + 0.35;
        var keep = new List<int>(mesh.Indices.Count);
        for (var t = 0; t < mesh.Indices.Count; t += 3)
        {
            var nearest = 1e9;
            for (var k = 0; k < 3; k++)
            {
                var p = mesh.Position(mesh.Indices[t + k]);
                nearest = Math.Min(nearest, MathX.Hypot(p.X, p.Z));
            }
            if (nearest > radius) keep.AddRange([mesh.Indices[t], mesh.Indices[t + 1], mesh.Indices[t + 2]]);
        }
        return keep;
    }

    /// <summary>The coarse tile for afar: the obstacle of the model, with places in the picture that fit the fine one.</summary>
    public static MeshData Low(GlbFile tile)
    {
        var mesh = tile.Mesh("collider");
        mesh.Uvs.Clear();
        for (var i = 0; i < mesh.Points; i++) mesh.Uvs.AddRange([(float)(mesh.Positions[i * 3] * -0.2), (float)(mesh.Positions[i * 3 + 2] * 0.2)]);
        return mesh;
    }
}
