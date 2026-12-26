using System.Globalization;
using Echolot.Core.Maths;

namespace Echolot.Core.Ui;

/// <summary>Writes a short text into a buffer on the stack, so that a display can compare it before it allocates a string.</summary>
public ref struct CharWriter(Span<char> buffer)
{
    private readonly Span<char> _buffer = buffer;
    private int _length;

    public readonly ReadOnlySpan<char> Text => _buffer[.._length];

    public void Add(char c) => _buffer[_length++] = c;

    public void Add(scoped ReadOnlySpan<char> text)
    {
        text.CopyTo(_buffer[_length..]);
        _length += text.Length;
    }

    /// <summary>Number in the format of the language: grouped, fixed decimals, real minus sign, ties away from zero.</summary>
    public void Number(double v, int decimals = 0)
    {
        if (Math.Abs(v) < 0.5 * Math.Pow(10, -decimals)) v = 0;
        // Intl.NumberFormat rounds the shortest decimal form of a number; decimal comes closest to that.
        var rounded = Math.Round((decimal)Math.Abs(v), decimals, MidpointRounding.AwayFromZero);
        if (v < 0) Add('−');
        Span<char> digits = stackalloc char[48];
        ReadOnlySpan<char> format = decimals switch { 0 => "F0", 1 => "F1", 2 => "F2", _ => "F3" };
        rounded.TryFormat(digits, out var count, format, CultureInfo.InvariantCulture);
        var whole = decimals > 0 ? count - decimals - 1 : count;
        for (var i = 0; i < whole; i++)
        {
            if (i > 0 && (whole - i) % 3 == 0) Add(Loc.En ? ',' : '.');
            Add(digits[i]);
        }
        if (decimals == 0) return;
        Add(Loc.En ? '.' : ',');
        Add(digits[(whole + 1)..count]);
    }
}

/// <summary>A displayed text. Allocates only when it really changes, and tells so.</summary>
public sealed class TextCell
{
    public string Text { get; private set; } = "";

    public bool Set(ReadOnlySpan<char> text)
    {
        if (text.SequenceEqual(Text)) return false;
        Text = text.ToString();
        return true;
    }

    public bool Set(string text)
    {
        if (text == Text) return false;
        Text = text;
        return true;
    }
}

/// <summary>Port of src/ui/fmt.ts: numbers, units and dates of the displays.</summary>
public static partial class Fmt
{
    /// <summary>Protected space: no line break here.</summary>
    public const char Nbsp = '\u00a0';
    private const double Jd0 = 2480824.5;

    private static readonly string[] MonthsDe = ["Januar", "Februar", "März", "April", "Mai", "Juni", "Juli", "August", "September", "Oktober", "November", "Dezember"];
    private static readonly string[] MonthsEn = ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"];

    /// <summary>Writes the number of a distance and returns its unit.</summary>
    public static string Dist(ref CharWriter w, double m)
    {
        var a = Math.Abs(m);
        if (a < 995)
        {
            w.Number(m, a < 9.95 ? 1 : 0);
            return "m";
        }
        if (a < 999.5e3)
        {
            w.Number(m / 1e3, a < 99.5e3 ? 1 : 0);
            return "km";
        }
        if (a < 9.995e8)
        {
            var step = a > 1e7 ? 100 : 1;
            w.Number(MathX.Round(m / 1e3 / step) * step);
            return "km";
        }
        if (a < 7.4e10)
        {
            w.Number(m / 1e9, a < 1e10 ? 2 : 1);
            return Loc.L("Mio. km", "M km");
        }
        if (a > 1e15)
        {
            w.Number(m / 9.4607e15, a < 9.4607e16 ? 1 : 0);
            return Loc.L("Lichtjahre", "light years");
        }
        w.Number(m / 1.495978707e11, 2);
        return Loc.L("AE", "AU");
    }

    public static string Speed(ref CharWriter w, double v)
    {
        var a = Math.Abs(v);
        if (a < 999.5)
        {
            w.Number(v, a < 9.95 ? 1 : 0);
            return "m/s";
        }
        w.Number(v / 1e3, a < 99.95e3 ? 2 : 0);
        return "km/s";
    }

    /// <summary>Distance with its unit.</summary>
    public static void DistUnit(ref CharWriter w, double m)
    {
        var unit = Dist(ref w, m);
        w.Add(' ');
        w.Add(unit);
    }

    public static void SpeedUnit(ref CharWriter w, double v)
    {
        var unit = Speed(ref w, v);
        w.Add(' ');
        w.Add(unit);
    }

    public static void Temp(ref CharWriter w, double kelvin)
    {
        w.Number(kelvin - 273.15);
        w.Add(' ');
        w.Add("°C");
    }

    public static void Pressure(ref CharWriter w, double pa)
    {
        if (pa < 0.01)
        {
            w.Add(Loc.L("Vakuum", "Vacuum"));
            return;
        }
        if (pa < 100) w.Number(pa, pa < 10 ? 1 : 0);
        else if (pa < 1e4) w.Number(pa / 100, 1);
        else w.Number(pa / 1e5, pa < 1e6 ? 2 : pa < 1e7 ? 1 : 0);
        w.Add(' ');
        w.Add(pa < 100 ? "Pa" : pa < 1e4 ? "mbar" : "bar");
    }

    public static void Date(ref CharWriter w, double jd)
    {
        var date = DateTime.UnixEpoch.AddMilliseconds(Math.Truncate((jd - 2440587.5) * 864e5));
        w.Number(date.Day);
        w.Add(Loc.En ? " " : ". ");
        w.Add((Loc.En ? MonthsEn : MonthsDe)[date.Month - 1]);
        w.Add(' ');
        Span<char> year = stackalloc char[8];
        date.Year.TryFormat(year, out var count, default, CultureInfo.InvariantCulture);
        w.Add(year[..count]);
    }

    /// <summary>Day of the mission, beginning with 1.</summary>
    public static int Day(double jd) => (int)Math.Max(1, Math.Floor(jd - Jd0) + 1);

    /// <summary>Heading in degrees, three digits.</summary>
    public static void Heading(ref CharWriter w, double degrees)
    {
        var d = (int)MathX.Round(degrees) % 360;
        w.Add((char)('0' + d / 100));
        w.Add((char)('0' + d / 10 % 10));
        w.Add((char)('0' + d % 10));
        w.Add('°');
    }

    public static string Number(double v, int decimals = 0)
    {
        var w = new CharWriter(stackalloc char[64]);
        w.Number(v, decimals);
        return w.Text.ToString();
    }

    public static string Date(double jd)
    {
        var w = new CharWriter(stackalloc char[64]);
        Date(ref w, jd);
        return w.Text.ToString();
    }
}
