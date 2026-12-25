using Echolot.Core.Maths;

namespace Echolot.Core.World;

/// <summary>
/// Port of the processor side of src/render/atmosphere.ts: density and pressure for the flight, colour of the sun and
/// light from the sky for the lighting. The picture of the air is made by the post effect.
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

    /// <summary>Share of the sunlight that arrives at height h (m); mu is the cosine of the sun's zenith angle.</summary>
    public DVec3 SunTransmittance(double h, double mu)
    {
        double R = Body.R, top = R + Params.Top, r = R + Math.Max(0, h), b = r * mu;
        if (r >= top && b > 0) return DVec3.One;
        var disc = b * b - (r - top) * (r + top);
        if (disc < 0) return DVec3.One;
        var horizon = -Math.Sqrt(Math.Max(0, 1 - R / r * (R / r)));
        var visible = MathX.Saturate((mu - horizon + 0.005) / 0.01);
        if (visible <= 0) return DVec3.Zero;
        const int steps = 40;
        var way = -b + Math.Sqrt(disc);
        var depth = DVec3.Zero;
        for (var i = 0; i < steps; i++)
        {
            double a0 = (double)i / steps, a1 = (double)(i + 1) / steps, s0 = a0 * a0 * way, s1 = a1 * a1 * way, t = (s0 + s1) / 2;
            depth += Extinction(Math.Max(0, Math.Sqrt(r * r + t * t + 2 * r * t * mu) - R)) * (s1 - s0);
        }
        return new DVec3(visible * Math.Exp(-depth.X), visible * Math.Exp(-depth.Y), visible * Math.Exp(-depth.Z));
    }

    private DVec3 Extinction(double h)
    {
        var a = Params;
        if (a.Base != 0) h = Math.Max(0, h - a.Base);
        double rayleigh = Math.Exp(-h / a.HR), mie = Math.Exp(-h / a.HM), layer = Math.Max(0, 1 - Math.Abs(h - a.AbsC) / a.AbsW);
        double Channel(int i) => a.Rayleigh[i] * rayleigh + (a.Mie[i] + a.MieAbs[i]) * mie + a.Abs[i] * layer;
        return new DVec3(Channel(0), Channel(1), Channel(2));
    }

    /// <summary>Rough diffuse light from the sky at height h as a share of the sun's: total transmission of a two-stream model minus the direct part.</summary>
    public DVec3 SkyIrradiance(double h, double mu)
    {
        var a = Params;
        if (a.Base != 0) h = Math.Max(0, h - a.Base);
        double day = Math.Max(0, mu + 0.12) / 1.12, rayleigh = a.HR * Math.Exp(-h / a.HR), mie = a.HM * Math.Exp(-h / a.HM);
        double Channel(int i)
        {
            var scattering = a.Rayleigh[i] * rayleigh + a.Mie[i] * mie;
            var absorption = a.MieAbs[i] * mie + a.Abs[i] * a.AbsW;
            var t = scattering * (1 - 0.6 * a.G * (a.Mie[i] > a.Rayleigh[i] ? 1 : 0));
            var w = scattering / Math.Max(1e-9, scattering + absorption);
            var total = 1 / (1 + 0.75 * t * (1 - 0.5 * a.Ground[i])) * Math.Exp(-Math.Sqrt(3 * (1 - w)) * (scattering + absorption) * 0.6);
            var direct = Math.Exp(-(scattering + absorption) / Math.Max(0.08, mu));
            return Math.Max(0, total * day - direct * Math.Max(0, mu));
        }
        return new DVec3(Channel(0), Channel(1), Channel(2));
    }
}
