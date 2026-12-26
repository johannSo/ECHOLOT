using System.Text;
using Echolot.Core.Ui;

namespace Echolot.Core.Crew;

/// <summary>Display on the chest (class Badge of src/crew/suit.ts): colour, first letter of the name, air in ten strokes.</summary>
public static class BadgePage
{
    public const int Width = 128, Height = 64;

    private static readonly Rgba Ground = Rgba.Hex("050607"), Letter = Rgba.Hex("0a0b0c"), Low = Rgba.Hex("FF7A33"), Full = Rgba.Hex("EDE6D6"), Empty = Full with { A = 0.16f };

    /// <summary>Strokes that are lit. The page only changes with them and with the name.</summary>
    public static int Strokes(double o2) => (int)Math.Clamp(Math.Ceiling(o2 * 10), 0, 10);

    public static string Initial(string name)
    {
        foreach (var letter in name.Trim().EnumerateRunes()) return Rune.ToUpperInvariant(letter).ToString();
        return "";
    }

    public static void Draw(ICanvas c, string color, string name, double o2)
    {
        c.FillStyle = Ground;
        c.FillRect(0, 0, Width, Height);
        c.FillStyle = Rgba.Hex(color[1..]);
        c.FillRect(0, 0, 46, Height);
        c.FillStyle = Letter;
        c.FontSize = 46;
        c.Align = TextAlign.Center;
        c.FillText(Initial(name), 23, 35);
        var lit = Strokes(o2);
        for (var i = 0; i < 10; i++)
        {
            c.FillStyle = i >= lit ? Empty : o2 < 0.25 ? Low : Full;
            c.FillRect(56 + i * 7, 20, 4, 26);
        }
    }
}
