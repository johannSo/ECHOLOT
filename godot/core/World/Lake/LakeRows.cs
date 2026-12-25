using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.World.Lake;

/// <summary>
/// What all materials of the dive need in a frame (the uniforms W of src/entities/dive/water.ts and the point lights), as rows
/// of four floats. They become one small picture, so nobody has to write dozens of uniforms into every material.
/// shaders/water.gdshaderinc and speck.gdshaderinc read the same rows.
/// </summary>
public sealed class LakeRows
{
    /// <summary>Numbers of the lights: glow of the nearest animal, lamp at the stern, wreck, cabin.</summary>
    public const int Glow = 0, Stern = 1, Wreck = 2, Cabin = 3;

    private const int Shells = 2, ShellColors = Shells + DiveWater.ShellCount, Lights = ShellColors + DiveWater.ShellCount, LightCount = 4,
        LightColors = Lights + LightCount, Bios = LightColors + LightCount, BioColors = Bios + DiveWater.BioCount;
    public const int Count = BioColors + DiveWater.BioCount;

    public float[] Values { get; } = new float[Count * 4];

    public void Fill(DiveWater water)
    {
        Set(0, water.Camera, water.Beat);
        Set(1, water.Nereus, water.Awake);
        for (var i = 0; i < DiveWater.ShellCount; i++)
        {
            Set(Shells + i, water.ShellPos[i], water.ShellRadius[i]);
            Set(ShellColors + i, water.ShellColor[i], i == 0 ? water.Trail : 0);
        }
        for (var i = 0; i < DiveWater.BioCount; i++)
        {
            Set(Bios + i, water.BioPos[i], water.BioSize[i]);
            Set(BioColors + i, water.BioColor[i], 0);
        }
    }

    public void Light(int i, DiveLight light, bool on)
    {
        Set(Lights + i, light.Position, light.Range);
        Set(LightColors + i, light.Color * (on ? light.Intensity : 0), light.Decay);
    }

    private void Set(int row, in DVec3 v, double w)
    {
        var at = row * 4;
        Values[at] = (float)v.X;
        Values[at + 1] = (float)v.Y;
        Values[at + 2] = (float)v.Z;
        Values[at + 3] = (float)w;
    }
}
