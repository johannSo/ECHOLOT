using Echolot.Core.Maths;

namespace Echolot.Core.World.Sites;

/// <summary>Port of rnd in src/entities/sites/icekit.ts: the numbers from which the ice sites are scattered (Lehmer).</summary>
public sealed class IceRng(long seed)
{
    private long _state = seed;

    /// <summary>Next number in (0, 1).</summary>
    public double Next()
    {
        _state = _state * 48271 % 2147483647;
        return _state / 2147483647.0;
    }
}

/// <summary>Port of the noises of src/entities/sites/icekit.ts, from which the walls of broken ice are made.</summary>
public static class IceNoise
{
    private static double Hash(int x, int y, int z)
    {
        unchecked
        {
            var n = (uint)x * 374761393u ^ (uint)y * 668265263u ^ (uint)z * 2147483629u;
            n = (n ^ (n >> 13)) * 1274126177u;
            n = (n ^ (n >> 16)) * 1911520717u;
            return (n ^ (n >> 15)) / 4294967295.0;
        }
    }

    private static double Fade(double t) => t * t * t * (t * (t * 6 - 15) + 10);

    /// <summary>smoothstep, also with falling edges.</summary>
    public static double Smooth(double a, double b, double x)
    {
        var t = Math.Min(1, Math.Max(0, (x - a) / (b - a)));
        return t * t * (3 - 2 * t);
    }

    /// <summary>Smooth noise −1…1.</summary>
    public static double Noise(double x, double y, double z = 0)
    {
        int i = (int)Math.Floor(x), j = (int)Math.Floor(y), k = (int)Math.Floor(z);
        double u = Fade(x - i), v = Fade(y - j), w = Fade(z - k);
        var a = MathX.Lerp(MathX.Lerp(Hash(i, j, k), Hash(i + 1, j, k), u), MathX.Lerp(Hash(i, j + 1, k), Hash(i + 1, j + 1, k), u), v);
        var b = MathX.Lerp(MathX.Lerp(Hash(i, j, k + 1), Hash(i + 1, j, k + 1), u), MathX.Lerp(Hash(i, j + 1, k + 1), Hash(i + 1, j + 1, k + 1), u), v);
        return MathX.Lerp(a, b, w) * 2 - 1;
    }

    /// <summary>Several octaves of <see cref="Noise"/>, turned against each other.</summary>
    public static double Fbm(double x, double y, double z = 0, int octaves = 4)
    {
        double sum = 0, size = 0.55;
        for (var o = 0; o < octaves; o++)
        {
            sum += size * Noise(x, y, z);
            size *= 0.5;
            var t = x * 1.62 + y * 1.18;
            y = y * 1.62 - x * 1.18 + 5.3;
            x = t + 1.7;
            z = z * 2.02 + 3.1;
        }
        return sum;
    }

    /// <summary>
    /// Blocks between cracks: every cell stands out by an amount of its own and is tilted a little, with a joint in between.
    /// About −1…1.
    /// </summary>
    /// <param name="x">In cells.</param>
    /// <param name="y">In cells.</param>
    /// <param name="seed">Another seed gives other blocks.</param>
    /// <param name="width">Width of the step between two cells, in cells; at least a little more than the spacing of the mesh.</param>
    /// <param name="groove">Depth of the joint.</param>
    public static double Blocks(double x, double y, int seed, double width = 0.2, double groove = 0.35)
    {
        int i = (int)Math.Floor(x), j = (int)Math.Floor(y);
        double nearest = 9, second = 9, value = 0, other = 0;
        for (var b = -1; b <= 1; b++)
        {
            for (var a = -1; a <= 1; a++)
            {
                int p = i + a, q = j + b;
                double dx = p + 0.12 + 0.76 * Hash(p, q, seed) - x, dy = q + 0.12 + 0.76 * Hash(p, q, seed + 1) - y;
                var d = dx * dx + dy * dy;
                if (d >= second) continue;
                var v = Hash(p, q, seed + 2) * 2 - 1 + dx * (Hash(p, q, seed + 3) - 0.5) * 1.5 + dy * (Hash(p, q, seed + 4) - 0.5) * 1.1;
                if (d < nearest)
                {
                    second = nearest;
                    other = value;
                    nearest = d;
                    value = v;
                }
                else
                {
                    second = d;
                    other = v;
                }
            }
        }
        var edge = Math.Sqrt(second) - Math.Sqrt(nearest);
        var t = 0.5 + 0.5 * Smooth(0, width * 2, edge);
        return MathX.Lerp(other, value, t) - groove * Math.Exp(-(edge * edge) / (width * width * 0.6));
    }

    /// <summary>
    /// A block that fell and began to melt: cut from a few planes that blend into each other, with slight waves. Middle at
    /// the origin, radius about 1.
    /// </summary>
    /// <param name="seed">Another seed gives another block.</param>
    /// <param name="sharpness">Of its edges.</param>
    /// <param name="around">Points around.</param>
    /// <param name="rows">Rows from top to bottom.</param>
    public static MeshData Lump(int seed, double sharpness = 14, int around = 18, int rows = 11)
    {
        var rng = new IceRng(seed * 7919L + 13);
        for (var i = 0; i < 3; i++) rng.Next();
        var planes = new (DVec3 Normal, double Distance)[9];
        for (var i = 0; i < 9; i++)
        {
            var y = 1 - 2 * (i + 0.5) / 9 + 0.25 * (rng.Next() - 0.5);
            var a = i * 2.4 + rng.Next() * 1.1;
            var c = Math.Sqrt(Math.Max(0, 1 - y * y));
            planes[i] = (new DVec3(c * Math.Cos(a), y, c * Math.Sin(a)), 0.62 + 0.42 * rng.Next());
        }
        var mesh = new MeshData();
        for (var j = 0; j <= rows; j++)
        {
            for (var i = 0; i < around; i++)
            {
                double t = (double)j / rows * Math.PI, a = (double)i / around * 6.28319;
                double x = Math.Sin(t) * Math.Cos(a), y = Math.Cos(t), z = Math.Sin(t) * Math.Sin(a);
                double sum = 0;
                foreach (var (n, distance) in planes) sum += Math.Pow(Math.Max(0, x * n.X + y * n.Y + z * n.Z) / distance, sharpness);
                var radius = Math.Pow(sum, -1 / sharpness) * (1 + 0.07 * Noise(x * 1.7 + seed, y * 1.7, z * 1.7) + 0.03 * Noise(x * 4.5, y * 4.5 + seed, z * 4.5));
                mesh.AddPoint(new DVec3(x * radius, y * radius, z * radius));
            }
        }
        for (var j = 0; j < rows; j++)
        {
            for (var i = 0; i < around; i++)
            {
                int a = j * around + i, b = j * around + (i + 1) % around;
                if (j > 0) mesh.Indices.AddRange([a, b, a + around]);
                if (j < rows - 1) mesh.Indices.AddRange([b, b + around, a + around]);
            }
        }
        mesh.ComputeNormals();
        return mesh;
    }
}
