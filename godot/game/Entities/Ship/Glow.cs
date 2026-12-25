using Echolot.Core.Maths;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities.Ship;

/// <summary>Sets the luminance of a material, but only bothers the engine when it changes.</summary>
public sealed class Glow(ShaderMaterial material, Vector3 color)
{
    private float _last = float.NaN;
    private Vector3 _lastColor;

    public Glow(ShaderMaterial material) : this(material, Vector3.One) { }

    /// <summary>Colour of the material times a strength.</summary>
    public void Set(double strength)
    {
        var k = (float)strength;
        if (k == _last) return;
        _last = k;
        material.SetShaderParameter(ModelMaterials.Emissive, color * k);
    }

    public void Set(in DVec3 light)
    {
        var c = light.ToGodot();
        if (c == _lastColor) return;
        _lastColor = c;
        material.SetShaderParameter(ModelMaterials.Emissive, c);
    }
}
