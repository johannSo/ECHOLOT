using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities.Ship;

/// <summary>Small work on meshes while loading.</summary>
public static class MeshTools
{
    /// <summary>Puts simple bodies together into one mesh with one surface per material, so that they cost few draw calls.</summary>
    public sealed class Builder
    {
        private readonly List<(Material Material, SurfaceTool Tool)> _parts = [];

        public void Add(PrimitiveMesh mesh, Transform3D place, Material material)
        {
            var i = _parts.FindIndex(p => p.Material == material);
            if (i < 0)
            {
                i = _parts.Count;
                _parts.Add((material, new SurfaceTool()));
            }
            _parts[i].Tool.AppendFrom(mesh, 0, place);
        }

        public ArrayMesh Build()
        {
            var mesh = new ArrayMesh();
            foreach (var (material, tool) in _parts)
            {
                tool.Commit(mesh);
                mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, material);
            }
            return mesh;
        }
    }

    /// <summary>Splits a mesh by the first corner of every triangle: z above and below a limit, in the axes that place leads to.</summary>
    public static (ArrayMesh Above, ArrayMesh Below) SplitAtZ(Mesh mesh, Transform3D place, float limit)
    {
        var arrays = mesh.SurfaceGetArrays(0);
        var corners = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
        List<int> above = [], below = [];
        for (var i = 0; i < indices.Length; i += 3) ((place * corners[indices[i]]).Z > limit ? above : below).AddRange([indices[i], indices[i + 1], indices[i + 2]]);
        return (With(above), With(below));

        ArrayMesh With(List<int> chosen)
        {
            var part = arrays.Duplicate();
            part[(int)Mesh.ArrayType.Index] = chosen.ToArray();
            var made = new ArrayMesh();
            made.AddArrays(Mesh.PrimitiveType.Triangles, part);
            return made;
        }
    }

    /// <summary>Ladder of the ship as a narrow plate: an eight-sided cylinder, flattened, tilted and moved, with the corners of three.js.</summary>
    public static void AddLadder(List<float> vertices, List<int> indices)
    {
        const int sides = 8;
        const double radius = 0.23, half = 1.25;
        var first = vertices.Count / 3;
        var tilt = -0.206;
        void Corner(double x, double y, double z)
        {
            x *= 0.35;
            vertices.Add((float)(x * Math.Cos(tilt) - y * Math.Sin(tilt) - 3.07));
            vertices.Add((float)(x * Math.Sin(tilt) + y * Math.Cos(tilt) - 1.66));
            vertices.Add((float)(z - 3.26));
        }
        void Ring(double y)
        {
            for (var i = 0; i <= sides; i++) Corner(radius * Math.Sin(i * Math.Tau / sides), y, radius * Math.Cos(i * Math.Tau / sides));
        }
        Ring(half);
        Ring(-half);
        for (var i = 0; i < sides; i++)
        {
            int a = first + i, b = a + sides + 1;
            indices.AddRange([a, b, a + 1, b, b + 1, a + 1]);
        }
        foreach (var top in new[] { true, false })
        {
            var middle = vertices.Count / 3;
            for (var i = 0; i < sides; i++) Corner(0, top ? half : -half, 0);
            Ring(top ? half : -half);
            for (var i = 0; i < sides; i++)
            {
                var rim = middle + sides + i;
                indices.AddRange(top ? [rim, rim + 1, middle + i] : [rim + 1, rim, middle + i]);
            }
        }
    }
}
