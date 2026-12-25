using Godot;

namespace Echolot.Game.Render;

/// <summary>Meshes of distant things: no shadows, never culled by their box, which means nothing at such distances.</summary>
public static class FarMesh
{
    public static MeshInstance3D Create(string name, Mesh mesh, Material material)
    {
        var node = new MeshInstance3D
        {
            Name = name,
            Mesh = mesh,
            MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            GIMode = GeometryInstance3D.GIModeEnum.Disabled,
            Visible = false,
        };
        RenderingServer.InstanceSetIgnoreCulling(node.GetInstance(), true);
        return node;
    }

    public static ShaderMaterial Material(string shader) => new() { Shader = Assets.Keep<Shader>($"res://shaders/{shader}.gdshader") };

    /// <summary>Unit ball with the poles on Y.</summary>
    public static SphereMesh Ball(int segments, int rings) => new() { Radius = 1, Height = 2, RadialSegments = segments, Rings = rings - 1 };
}
