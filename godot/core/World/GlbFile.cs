using System.Buffers.Binary;
using System.Text.Json;
using Echolot.Core.World.Sites;

namespace Echolot.Core.World;

/// <summary>
/// Numbers out of an unpacked GLB file, on any thread and without graphics. Obstacles and the figure read their models
/// this way, because the engine only gives meshes back after a round trip to the graphics card.
/// </summary>
public sealed class GlbFile : IDisposable
{
    private readonly JsonDocument _document;
    private readonly ReadOnlyMemory<byte> _binary;

    public JsonElement Root => _document.RootElement;

    public GlbFile(ReadOnlyMemory<byte> glb)
    {
        var file = glb.Span;
        if (file.Length < 20 || BinaryPrimitives.ReadUInt32LittleEndian(file) != 0x46546c67) throw new InvalidDataException("Not a GLB file");
        var jsonLength = BinaryPrimitives.ReadInt32LittleEndian(file[12..]);
        _document = JsonDocument.Parse(glb.Slice(20, jsonLength));
        _binary = glb[(20 + jsonLength + 8)..];
        if (!Root.TryGetProperty("extensionsRequired", out var required)) return;
        foreach (var e in required.EnumerateArray())
            if (e.GetString() is "EXT_meshopt_compression" or "KHR_draco_mesh_compression") throw new InvalidDataException($"The model is still packed ({e})");
    }

    private static int Number(JsonElement e, string key, int fallback) => e.TryGetProperty(key, out var v) ? v.GetInt32() : fallback;

    private (int Start, int Stride, int Count, int Kind) Place(int accessor, int size)
    {
        var a = Root.GetProperty("accessors")[accessor];
        var view = Root.GetProperty("bufferViews")[a.GetProperty("bufferView").GetInt32()];
        var kind = a.GetProperty("componentType").GetInt32();
        var bytes = kind switch { 5121 => 1, 5123 => 2, 5125 or 5126 => 4, _ => throw new InvalidDataException($"component type {kind}") };
        return (Number(view, "byteOffset", 0) + Number(a, "byteOffset", 0), Number(view, "byteStride", size * bytes), a.GetProperty("count").GetInt32(), kind);
    }

    /// <summary>All values of an accessor with so many floats per entry.</summary>
    public float[] Floats(int accessor, int size)
    {
        var (start, stride, count, kind) = Place(accessor, size);
        if (kind != 5126) throw new InvalidDataException("Floats expected");
        var values = new float[count * size];
        var from = _binary.Span;
        for (var i = 0; i < values.Length; i++) values[i] = BinaryPrimitives.ReadSingleLittleEndian(from[(start + i / size * stride + i % size * 4)..]);
        return values;
    }

    /// <summary>The same for whole numbers.</summary>
    public int[] Indices(int accessor, int size = 1)
    {
        var (start, stride, count, kind) = Place(accessor, size);
        var values = new int[count * size];
        var from = _binary.Span;
        for (var i = 0; i < values.Length; i++)
        {
            var at = from[(start + i / size * stride + i % size * (kind switch { 5121 => 1, 5123 => 2, _ => 4 }))..];
            values[i] = kind switch { 5121 => at[0], 5123 => BinaryPrimitives.ReadUInt16LittleEndian(at), _ => BinaryPrimitives.ReadInt32LittleEndian(at) };
        }
        return values;
    }

    /// <summary>First surface of a node, in the axes of the node.</summary>
    public MeshData Mesh(string node)
    {
        foreach (var n in Root.GetProperty("nodes").EnumerateArray())
        {
            if (!n.TryGetProperty("name", out var name) || name.GetString() != node || !n.TryGetProperty("mesh", out var number)) continue;
            var surface = Root.GetProperty("meshes")[number.GetInt32()].GetProperty("primitives")[0];
            var attributes = surface.GetProperty("attributes");
            var mesh = new MeshData();
            mesh.Positions.AddRange(Floats(attributes.GetProperty("POSITION").GetInt32(), 3));
            if (attributes.TryGetProperty("NORMAL", out var normals)) mesh.Normals.AddRange(Floats(normals.GetInt32(), 3));
            if (attributes.TryGetProperty("TEXCOORD_0", out var uvs)) mesh.Uvs.AddRange(Floats(uvs.GetInt32(), 2));
            if (attributes.TryGetProperty("JOINTS_0", out var joints) && n.TryGetProperty("skin", out var skin))
            {
                mesh.Joints.AddRange(Indices(joints.GetInt32(), 4));
                mesh.Weights.AddRange(Floats(attributes.GetProperty("WEIGHTS_0").GetInt32(), 4));
                // The points are scaled to -1…1; the matrix that binds the root, which stands at 0, undoes it.
                var bind = Floats(Root.GetProperty("skins")[skin.GetInt32()].GetProperty("inverseBindMatrices").GetInt32(), 16);
                for (var i = 0; i < mesh.Points; i++) mesh.Rest.Add(mesh.Positions[i * 3 + 1] * bind[5] + bind[13]);
            }
            mesh.Indices.AddRange(surface.TryGetProperty("indices", out var indices) ? Indices(indices.GetInt32()) : Enumerable.Range(0, mesh.Points));
            return mesh;
        }
        throw new InvalidDataException($"no mesh at the node {node}");
    }

    public void Dispose() => _document.Dispose();
}
