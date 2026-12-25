using Echolot.Core.Maths;

namespace Echolot.Core.Ui;

/// <summary>Port of the formats of numbers in src/entities/cockpitScreens.ts (de, thousands, fmtDist, fmtSpeed, fmtTime), as the displays on board show them.</summary>
public static class DisplayNumbers
{
    /// <summary>Number in the format of the language; "−0" becomes "0", no number becomes a dash.</summary>
    public static string Number(double x, int decimals = 0)
    {
        if (!double.IsFinite(x)) return "––";
        var text = Loc.Dec(x, decimals);
        if (!text.StartsWith('-')) return text;
        foreach (var sign in text) if (sign is >= '1' and <= '9') return "−" + text[1..];
        return text[1..];
    }

    public static string Thousands(double x)
    {
        var text = Number(MathX.Round(x));
        var first = text.StartsWith('−') ? 1 : 0;
        if (!double.IsFinite(x)) return text;
        for (var at = text.Length - 3; at > first; at -= 3) text = text.Insert(at, Loc.L("\u2009", ","));
        return text;
    }

    public static (string Value, string Unit) Distance(double m)
    {
        var a = Math.Abs(m);
        if (a < 1e4) return (Thousands(m), "m");
        if (a < 1e5) return (Number(m / 1e3, 1), "km");
        if (a < 1e9) return (Thousands(m / 1e3), "km");
        return a < 7.5e10 ? (Number(m / 1e9, 2), Loc.L("Mio km", "M km")) : (Number(m / 1.495978707e11, 3), Loc.L("AE", "AU"));
    }

    public static (string Value, string Unit) Speed(double v)
    {
        var a = Math.Abs(v);
        if (a < 100) return (Number(v, 1), "m/s");
        if (a < 1e4) return (Number(v), "m/s");
        return (a < 1e6 ? Number(v / 1e3, 2) : Thousands(v / 1e3), "km/s");
    }

    public static string Duration(double s)
    {
        if (!double.IsFinite(s) || s < 0) return "––";
        if (s >= 2 * 86400) return $"{Number(s / 86400, 1)} d";
        int h = (int)(s / 3600), m = (int)(s % 3600 / 60), rest = (int)(s % 60);
        return h > 0 ? $"{h:00}:{m:00}:{rest:00}" : $"{m:00}:{rest:00}";
    }

    public static string Percent => Loc.L(" %", "%");
}
