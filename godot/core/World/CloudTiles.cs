namespace Echolot.Core.World;

/// <summary>A small square picture for the processor, three channels of 8 bit, that repeats in both directions (CpuTex in src/render/clouds.ts).</summary>
public sealed class SmallTile
{
    private const int Channels = 3;
    private readonly byte[] _data;
    private readonly int _n;

    private SmallTile(byte[] data, int n) => (_data, _n) = (data, n);

    /// <summary>
    /// Shrinks a large square picture by averages. The browser version lets its canvas do that for the threads of the flow; how
    /// a canvas scales is not specified, so both sides of the tests take averages.
    /// </summary>
    /// <param name="pixels">Rows without gaps.</param>
    /// <param name="width">Edge of the picture.</param>
    /// <param name="stride">Bytes per pixel, at least three.</param>
    /// <param name="n">Edge of the small one.</param>
    public static SmallTile Shrink(ReadOnlySpan<byte> pixels, int width, int stride, int n)
    {
        var k = width / (double)n;
        var data = new byte[n * n * Channels];
        for (var j = 0; j < n; j++)
        {
            for (var i = 0; i < n; i++)
            {
                for (var c = 0; c < Channels; c++)
                {
                    int sum = 0, count = 0;
                    for (var y = (int)(j * k); y < (j + 1) * k; y++)
                    {
                        for (var x = (int)(i * k); x < (i + 1) * k; x++)
                        {
                            sum += pixels[(y * width + x) * stride + c];
                            count++;
                        }
                    }
                    data[(j * n + i) * Channels + c] = (byte)(sum / count);
                }
            }
        }
        return new SmallTile(data, n);
    }

    private double At(int x, int y, int channel) => _data[((y + _n) % _n * _n + (x + _n) % _n) * Channels + channel];

    /// <summary>0…1, with straight lines between the middles of the pixels.</summary>
    public double Read(double u, double v, int channel)
    {
        double x = (u - Math.Floor(u)) * _n - 0.5, y = (v - Math.Floor(v)) * _n - 0.5;
        int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y);
        double fx = x - x0, fy = y - y0;
        return ((At(x0, y0, channel) * (1 - fx) + At(x0 + 1, y0, channel) * fx) * (1 - fy)
            + (At(x0, y0 + 1, channel) * (1 - fx) + At(x0 + 1, y0 + 1, channel) * fx) * fy) / 255;
    }
}

/// <summary>The pictures of structure as the processor needs them, to know where there are clouds. The same files as in the shaders.</summary>
public sealed class CloudTiles
{
    private const int NoiseSize = 128, Mask = NoiseSize - 1;
    private readonly byte[] _noise;

    /// <summary>Threads of the flow, sharp (first scale) and blurred (second scale), and heaps of cloud.</summary>
    public SmallTile Threads { get; }
    public SmallTile BlurredThreads { get; }
    public SmallTile Heaps { get; }

    /// <param name="threads">gas/turb.webp, turned upside down as the shaders have it: pixels of threadStride bytes.</param>
    /// <param name="heaps">gas/clouds.webp, its three grey pictures as channels.</param>
    /// <param name="noise">gas/noise128.bin.</param>
    public CloudTiles(ReadOnlySpan<byte> threads, int threadWidth, int threadStride, ReadOnlySpan<byte> heaps, int heapWidth, int heapStride, byte[] noise)
    {
        if (noise.Length < NoiseSize * NoiseSize * NoiseSize) throw new InvalidDataException("noise128 is too short");
        Threads = SmallTile.Shrink(threads, threadWidth, threadStride, 512);
        BlurredThreads = SmallTile.Shrink(threads, threadWidth, threadStride, 96);
        Heaps = SmallTile.Shrink(heaps, heapWidth, heapStride, 48);
        _noise = noise;
    }

    /// <summary>noise3: 0…1, period 1 in every direction.</summary>
    public double Noise(double x, double y, double z)
    {
        double X = Texel(x), Y = Texel(y), Z = Texel(z);
        int a = (int)Math.Floor(X), b = (int)Math.Floor(Y), c = (int)Math.Floor(Z);
        double u = X - a, v = Y - b, w = Z - c;
        return (Layer(a, b, c, u, v) * (1 - w) + Layer(a, b, c + 1, u, v) * w) / 255;
    }

    private static double Texel(double x) => (x - Math.Floor(x)) * NoiseSize - 0.5;

    private double Layer(int a, int b, int k, double u, double v) =>
        (At(a, b, k) * (1 - u) + At(a + 1, b, k) * u) * (1 - v) + (At(a, b + 1, k) * (1 - u) + At(a + 1, b + 1, k) * u) * v;

    private double At(int i, int j, int k) => _noise[(k & Mask) << 14 | (j & Mask) << 7 | (i & Mask)];
}
