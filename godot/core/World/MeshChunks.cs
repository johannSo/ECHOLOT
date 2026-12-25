using System.Numerics;

namespace Echolot.Core.World;

/// <summary>
/// Port of split() in src/render/chunk.ts: divides a large unmoving mesh (floes, debris) into pieces on a grid. A mesh over
/// hundreds of metres is always in view and in every shadow split, and would always be drawn as a whole.
/// </summary>
public static class MeshChunks
{
    /// <summary>Smaller meshes stay whole.</summary>
    public const int MinTriangles = 12000;
    public const double MinRadius = 45;

    /// <summary>
    /// Triangles by grid cell, as indices into the original vertices, in the order in which the cells first appear. Empty
    /// if everything lies in one cell.
    /// </summary>
    public static List<int[]> Split(ReadOnlySpan<Vector3> vertices, ReadOnlySpan<int> indices, double radius)
    {
        var size = Math.Max(26, radius / 3);
        var cells = new Dictionary<(int X, int Z), List<int>>();
        var order = new List<List<int>>();
        for (var i = 0; i + 2 < indices.Length; i += 3)
        {
            Vector3 a = vertices[indices[i]], b = vertices[indices[i + 1]], c = vertices[indices[i + 2]];
            var key = ((int)Math.Floor((a.X + b.X + c.X) / 3.0 / size), (int)Math.Floor((a.Z + b.Z + c.Z) / 3.0 / size));
            if (!cells.TryGetValue(key, out var list))
            {
                cells.Add(key, list = []);
                order.Add(list);
            }
            list.Add(indices[i]);
            list.Add(indices[i + 1]);
            list.Add(indices[i + 2]);
        }
        return order.Count < 2 ? [] : order.ConvertAll(l => l.ToArray());
    }

    /// <summary>The vertices a piece uses, and its indices into them.</summary>
    public static (int[] Used, int[] Indices) Compact(ReadOnlySpan<int> indices)
    {
        var place = new Dictionary<int, int>();
        var used = new List<int>();
        var result = new int[indices.Length];
        for (var i = 0; i < indices.Length; i++)
        {
            if (!place.TryGetValue(indices[i], out var at))
            {
                place.Add(indices[i], at = used.Count);
                used.Add(indices[i]);
            }
            result[i] = at;
        }
        return ([.. used], result);
    }
}
