using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Core.Game;

/// <summary>
/// Glow of the entry into an atmosphere: port of the numbers late() and effects() in src/entities/shipView.ts work out. The
/// skin glows by its temperature, also after the entry; the gas around the ship only while it heats.
/// </summary>
public sealed class EntryGlow
{
    /// <summary>From this temperature in K on something glows.</summary>
    private const double Begin = 850;

    /// <summary>Glow of the skin, 0 = cold; 1 at 1750 K.</summary>
    public double Heat { get; private set; }
    /// <summary>Share of it that lights up the cabin.</summary>
    public double Cabin { get; private set; }
    /// <summary>Where the ship drives into the air, on true axes.</summary>
    public DVec3 Flow { get; private set; } = new(0, 0, -1);
    /// <summary>Light of the skin at its hottest point.</summary>
    public DVec3 Skin { get; private set; }

    /// <summary>The gas shines.</summary>
    public bool Gas { get; private set; }
    /// <summary><see cref="Flow"/> in ship axes.</summary>
    public DVec3 LocalFlow { get; private set; } = new(0, 0, -1);
    /// <summary>Strength of the gas; distance of the shock wave at the stagnation point, length of the wake and its half width in m.</summary>
    public double Strength { get; private set; }
    public double Gap { get; private set; } = 0.4;
    public double Wake { get; private set; } = 16;
    public double Width { get; private set; } = 3;
    /// <summary>Colours of the gas from hot to cool, and the light they stand for.</summary>
    public DVec3 Hot { get; private set; }
    public DVec3 Middle { get; private set; }
    public DVec3 Cool { get; private set; }
    public double Light { get; private set; }

    /// <param name="g">Ship, body and mode.</param>
    /// <param name="hullT">Temperature of the skin in K.</param>
    /// <param name="day">Daylight at the ship, 0…1.</param>
    /// <param name="inside">The camera sits in the cockpit.</param>
    public void Late(GameCore g, double hullT, double day, bool inside)
    {
        var s = g.Ship;
        Heat = g.Mode != "menu" && hullT > Begin ? Math.Pow((hullT - Begin) / 900, 2.2) : 0;
        Cabin = Math.Min(1, Heat) * 0.5;
        // A lifting body: in an entry the air comes from below at a slant, onto belly and nose.
        var flow = s.Vel.LengthSq > 1 ? s.Vel.Normalized() : new DVec3(0, 0, -1).Rotate(s.Quat);
        var forward = new DVec3(0, 0, -1).Rotate(s.Quat);
        Flow = flow.AddScaled(new DVec3(0, -1, 0).Rotate(s.Quat), 0.62 * MathX.Smoothstep(0.3, 0.9, flow.Dot(forward))).Normalized();
        LocalFlow = Flow.Rotate(s.Quat.Inverse());
        Skin = BlackBody(hullT) * (g.Pipeline.RefLum * 0.62 * Math.Min(Heat, 1.8));

        var gasT = Math.Pow(s.HeatFlux * 1.9e7, 0.25);
        var gas = gasT > Begin ? Math.Min(Heat, 1.25 * Math.Pow((gasT - Begin) / 900, 2.2)) : 0;
        Gas = gas > 0.02 && !s.Landed && g.Mode != "dive";
        if (!Gas) return;
        var k = Math.Min(1.6, gas);
        var a = LocalFlow;
        Strength = (inside ? 0.5 : 0.9) * Math.Pow(k, 0.7);
        Gap = 0.30 + 0.16 * MathX.Saturate(1 - k);
        Wake = 34 + 38 * k;
        Width = Math.Max(1.7, Math.Sqrt(Square(3.0 * a.Z) + Square(8.5 * a.Y) * 0.28 + Square(4 * a.X)) * 0.8);
        Light = g.Pipeline.RefLum * (0.35 + 0.65 * day);
        (Hot, Middle, Cool) = Colours(g.World.Ref);
    }

    private static double Square(double x) => x * x;

    /// <summary>Own light of the gas: hydrogen rose, air pink and orange, carbon dioxide violet.</summary>
    private static (DVec3 Hot, DVec3 Middle, DVec3 Cool) Colours(BodyDef body)
    {
        if (body.Kind == "gas") return (new(1, 0.7, 0.72), new(1, 0.27, 0.36), new(1, 0.2, 0.14));
        if (body.Id is "earth" or "titan") return (new(1, 0.8, 0.72), new(1, 0.42, 0.4), new(1, 0.34, 0.1));
        return (new(1, 0.8, 0.95), new(0.94, 0.36, 0.66), new(1, 0.33, 0.13));
    }

    /// <summary>Colour of something that glows at so many K, red = 1.</summary>
    public static DVec3 BlackBody(double kelvin)
    {
        var x = MathX.Saturate((kelvin - 800) / 1400);
        return new DVec3(1, 0.18 + 0.52 * x, 0.02 + 0.34 * x * x);
    }
}
