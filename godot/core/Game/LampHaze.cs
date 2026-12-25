namespace Echolot.Core.Game;

/// <summary>How much of the light of the ship's lamps the air scatters: port of the light cones in effects() of src/entities/shipView.ts.</summary>
public static class LampHaze
{
    /// <summary>Radius around the ship in m in which the cones are drawn.</summary>
    public const double Reach = 70;

    /// <summary>Share scattered per metre; 0 = clear air or no lamps.</summary>
    public static double Density(GameCore g, double lampPower)
    {
        if (lampPower <= 0.01 || g.Lamps[0].Intensity + g.Lamps[1].Intensity <= 0 || g.Mode == "dive") return 0;
        var body = g.World.Ref.Id;
        double fog = 0;
        if (g.Ship.Pressure > 2e4 && body == "titan") fog = 0.0045;
        else if (g.Get<IClouds>("clouds") is { Here: > 0.01 } clouds && clouds.Id == body) fog = Math.Min(0.02, 1.2 / Math.Max(60, clouds.Visibility));
        return fog > 1e-4 ? fog : 0;
    }
}
