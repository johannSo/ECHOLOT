using System.Runtime.InteropServices;
using Echolot.Core.World.Sites;
using Godot;

namespace Echolot.Game.Render;

/// <summary>From the plain triangles of the core to meshes of the engine. Works on every thread. UV2.x = height in the rest pose.</summary>
public static class MeshConvert
{
    /// <param name="data">Front faces anticlockwise, as in three.js; Godot wants them clockwise.</param>
    /// <param name="material">For the only surface, or null.</param>
    /// <param name="tangents">Needed by materials with a normal map.</param>
    /// <param name="custom0">Four numbers per point for CUSTOM0 of the shader.</param>
    /// <param name="custom1">The same for CUSTOM1.</param>
    public static ArrayMesh ToGodot(this MeshData data, Material? material = null, bool tangents = false, List<float>? custom0 = null, List<float>? custom1 = null)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = MemoryMarshal.Cast<float, Vector3>(CollectionsMarshal.AsSpan(data.Positions)).ToArray();
        if (data.Normals.Count > 0) arrays[(int)Mesh.ArrayType.Normal] = MemoryMarshal.Cast<float, Vector3>(CollectionsMarshal.AsSpan(data.Normals)).ToArray();
        if (data.Uvs.Count > 0) arrays[(int)Mesh.ArrayType.TexUV] = MemoryMarshal.Cast<float, Vector2>(CollectionsMarshal.AsSpan(data.Uvs)).ToArray();
        if (data.Colors.Count > 0) arrays[(int)Mesh.ArrayType.Color] = MemoryMarshal.Cast<float, Color>(CollectionsMarshal.AsSpan(data.Colors)).ToArray();
        if (data.Joints.Count > 0)
        {
            arrays[(int)Mesh.ArrayType.Bones] = data.Joints.ToArray();
            arrays[(int)Mesh.ArrayType.Weights] = data.Weights.ToArray();
            arrays[(int)Mesh.ArrayType.TexUV2] = data.Rest.ConvertAll(y => new Vector2(y, 0)).ToArray();
        }
        var indices = data.Indices.ToArray();
        for (var i = 0; i < indices.Length; i += 3) (indices[i + 1], indices[i + 2]) = (indices[i + 2], indices[i + 1]);
        arrays[(int)Mesh.ArrayType.Index] = indices;
        Mesh.ArrayFormat flags = 0;
        if (custom0 is not null)
        {
            arrays[(int)Mesh.ArrayType.Custom0] = custom0.ToArray();
            flags |= (Mesh.ArrayFormat)((long)Mesh.ArrayCustomFormat.RgbaFloat << (int)Mesh.ArrayFormat.FormatCustom0Shift);
        }
        if (custom1 is not null)
        {
            arrays[(int)Mesh.ArrayType.Custom1] = custom1.ToArray();
            flags |= (Mesh.ArrayFormat)((long)Mesh.ArrayCustomFormat.RgbaFloat << (int)Mesh.ArrayFormat.FormatCustom1Shift);
        }
        var mesh = new ArrayMesh();
        if (tangents)
        {
            using var tool = new SurfaceTool();
            tool.CreateFromArrays(arrays);
            GC.KeepAlive(arrays);   // see MeshArrays
            tool.GenerateTangents();
            if (flags == 0) tool.Commit(mesh);
            else
            {
                // The tool does not carry the numbers of our own; the points keep their order.
                var made = tool.CommitToArrays();
                foreach (var slot in (Mesh.ArrayType[])[Mesh.ArrayType.Custom0, Mesh.ArrayType.Custom1]) made[(int)slot] = arrays[(int)slot];
                mesh.AddArrays(Mesh.PrimitiveType.Triangles, made, flags: flags);
                GC.KeepAlive(made);
            }
        }
        else mesh.AddArrays(Mesh.PrimitiveType.Triangles, arrays, flags: flags);
        if (material is not null) mesh.SurfaceSetMaterial(0, material);
        return mesh;
    }
}
