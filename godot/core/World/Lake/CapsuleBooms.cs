using Echolot.Core.World.Sites;

namespace Echolot.Core.World.Lake;

/// <summary>Port of Cabin.arms in src/entities/dive/cabin.ts: the parts of the hull that can be seen through the window (booms, lamps).</summary>
public static class CapsuleBooms
{
    /// <summary>Triangles of the outer model outside the sphere, in front and not far below.</summary>
    public static List<int> Pick(MeshData hull)
    {
        var keep = new List<int>();
        for (var t = 0; t < hull.Indices.Count; t += 3)
        {
            var all = true;
            for (var k = 0; k < 3 && all; k++)
            {
                var p = hull.Position(hull.Indices[t + k]);
                all = !(p.LengthSq < 1.075 * 1.075 || p.Z > -0.05 || p.Y < -1.15);
            }
            if (all) keep.AddRange([hull.Indices[t], hull.Indices[t + 1], hull.Indices[t + 2]]);
        }
        return keep;
    }
}
