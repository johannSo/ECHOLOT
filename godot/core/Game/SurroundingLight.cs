using Echolot.Core.Maths;

namespace Echolot.Core.Game;

/// <summary>
/// The small model of the surroundings in src/render/env.ts (sky, disc of the planet, glow around the sun), evaluated on the
/// processor: for shaders that need the light from one direction only and must not depend on Godot's sky.
/// </summary>
public static class SurroundingLight
{
    private const int Samples = 64;
    /// <summary>Directions around +Z, denser towards it (cosine), so that a plain mean gives irradiance / π.</summary>
    private static readonly DVec3[] Around = [.. Enumerable.Range(0, Samples).Select(i =>
    {
        double r = Math.Sqrt((i + 0.5) / Samples), a = i * 2.399963229728653;
        return new DVec3(r * Math.Cos(a), r * Math.Sin(a), Math.Sqrt(1 - r * r));
    })];

    /// <summary>Radiance from direction d (unit vector, scene axes).</summary>
    public static DVec3 Radiance(SceneLight l, in DVec3 d)
    {
        var below = MathX.Smoothstep(l.PlanetCos - 0.03, l.PlanetCos + 0.03, -d.Dot(l.Up));
        var above = 1 + 0.6 * Math.Pow(Math.Max(0, 1 - Math.Abs(d.Dot(l.Up))), 3) + 0.8 * Math.Pow(Math.Max(0, d.Dot(l.SunDir)), 6);
        var sky = l.AmbientSky * (above / Math.PI);
        var ground = l.AmbientGround * (1 / Math.PI / Math.Max(0.02, 1 - l.PlanetCos * l.PlanetCos));
        return sky.Lerp(ground, below).Max(l.Sun * 2e-5);
    }

    /// <summary>Irradiance on a surface that faces n.</summary>
    public static DVec3 Irradiance(SceneLight l, in DVec3 n)
    {
        var turn = DQuat.FromUnitVectors(DVec3.UnitZ, n);
        var sum = DVec3.Zero;
        foreach (var d in Around) sum += Radiance(l, d.Rotate(turn));
        return sum * (Math.PI / Samples);
    }
}
