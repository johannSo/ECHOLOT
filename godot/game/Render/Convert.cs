using Echolot.Core.Maths;
using Godot;

namespace Echolot.Game.Render;

/// <summary>From the doubles of the simulation to Godot's floats. True positions only after subtracting the camera.</summary>
public static class Convert
{
    public static Vector3 ToGodot(this in DVec3 v) => new((float)v.X, (float)v.Y, (float)v.Z);
    public static Quaternion ToGodot(this in DQuat q) => new((float)q.X, (float)q.Y, (float)q.Z, (float)q.W);
    /// <summary>For shader parameters: a Basis or a Projection as Variant leaves garbage on the heap (turned.gdshaderinc).</summary>
    public static Vector4 ToVector4(this in DQuat q) => new((float)q.X, (float)q.Y, (float)q.Z, (float)q.W);
    public static Basis ToGodotBasis(this in DQuat q) => new(q.ToGodot());
    public static Vector3 ToGodot(this double[] v) => new((float)v[0], (float)v[1], (float)v[2]);
}
