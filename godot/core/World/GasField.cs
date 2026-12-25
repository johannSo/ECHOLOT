using Echolot.Core.Maths;

namespace Echolot.Core.World;

/// <summary>
/// Port of GAS_FIELD and of the numbers GasView.update computes in src/render/gas.ts. The shaders have the same functions
/// (gas_field.gdshaderinc); the clouds use these to know on the processor what the picture shows.
/// </summary>
public static class GasField
{
    /// <summary>Moons whose shadow falls on the clouds, at most.</summary>
    public const int MaxMoons = 4;

    /// <summary>Weight of the shift and of the drift, one per scale.</summary>
    private static readonly double[] Follow = [0.35, 1, 2.4], Wander = [0.2, 1, 4.9];

    /// <summary>uT of the shaders: the structure drifts to and fro within hours. seconds: uTime.</summary>
    public static double Drift(double seconds) => 0.22 * Math.Sin(seconds / 2600);

    /// <summary>gasShift. v: row of the map 0…1, north at 0; brightness: of the blurred map, times two.</summary>
    public static (double X, double Y) Shift(GasLook look, double v, double brightness)
    {
        var lat = (0.5 - v) * Math.PI;
        var j = Math.Sin(lat * look.Jets + 0.6) + 0.6 * Math.Sin(lat * look.Jets * 1.73 + 2);
        return (brightness * look.Shear * 0.6 + j * 0.35, brightness * look.Shear * 0.34);
    }

    /// <summary>gasQ: place in the tiles of scale i (0 to 2) for the place u, v of the map.</summary>
    public static (double X, double Y) Tile(GasLook look, int i, double u, double v, double brightness, double drift)
    {
        var shift = Shift(look, v, brightness);
        double n = look.N[i], a = look.A[i];
        return (u * n + shift.X * Follow[i] + shift.X * drift * Wander[i], v * n * 0.5 * a + shift.Y * Follow[i]);
    }

    /// <summary>1 near the clouds, 0 from afar: how much the air is drawn as a volume. hR: scale height, h: height above the clouds.</summary>
    public static double VolumeShare(double hR, double h) => MathX.Smoothstep(480 * hR, 200 * hR, h);

    /// <summary>Strength of the stage of the air. The air of Venus reaches so high that it is always drawn there.</summary>
    public static double AirStrength(GasLook look, double volume) => look.Id == "venus" ? 1 : volume;

    /// <summary>uAir: the thin blue layer in the shader of the globe, which stands in for the stage of the air.</summary>
    public static double ThinAir(GasLook look, double volume) => look.Id == "venus" ? 0 : 1 - volume;

    /// <summary>uNight. gain: PipelineState.SceneGain.</summary>
    public static double NightLight(GasLook look, double gain) => look.Night / Math.Max(1, gain);

    /// <summary>The large moons of a body, in the order of the table of bodies.</summary>
    public static IReadOnlyList<BodyDef> MoonsOf(string id) => [.. Bodies.All.Where(m => m.Parent == id && m.R > 4e5).Take(MaxMoons)];

    /// <summary>Centres of these moons in the axes of the body.</summary>
    public static void PlaceMoons(WorldModel world, string id, IReadOnlyList<BodyDef> moons, Span<DVec3> at)
    {
        var centre = world.BodyPos(id);
        var back = world.BodyQuat(id).Inverse();
        for (var i = 0; i < moons.Count; i++) at[i] = (world.BodyPos(moons[i].Id) - centre).Rotate(back);
    }
}
