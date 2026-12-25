namespace Echolot.Core.World;

// Port of src/world/bodies.ts. The numbers live in Data/bodies.json.

/// <summary>Atmosphere of a body. Coefficients in 1/m, heights in m.</summary>
public sealed record AtmoParams
{
    public double Top { get; init; }
    public required double[] Rayleigh { get; init; }
    public double HR { get; init; }
    public required double[] Mie { get; init; }
    public required double[] MieAbs { get; init; }
    public double HM { get; init; }
    public double G { get; init; }
    /// <summary>Absorbing layer (ozone, methane): coefficient, centre, width.</summary>
    public required double[] Abs { get; init; }
    public double AbsC { get; init; }
    public double AbsW { get; init; }
    /// <summary>Ground albedo for multiple scattering.</summary>
    public required double[] Ground { get; init; }
    /// <summary>Surface pressure in Pa and temperature in K.</summary>
    public double P0 { get; init; }
    public double T0 { get; init; }
    /// <summary>Height at which the scattering profiles begin (Venus: cloud tops).</summary>
    public double Base { get; init; }
}

/// <summary>a in m, angles in degrees, rates per century (planets), n in degrees per day.</summary>
public sealed record Orbit
{
    public double A { get; init; }
    public double E { get; init; }
    public double I { get; init; }
    public double Node { get; init; }
    public double Peri { get; init; }
    public double L { get; init; }
    public double N { get; init; }
    public double Da { get; init; }
    public double De { get; init; }
    public double Di { get; init; }
    public double Dnode { get; init; }
    public double Dperi { get; init; }
    /// <summary>"ecliptic" or "equator" (of the parent).</summary>
    public string Plane { get; init; } = "ecliptic";
}

public sealed record RingSpan(double Inner, double Outer);

public sealed record BodyDef
{
    public required string Id { get; init; }
    public required LText Name { get; init; }
    public string? Parent { get; init; }
    /// <summary>"star", "rocky", "gas" or "cloudy".</summary>
    public required string Kind { get; init; }
    public double R { get; init; }
    public double Flat { get; init; }
    public double Mu { get; init; }
    public double G { get; init; }
    public Orbit? Orbit { get; init; }
    /// <summary>Right ascension and declination of the pole (J2000, degrees).</summary>
    public double[]? Pole { get; init; }
    public double W0 { get; init; }
    public double Wd { get; init; }
    /// <summary>Tidally locked to the parent.</summary>
    public bool Locked { get; init; }
    public required double[] Albedo { get; init; }
    public double GeoAlbedo { get; init; }
    public double TempK { get; init; }
    public bool Landable { get; init; }
    public AtmoParams? Atmo { get; init; }
    /// <summary>Terrain style of the procedural detail.</summary>
    public string? Style { get; init; }
    public RingSpan? Rings { get; init; }
    public bool Major { get; init; }
}

public static class Bodies
{
    public const double AU = 1.495978707e11;

    public static readonly IReadOnlyList<BodyDef> All = WorldData.Read<BodyDef[]>("bodies.json");
    private static readonly Dictionary<string, BodyDef> ById = All.ToDictionary(b => b.Id);

    public static BodyDef Get(string id) => ById[id];
    public static BodyDef? Find(string id) => ById.GetValueOrDefault(id);
}
