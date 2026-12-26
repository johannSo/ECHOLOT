using Echolot.Core.World;

namespace Echolot.Core.Creatures;

/// <summary>
/// Port of loadGeometries in src/entities/creatures/gltfgeo.ts: the meshes of a model as plain numbers, with place and size
/// of their nodes applied. The second and third pair of texture coordinates together are the attribute "rig": the four numbers
/// that the browser version stores as _AFAN and _ARIG.
/// </summary>
public static class CreatureModel
{
    public static Dictionary<string, MeshData> Read(ReadOnlyMemory<byte> glb)
    {
        using var file = new GlbFile(glb);
        var made = new Dictionary<string, MeshData>();
        foreach (var node in file.Root.GetProperty("nodes").EnumerateArray())
        {
            if (!node.TryGetProperty("mesh", out var number)) continue;
            if (node.TryGetProperty("rotation", out _) || node.TryGetProperty("matrix", out _)) throw new InvalidDataException("a node of a creature is turned");
            var surface = file.Root.GetProperty("meshes")[number.GetInt32()].GetProperty("primitives")[0];
            var from = surface.GetProperty("attributes");
            float[] Of(string name, int size) => file.Floats(from.GetProperty(name).GetInt32(), size);
            var positions = Of("POSITION", 3);
            double[] at = Three(node, "translation", 0), scale = Three(node, "scale", 1);
            for (var i = 0; i < positions.Length; i++) positions[i] = (float)(positions[i] * scale[i % 3] + at[i % 3]);
            var attributes = new Dictionary<string, (int, float[])> { ["position"] = (3, positions), ["normal"] = (3, Of("NORMAL", 3)) };
            if (from.TryGetProperty("TEXCOORD_0", out _)) attributes["uv"] = (2, Of("TEXCOORD_0", 2));
            if (from.TryGetProperty("TEXCOORD_2", out _)) attributes["rig"] = (4, Pairs(Of("TEXCOORD_2", 2), Of("TEXCOORD_3", 2)));
            var indices = file.Indices(surface.GetProperty("indices").GetInt32());
            made[node.GetProperty("name").GetString()!] = new MeshData(attributes, indices, [indices.Length]);
        }
        return made;
    }

    private static double[] Three(System.Text.Json.JsonElement node, string key, double otherwise) =>
        node.TryGetProperty(key, out var v) ? [v[0].GetDouble(), v[1].GetDouble(), v[2].GetDouble()] : [otherwise, otherwise, otherwise];

    private static float[] Pairs(float[] first, float[] second)
    {
        var all = new float[first.Length * 2];
        for (var i = 0; i < first.Length; i += 2) (all[i * 2], all[i * 2 + 1], all[i * 2 + 2], all[i * 2 + 3]) = (first[i], first[i + 1], second[i], second[i + 1]);
        return all;
    }
}
