using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Echolot.Core.Crew;

/// <summary>
/// Writes JSON exactly as JSON.stringify does: packets, their size and the content hash have to be byte for byte those of the
/// browser version.
/// </summary>
internal static class JsJson
{
    private const string Hex = "0123456789abcdef";

    public static string Write(JsonNode? node)
    {
        var text = new StringBuilder();
        Append(text, node);
        return text.ToString();
    }

    public static StringBuilder Append(StringBuilder to, JsonNode? node)
    {
        switch (node)
        {
            case null: return to.Append("null");
            case JsonObject o:
                to.Append('{');
                var first = true;
                foreach (var (key, value) in o)
                {
                    if (!first) to.Append(',');
                    first = false;
                    Append(to, key).Append(':');
                    Append(to, value);
                }
                return to.Append('}');
            case JsonArray a:
                to.Append('[');
                for (var i = 0; i < a.Count; i++)
                {
                    if (i > 0) to.Append(',');
                    Append(to, a[i]);
                }
                return to.Append(']');
        }
        if (Number(node) is { } x) return Append(to, x);
        if (Text(node) is { } s) return Append(to, s);
        return to.Append(node.GetValueKind() switch { JsonValueKind.True => "true", JsonValueKind.False => "false", _ => "null" });
    }

    /// <summary>The number in it, also NaN and infinite ones; null = something else.</summary>
    public static double? Number(JsonNode? node)
    {
        // Values made in this process can only be read as what they were made of.
        if (node is not JsonValue v) return null;
        if (v.TryGetValue(out double d)) return d;
        if (v.TryGetValue(out int i)) return i;
        if (v.TryGetValue(out long l)) return l;
        if (v.TryGetValue(out uint u)) return u;
        return v.TryGetValue(out float f) ? f : null;
    }

    /// <summary>The text in it; null = something else, or half a character.</summary>
    public static string? Text(JsonNode? node)
    {
        try
        {
            return node is JsonValue v && v.TryGetValue(out string? s) ? s : null;
        }
        catch (InvalidOperationException)
        {
            // Half of a pair of UTF-16 units written as \ud800.
            return null;
        }
    }

    public static StringBuilder Append(StringBuilder to, string text)
    {
        to.Append('"');
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            switch (c)
            {
                case '"': to.Append("\\\""); break;
                case '\\': to.Append("\\\\"); break;
                case '\b': to.Append("\\b"); break;
                case '\f': to.Append("\\f"); break;
                case '\n': to.Append("\\n"); break;
                case '\r': to.Append("\\r"); break;
                case '\t': to.Append("\\t"); break;
                default:
                    if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1])) to.Append(c).Append(text[++i]);
                    else if (c < ' ' || char.IsSurrogate(c)) to.Append("\\u").Append(Hex[c >> 12]).Append(Hex[(c >> 8) & 15]).Append(Hex[(c >> 4) & 15]).Append(Hex[c & 15]);
                    else to.Append(c);
                    break;
            }
        }
        return to.Append('"');
    }

    public static string Number(double x) => Append(new StringBuilder(), x).ToString();

    public static StringBuilder Append(StringBuilder to, double x)
    {
        if (!double.IsFinite(x)) return to.Append("null");
        if (x == 0) return to.Append('0');
        // The shortest digits that read back as the same number are the same in both languages, only the form differs.
        Span<char> raw = stackalloc char[32], digits = stackalloc char[24];
        x.TryFormat(raw, out var length, "R", CultureInfo.InvariantCulture);
        var (count, exponent) = Digits(raw[..length], digits);
        var d = digits[..count];
        if (x < 0) to.Append('-');
        // exponent = place of the decimal point behind the first digit's left edge: 0.d1d2… · 10^exponent
        if (exponent is > 0 and <= 21)
        {
            if (count <= exponent) return to.Append(d).Append('0', exponent - count);
            return to.Append(d[..exponent]).Append('.').Append(d[exponent..]);
        }
        if (exponent is > -6 and <= 0) return to.Append("0.").Append('0', -exponent).Append(d);
        to.Append(d[0]);
        if (count > 1) to.Append('.').Append(d[1..]);
        var e = exponent - 1;
        return to.Append(e < 0 ? "e-" : "e+").Append(Math.Abs(e));
    }

    /// <summary>Significant digits without zeros at either end, and the power of ten that belongs to 0.d1d2d3…</summary>
    private static (int Count, int Exponent) Digits(ReadOnlySpan<char> text, Span<char> digits)
    {
        int count = 0, exponent = 0, i = text[0] == '-' ? 1 : 0;
        var behind = false;
        for (; i < text.Length && text[i] != 'E'; i++)
        {
            if (text[i] == '.')
            {
                behind = true;
                continue;
            }
            if (count > 0 || text[i] != '0')
            {
                // Zeros at the end are taken off below; more than 17 digits only ever are such zeros.
                if (count < digits.Length) digits[count++] = text[i];
                if (!behind) exponent++;
            }
            else if (behind) exponent--;
        }
        if (i < text.Length) exponent += int.Parse(text[(i + 1)..], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        while (count > 1 && digits[count - 1] == '0') count--;
        return (count, exponent);
    }

    /// <summary>JavaScript's +x.toPrecision(digits).</summary>
    public static double Precise(double x, int digits)
    {
        if (x == 0 || !double.IsFinite(x)) return x;
        Span<char> text = stackalloc char[80];
        x.TryFormat(text, out var length, "E60", CultureInfo.InvariantCulture);
        return Rounded(text[..length], text.IndexOf('.') + digits, text[text.IndexOf('E')..length]);
    }

    /// <summary>JavaScript's +x.toFixed(digits) (session.ts rounds its times and places so). digits > 0.</summary>
    public static double Fixed(double x, int digits)
    {
        if (!double.IsFinite(x) || Math.Abs(x) >= 1e21) return x;
        Span<char> text = stackalloc char[96];
        x.TryFormat(text, out var length, "F" + (digits + 40), CultureInfo.InvariantCulture);
        return Rounded(text[..length], text.IndexOf('.') + 1 + digits, []);
    }

    /// <summary>
    /// Number of which only the first characters are kept. An exact half is rounded away from zero as in JavaScript; .NET would take
    /// the even digit.
    /// </summary>
    private static double Rounded(ReadOnlySpan<char> text, int keep, ReadOnlySpan<char> exponent)
    {
        // One more in front for a 9 that becomes 10.
        Span<char> kept = stackalloc char[keep + 1 + exponent.Length];
        var negative = text[0] == '-';
        text[..keep].CopyTo(kept[1..]);
        exponent.CopyTo(kept[(keep + 1)..]);
        kept[0] = '0';
        if (negative) kept[1] = '0';
        if (text[keep] >= '5')
        {
            var i = keep;
            for (; kept[i] is '9' or '.'; i--) if (kept[i] == '9') kept[i] = '0';
            kept[i]++;
        }
        var rounded = double.Parse(kept, NumberStyles.Float, CultureInfo.InvariantCulture);
        return negative ? -rounded : rounded;
    }
}
