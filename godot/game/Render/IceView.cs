using System.Runtime.InteropServices;
using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Godot;

namespace Echolot.Game.Render;

/// <summary>
/// Draws the ice of the fight in the ring (src/render/icechunks.ts): pieces, splinters, mist with sparkle, and the visible
/// beams. Four calls at most, and one for each friend who shoots, all relative to the ship. State: <see cref="IceFight.Pieces"/> and <see cref="IceFight.Debris"/>.
/// </summary>
public sealed class IceView : IRenderPart, IDisposable
{
    private static readonly StringName T = "uT", K = "uK", A = "uA", B = "uB";
    private const int MistPriority = 21, RayPriority = 22;
    /// <summary>A weaker beam is not drawn.</summary>
    private const double Faint = 0.02;

    private readonly GameCore g;
    private readonly RenderHost _host;
    private readonly Node3D _root = new() { Name = "ice", Visible = false };
    private readonly ShaderMaterial _mistMaterial = FarMesh.Material("ice_mist"), _rayMaterial = FarMesh.Material("ice_ray");
    private readonly RowInstances _pieces, _shards, _mist;
    private readonly MeshInstance3D _ray;
    /// <summary>By slot.</summary>
    private readonly (MeshInstance3D Node, ShaderMaterial Material)?[] _friends = new (MeshInstance3D, ShaderMaterial)?[CrewTables.Max];
    private readonly float[] _pieceRows = new float[IceMeshes.PieceCount * IceMeshes.RowSize], _shardRows = new float[IceDebris.ShardCount * IceMeshes.RowSize];
    private IceDebris? _debris;
    private int _version;

    public IceView(GameCore game, RenderHost host)
    {
        (g, _host) = (game, host);
        _pieces = new RowInstances("ice_pieces", Triangles(IceMeshes.Ball(IceMeshes.PieceDetail)), FarMesh.Material("ice_chunk"), IceMeshes.PieceCount);
        _shards = new RowInstances("ice_splinters", Triangles(IceMeshes.Ball(IceMeshes.SplinterDetail)), FarMesh.Material("ice_chunk"), IceDebris.ShardCount);
        _mistMaterial.RenderPriority = MistPriority;
        _mist = new RowInstances("ice_mist", RowInstances.Quad(0.5f), _mistMaterial, IceDebris.ParticleCount);
        _rayMaterial.RenderPriority = RayPriority;
        _ray = FarMesh.Create("ice_ray", Triangles(IceMeshes.Ray()), _rayMaterial);
        foreach (var node in (ReadOnlySpan<Node3D>)[_pieces.Node, _shards.Node, _mist.Node, _ray]) _root.AddChild(node);
        host.AddChild(_root);
    }

    private static ArrayMesh Triangles(float[] points)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = MemoryMarshal.Cast<float, Vector3>(points).ToArray();
        var mesh = new ArrayMesh();
        mesh.AddArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    /// <summary>For drawing them behind the loading screen (see WarmUp).</summary>
    public Node3D[] Samples() => [_pieces.Sample(), _mist.Sample(), (Node3D)_ray.Duplicate()];

    void IRenderPart.FrameDone(double real)
    {
        var ice = g.Get<IceFight>("ice");
        var debris = ice?.Debris;
        if (_root.Visible != debris is not null) _root.Visible = debris is not null;
        if (ice is null || debris is null) return;
        if (_debris != debris) (_debris, _version) = (debris, -1);
        _host.Place(_root, g.Ship.Pos);
        Fill(_pieces, _pieceRows, IceMeshes.WritePieces(ice.Pieces, _pieceRows));
        Fill(_shards, _shardRows, IceMeshes.WriteShards(debris.Shards, _shardRows));
        DrawMist(debris);
        DrawRay(debris);
    }

    private static void Fill(RowInstances target, float[] rows, int count)
    {
        target.Count = count;
        if (count == 0) return;
        for (var i = 0; i < count; i++) rows.AsSpan(i * IceMeshes.RowSize, IceMeshes.RowSize).CopyTo(target.Rows.Row(i));
        target.Rows.Upload();
    }

    private void DrawMist(IceDebris debris)
    {
        _mist.Count = debris.Busy ? IceDebris.ParticleCount : 0;
        if (!debris.Busy) return;
        if (_version != debris.ParticleVersion)
        {
            _version = debris.ParticleVersion;
            for (var i = 0; i < IceDebris.ParticleCount; i++)
            {
                var row = _mist.Rows.Row(i);
                debris.ParticleStart.AsSpan(i * 4, 4).CopyTo(row);
                debris.ParticleMotion.AsSpan(i * 4, 4).CopyTo(row[4..]);
                debris.ParticleLook.AsSpan(i * 4, 4).CopyTo(row[8..]);
            }
            _mist.Rows.Upload();
        }
        RenderingServer.MaterialSetParam(_mistMaterial.GetRid(), T, (float)debris.Time);
    }

    private void DrawRay(IceDebris debris)
    {
        var ship = g.Ship.Pos - g.World.Camera;
        Draw(_ray, _rayMaterial, debris.Ray, debris.RayLight, debris.RayFrom + ship, debris.RayTo + ship, debris.Time);
        for (var i = 0; i < debris.Others.Length; i++)
        {
            ref readonly var ray = ref debris.Others[i];
            if (_friends[i] is null && ray.Strength <= Faint) continue;
            var (node, material) = _friends[i] ??= NewRay(i);
            Draw(node, material, ray.Strength, ray.Light, ray.From + ship, ray.To + ship, debris.Time);
        }
    }

    /// <summary>Beam of a friend: the same mesh and shader, with values of its own. Made when it is seen for the first time.</summary>
    private (MeshInstance3D Node, ShaderMaterial Material) NewRay(int slot)
    {
        var material = (ShaderMaterial)_rayMaterial.Duplicate();
        var node = FarMesh.Create($"ice_ray_{slot}", _ray.Mesh, material);
        _root.AddChild(node);
        return (node, material);
    }

    private static void Draw(MeshInstance3D node, ShaderMaterial shader, double strength, double light, in DVec3 from, in DVec3 to, double time)
    {
        var visible = strength > Faint;
        if (node.Visible != visible) node.Visible = visible;
        if (!visible) return;
        var material = shader.GetRid();
        RenderingServer.MaterialSetParam(material, A, from.ToGodot());
        RenderingServer.MaterialSetParam(material, B, to.ToGodot());
        RenderingServer.MaterialSetParam(material, T, (float)time);
        RenderingServer.MaterialSetParam(material, K, (float)light);
    }

    public void Dispose()
    {
        _pieces.Dispose();
        _shards.Dispose();
        _mist.Dispose();
        if (GodotObject.IsInstanceValid(_root)) _root.Free();
        _rayMaterial.Dispose();
        foreach (var friend in _friends) friend?.Material.Dispose();
    }
}
