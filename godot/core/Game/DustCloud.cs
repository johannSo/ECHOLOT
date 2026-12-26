using Echolot.Core.Maths;

namespace Echolot.Core.Game;

/// <summary>
/// The rolling cloud of dust around a ship that lands in an atmosphere: port of cloud in dust() of src/entities/shipView.ts.
/// It rolls outwards while the lift engines blow, comes loose and settles.
/// </summary>
public sealed class DustCloud
{
    /// <summary>Above this pressure in Pa dust floats, and above the second one it floats for long.</summary>
    public const double Air = 60, Dense = 1e4;
    private const double FirstRadius = 7;

    /// <summary>How much of it there is, 0…1.</summary>
    public double Amount { get; private set; }
    /// <summary>Radius in m.</summary>
    public double Radius { get; private set; } = FirstRadius;
    /// <summary>Age in s.</summary>
    public double Age { get; private set; }

    /// <summary>There is something to be seen of it.</summary>
    public bool Live => Amount > 0.01;
    /// <summary>Height of its rolls in m.</summary>
    public double Height => 0.7 + Radius * 0.085;

    /// <summary>How strongly the lift engines blow dust off the ground, 0…1.</summary>
    public static double Source(double lift, double altitude) =>
        Math.Sqrt(lift) * MathX.Smoothstep(0.02, 0.1, lift) * Math.Pow(MathX.Smoothstep(40, 3, altitude), 1.5);

    /// <summary>Highest dust above the ground in m.</summary>
    public double Top(double pressure) => pressure > Air ? Math.Max(2.6, Height * 1.9) : 2.6;

    /// <summary>Its density in the picture.</summary>
    public double Density(double pressure) => Amount * (pressure > Dense ? 0.14 : 0.2);

    public void Clear() => Amount = 0;

    /// <summary>The ship comes down with v m/s.</summary>
    public void Touchdown(double v, double pressure)
    {
        if (pressure > Air) Amount = Math.Min(1, Amount + 0.1 * v);
    }

    /// <param name="source">See <see cref="Source"/>.</param>
    /// <param name="pressure">Of the air at the ship in Pa.</param>
    /// <param name="dt">Seconds.</param>
    public void Update(double source, double pressure, double dt)
    {
        if (dt <= 0) return;
        var feed = pressure > Air ? source : 0;
        var settling = pressure > Dense ? 11 : feed > 0.05 ? 7 : 4.2;
        Amount = MathX.Clamp(Amount + (feed * 0.5 - Amount / settling) * dt, 0, 1);
        if (Amount < 0.02 && feed < 0.02)
        {
            (Amount, Radius, Age) = (0, FirstRadius, 0);
            return;
        }
        Radius += (feed * 9 + 1.6) * Math.Exp(-Math.Pow(Radius / 26, 2)) * dt;
        Age += dt;
    }
}
