using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Game.Entities.Ship;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities.Gear;

/// <summary>The cables from things that were put down to their post (lay in src/story/carry.ts), see <see cref="CableLay"/>.</summary>
public sealed class CableView(GameCore g, RenderHost host) : IDisposable
{
    private sealed record Cable(Carry.Standing From, DVec3 To, MeshInstance3D Node);

    private readonly List<Cable> _cables = [];
    private readonly ShaderMaterial _material = ModelMaterials.Plain(0x15161a, 0, 0.62);

    /// <summary>For checks.</summary>
    public int Count => _cables.Count;

    public void Update(Carry carry)
    {
        for (var i = _cables.Count - 1; i >= 0; i--)
        {
            var (from, to, node) = _cables[i];
            if (from.WireTo is { } end && end.Equals(to) && Contains(carry.Shown, from))
            {
                host.Place(node, from.Pos);
                continue;
            }
            Free(node);
            _cables.RemoveAt(i);
        }
        for (var i = 0; i < carry.Shown.Count; i++)
        {
            var from = carry.Shown[i];
            if (from.WireTo is not { } to || Has(from) || g.Ground is not { } ground) continue;
            var node = new MeshInstance3D { Name = "cable", Mesh = Build(CableLay.Tube(CableLay.Way(from.Pos, from.Quat, to, ground, g.World.Ref.R))), MaterialOverride = _material };
            host.AddChild(node);
            host.Place(node, from.Pos);
            _cables.Add(new Cable(from, to, node));
        }
    }

    private static bool Contains(IReadOnlyList<Carry.Standing> list, Carry.Standing one)
    {
        for (var i = 0; i < list.Count; i++) if (list[i] == one) return true;
        return false;
    }

    private bool Has(Carry.Standing from)
    {
        foreach (var cable in _cables) if (cable.From == from) return true;
        return false;
    }

    private static ArrayMesh Build((float[] Points, float[] Normals, int[] Indices) tube)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = Vectors(tube.Points);
        arrays[(int)Mesh.ArrayType.Normal] = Vectors(tube.Normals);
        arrays[(int)Mesh.ArrayType.Index] = tube.Indices;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    private static Vector3[] Vectors(float[] list)
    {
        var made = new Vector3[list.Length / 3];
        for (var i = 0; i < made.Length; i++) made[i] = new Vector3(list[i * 3], list[i * 3 + 1], list[i * 3 + 2]);
        return made;
    }

    private static void Free(Node node)
    {
        if (GodotObject.IsInstanceValid(node)) node.Free();
    }

    public void Dispose()
    {
        foreach (var cable in _cables) Free(cable.Node);
        _cables.Clear();
        _material.Dispose();
    }
}
