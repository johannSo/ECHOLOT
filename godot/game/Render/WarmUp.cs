using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World.Sites;
using Godot;

namespace Echolot.Game.Render;

/// <summary>
/// Draws things for a few frames right in front of the camera, but too small to be seen. The engine and the driver compile
/// what a material needs when it is first drawn: up to a second, during which the picture stops. So this happens behind the
/// loading screen (src/render/warm.ts does the same in the browser version).
/// </summary>
public static class WarmUp
{
    private const int Frames = 3;

    /// <summary>Takes the nodes over and frees them afterwards; meshes and materials stay with their owners.</summary>
    public static async GameTask Draw(RenderHost host, params Node3D[] things)
    {
        var holder = new Node3D { Name = "WarmUp", Position = new Vector3(0, 0, -2), Scale = Vector3.One * 1e-4f };
        foreach (var thing in things)
        {
            thing.Visible = true;
            holder.AddChild(thing);
        }
        host.Camera.AddChild(holder);
        for (var i = 0; i < Frames; i++) await Assets.NextFrame();
        holder.QueueFree();
    }

    /// <summary>A triangle with a new material of this shader. The engine compiles per layout of the points, so it has to match the real mesh.</summary>
    /// <param name="shader">File without folder and extension.</param>
    /// <param name="custom">How many of CUSTOM0 and CUSTOM1 the points carry.</param>
    /// <param name="colors">Points have colours.</param>
    /// <param name="uvs">Points have places in a picture.</param>
    /// <param name="normals">Points have normals.</param>
    /// <param name="casts">Also into the shadow maps.</param>
    /// <param name="many">Drawn as a MultiMesh, as <see cref="RowInstances"/> do.</param>
    /// <param name="points">Single points instead of a triangle, as FarMesh.Points makes them.</param>
    public static GeometryInstance3D Sample(string shader, int custom = 0, bool colors = false, bool uvs = true, bool normals = true, bool casts = false, bool many = false, bool points = false)
    {
        var triangle = new MeshData();
        for (var i = 0; i < 3; i++) triangle.Add(new DVec3(i & 1, i >> 1, 0), DVec3.UnitZ, i & 1, i >> 1);
        triangle.Indices.AddRange([0, 1, 2]);
        if (colors) triangle.Colors.AddRange(Enumerable.Repeat(1f, 12));
        if (!uvs) triangle.Uvs.Clear();
        if (!normals) triangle.Normals.Clear();
        List<float> four = [.. new float[12]];
        var mesh = points
            ? FarMesh.Points(new float[9], custom > 0 ? new float[12] : null, uvs ? new float[6] : null)
            : triangle.ToGodot(custom0: custom > 0 ? four : null, custom1: custom > 1 ? four : null);
        GeometryInstance3D node;
        if (many)
        {
            var multi = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = mesh, InstanceCount = 1 };
            multi.SetInstanceTransform(0, Transform3D.Identity);
            node = new MultiMeshInstance3D { Multimesh = multi };
        }
        else node = new MeshInstance3D { Mesh = mesh };
        node.MaterialOverride = new ShaderMaterial { Shader = ModelMaterials.Shader(shader) };
        node.CastShadow = casts ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off;
        return node;
    }
}
