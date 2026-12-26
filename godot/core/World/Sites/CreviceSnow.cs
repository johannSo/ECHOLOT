using Echolot.Core.Maths;

namespace Echolot.Core.World.Sites;

/// <summary>
/// Port of Firn in src/entities/sites/damascus.ts: the tongue of snow in the crevice. Axes of the crevice: z along it, the
/// entrance at +31. A soft ramp from the edge to a pulpit in front of the colony, steeper behind it.
/// </summary>
public sealed class CreviceSnow
{
    private const double First = 34, Step = 0.8;

    /// <summary>Corners of the triangles of the old model of the crevice.</summary>
    private readonly float[] _corners;
    private readonly double[] _middle;

    /// <param name="walls">Mesh "collider" of props/enc_crevice.glb.</param>
    public CreviceSnow(MeshData walls)
    {
        _corners = new float[walls.Indices.Count * 3];
        for (var i = 0; i < walls.Indices.Count; i++)
            for (var c = 0; c < 3; c++) _corners[i * 3 + c] = walls.Positions[walls.Indices[i] * 3 + c];

        var rows = new List<double>();
        var middle = -1.6;
        for (var z = First; z >= -28; z -= Step)
        {
            double left = -99, right = 99;
            foreach (var h in (double[])[0.25, 1, 1.8])
            {
                var (a, b) = Walls(z, Height(z) + h, middle);
                left = Math.Max(left, a);
                right = Math.Min(right, b);
            }
            left = Math.Max(left, middle - 2.8);
            right = Math.Min(right, middle + 2.8);
            middle = (left + right) / 2;
            rows.Add(middle);
        }
        _middle = new double[rows.Count];
        for (var i = 0; i < _middle.Length; i++)
        {
            double sum = 0;
            var count = 0;
            for (var k = -2; k <= 2; k++)
            {
                if (i + k < 0 || i + k >= rows.Count) continue;
                sum += rows[i + k];
                count++;
            }
            _middle[i] = sum / count;
        }
    }

    /// <summary>Height of the snow in the middle.</summary>
    public static double Height(double z)
    {
        double a = -(31 - z) * 0.335 + 0.15, b = -9.35 - (3 - z) * 0.05, c = -9.6 + (z + 2.2) * 0.62;
        return Lower(Lower(0.12, Upper(a, b)), c);

        static double Upper(double u, double v) => (u + v + Math.Sqrt((u - v) * (u - v) + 1.2 * 0.05)) / 2;
        static double Lower(double u, double v) => (u + v - Math.Sqrt((u - v) * (u - v) + 0.06)) / 2;
    }

    /// <summary>Middle of the passage.</summary>
    public double Middle(double z)
    {
        var i = Math.Min(_middle.Length - 1.001, Math.Max(0, (First - z) / Step));
        var k = (int)Math.Floor(i);
        return _middle[k] + (_middle[k + 1] - _middle[k]) * (i - k);
    }

    /// <summary>Nearest wall of the old model to the left and right of x0 on the level line (·, y, z).</summary>
    public (double Left, double Right) Walls(double z, double y, double x0)
    {
        double left = -99, right = 99;
        var t = _corners;
        for (var i = 0; i < t.Length; i += 9)
        {
            double ay = t[i + 1], az = t[i + 2], py = t[i + 4] - ay, pz = t[i + 5] - az, qy = t[i + 7] - ay, qz = t[i + 8] - az;
            var d = py * qz - qy * pz;
            if (Math.Abs(d) < 1e-9) continue;
            double u = ((y - ay) * qz - qy * (z - az)) / d, v = (py * (z - az) - (y - ay) * pz) / d;
            if (u < 0 || v < 0 || u + v > 1) continue;
            var x = t[i] + u * ((double)t[i + 3] - t[i]) + v * ((double)t[i + 6] - t[i]);
            if (x > x0) right = Math.Min(right, x);
            else left = Math.Max(left, x);
        }
        return (left, right);
    }
}
