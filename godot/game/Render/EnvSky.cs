using Echolot.Core.Game;
using Echolot.Core.Maths;
using Godot;

namespace Echolot.Game.Render;

/// <summary>
/// Port of src/render/env.ts: light from the surroundings for Godot's ambient light and reflections, as a tiny model of sky
/// and planet. The radiance map is made afresh only when the light has changed noticeably.
/// </summary>
public sealed class EnvSky : IRenderPart
{
    private static readonly StringName AboveName = "uSky", BelowName = "uGround", UpName = "uUpDir", SunToName = "uSunTo", SunLightName = "uSunLight", PlanetDirName = "uPlanetDir", PlanetCosName = "uPlanetCos", EnergyName = "uEnergy";

    private readonly GameCore g;
    private readonly Godot.Environment _environment;
    private readonly ShaderMaterial _material = FarMesh.Material("env");
    private double _since = 99, _lastSum = -1, _lastCos;
    private DVec3 _lastDir = new(9, 9, 9);

    /// <summary>scene.environmentIntensity of the browser version: a narrow canyon sees less of the sky.</summary>
    public double Intensity { get; set; } = 1;
    /// <summary>How often the map has been made.</summary>
    public int Updates { get; private set; }

    public EnvSky(GameCore game, Godot.Environment environment)
    {
        g = game;
        _environment = environment;
        environment.Sky = new Sky { SkyMaterial = _material, RadianceSize = Sky.RadianceSizeEnum.Size64, ProcessMode = Sky.ProcessModeEnum.Quality };
        environment.AmbientLightSource = Godot.Environment.AmbientSource.Sky;
        environment.ReflectedLightSource = Godot.Environment.ReflectionSource.Sky;
        environment.AmbientLightSkyContribution = 1;
    }

    public void FrameDone(double real)
    {
        // AmbientLightEnergy only weighs AmbientLightColor; light that comes from the sky follows the energy of the background.
        if (_environment.BackgroundEnergyMultiplier != (float)Intensity) _environment.BackgroundEnergyMultiplier = (float)Intensity;
        var l = g.Light;
        _since += real;
        var sum = l.AmbientGround.X + l.AmbientGround.Y * 2 + l.AmbientSky.Z * 3 + l.AmbientSky.X;
        var toPlanet = -l.Up;
        var changed = Math.Abs(sum - _lastSum) > 0.08 * Math.Max(1e-6, Math.Abs(_lastSum)) || Math.Abs(l.PlanetCos - _lastCos) > 0.04 || (toPlanet - _lastDir).Length > 0.05;
        // A jump to another place: the old light could be 400 times too bright
        var jump = Math.Max(sum, _lastSum) > 1.6 * Math.Max(1e-9, Math.Min(sum, _lastSum));
        if (!g.Pipeline.ResetExposure && !((_since > 0.4 || (jump && _since > 0.05)) && changed)) return;
        _since = 0;
        (_lastSum, _lastCos, _lastDir) = (sum, l.PlanetCos, toPlanet);
        Updates++;
        _material.SetShaderParameter(AboveName, l.AmbientSky.ToGodot());
        _material.SetShaderParameter(BelowName, l.AmbientGround.ToGodot());
        _material.SetShaderParameter(UpName, l.Up.ToGodot());
        _material.SetShaderParameter(SunToName, l.SunDir.ToGodot());
        _material.SetShaderParameter(SunLightName, l.Sun.ToGodot());
        _material.SetShaderParameter(PlanetDirName, toPlanet.ToGodot());
        _material.SetShaderParameter(PlanetCosName, (float)l.PlanetCos);
        _material.SetShaderParameter(EnergyName, _environment.BackgroundEnergyMultiplier);
    }
}
