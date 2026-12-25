using Echolot.Core.Game;
using Godot;

namespace Echolot.Game.Render;

/// <summary>
/// Compiles what the ground, its rocks and the mark of a landing need behind the loading screen (see WarmUp). Otherwise the
/// picture stopped for a second at touchdown. The samples have meshes of the same make as the real ones: the engine compiles
/// per shader and per layout of the points.
/// </summary>
public sealed class GroundWarmUp(GameCore g, RenderHost host) : IGameSystem
{
    public string Name => "groundWarmUp";

    private static ShaderMaterial Of(string shader) => new() { Shader = ModelMaterials.Shader(shader) };

    /// <summary>One triangle; marks also carry normals and places in the net.</summary>
    private static ArrayMesh Triangle(bool indexed, bool mark)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = new Vector3[] { Vector3.Zero, Vector3.Right, Vector3.Up };
        if (indexed) arrays[(int)Mesh.ArrayType.Index] = new[] { 0, 1, 2 };
        if (mark)
        {
            arrays[(int)Mesh.ArrayType.Normal] = new Vector3[] { Vector3.Back, Vector3.Back, Vector3.Back };
            arrays[(int)Mesh.ArrayType.TexUV] = new Vector2[] { Vector2.Zero, Vector2.Right, Vector2.Down };
        }
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    /// <summary>The way DrawGroup draws.</summary>
    private static MultiMeshInstance3D Group(string shader, Mesh mesh, bool caster)
    {
        var multi = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = mesh, InstanceCount = 1 };
        multi.SetInstanceTransform(0, Transform3D.Identity);
        return new MultiMeshInstance3D
        {
            Multimesh = multi, MaterialOverride = Of(shader), CustomAabb = new Aabb(-Vector3.One * 1e6f, Vector3.One * 2e6f), GIMode = GeometryInstance3D.GIModeEnum.Disabled,
            CastShadow = caster ? GeometryInstance3D.ShadowCastingSetting.ShadowsOnly : GeometryInstance3D.ShadowCastingSetting.Off,
        };
    }

    public async GameTask Init()
    {
        ArrayMesh grid = Triangle(true, false), loose = Triangle(false, false);
        var ground = QualityTier.Of(g.Settings).Micro ? "terrain" : "terrain_low";
        await WarmUp.Draw(host, Group(ground, grid, false), Group("terrain_shadow", grid, true), Group("rocks", loose, false), Group("rocks_shadow", loose, true),
            new MeshInstance3D { Mesh = Triangle(true, true), MaterialOverride = Of("ground_mark"), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }
}
