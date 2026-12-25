using Echolot.Core.Maths;

namespace Echolot.Core.Creatures;

/// <summary>One line of the picture: from, to, width in pixels, colour 0…255.</summary>
public readonly record struct ChoirStroke(double X0, double Y0, double X1, double Y1, double Width, int R, int G, int B);

/// <summary>
/// The picture of the four kinds of rosettes in src/entities/creatures/tri_choir.ts, drawn from the same threads: red = core,
/// green = way from the middle, blue = soft tissue. The browser draws it on a canvas; here the lines are drawn point by point
/// with the same rule (round ends, the lighter value wins). The smoothing of the edges can differ a little from a browser's.
/// </summary>
public static class ChoirAtlas
{
    /// <summary>Side of the picture of one kind in pixels.</summary>
    public const int Side = 512;

    /// <summary>The lines in their order: per kind first the wide soft ones, then the thin bright ones.</summary>
    public static IEnumerable<ChoirStroke> Strokes(ChoirThread[][] kinds)
    {
        for (var v = 0; v < kinds.Length; v++)
        {
            for (var pass = 0; pass < 2; pass++)
            {
                foreach (var thread in kinds[v])
                {
                    var last = thread.Points.Length - 1;
                    for (var i = 0; i < last; i++)
                    {
                        var way = (int)MathX.Round(thread.Along((double)i / last) * 255);
                        var w = thread.Radius * (1 - 0.65 * i / last) * Side;
                        DVec3 a = thread.Points[i], b = thread.Points[i + 1];
                        double x0 = (v + 0.5 + a.X) * Side, y0 = (0.5 + a.Z) * Side, x1 = (v + 0.5 + b.X) * Side, y1 = (0.5 + b.Z) * Side;
                        yield return pass == 0
                            ? new ChoirStroke(x0, y0, x1, y1, Math.Max(5, w * 5), 0, way, 34)
                            : new ChoirStroke(x0, y0, x1, y1, Math.Max(1.1, w * 1.1), (int)MathX.Round(255 * Math.Min(1, 0.45 + w * 0.5)), way, 90);
                    }
                }
            }
        }
    }

    /// <summary>The whole picture as rows of RGB, one kind beside the other.</summary>
    public static byte[] Draw(ChoirThread[][] kinds)
    {
        var width = Side * kinds.Length;
        var pixels = new byte[width * Side * 3];
        // Every kind stays within its own square.
        var perKind = new int[kinds.Length];
        for (var v = 0; v < kinds.Length; v++) perKind[v] = 2 * kinds[v].Sum(t => t.Points.Length - 1);
        int kind = 0, left = perKind.Length > 0 ? perKind[0] : 0;
        foreach (var s in Strokes(kinds))
        {
            while (left == 0) left = perKind[++kind];
            left--;
            Line(pixels, width, kind * Side, s);
        }
        return pixels;
    }

    private static void Line(byte[] pixels, int width, int from, in ChoirStroke s)
    {
        var half = s.Width / 2;
        int x0 = Math.Max(from, (int)Math.Floor(Math.Min(s.X0, s.X1) - half - 1)), x1 = Math.Min(from + Side - 1, (int)Math.Ceiling(Math.Max(s.X0, s.X1) + half + 1));
        int y0 = Math.Max(0, (int)Math.Floor(Math.Min(s.Y0, s.Y1) - half - 1)), y1 = Math.Min(Side - 1, (int)Math.Ceiling(Math.Max(s.Y0, s.Y1) + half + 1));
        double dx = s.X1 - s.X0, dy = s.Y1 - s.Y0, square = dx * dx + dy * dy;
        for (var y = y0; y <= y1; y++)
        {
            for (var x = x0; x <= x1; x++)
            {
                double px = x + 0.5 - s.X0, py = y + 0.5 - s.Y0;
                var t = square > 0 ? MathX.Clamp((px * dx + py * dy) / square, 0, 1) : 0;
                var cover = MathX.Clamp(half + 0.5 - MathX.Hypot(px - dx * t, py - dy * t), 0, 1);
                if (cover <= 0) continue;
                var at = (y * width + x) * 3;
                Lighten(ref pixels[at], s.R, cover);
                Lighten(ref pixels[at + 1], s.G, cover);
                Lighten(ref pixels[at + 2], s.B, cover);
            }
        }
    }

    private static void Lighten(ref byte to, int value, double cover)
    {
        if (value > to) to = (byte)MathX.Round(to + (value - to) * cover);
    }
}
