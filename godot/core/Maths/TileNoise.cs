namespace Echolot.Core.Maths;

/// <summary>Noise that repeats, 32³ points with two bytes each (coarse, fine): noise3D in src/entities/ship/fx.ts.</summary>
public static class TileNoise
{
    public const int Size = 32;

    public static byte[] Create()
    {
        var lattices = new (int N, float[] Values)[3];
        for (var i = 0; i < 3; i++) lattices[i] = (4 << i, Values(4 << i, 1234 + i * 777));
        var data = new byte[Size * Size * Size * 2];
        var o = 0;
        for (var k = 0; k < Size; k++)
        {
            for (var j = 0; j < Size; j++)
            {
                for (var i = 0; i < Size; i++)
                {
                    double x = (double)i / Size, y = (double)j / Size, z = (double)k / Size;
                    double a = At(lattices[0], x, y, z), b = At(lattices[1], x, y, z), c = At(lattices[2], x, y, z);
                    data[o++] = (byte)(255 * (0.6 * a + 0.4 * b));
                    data[o++] = (byte)(255 * (0.55 * b + 0.45 * c));
                }
            }
        }
        return data;
    }

    private static float[] Values(int n, long seed)
    {
        var a = new float[n * n * n];
        for (var i = 0; i < a.Length; i++)
        {
            seed = seed * 48271 % 2147483647;
            a[i] = (float)(seed / 2147483647.0);
        }
        return a;
    }

    private static double At((int N, float[] Values) lattice, double x, double y, double z)
    {
        var (n, values) = lattice;
        double px = x * n, py = y * n, pz = z * n;
        int i = (int)px, j = (int)py, k = (int)pz;
        double u = Smooth(px - i), v = Smooth(py - j), w = Smooth(pz - k);
        double near = MathX.Lerp(MathX.Lerp(P(i, j, k), P(i + 1, j, k), u), MathX.Lerp(P(i, j + 1, k), P(i + 1, j + 1, k), u), v);
        double far = MathX.Lerp(MathX.Lerp(P(i, j, k + 1), P(i + 1, j, k + 1), u), MathX.Lerp(P(i, j + 1, k + 1), P(i + 1, j + 1, k + 1), u), v);
        return MathX.Lerp(near, far, w);

        double P(int a, int b, int c) => values[(c % n * n + b % n) * n + a % n];
        static double Smooth(double t) => t * t * (3 - 2 * t);
    }
}
