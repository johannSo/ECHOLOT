using Echolot.Core.Maths;

namespace Echolot.Core.World.Sites;

/// <summary>
/// Port of OccVolume in src/entities/sites/common.ts: how much of the sky and of the sunlit ground is seen from points inside
/// of a model, baked by tools/sites/bake_occ.mjs. The shaders read it as two pictures (shaders/site_volume.gdshaderinc).
/// </summary>
public sealed class OccVolume
{
    private readonly byte[] _data;

    /// <summary>Points along the three axes; each has four numbers for the sky, then as many for the ground.</summary>
    public int X { get; }
    public int Y { get; }
    public int Z { get; }
    /// <summary>Corner and size in the axes of the model.</summary>
    public DVec3 Min { get; }
    public DVec3 Size { get; }
    /// <summary>uOv: from the axes of the place to those of the model, 16 numbers column by column.</summary>
    public double[] FromPlace { get; }
    /// <summary>uOn: from the axes of the scene to those of the model, for directions; 9 numbers column by column.</summary>
    public double[] FromScene { get; }

    /// <param name="data">8 · x · y · z bytes.</param>
    /// <param name="grid">Points along the three axes.</param>
    /// <param name="min">Corner in the axes of the model.</param>
    /// <param name="max">Opposite corner.</param>
    /// <param name="model">Where the model stands in the axes of the place: 16 numbers column by column, last row 0 0 0 1.</param>
    /// <param name="place">Turn from the axes of the place to those of the scene.</param>
    public OccVolume(byte[] data, (int X, int Y, int Z) grid, in DVec3 min, in DVec3 max, double[] model, in DQuat place)
    {
        (X, Y, Z) = grid;
        if (data.Length != X * Y * Z * 8) throw new InvalidDataException($"volume of {data.Length} bytes instead of {X * Y * Z * 8}");
        _data = data;
        Min = min;
        Size = max - min;
        FromPlace = Inverse(model);
        var back = place.Inverse();
        FromScene = new double[9];
        for (var c = 0; c < 3; c++)
        {
            var axis = Turn(new DVec3(c == 0 ? 1 : 0, c == 1 ? 1 : 0, c == 2 ? 1 : 0).Rotate(back));
            (FromScene[c * 3], FromScene[c * 3 + 1], FromScene[c * 3 + 2]) = (axis.X, axis.Y, axis.Z);
        }
    }

    /// <summary>Bytes of a picture, four per point: 0 = sky (uOs), 1 = ground (uOg).</summary>
    public byte[] Picture(int which) => _data.AsSpan(which * X * Y * Z * 4, X * Y * Z * 4).ToArray();

    /// <summary>Share of the sky 0…1 at a point in the axes of the place; 1 = outside.</summary>
    public double Open(in DVec3 p)
    {
        var m = FromPlace;
        var q = (Turn(p) + new DVec3(m[12], m[13], m[14]) - Min);
        double x = q.X / Size.X, y = q.Y / Size.Y, z = q.Z / Size.Z;
        if (x < 0 || y < 0 || z < 0 || x >= 1 || y >= 1 || z >= 1) return 1;
        var edge = Math.Max(Math.Abs(x - 0.5), Math.Max(Math.Abs(y - 0.5), Math.Abs(z - 0.5))) * 2;
        var at = ((int)Math.Floor(z * Z) * Y + (int)Math.Floor(y * Y)) * X + (int)Math.Floor(x * X);
        var a = _data[at * 4] / 255.0;
        var v = Math.Min(1, a * 2) * (0.22 + 0.78 * MathX.Smoothstep(0.02, 0.32, a));   // like dk in the shader
        return edge > 0.9 ? v + (1 - v) * (edge - 0.9) * 10 : v;
    }

    /// <summary>A direction from the axes of the place into those of the model.</summary>
    private DVec3 Turn(in DVec3 d)
    {
        var m = FromPlace;
        return new DVec3(m[0] * d.X + m[4] * d.Y + m[8] * d.Z, m[1] * d.X + m[5] * d.Y + m[9] * d.Z, m[2] * d.X + m[6] * d.Y + m[10] * d.Z);
    }

    private static double[] Inverse(double[] m)
    {
        DVec3 a = new(m[0], m[1], m[2]), b = new(m[4], m[5], m[6]), c = new(m[8], m[9], m[10]), t = new(m[12], m[13], m[14]);
        DVec3 bc = b.Cross(c), ca = c.Cross(a), ab = a.Cross(b);
        var k = 1 / a.Dot(bc);
        return [bc.X * k, ca.X * k, ab.X * k, 0, bc.Y * k, ca.Y * k, ab.Y * k, 0, bc.Z * k, ca.Z * k, ab.Z * k, 0, -bc.Dot(t) * k, -ca.Dot(t) * k, -ab.Dot(t) * k, 1];
    }
}
