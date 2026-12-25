using System.Runtime.InteropServices;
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

    /// <summary>A mesh of core/World/BodyMeshes: three numbers per point, from which the vertex shader makes a place.</summary>
    public static ArrayMesh Build((float[] Points, int[] Indices) mesh)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = MemoryMarshal.Cast<float, Vector3>(mesh.Points).ToArray();
        arrays[(int)Mesh.ArrayType.Index] = mesh.Indices;
        var made = new ArrayMesh();
        made.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return made;
    }

    /// <summary>Single points. custom0: four numbers per point, uvs: two.</summary>
    public static ArrayMesh Points(float[] places, float[]? custom0 = null, float[]? uvs = null)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = MemoryMarshal.Cast<float, Vector3>(places).ToArray();
        Mesh.ArrayFormat flags = 0;
        if (uvs is not null) arrays[(int)Mesh.ArrayType.TexUV] = MemoryMarshal.Cast<float, Vector2>(uvs).ToArray();
        if (custom0 is not null)
        {
            arrays[(int)Mesh.ArrayType.Custom0] = custom0;
            flags = (Mesh.ArrayFormat)((long)Mesh.ArrayCustomFormat.RgbaFloat << (int)Mesh.ArrayFormat.FormatCustom0Shift);
        }
        var made = new ArrayMesh();
        made.AddSurfaceFromArrays(Mesh.PrimitiveType.Points, arrays, flags: flags);
        return made;
    }

    public static ShaderMaterial Material(string shader) => new() { Shader = Assets.Keep<Shader>($"res://shaders/{shader}.gdshader") };

    /// <summary>Unit ball with the poles on Y.</summary>
    public static SphereMesh Ball(int segments, int rings) => new() { Radius = 1, Height = 2, RadialSegments = segments, Rings = rings - 1 };
}
