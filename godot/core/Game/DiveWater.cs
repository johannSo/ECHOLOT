using Echolot.Core.Maths;

namespace Echolot.Core.Game;

/// <summary>
/// The uniforms W of src/entities/dive/water.ts as plain numbers: what the water, the ice and everything in it is lit by.
/// Dive writes them, the materials of the picture read them. Positions are relative to the camera.
/// </summary>
public sealed class DiveWater
{
    public const int BioCount = 8, ShellCount = 3;

    /// <summary>uWExt: loss per metre; red is gone after a few metres. uWSca: scattering per metre.</summary>
    public static readonly DVec3 Extinction = new(0.17, 0.045, 0.034);
    public const double Scattering = 0.0007;

    /// <summary>uCamL: the camera in local axes.</summary>
    public DVec3 Camera;
    /// <summary>uShell, uShellC: pressure waves (0 and 1 from the wreck, 2 the ping): centre, radius, colour.</summary>
    public readonly DVec3[] ShellPos = new DVec3[ShellCount], ShellColor = new DVec3[ShellCount];
    public readonly double[] ShellRadius = [1, 1, 1];
    /// <summary>uBio, uBioC: things that glow in the water (0 the wreck, 1…5 the singers): position, size, colour.</summary>
    public readonly DVec3[] BioPos = new DVec3[BioCount], BioColor = new DVec3[BioCount];
    public readonly double[] BioSize = [1, 1, 1, 1, 1, 1, 1, 1];
    /// <summary>uWAmb: the water's own faint light.</summary>
    public DVec3 Ambient;
    /// <summary>uWBeat: phase of the beat; uNer: middle of the wreck, local.</summary>
    public double Beat;
    public DVec3 Nereus;
    /// <summary>uAwake: how far from the wreck the ice has woken up (m); uTrail: strength of the glowing traces.</summary>
    public double Awake, Trail = 1;
}

/// <summary>A point light of the dive. Position relative to the camera, range in m.</summary>
public sealed class DiveLight(DVec3 color, double range, double decay)
{
    public DVec3 Color { get; } = color;
    public double Range { get; } = range;
    public double Decay { get; } = decay;
    public DVec3 Position;
    public double Intensity;
}

/// <summary>Something the sonar has found (local x, z). Strength 0…1, negative = the wave is still on its way.</summary>
public sealed class DiveEcho
{
    public double X, Z, Strength;
}

/// <summary>What the two screens in the cabin show (PanelData in src/entities/dive/cabin.ts).</summary>
/// <param name="Yaw">Heading of the capsule in rad.</param>
/// <param name="Speed">m/s</param>
/// <param name="Ceiling">Distance to the ice in m; 99 in the shaft.</param>
/// <param name="Floor">Distance to the lake bed in m.</param>
/// <param name="Ping">Radius of the ping in m, 0 = none.</param>
/// <param name="Target">Goal of the story, local, or null.</param>
public readonly record struct DivePanel(double Depth, double X, double Z, double Yaw, double Speed, double Ceiling, double Floor, bool Lamp, double Ping, DVec3? Target)
{
    /// <summary>Degrees, not wrapped.</summary>
    public double Heading => Yaw * 180 / Math.PI;
}

/// <summary>
/// The picture of the dive (task D7). Dive simulates without it; it is told when to come and go and otherwise reads
/// Dive's properties in its own Late.
/// </summary>
public interface IDiveScene
{
    /// <summary>Loads models and textures. The parts of the simulation (Ice, Singers, Wreck, Bubbles) exist already.</summary>
    GameTask Load();
    /// <summary>Everything stands in its place and the picture is black: prepare the shaders now.</summary>
    GameTask Warm();
    /// <summary>The capsule is on its way or in the water; false = back on the ice.</summary>
    void Show(bool on);
    /// <summary>Frees everything; Load may follow later.</summary>
    void Unload();
}

/// <summary>Port of the calculating part of src/entities/dive/nereus.ts: the wreck of the probe Nereus (2049), grown to the ice upside down.</summary>
public sealed class NereusWreck
{
    /// <summary>Foot at the ice and middle of the probe, local.</summary>
    public DVec3 Pos { get; }
    public DVec3 Middle { get; }
    /// <summary>Mean height of the ice around the foot; the reef follows the relief of the ice relative to it.</summary>
    public double IceHeight { get; }
    /// <summary>Is the working light on? Then the reef around the wreck turns warm.</summary>
    public bool On;
    /// <summary>Extra brightness for the direction, back to 1 by itself.</summary>
    public double Boost = 1;
    /// <summary>The ping light in the axes of the model (node ping_led of props/nereus.glb).</summary>
    public static readonly DVec3 Led = new(0.315571129322052, -1.8816412687301636, 0.3501586318016052);
    /// <summary>Strength of the glowing ping light (emissiveIntensity, colour 1, 0.42, 0.12).</summary>
    public double LedGlow { get; private set; }
    public DiveLight Light { get; } = new(new DVec3(1, 0.27, 0.07), 16, 2);
    private double _on;

    public NereusWreck(IceUnderside ice)
    {
        var at = DiveLayout.Nereus;
        var height = ice.HeightAt(at.X, at.Z);
        for (var i = 0; i < 12; i++) height += ice.HeightAt(at.X + Math.Cos(i / 12.0 * 6.283) * 2.2, at.Z + Math.Sin(i / 12.0 * 6.283) * 2.2);
        IceHeight = height / 13;
        Pos = new DVec3(at.X, IceHeight - 0.12, at.Z);
        Middle = Pos + new DVec3(0.35, -1.7, 0.2);
    }

    /// <param name="beat">0…1, envelope of the ping.</param>
    public void Update(double dt, double beat, DiveWater water)
    {
        _on = MathX.Damp(_on, On ? 1 : 0, 1.2, dt);
        double e = (0.25 + 0.75 * _on) * Boost, p = 0.04 + beat;
        LedGlow = 14 * p * e;
        // Warm against the blue-green: the wreck is the main character.
        Light.Intensity = (26 * _on + 85 * beat * (0.1 + 0.9 * _on)) * (0.6 + 0.4 * Boost);
        water.BioPos[0] = Pos + Led - water.Camera;
        water.BioSize[0] = 0.05;
        // Redder than the lamp: the water takes it away on the way.
        water.BioColor[0] = new DVec3(1, 0.2, 0.03) * (4.2 * p * e);
    }

    /// <summary>Call in Late.</summary>
    public void PlaceLight(in DVec3 camera) => Light.Position = Pos + Led + new DVec3(-0.9, -0.5, 1.9) - camera;
}
