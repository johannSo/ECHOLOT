using System.Globalization;
using Echolot.Core.Maths;

namespace Echolot.Core.Ui;

/// <summary>Port of src/ui/fmt.ts, second part: finished texts for menus, map and logbook.</summary>
public static partial class Fmt
{
    private delegate void Writing(ref CharWriter w, double v);

    private static string Text(Writing write, double v)
    {
        var w = new CharWriter(stackalloc char[64]);
        write(ref w, v);
        return w.Text.ToString();
    }

    /// <summary>About three digits that mean something.</summary>
    public static string Sig(double v)
    {
        var a = Math.Abs(v);
        return Number(v, a >= 100 || a == 0 ? 0 : a >= 10 ? 1 : 2);
    }

    public static string DistText(double m) => Text(DistUnit, m);
    public static string SpeedText(double v) => Text(SpeedUnit, v);
    public static string TempText(double kelvin) => Text(Temp, kelvin);
    public static string PressureText(double pa) => Text(Pressure, pa);

    /// <summary>A length of time, for example a delay or a playing time.</summary>
    public static string Span(double seconds)
    {
        if (seconds < 1) return Loc.L($"unter 1 s", $"under 1 s");
        if (seconds < 90) return Number(seconds) + " s";
        if (seconds < 5400) return Number(seconds / 60) + " min";
        var hours = (int)Math.Floor(seconds / 3600);
        var minutes = (int)MathX.Round(seconds % 3600 / 60);
        return minutes != 0 ? $"{hours} h {minutes} min" : $"{hours} h";
    }

    public static string Days(double d)
    {
        if (d >= 1.5) return Number(d) + " " + Loc.L("Tage", "days");
        var hours = Number(d * 24);
        return hours + " " + Loc.L("Stunden", hours == "1" ? "hour" : "hours");
    }

    /// <summary>Time of rotation, in days.</summary>
    public static string Rotation(double d) => d < 3 ? Span(MathX.Round(d * 1440) * 60) : Number(d, d < 100 ? 1 : 0) + " " + Loc.L("Tage", "days");

    /// <summary>Time of day, "18:14".</summary>
    public static string Clock(double jd) =>
        DateTime.UnixEpoch.AddMilliseconds(Math.Truncate((jd - 2440587.5) * 864e5)).ToString("HH:mm", CultureInfo.InvariantCulture);

    public static string LatLon(double lat, double lon) =>
        $"{Number(Math.Abs(lat), 1)}° {(lat < 0 ? "S" : "N")}, {Number(Math.Abs(lon), 1)}° {(lon < 0 ? "W" : Loc.L("O", "E"))}";

    public static string Percent(double share) => Number(share * 100) + Loc.L(" %", "%");
}
