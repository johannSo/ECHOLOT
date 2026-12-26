using Echolot.Core.Ui;
using Godot;

namespace Echolot.Game.Ui;

/// <summary>Dark glow around letters, so that they can be read in front of anything.</summary>
public enum Halo { None, Hud, Marker, Subtitle, Title }

/// <summary>A font in one size, with the frame of a key in proportion to it.</summary>
public sealed class Letters(Font font, int size) : ITextMeasure
{
    private const float KeyPadding = 0.4f, KeyMargin = 0.15f;

    public Font Font { get; } = font;
    public int Size { get; } = size;
    public int KeySize { get; } = Mathf.RoundToInt(size * 0.9f);
    public float Ascent { get; } = font.GetAscent(size);
    public float Descent { get; } = font.GetDescent(size);

    public float Width(string text) => Measure(Font, Size, text);
    public double Text(string text) => Width(text);
    public double Key(string name) => KeyBox(name) + 2 * KeyMargin * KeySize;
    private float KeyBox(string name) => Measure(Style.Medium, KeySize, name) + 2 * KeyPadding * KeySize + 2;

    /// <summary>
    /// Godot rounds the width of a text up to whole pixels, which adds up over the words of a line. The widths of the letters
    /// are exact but know no kerning; where both agree the exact one is right.
    /// </summary>
    internal static float Measure(Font font, int size, string text)
    {
        if (text.Length == 0) return 0;
        var rounded = font.GetStringSize(text, HorizontalAlignment.Left, -1, size).X;
        var sum = 0f;
        foreach (var c in text) sum += font.GetCharSize(c, size).X;
        return sum > rounded - 1 && sum <= rounded ? sum : rounded - 0.5f;
    }

    /// <summary>The text, cut short with dots if it is wider than this.</summary>
    public string Fitting(string text, float width)
    {
        if (Width(text) <= width) return text;
        var n = text.Length;
        while (n > 0 && Width(text[..n] + "…") > width) n--;
        return text[..n].TrimEnd() + "…";
    }

    /// <summary>Base line of a text whose line box begins at top.</summary>
    public float Baseline(float top, float lineHeight) => Mathf.Round(top + (lineHeight - Ascent - Descent) / 2 + Ascent);

    /// <summary>Draws the frame with the name of a key; x is the left end including the margin.</summary>
    public void DrawKey(CanvasItem c, float x, float baseline, string name, Color frame, float line)
    {
        x = Mathf.Round(x + KeyMargin * KeySize);
        var height = Mathf.Round(KeySize * 1.4f) + 2 * line;
        float ascent = Style.Medium.GetAscent(KeySize), descent = Style.Medium.GetDescent(KeySize);
        var top = Mathf.Round(baseline - ascent - (height - ascent - descent) / 2);
        Pen.Frame(c, new Rect2(x, top, Mathf.Round(KeyBox(name)), height), frame, line);
        Pen.Heard(c, this, x + line + KeyPadding * KeySize, baseline, name, true);
        c.DrawString(Style.Medium, new Vector2(x + line + KeyPadding * KeySize, baseline), name, HorizontalAlignment.Left, -1, KeySize, Style.Ink);
    }
}

/// <summary>Drawing helpers for everything the browser did with CSS. Only called from _Draw.</summary>
public static class Pen
{
    // Width of an outline in parts of the font size, and how dark it is. Several of them together look like a blurred shadow.
    private static readonly (float Em, float Alpha)[][] Halos =
    [
        [],
        [(0.62f, 0.05f), (0.36f, 0.1f), (0.18f, 0.26f)],
        [(0.7f, 0.07f), (0.42f, 0.16f), (0.2f, 0.42f)],
        [(0.4f, 0.12f), (0.18f, 0.4f)],
        [(0.3f, 0.05f), (0.16f, 0.07f), (0.06f, 0.16f)],
    ];

    /// <summary>Hears of every text that is drawn, with the box its letters fill; set by checks.</summary>
    public static Action<CanvasItem, Rect2, string>? Audit { get; set; }

    internal static void Heard(CanvasItem c, Letters f, float x, float baseline, string text, bool key)
    {
        if (Audit is null) return;
        var size = key ? f.KeySize : f.Size;
        var width = Letters.Measure(key ? Style.Medium : f.Font, size, text);
        Hear(c, x, baseline, width, size, text);
    }

    private static void Hear(CanvasItem c, float x, float baseline, float width, int size, string text) =>
        Audit?.Invoke(c, new Rect2(x, baseline - 0.72f * size, width, (text.IndexOfAny(['g', 'j', 'p', 'q', 'y', 'Q', '(', ',']) >= 0 ? 0.92f : 0.74f) * size), text);

    public static void Text(CanvasItem c, Letters f, float x, float baseline, string text, Color color, Halo halo = Halo.Hud)
    {
        if (text.Length == 0) return;
        Heard(c, f, x, baseline, text, false);
        var at = new Vector2(x, baseline);
        foreach (var (em, alpha) in Halos[(int)halo])
        {
            var width = Mathf.Max(1, Mathf.RoundToInt(em * f.Size));
            c.DrawStringOutline(f.Font, at, text, HorizontalAlignment.Left, -1, f.Size, width, new Color(0, 0, 0, alpha));
        }
        c.DrawString(f.Font, at, text, HorizontalAlignment.Left, -1, f.Size, color);
    }

    /// <summary>Text in monospaced digits, comma and point closer to their neighbours. Returns the width; draws nothing without a canvas.</summary>
    public static float Number(CanvasItem? c, Letters f, float x, float baseline, string text, Color color, Halo halo = Halo.Hud, float spacing = 0)
    {
        if (c is not null && Audit is { } audit)
        {
            // One text for the check, although its parts are drawn one by one.
            Hear(c, x, baseline, NumberWidth(f, text, spacing), f.Size, text);
            Audit = null;
            var width = Number(c, f, x, baseline, text, color, halo, spacing);
            Audit = audit;
            return width;
        }
        var step = f.Font.GetCharSize('0', f.Size).X + spacing * f.Size;
        var start = x;
        var from = 0;
        for (var i = 0; i < text.Length; i++)
        {
            var tight = text[i] is '.' or ',' && i + 1 < text.Length && char.IsAsciiDigit(text[i + 1]);
            if (!tight && spacing == 0) continue;
            if (i > from)
            {
                if (c is not null) Text(c, f, x, baseline, text[from..i], color, halo);
                x += step * (i - from);
            }
            from = i + 1;
            if (tight) x -= 0.09f * f.Size;
            if (c is not null) Text(c, f, x, baseline, text[i].ToString(), color, halo);
            x += step - (tight ? 0.27f * f.Size : 0);
        }
        if (from < text.Length)
        {
            if (c is not null) Text(c, f, x, baseline, text[from..], color, halo);
            x += step * (text.Length - from);
        }
        return x - start;
    }

    public static float NumberWidth(Letters f, string text, float spacing = 0) => Number(null, f, 0, 0, text, default, Halo.None, spacing);

    /// <summary>Height of a line with a key in it is a little more.</summary>
    public static float LineHeight(Letters f, FlowLine line, float height, float thin) => line.HasKey ? Mathf.Max(height, Mathf.Round(f.KeySize * 1.4f) + 2 * thin + 1) : height;

    public static float Height(Letters f, IReadOnlyList<FlowLine> lines, float height, float thin)
    {
        var sum = 0f;
        foreach (var line in lines) sum += LineHeight(f, line, height, thin);
        return sum;
    }

    public static float Width(IReadOnlyList<FlowLine> lines)
    {
        var width = 0.0;
        foreach (var line in lines) width = Math.Max(width, line.Width);
        return (float)width;
    }

    /// <summary>Draws broken text. align: 0 = left at x, 0.5 = around x, 1 = right at x. Returns the lower edge.</summary>
    public static float Lines(CanvasItem c, Letters f, IReadOnlyList<FlowLine> lines, float x, float top, float height, float thin, Color color, Halo halo = Halo.Hud, float align = 0, Color? frame = null)
    {
        foreach (var line in lines)
        {
            var h = LineHeight(f, line, height, thin);
            var left = Mathf.Round(x - align * (float)line.Width);
            var baseline = f.Baseline(top, h);
            foreach (var run in line.Runs)
            {
                if (run.Key) f.DrawKey(c, left + (float)run.X, baseline, run.Text, frame ?? color, thin);
                else Text(c, f, left + (float)run.X, baseline, run.Text, color, halo);
            }
            top += h;
        }
        return top;
    }

    /// <summary>Border inside a rectangle.</summary>
    public static void Frame(CanvasItem c, Rect2 r, Color color, float line)
    {
        c.DrawRect(new Rect2(r.Position, new Vector2(r.Size.X, line)), color);
        c.DrawRect(new Rect2(r.Position.X, r.End.Y - line, r.Size.X, line), color);
        c.DrawRect(new Rect2(r.Position.X, r.Position.Y + line, line, r.Size.Y - 2 * line), color);
        c.DrawRect(new Rect2(r.End.X - line, r.Position.Y + line, line, r.Size.Y - 2 * line), color);
    }

    public static readonly Vector2[] FourPoints = new Vector2[4];
    public static readonly Color[] FourColors = new Color[4];

    /// <summary>Gradient from left to right (or top to bottom) through colours at the given places, 0…1.</summary>
    public static void Gradient(CanvasItem c, Rect2 r, bool vertical, params ReadOnlySpan<(float At, Color Color)> stops)
    {
        for (var i = 0; i + 1 < stops.Length; i++)
        {
            var (a, first) = stops[i];
            var (b, second) = stops[i + 1];
            if (b <= a || (first.A == 0 && second.A == 0)) continue;
            Vector2 p = r.Position, s = r.Size;
            var (q0, q1, q2, q3) = vertical
                ? (p + new Vector2(0, s.Y * a), p + new Vector2(s.X, s.Y * a), p + new Vector2(s.X, s.Y * b), p + new Vector2(0, s.Y * b))
                : (p + new Vector2(s.X * a, s.Y), p + new Vector2(s.X * a, 0), p + new Vector2(s.X * b, 0), p + new Vector2(s.X * b, s.Y));
            (FourPoints[0], FourPoints[1], FourPoints[2], FourPoints[3]) = (q0, q1, q2, q3);
            (FourColors[0], FourColors[1], FourColors[2], FourColors[3]) = (first, first, second, second);
            c.DrawPolygon(FourPoints, FourColors);
        }
    }

    /// <summary>The band behind a text that fades out on both sides.</summary>
    public static void Band(CanvasItem c, Rect2 r, float fade) =>
        Gradient(c, r, false, (0, Clear), (fade, Style.Band), (1 - fade, Style.Band), (1, Clear));

    public static readonly Color Clear = new(3 / 255f, 4 / 255f, 5 / 255f, 0);

    /// <summary>A filled shape with smooth edges.</summary>
    public static void Shape(CanvasItem c, Vector2[] points, Color color)
    {
        c.DrawColoredPolygon(points, color);
        for (var i = 0; i < points.Length; i++) c.DrawLine(points[i], points[(i + 1) % points.Length], color, 0.5f, true);
    }

    /// <summary>A diamond standing on its tip.</summary>
    public static void Diamond(CanvasItem c, Vector2 middle, float half, Color color)
    {
        (FourPoints[0], FourPoints[1], FourPoints[2], FourPoints[3]) = (middle + new Vector2(0, -half), middle + new Vector2(half, 0), middle + new Vector2(0, half), middle + new Vector2(-half, 0));
        Shape(c, FourPoints, color);
    }

    // ---------- Soft shadows behind groups of displays ----------

    public static readonly Texture2D CornerTopLeft = Radial(new Vector2(0, 0), new Vector2(1, 0), (0, 0.62f), (0.42f, 0.42f), (0.74f, 0.14f), (1, 0));
    public static readonly Texture2D CornerBottomLeft = Radial(new Vector2(0, 1), new Vector2(1, 1), (0, 0.62f), (0.42f, 0.42f), (0.74f, 0.14f), (1, 0));
    public static readonly Texture2D CornerBottomRight = Radial(new Vector2(1, 1), new Vector2(0, 1), (0, 0.62f), (0.42f, 0.42f), (0.74f, 0.14f), (1, 0));
    public static readonly Texture2D Spot = Radial(new Vector2(0.5f, 0.5f), new Vector2(0.99f, 0.5f), (0, 0.64f), (0.5f, 0.4f), (0.78f, 0.12f), (1, 0));

    /// <summary>Background of the box for repairs: dark up to 40 % of the way to the edge.</summary>
    public static readonly Texture2D Oval = Radial(new Vector2(0.5f, 0.5f), new Vector2(1, 0.5f), (0, 0.72f), (0.4f, 0.72f), (1, 0));

    private static GradientTexture2D Radial(Vector2 from, Vector2 to, params (float At, float Alpha)[] stops)
    {
        var dark = new Color(2 / 255f, 3 / 255f, 4 / 255f);
        return new GradientTexture2D
        {
            Width = 128,
            Height = 128,
            Fill = GradientTexture2D.FillEnum.Radial,
            FillFrom = from,
            FillTo = to,
            Gradient = new Gradient { Offsets = [.. stops.Select(s => s.At)], Colors = [.. stops.Select(s => new Color(dark, s.Alpha))] },
        };
    }

    public static void Shadow(CanvasItem c, Texture2D texture, float left, float top, float right, float bottom) =>
        c.DrawTextureRect(texture, new Rect2(left, top, right - left, bottom - top), false);
}
