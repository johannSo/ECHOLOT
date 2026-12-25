using Echolot.Core.World;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Checks;

/// <summary>
/// The distant ball is replaced by the terrain at nine radii. Both have maps of their own: the ball a small one whose colours
/// were corrected when it was made (tools/terrain/color_lo.py), the terrain the large one, corrected in its shader. This
/// compares the colours that come out, without light, for every body one can land on. Works with --headless.
/// </summary>
public sealed class GlobeMeetsTerrain : Check
{
    private const int W = 32, H = 16;
    /// <summary>
    /// Largest difference of the mean brightness and of the share of a colour in it. What the maps of the browser version
    /// differ by (Enceladus, Triton) is not an error of the port, so the limits lie just above the largest found there.
    /// </summary>
    private const double Brightness = 0.02, Hue = 0.05;

    protected override Task Run()
    {
        foreach (var body in Bodies.All.Where(b => b is { Landable: true, Kind: "rocky", Style: not null }))
        {
            var look = Looks.Get(body.Style);
            using var ball = Assets.ReadImage($"bodies/{body.Id}/color_lo.webp", mipmaps: false);
            var bodies = Assets.ReadJson("bodies/manifest.json");
            var colour = (bodies[body.Id] ?? bodies["bodies"]![body.Id])!["color"]!;
            var file = colour["file"]!.GetValue<string>();
            var gain = colour["albedoScale"]?.GetValue<double>() ?? 1;
            using var map = Assets.ReadImage("bodies/" + (file.Contains('/') ? file : body.Id + "/" + file), mipmaps: false);
            if (map.IsCompressed())
            {
                var error = map.Decompress();
                Expect(error == Error.Ok, $"{body.Id}: {file} cannot be unpacked ({error})");
                if (error != Error.Ok) continue;
            }
            double[] far = Means(ball), near = Means(map);
            var tint = FarBodies.MapTint(body.Id);
            for (var i = 0; i < far.Length; i++) far[i] *= tint[i % 3];
            for (var i = 0; i < W * H; i++) Terrain(near.AsSpan(i * 3, 3), look, gain);
            double[] a = Mean(far), b = Mean(near);
            double la = Luma(a), lb = Luma(b), worst = 0;
            for (var i = 0; i < W * H; i++) worst = Math.Max(worst, Math.Abs(Luma(near.AsSpan(i * 3, 3)) / Math.Max(1e-4, Luma(far.AsSpan(i * 3, 3))) - 1));
            var hue = Enumerable.Range(0, 3).Max(c => Math.Abs(b[c] / lb - a[c] / la));
            GD.Print($"info {body.Id}: ball {a[0]:0.000} {a[1]:0.000} {a[2]:0.000}, terrain {b[0]:0.000} {b[1]:0.000} {b[2]:0.000}, brightness {(lb / la - 1) * 100:0.0} %, share of a colour {hue:0.000}, worst place {worst * 100:0} %");
            Expect(Math.Abs(lb / la - 1) <= Brightness, $"{body.Id}: brightness jumps by {(lb / la - 1) * 100:0.0} %");
            Expect(hue <= Hue, $"{body.Id}: colour jumps by {hue:0.000}");
        }
        return Task.CompletedTask;
    }

    /// <summary>What terrain.gdshader does with the map beyond the reach of its look from a height, on level ground of mean brightness.</summary>
    private static void Terrain(Span<double> c, SurfaceLook look, double gain)
    {
        for (var k = 0; k < 3; k++) c[k] *= gain * look.Cast[k];
        var luma = Luma(c);
        for (var k = 0; k < 3; k++) c[k] = Math.Max(0, luma + (c[k] - luma) * look.Saturation);
    }

    private static double Luma(ReadOnlySpan<double> c) => 0.2126 * c[0] + 0.7152 * c[1] + 0.0722 * c[2];

    /// <summary>Linear means of the fields of a coarse grid.</summary>
    private static double[] Means(Image image)
    {
        image.Convert(Image.Format.Rgb8);
        int w = image.GetWidth(), h = image.GetHeight();
        var data = image.GetData();
        var linear = Enumerable.Range(0, 256).Select(i => i / 255.0 <= 0.04045 ? i / 255.0 / 12.92 : Math.Pow((i / 255.0 + 0.055) / 1.055, 2.4)).ToArray();
        var sums = new double[W * H * 3];
        // Every fourth pixel of the large maps
        var step = Math.Max(1, w / 2048);
        for (var y = 0; y < h; y += step)
            for (var x = 0; x < w; x += step)
                for (var c = 0; c < 3; c++) sums[(y * H / h * W + x * W / w) * 3 + c] += linear[data[(y * w + x) * 3 + c]];
        var each = (double)(w / step) * (h / step) / (W * H);
        return [.. sums.Select(s => s / each)];
    }

    private static double[] Mean(double[] fields) => [.. Enumerable.Range(0, 3).Select(c => Enumerable.Range(0, W * H).Average(i => fields[i * 3 + c]))];
}
