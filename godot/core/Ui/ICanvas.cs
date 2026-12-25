using System.Globalization;
using System.Numerics;

namespace Echolot.Core.Ui;

public enum TextAlign { Left, Center, Right }

/// <summary>A colour as it is written in CSS: sRGB, 0…1, with its opacity.</summary>
public readonly record struct Rgba(float R, float G, float B, float A = 1)
{
    public static readonly Rgba Black = new(0, 0, 0), White = new(1, 1, 1);

    /// <summary>Six digits, or eight with the opacity.</summary>
    public static Rgba Hex(string digits)
    {
        float At(int i) => int.Parse(digits.AsSpan(i, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255f;
        return new Rgba(At(0), At(2), At(4), digits.Length > 6 ? At(6) : 1);
    }

    public Rgba Lerp(in Rgba to, float k) => new(R + (to.R - R) * k, G + (to.G - G) * k, B + (to.B - B) * k, A + (to.A - A) * k);
}

/// <summary>
/// Drawing with the methods of the browser's CanvasRenderingContext2D, so that pages written for it can be ported line by
/// line and tested without a picture. The game draws them with Canvas2D (godot/game/Render), which also begins and ends a page.
/// </summary>
/// <remarks>
/// Instead of gradients as a style there are three shapes that carry their colours. A clip ends with Restore. Angles and
/// axes are those of the browser: y runs downwards, arcs clockwise. The middle of a text lies at its y, or its base line
/// (OnBaseline).
/// </remarks>
public interface ICanvas
{
    Rgba FillStyle { set; }
    Rgba StrokeStyle { set; }
    double LineWidth { set; }
    double GlobalAlpha { set; }
    /// <summary>Text size in units of the page.</summary>
    double FontSize { get; set; }
    bool FontBold { get; set; }
    TextAlign Align { get; set; }
    /// <summary>textBaseline "alphabetic" instead of "middle".</summary>
    bool OnBaseline { get; set; }

    void Save();
    void Restore();
    void Translate(double x, double y);
    void Rotate(double angle);
    void Scale(double x, double y);
    /// <summary>Lengths of dash and gap; nothing = solid.</summary>
    void SetLineDash(params float[] lengths);
    void ClipToCircle(double x, double y, double r);
    void ClipToRect(double x, double y, double w, double h);

    void FillRect(double x, double y, double w, double h);
    void StrokeRect(double x, double y, double w, double h);
    /// <summary>Rectangle whose colour changes evenly from top to bottom (createLinearGradient).</summary>
    void FillRectVertical(double x, double y, double w, double h, Rgba top, Rgba bottom);
    /// <summary>
    /// Disc filled with a radial gradient (createRadialGradient): from a circle inside to the outer circle, which is the edge
    /// of the disc. The inner circle is filled with the first colour unless hollow.
    /// </summary>
    void FillDisc(double x0, double y0, double r0, Rgba inside, double x1, double y1, double r1, Rgba outside, bool hollow = false);
    /// <summary>Area between two lines with equally many points; the colour comes from a function of the place.</summary>
    void FillBetween(ReadOnlySpan<Vector2> upper, ReadOnlySpan<Vector2> lower, int rows, Func<Vector2, Rgba> color);

    void BeginPath();
    void MoveTo(double x, double y);
    void LineTo(double x, double y);
    void ClosePath();
    /// <summary>Clockwise from one angle to a larger one; joined to the path by a line, as in the browser. A full circle is closed.</summary>
    void Arc(double x, double y, double r, double from, double to);
    /// <summary>Every part of the path has to be a simple polygon (it may be hollow).</summary>
    void Fill();
    void Stroke();

    /// <summary>Width in units of the page.</summary>
    double MeasureText(string text);
    void FillText(string text, double x, double y);
}
