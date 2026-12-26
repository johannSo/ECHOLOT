using Echolot.Core.Ui;
using Flat = System.Numerics.Vector2;

namespace Echolot.Tests;

/// <summary>Notes what a page draws, in pixels after all turns and shifts, like the Listener in tools/goldens/displays.ts.</summary>
public sealed class ListeningCanvas : ICanvas
{
    public sealed record Written(string Text, double X, double Y, double Size, TextAlign Align, bool Bold, string Color, double Width)
    {
        public double Left => X - Align switch { TextAlign.Center => Width / 2, TextAlign.Right => Width, _ => 0 };
        public double Right => Left + Width;
    }

    /// <summary>Colour, width, opacity, dashes, then the path: letters M, L, A, R as a number each, followed by its coordinates.</summary>
    public sealed record Drawn(string Color, double Width, double Alpha, int Dashes, List<object> Path);

    private struct State
    {
        public double A, B, C, D, E, F, LineWidth, Alpha;
        public Rgba Fill, Stroke;
        public (double Left, double Top, double Right, double Bottom)? Clip;
    }

    private readonly Stack<State> _saved = new();
    private State _s = Fresh();
    private List<object> _path = [];
    private int _dashes;

    public List<Written> Texts { get; } = [];
    public List<Drawn> Strokes { get; } = [];
    public List<Drawn> Fills { get; } = [];
    public List<Drawn> Shades { get; } = [];
    /// <summary>Area texts are cut off at, for every text; null = the whole page.</summary>
    public List<(double Left, double Top, double Right, double Bottom)?> Clips { get; } = [];

    private static State Fresh() => new() { A = 1, D = 1, LineWidth = 1, Alpha = 1 };

    public void Begin()
    {
        _s = Fresh();
        foreach (var list in (System.Collections.IList[])[Texts, Strokes, Fills, Shades, Clips]) list.Clear();
    }

    public Rgba FillStyle { set => _s.Fill = value; }
    public Rgba StrokeStyle { set => _s.Stroke = value; }
    public double LineWidth { set => _s.LineWidth = value; }
    public double GlobalAlpha { set => _s.Alpha = value; }
    public double FontSize { get; set; }
    public bool FontBold { get; set; }
    public TextAlign Align { get; set; }
    public bool OnBaseline { get; set; }

    private double Factor => Math.Sqrt(_s.A * _s.A + _s.B * _s.B);
    private (double X, double Y) At(double x, double y) => (_s.A * x + _s.C * y + _s.E, _s.B * x + _s.D * y + _s.F);

    private void Transform(double a, double b, double c, double d, double e, double f)
    {
        var m = _s;
        (_s.A, _s.B, _s.C, _s.D) = (m.A * a + m.C * b, m.B * a + m.D * b, m.A * c + m.C * d, m.B * c + m.D * d);
        (_s.E, _s.F) = (m.A * e + m.C * f + m.E, m.B * e + m.D * f + m.F);
    }

    public void Save() => _saved.Push(_s);
    public void Restore() => _s = _saved.Pop();
    public void Translate(double x, double y) => Transform(1, 0, 0, 1, x, y);
    public void Rotate(double a) => Transform(Math.Cos(a), Math.Sin(a), -Math.Sin(a), Math.Cos(a), 0, 0);
    public void Scale(double x, double y) => Transform(x, 0, 0, y, 0, 0);
    public void SetLineDash(params float[] lengths) => _dashes = lengths.Length;
    public void ClipToCircle(double x, double y, double r) => ClipToRect(x - r, y - r, 2 * r, 2 * r);

    public void ClipToRect(double x, double y, double w, double h)
    {
        var (a, b) = (At(x, y), At(x + w, y + h));
        _s.Clip = (a.X, a.Y, b.X, b.Y);
    }

    private static string Name(Rgba c) => string.Concat(((float[])[c.R, c.G, c.B, c.A]).Select(v => ((int)Math.Round(v * 255)).ToString("x2")));

    private void Put(string kind, double x, double y)
    {
        var (a, b) = At(x, y);
        _path.Add(kind);
        _path.Add(a);
        _path.Add(b);
    }

    public void FillRect(double x, double y, double w, double h)
    {
        var (a, b) = (At(x, y), At(x + w, y + h));
        Fills.Add(new Drawn(Name(_s.Fill), 0, _s.Alpha, 0, ["R", a.X, a.Y, b.X, b.Y]));
    }

    public void StrokeRect(double x, double y, double w, double h)
    {
        BeginPath();
        MoveTo(x, y);
        LineTo(x + w, y);
        LineTo(x + w, y + h);
        LineTo(x, y + h);
        Stroke();
    }

    public void FillRectVertical(double x, double y, double w, double h, Rgba top, Rgba bottom) { }

    public void FillDisc(double x0, double y0, double r0, Rgba inside, double x1, double y1, double r1, Rgba outside, bool hollow = false)
    {
        var (a, b) = (At(x0, y0), At(x1, y1));
        Shades.Add(new Drawn(Name(inside) + Name(outside), 0, 1, 0, [a.X, a.Y, r0 * Factor, b.X, b.Y, r1 * Factor]));
    }

    public void FillBetween(ReadOnlySpan<Flat> upper, ReadOnlySpan<Flat> lower, int rows, Func<Flat, Rgba> color) { }

    public void BeginPath() => _path = [];
    public void MoveTo(double x, double y) => Put("M", x, y);
    public void LineTo(double x, double y) => Put(_path.Count == 0 ? "M" : "L", x, y);
    public void ClosePath() { }

    public void Arc(double x, double y, double r, double from, double to)
    {
        Put("A", x, y);
        _path.Add(r * Factor);
    }

    public void Fill() => Fills.Add(new Drawn(Name(_s.Fill), 0, _s.Alpha, 0, _path));
    public void Stroke() => Strokes.Add(new Drawn(Name(_s.Stroke), _s.LineWidth * Factor, _s.Alpha, _dashes, _path));

    /// <summary>B612 Mono; the engine check CockpitLoads compares it with the font itself.</summary>
    public double MeasureText(string text) => text.Sum(c => c switch { '₂' or '₄' => 0.65 * 0.62, '∞' => 0.8, '\u2009' => 0.2, _ => 0.65 }) * FontSize;

    public void FillText(string text, double x, double y)
    {
        var (a, b) = At(x, y);
        Texts.Add(new Written(text, a, b, FontSize * Factor, Align, FontBold, Name(_s.Fill), MeasureText(text) * Factor));
        Clips.Add(_s.Clip);
    }
}
