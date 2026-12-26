using System.Globalization;
using System.Text;

namespace Echolot.Core;

public enum Lang { De, En }

/// <summary>Port of src/core/i18n.ts: both languages stand side by side in the code. Unlike the browser version the language can change while running.</summary>
public static class Loc
{
    [ThreadStatic] private static Lang? _here;
    private static Lang _lang = Lang.De;

    /// <summary>The language of the game.</summary>
    public static Lang Lang { get => _here ?? _lang; set => _lang = value; }

    /// <summary>Tests only: language on this thread instead of the one of the game. Several players with different languages run in one process there.</summary>
    public static Lang? Here { get => _here; set => _here = value; }

    public static bool En => Lang == Lang.En;

    /// <summary>"de" or "en", as stored and as used in file names.</summary>
    public static string Code => En ? "en" : "de";

    public static T L<T>(T de, T en) => En ? en : de;

    public static Lang Parse(string? code, Lang fallback) => code switch { "de" => Lang.De, "en" => Lang.En, _ => fallback };

    /// <summary>Fixed number of decimals in the format of the language, without grouping (JavaScript's toFixed).</summary>
    public static string Dec(double v, int decimals = 1)
    {
        var a = Math.Abs(v);
        // JavaScript rounds exact ties away from zero, .NET to the even digit: 7.25 is "7.3" there and "7.2" here.
        if (IsTie(a, decimals)) a = Math.BitIncrement(a);
        var text = (v < 0 ? "-" : "") + a.ToString("F" + decimals, CultureInfo.InvariantCulture);
        return En ? text : text.Replace('.', ',');
    }

    private static bool IsTie(double a, int decimals)
    {
        // A tie times 2·10^decimals is an odd whole number, and small enough to be exact in a double.
        var doubled = a * 2;
        for (var i = 0; i < decimals; i++) doubled *= 10;
        if (doubled % 2 != 1) return false;
        // The products above may have been rounded; the exact decimal expansion decides.
        return a.ToString("F" + (decimals + 25), CultureInfo.InvariantCulture).EndsWith("5" + new string('0', 24), StringComparison.Ordinal);
    }

    /// <summary>Whole number with thousands separators.</summary>
    public static string Grouped(double v)
    {
        var digits = Math.Abs(v).ToString("F0", CultureInfo.InvariantCulture);
        var sb = new StringBuilder(v < 0 ? "-" : "");
        for (var i = 0; i < digits.Length; i++)
        {
            if (i > 0 && (digits.Length - i) % 3 == 0) sb.Append(En ? ',' : '.');
            sb.Append(digits[i]);
        }
        return sb.ToString();
    }
}

/// <summary>A text in both languages; resolves to the current one when read.</summary>
public sealed record LText(string De, string En)
{
    public override string ToString() => Loc.L(De, En);
    public static implicit operator string(LText t) => t.ToString();
}
