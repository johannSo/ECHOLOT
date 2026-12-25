using Echolot.Core.Game;
using Echolot.Game.Entities.Ship;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities.Gear;

/// <summary>Anchors and ropes of the mast on Titan (class Rig in src/game/storm.ts), as <see cref="MastRig"/> has worked them out.</summary>
public sealed class MastRigView : IDisposable
{
    private const int RopePriority = 9;
    private static readonly StringName Points = "uP", Tangents = "uT";

    private readonly Vector3[] _points = new Vector3[3 * (MastRig.Segments + 1)], _tangents = new Vector3[3 * (MastRig.Segments + 1)];
    private readonly ShaderMaterial _material = new() { Shader = ModelMaterials.Shader("mast_ropes"), RenderPriority = RopePriority };
    private readonly Node3D[] _anchors = new Node3D[3];
    private MastRig? _shown;
    private int _version = -1;

    public Node3D? Root { get; private set; }

    /// <summary>The ropes; without points they lie in the foot of the mast.</summary>
    public MeshInstance3D Ropes() => new()
    {
        Name = "ropes", Mesh = Band(), MaterialOverride = _material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        // The shader moves the points, so the engine cannot know where the ropes are.
        CustomAabb = new Aabb(new Vector3(-20, -20, -20), new Vector3(40, 40, 40)),
    };

    public void Update(RenderHost host, MastRig? rig, Func<string, Node3D?> copy)
    {
        if (rig is null)
        {
            Remove();
            return;
        }
        if (rig != _shown)
        {
            Remove();
            _shown = rig;
            Root = new Node3D { Name = "MastRig" };
            Root.AddChild(Ropes());
            for (var i = 0; i < _anchors.Length; i++)
            {
                _anchors[i] = copy("anker") ?? new Node3D();
                Root.AddChild(_anchors[i]);
            }
            host.AddChild(Root);
        }
        if (Root!.Visible != rig.Visible) Root.Visible = rig.Visible;
        if (!rig.Visible) return;
        host.Place(Root, rig.Mast);
        if (rig.Version == _version) return;
        _version = rig.Version;
        for (var i = 0; i < _anchors.Length; i++) (_anchors[i].Position, _anchors[i].Quaternion) = (rig.AnchorPos[i].ToGodot(), rig.AnchorQuat[i].ToGodot());
        for (var i = 0; i < _points.Length; i++) (_points[i], _tangents[i]) = (rig.Points[i].ToGodot(), rig.Tangents[i].ToGodot());
        _material.SetShaderParameter(Points, _points);
        _material.SetShaderParameter(Tangents, _tangents);
    }

    /// <summary>Two vertices per point: x = its number, y = side of the band.</summary>
    private static ArrayMesh Band()
    {
        var points = new Vector3[3 * (MastRig.Segments + 1) * 2];
        var indices = new List<int>();
        for (var i = 0; i < points.Length / 2; i++)
        {
            (points[i * 2], points[i * 2 + 1]) = (new Vector3(i, -1, 0), new Vector3(i, 1, 0));
            var v = i * 2;
            if (i % (MastRig.Segments + 1) != 0) indices.AddRange([v - 2, v - 1, v, v, v - 1, v + 1]);
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = points;
        arrays[(int)Mesh.ArrayType.Index] = indices.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    private void Remove()
    {
        if (_shown is null) return;
        if (GodotObject.IsInstanceValid(Root)) Root?.Free();
        (Root, _shown, _version) = (null, null, -1);
    }

    public void Dispose()
    {
        Remove();
        _material.Dispose();
    }
}
