using Echolot.Core.Game;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities;

/// <summary>Soft dark spots where soles and body keep the light of the sky away from the ground (contactMesh in src/entities/astronaut.ts).</summary>
public sealed class ContactShadow
{
    private static readonly StringName[] Spot = ["uSpot0", "uSpot1", "uSpot2"], SpotNormal = ["uNormal0", "uNormal1", "uNormal2"];
    private readonly ShaderMaterial _material = new() { Shader = ModelMaterials.Shader("contact"), RenderPriority = 7 };

    /// <summary>Belongs below the node of the figure.</summary>
    public MeshInstance3D Node { get; }

    public ContactShadow() => Node = new MeshInstance3D
    {
        Name = "ContactShadow", Mesh = SpotQuads(), MaterialOverride = _material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        CustomAabb = new Aabb(-2, -2, -2, 4, 4, 4),
    };

    public void Show(bool visible, ContactSpot[] spots)
    {
        if (Node.Visible != visible) Node.Visible = visible;
        if (!visible) return;
        var material = _material.GetRid();
        for (var i = 0; i < Spot.Length; i++)
        {
            ref readonly var s = ref spots[i];
            var p = s.Pos.ToGodot();
            RenderingServer.MaterialSetParam(material, Spot[i], new Vector4(p.X, p.Y, p.Z, (float)s.Strength));
            RenderingServer.MaterialSetParam(material, SpotNormal[i], s.Normal.ToGodot());
        }
    }

    private static ArrayMesh SpotQuads()
    {
        var corners = new Vector3[12];
        var indices = new int[18];
        for (var i = 0; i < 3; i++)
        {
            (corners[i * 4], corners[i * 4 + 1], corners[i * 4 + 2], corners[i * 4 + 3]) = (new(-1, -1, i), new(1, -1, i), new(1, 1, i), new(-1, 1, i));
            new[] { 0, 1, 2, 0, 2, 3 }.Select(k => i * 4 + k).ToArray().CopyTo(indices, i * 6);
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = corners;
        arrays[(int)Mesh.ArrayType.Index] = indices;
        var mesh = new ArrayMesh();
        mesh.AddArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }
}
