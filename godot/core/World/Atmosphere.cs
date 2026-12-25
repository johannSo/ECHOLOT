namespace Echolot.Core.World;

/// <summary>
/// Port of the processor side of src/render/atmosphere.ts, as far as the physics needs it: density and pressure.
/// The colours of sun and sky (sunTransmittance, skyIrradiance) belong to the renderer's task and can be added here.
/// </summary>
public sealed class Atmosphere
{
    public BodyDef Body { get; }
    public AtmoParams Params { get; }

    public Atmosphere(BodyDef body)
    {
        Body = body;
        Params = body.Atmo ?? throw new ArgumentException($"{body.Id} has no atmosphere", nameof(body));
    }

    /// <summary>Density as a share of the one at height 0.</summary>
    public double Density(double h) => Math.Exp(-Math.Max(0, h) / Params.HR);

    /// <summary>Pressure in Pa.</summary>
    public double Pressure(double h) => Params.P0 * Math.Exp(-h / Params.HR);
}
