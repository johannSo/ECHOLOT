namespace Echolot.Core.Maths;

/// <summary>Port of src/core/math.ts.</summary>
public static class MathX
{
    public const double Deg = Math.PI / 180;

    /// <summary>Unlike Math.Clamp this never throws; NaN passes through as in JavaScript.</summary>
    public static double Clamp(double x, double a, double b) => x < a ? a : x > b ? b : x;
    public static double Lerp(double a, double b, double t) => a + (b - a) * t;
    public static double Saturate(double x) => Clamp(x, 0, 1);

    public static double Smoothstep(double a, double b, double x)
    {
        var t = Saturate((x - a) / (b - a));
        return t * t * (3 - 2 * t);
    }

    /// <summary>Approach independent of the frame rate: rate = 1 / time constant.</summary>
    public static double Damp(double a, double b, double rate, double dt) => Lerp(a, b, 1 - Math.Exp(-rate * dt));
    public static DVec3 Damp(in DVec3 a, in DVec3 b, double rate, double dt) => a.Lerp(b, 1 - Math.Exp(-rate * dt));

    public static double WrapPi(double a)
    {
        a = (a + Math.PI) % (2 * Math.PI);
        return (a < 0 ? a + 2 * Math.PI : a) - Math.PI;
    }

    /// <summary>JavaScript's Math.round: halves go up, also below zero.</summary>
    public static double Round(double x) => Math.Floor(x) + (x - Math.Floor(x) >= 0.5 ? 1 : 0);

    /// <summary>JavaScript's Math.sign.</summary>
    public static double Sign(double x) => x > 0 ? 1 : x < 0 ? -1 : x;

    public static double Hypot(double x, double y) => Math.Sqrt(x * x + y * y);
    public static double Hypot(double x, double y, double z) => Math.Sqrt(x * x + y * y + z * z);

    /// <summary>Latitude and longitude (degrees, east positive) to a unit vector in body axes (Y north, X = 0°/0°, Z = −90°E).</summary>
    public static DVec3 LatLonToDir(double lat, double lon)
    {
        double f = lat * Deg, l = lon * Deg, c = Math.Cos(f);
        return new DVec3(c * Math.Cos(l), Math.Sin(f), -c * Math.Sin(l));
    }

    public static (double Lat, double Lon) DirToLatLon(in DVec3 d) =>
        (Math.Asin(Clamp(d.Y / d.Length, -1, 1)) / Deg, Math.Atan2(-d.Z, d.X) / Deg);

    /// <summary>Local east and north for an up vector.</summary>
    public static (DVec3 East, DVec3 North) EastNorth(in DVec3 up)
    {
        var east = new DVec3(up.Z, 0, -up.X);
        if (east.LengthSq < 1e-12) east = DVec3.UnitX;
        east = east.Normalized();
        return (east, up.Cross(east).Normalized());
    }

    /// <summary>Orientation that looks (−Z) along forward, with Y as close to up as possible.</summary>
    public static DQuat LookQuat(in DVec3 forward, in DVec3 up)
    {
        var z = (-forward).Normalized();
        var x = up.Cross(z);
        if (x.LengthSq < 1e-10) x = (Math.Abs(z.Y) < 0.9 ? DVec3.UnitY : DVec3.UnitX).Cross(z);
        x = x.Normalized();
        return DQuat.FromBasis(x, z.Cross(x), z).Normalized();
    }

    public static string FormatDistance(double m)
    {
        var a = Math.Abs(m);
        if (a < 1000) return $"{Loc.Dec(m, a < 10 ? 1 : 0)} m";
        if (a < 1e6) return $"{Loc.Dec(m / 1e3, a < 1e5 ? 1 : 0)} km";
        if (a < 1e9) return $"{Loc.Grouped(Round(m / 1e3))} km";
        if (a < 7.5e9) return $"{Loc.Dec(m / 1e9, 2)} {Loc.L("Mio. km", "M km")}";
        if (a > 1e15) return $"{Loc.Dec(m / 9.4607e15, a < 9.4607e16 ? 1 : 0)} {Loc.L("Lichtjahre", "light years")}";
        return $"{Loc.Dec(m / 1.495978707e11, 2)} {Loc.L("AE", "AU")}";
    }

    public static string FormatSpeed(double v)
    {
        var a = Math.Abs(v);
        return a < 1000 ? $"{Loc.Dec(v, a < 10 ? 1 : 0)} m/s" : $"{Loc.Dec(v / 1000, a < 1e5 ? 2 : 0)} km/s";
    }
}
