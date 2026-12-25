using Echolot.Core.World;
using Godot;

namespace Echolot.Game.Render;

/// <summary>
/// Port of chunkStatic in src/render/chunk.ts: divides the large unmoving meshes below a node into pieces that the engine can
/// leave out one by one. The mesh stays as the parent of its pieces (visibility, name) and draws nothing itself any more.
/// Unlike in the browser version every piece has points of its own, because Godot's surfaces cannot share them.
/// </summary>
public static class Chunks
{
    /// <summary>Meshes with this meta entry stay whole.</summary>
    public const string Whole = "whole";

    public static void Split(Node root, int minTriangles = MeshChunks.MinTriangles, double minRadius = MeshChunks.MinRadius)
    {
        var large = new List<MeshInstance3D>();
        Collect(root, large, minTriangles, minRadius);
        foreach (var node in large) Split(node);
    }

    private static void Collect(Node node, List<MeshInstance3D> large, int minTriangles, double minRadius)
    {
        foreach (var child in node.GetChildren()) Collect(child, large, minTriangles, minRadius);
        if (node is not MeshInstance3D { Mesh: ArrayMesh mesh } m || m.Skeleton is { IsEmpty: false } && m.Skin is not null) return;
        if (m.HasMeta(Whole) || m.GetChildCount() > 0 || mesh.GetSurfaceCount() != 1 || mesh.GetBlendShapeCount() > 0) return;
        var points = mesh.SurfaceGetArrayIndexLen(0) is > 0 and var n ? n : mesh.SurfaceGetArrayLen(0);
        if (points >= minTriangles * 3 && Radius(mesh) * m.Scale.X >= minRadius) large.Add(m);
    }

    private static double Radius(Mesh mesh) => mesh.GetAabb().Size.Length() / 2;

    private static void Split(MeshInstance3D node)
    {
        var mesh = (ArrayMesh)node.Mesh;
        var arrays = mesh.SurfaceGetArrays(0);
        var vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var indices = arrays[(int)Mesh.ArrayType.Index].VariantType == Variant.Type.Nil ? [.. Enumerable.Range(0, vertices.Length)] : arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
        var points = Array.ConvertAll(vertices, v => new System.Numerics.Vector3(v.X, v.Y, v.Z));
        var format = mesh.SurfaceGetFormat(0);
        foreach (var piece in MeshChunks.Split(points, indices, Radius(mesh)))
        {
            var (used, own) = MeshChunks.Compact(piece);
            var part = new Godot.Collections.Array();
            part.Resize((int)Mesh.ArrayType.Max);
            for (var i = 0; i < (int)Mesh.ArrayType.Index; i++) part[i] = Take(arrays[i], used, vertices.Length);
            part[(int)Mesh.ArrayType.Index] = own;
            var result = new ArrayMesh();
            result.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, part, flags: format & ~(Mesh.ArrayFormat)0xfff);
            result.SurfaceSetMaterial(0, mesh.SurfaceGetMaterial(0));
            node.AddChild(new MeshInstance3D { Mesh = result, MaterialOverride = node.MaterialOverride, CastShadow = node.CastShadow, Layers = node.Layers });
        }
        if (node.GetChildCount() > 0) node.Mesh = null;
    }

    /// <summary>The entries of the used points, whatever kind of array it is.</summary>
    private static Variant Take(Variant array, int[] used, int count)
    {
        static T[] Pick<T>(T[] from, int[] used, int count)
        {
            var each = from.Length / count;
            var to = new T[used.Length * each];
            for (var i = 0; i < used.Length; i++) Array.Copy(from, used[i] * each, to, i * each, each);
            return to;
        }
        return array.VariantType switch
        {
            Variant.Type.PackedVector3Array => Pick(array.AsVector3Array(), used, count),
            Variant.Type.PackedVector2Array => Pick(array.AsVector2Array(), used, count),
            Variant.Type.PackedColorArray => Pick(array.AsColorArray(), used, count),
            Variant.Type.PackedFloat32Array => Pick(array.AsFloat32Array(), used, count),
            Variant.Type.PackedByteArray => Pick(array.AsByteArray(), used, count),
            Variant.Type.PackedInt32Array => Pick(array.AsInt32Array(), used, count),
            _ => default,
        };
    }
}
