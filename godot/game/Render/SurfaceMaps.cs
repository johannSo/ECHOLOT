using Echolot.Core.World;
using Godot;

namespace Echolot.Game.Render;

/// <summary>
/// Pictures a ground needs beside its heights: map of the world, grain in three layers, relief (loadExtras in
/// src/render/terrain.ts, Game.detail and Assets.array). <see cref="GroundPictures"/> knows their names. Load reads, decodes and uploads on a worker thread.
/// </summary>
public sealed class SurfaceMaps
{
    /// <summary>File names, and the numbers that belong to them.</summary>
    public GroundPictures Pictures { get; private set; } = null!;

    public Texture2D Map { get; private set; } = null!;
    public Texture2D Relief { get; private set; } = null!;
    public Texture2DArray Albedo { get; private set; } = null!;
    public Texture2DArray Normal { get; private set; } = null!;

    private Image _map = null!, _relief = null!;
    private Godot.Collections.Array<Image> _albedo = [], _normal = [];

    /// <summary>Works on every thread. warn hears of pictures that are missing and can be done without.</summary>
    public static SurfaceMaps Load(string id, SurfaceLook look, int size, Action<string, Exception?> warn)
    {
        var maps = new SurfaceMaps();
        var bodies = Assets.ReadJson("bodies/manifest.json");
        try
        {
            maps.Pictures = GroundPictures.Of(id, look, bodies, Assets.ReadJson("surface/manifest.json"));
            maps.ReadGrain(size);
        }
        catch (Exception e)
        {
            warn("grain of the ground", e);
            maps.Pictures = GroundPictures.Of(id, look, bodies, null);
            (maps._albedo, maps._normal) = ([], []);
            for (var i = 0; i < 3; i++)
            {
                maps._albedo.Add(Flat(127, 127, 127, 128));
                maps._normal.Add(Flat(128, 128, 255, 255));
            }
        }
        maps._map = Assets.ReadImage(maps.Pictures.Map);
        try
        {
            maps._relief = Assets.ReadImage(maps.Pictures.Relief, mipmaps: false);
            maps._relief.FlipY();   // the browser version loads this one upside down
            maps._relief.GenerateMipmaps();
        }
        catch (Exception e)
        {
            warn("relief " + look.Relief, e);
            maps._relief = Flat(128, 128, 128, 255);
        }
        maps.Upload();
        return maps;
    }

    private void ReadGrain(int size)
    {
        for (var i = 0; i < Pictures.Albedo.Length; i++)
        {
            byte[] albedo = Pixels(Pictures.Albedo[i], size), orm = Pixels(Pictures.Orm[i], size);
            for (var p = 0; p < albedo.Length; p += 4) albedo[p + 3] = orm[p + 2];   // height into alpha
            _albedo.Add(MipChain.Build(albedo, size, srgb: true));
            _normal.Add(MipChain.Build(Pixels(Pictures.Normal[i], size), size, srgb: false));
        }
    }

    private static byte[] Pixels(string path, int size)
    {
        using var image = Assets.ReadImage(path, mipmaps: false);
        image.Convert(Image.Format.Rgba8);
        // Halving by averages of four, everything else smoothly.
        while (image.GetWidth() >= size * 2 && image.GetWidth() == image.GetHeight()) image.ShrinkX2();
        if (image.GetWidth() != size || image.GetHeight() != size) image.Resize(size, size, Image.Interpolation.Bilinear);
        return image.GetData();
    }

    private static Image Flat(byte r, byte g, byte b, byte a) => Image.CreateFromData(1, 1, false, Image.Format.Rgba8, [r, g, b, a]);

    /// <summary>Frees the pictures in main memory.</summary>
    private void Upload()
    {
        Map = ImageTexture.CreateFromImage(_map);
        Relief = ImageTexture.CreateFromImage(_relief);
        Albedo = new Texture2DArray();
        Albedo.CreateFromImages(_albedo);
        Normal = new Texture2DArray();
        Normal.CreateFromImages(_normal);
        (_map, _relief) = (null!, null!);
        (_albedo, _normal) = ([], []);
    }

    /// <summary>Frees the textures at once, not when the garbage collector finds them.</summary>
    public void Free()
    {
        Map?.Dispose();
        Relief?.Dispose();
        Albedo?.Dispose();
        Normal?.Dispose();
    }
}

/// <summary>
/// Mip levels as the graphics card of the browser version makes them: colours are averaged in linear light. Godot's own
/// averages the stored values, which darkens grain in the distance.
/// </summary>
public static class MipChain
{
    private static readonly float[] ToLinear = [.. Enumerable.Range(0, 256).Select(i => i / 255.0).Select(x => (float)(x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4)))];
    private static readonly byte[] ToSrgb = [.. Enumerable.Range(0, 4096).Select(i => i / 4095.0).Select(x => (byte)Math.Round(255 * (x <= 0.0031308 ? x * 12.92 : 1.055 * Math.Pow(x, 1 / 2.4) - 0.055)))];

    /// <summary>A square picture in RGBA8 whose edge is a power of two; alpha is never a colour.</summary>
    public static Image Build(byte[] pixels, int size, bool srgb)
    {
        var total = 0;
        for (var n = size; n > 0; n /= 2) total += n * n * 4;
        var all = new byte[total];
        pixels.CopyTo(all, 0);
        var from = 0;
        for (var n = size; n > 1; n /= 2)
        {
            var to = from + n * n * 4;
            for (var y = 0; y < n / 2; y++)
            {
                for (var x = 0; x < n / 2; x++)
                {
                    int a = from + (y * 2 * n + x * 2) * 4, b = a + n * 4, o = to + (y * (n / 2) + x) * 4;
                    for (var c = 0; c < 4; c++)
                    {
                        all[o + c] = srgb && c < 3
                            ? ToSrgb[(int)((ToLinear[all[a + c]] + ToLinear[all[a + 4 + c]] + ToLinear[all[b + c]] + ToLinear[all[b + 4 + c]]) * (4095 / 4f) + 0.5f)]
                            : (byte)((all[a + c] + all[a + 4 + c] + all[b + c] + all[b + 4 + c] + 2) >> 2);
                    }
                }
            }
            from = to;
        }
        return Image.CreateFromData(size, size, true, Image.Format.Rgba8, all);
    }
}
