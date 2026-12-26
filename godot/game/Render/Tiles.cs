using Echolot.Core.Game;
using Echolot.Core.World;
using Godot;

namespace Echolot.Game.Render;

/// <summary>Port of loadTiles in src/render/globe.ts: pictures of structure for Earth and the cloud worlds, loaded once.</summary>
public static class Tiles
{
    /// <summary>Edge of the noise.</summary>
    public const int NoiseSize = 128;

    private static readonly Shared<ImageTexture> CloudTile = new(LoadClouds), TurbulenceTile = new(LoadTurbulence);
    private static readonly Shared<ImageTexture3D> NoiseTile = new(() => Assets.Run(LoadNoise));

    /// <summary>Heaps of cloud, fibres, waves; one per channel.</summary>
    public static GameTask<ImageTexture> Clouds() => CloudTile.Get();
    /// <summary>Threads of a turbulent flow.</summary>
    public static GameTask<ImageTexture> Turbulence() => TurbulenceTile.Get();
    /// <summary>Noise in three dimensions, for the volume of the clouds.</summary>
    public static GameTask<ImageTexture3D> Noise() => NoiseTile.Get();

    /// <summary>The same three for the processor, which has to know where the clouds are dense (core/World/CloudField.cs).</summary>
    public static GameTask<CloudTiles> ForProcessor() => Assets.Run(ReadAll);

    internal static CloudTiles ReadAll()
    {
        using Image threads = ReadTurbulence(), heaps = Unstack();
        threads.ClearMipmaps();
        threads.Convert(Image.Format.Rgb8);
        heaps.ClearMipmaps();
        return new CloudTiles(threads.GetData(), threads.GetWidth(), 3, heaps.GetData(), heaps.GetWidth(), 3, Assets.Bytes("gas/noise128.bin"));
    }

    private static async GameTask<ImageTexture> LoadClouds() => ImageTexture.CreateFromImage(await Assets.Run(Unstack));
    private static async GameTask<ImageTexture> LoadTurbulence() => ImageTexture.CreateFromImage(await Assets.Run(ReadTurbulence));

    /// <summary>The browser version loads this one upside down. Works on every thread, as ReadTurbulence, for copies on the processor.</summary>
    internal static Image ReadTurbulence()
    {
        var image = Assets.ReadImage("gas/turb.webp", mipmaps: false);
        image.FlipY();
        image.GenerateMipmaps();
        return image;
    }

    /// <summary>Three grey pictures one below the other become the channels of one.</summary>
    internal static Image Unstack()
    {
        var stacked = Assets.ReadImage("gas/clouds.webp", mipmaps: false);
        stacked.Convert(Image.Format.Rgb8);
        int n = stacked.GetWidth(), third = n * n * 3;
        var from = stacked.GetData();
        var to = new byte[third];
        for (var i = 0; i < third; i += 3)
        {
            to[i] = from[i];
            to[i + 1] = from[i + third];
            to[i + 2] = from[i + 2 * third];
        }
        var image = Image.CreateFromData(n, n, false, Image.Format.Rgb8, to);
        image.GenerateMipmaps();
        return image;
    }

    /// <summary>The engine wants every slice of every level, the largest first.</summary>
    internal static ImageTexture3D LoadNoise()
    {
        var level = Assets.Bytes("gas/noise128.bin");
        var slices = new Godot.Collections.Array<Image>();
        for (var n = NoiseSize; ; n /= 2)
        {
            for (var z = 0; z < n; z++) slices.Add(Image.CreateFromData(n, n, false, Image.Format.R8, level[(z * n * n)..((z + 1) * n * n)]));
            if (n == 1) break;
            level = Halved(level, n);
        }
        var texture = new ImageTexture3D();
        var error = texture.Create(Image.Format.R8, NoiseSize, NoiseSize, NoiseSize, true, slices);
        foreach (var slice in slices) slice.Dispose();
        return error == Error.Ok ? texture : throw new InvalidDataException("noise128: " + error);
    }

    /// <summary>Averages of eight.</summary>
    internal static byte[] Halved(byte[] from, int n)
    {
        var half = n / 2;
        var to = new byte[half * half * half];
        for (int z = 0, o = 0; z < half; z++)
        {
            for (var y = 0; y < half; y++)
            {
                for (var x = 0; x < half; x++, o++)
                {
                    int a = ((z * 2) * n + y * 2) * n + x * 2, b = a + n, c = a + n * n, d = c + n;
                    to[o] = (byte)((from[a] + from[a + 1] + from[b] + from[b + 1] + from[c] + from[c + 1] + from[d] + from[d + 1] + 4) / 8);
                }
            }
        }
        return to;
    }
}
