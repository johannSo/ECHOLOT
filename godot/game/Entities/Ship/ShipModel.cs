using System.Text.RegularExpressions;
using Echolot.Core.Maths;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities.Ship;

/// <summary>A named point of ship.glb in ship axes; Dir is where the exhaust or the light goes.</summary>
public sealed record Port(string Name, DVec3 Pos, DVec3 Dir);

/// <summary>
/// One of the two models of the hull (ship.glb, ship_lod1.glb): moves gear, hatch, ladder and capsule bay to a progress of
/// 0…1 and presses the legs in. Port of make(), pose() and apply() in src/entities/ship/exterior.ts.
/// </summary>
public sealed partial class ShipModel
{
    private const int Legs = 4;
    private static readonly DVec3[] Hinge = [new(-1.6, -0.96, -5.15), new(1.6, -0.96, -5.15), new(-2.14, -0.94, 5.25), new(2.14, -0.94, 5.25)];
    private static readonly DVec3[] Ankle = [new(-2.72, -2.78, -5.45), new(2.72, -2.78, -5.45), new(-3.72, -2.78, 5.7), new(3.72, -2.78, 5.7)];

    private readonly record struct Track(int Index, int Bone, bool Turns);
    private sealed record Clip(Animation Animation, Track[] Tracks);

    public Node3D Root { get; }
    public Skeleton3D Rig { get; }
    public List<MeshInstance3D> Meshes { get; } = [];
    private readonly Clip?[] _clips;
    private readonly int[] _oleo = new int[Legs], _foot = new int[Legs];
    private readonly Vector3[] _oleoBase = new Vector3[Legs], _footBase = new Vector3[Legs], _legDir = new Vector3[Legs];

    [GeneratedRegex("^(eng_|rcs_|light_|foot_|eva_|cockpit_eye|cam_target|dock_port|capsule_bay)")]
    private static partial Regex PortName();

    public ShipModel(Node3D root)
    {
        Root = root;
        Rig = (Skeleton3D)root.FindChild("Skeleton3D", true, false);
        foreach (var node in root.FindChildren("*", nameof(MeshInstance3D), true, false)) Meshes.Add((MeshInstance3D)node);
        var player = (AnimationPlayer)root.FindChild("AnimationPlayer", true, false);
        _clips = [ReadClip(player, "gear"), ReadClip(player, "hatch"), ReadClip(player, "capsule")];
        // The bones are set by hand, a player would only cost time.
        player.GetParent().RemoveChild(player);
        player.QueueFree();
        foreach (var mesh in Meshes)
        {
            mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            // The box of a skinned mesh does not follow its bones.
            if (mesh.Skin is not null) mesh.CustomAabb = InMesh(mesh, new Aabb(-5, -3.6f, -10, 10, 7, 20));
        }
        for (var i = 0; i < Legs; i++)
        {
            _oleo[i] = Rig.FindBone($"gear{i}_oleo");
            _foot[i] = Rig.FindBone($"gear{i}_foot");
            _legDir[i] = (Ankle[i] - Hinge[i]).Normalized().ToGodot();
        }
    }

    private Clip? ReadClip(AnimationPlayer player, string name)
    {
        if (!player.HasAnimation(name)) return null;
        var animation = player.GetAnimation(name);
        var tracks = new List<Track>();
        for (var i = 0; i < animation.GetTrackCount(); i++)
        {
            // The importer adds every resting bone to every clip with a single key.
            if (animation.TrackGetKeyCount(i) < 2) continue;
            var kind = animation.TrackGetType(i);
            if (kind is not (Animation.TrackType.Position3D or Animation.TrackType.Rotation3D)) continue;
            tracks.Add(new Track(i, Rig.FindBone(animation.TrackGetPath(i).GetSubName(0)), kind == Animation.TrackType.Rotation3D));
        }
        return new Clip(animation, [.. tracks]);
    }

    /// <summary>A box in ship axes, in the axes of a mesh below the skeleton.</summary>
    private Aabb InMesh(MeshInstance3D mesh, Aabb box) => InShip(mesh).AffineInverse() * box;

    /// <summary>Place of a node in ship axes, also before it is in the scene.</summary>
    public Transform3D InShip(Node3D node)
    {
        var t = node.Transform;
        for (var p = node.GetParent(); p is Node3D up && p != Root; p = p.GetParent()) t = up.Transform * t;
        return Root.Transform * t;
    }

    public MeshInstance3D? Mesh(string name) => Meshes.Find(m => m.Name == name);

    /// <summary>All empty nodes with a meaning.</summary>
    public Dictionary<string, Port> Ports()
    {
        var ports = new Dictionary<string, Port>();
        foreach (var node in Root.FindChildren("*", nameof(Node3D), true, false))
        {
            var name = node.Name.ToString();
            if (node is MeshInstance3D || !PortName().IsMatch(name)) continue;
            var t = InShip((Node3D)node);
            var dir = -t.Basis.Z.Normalized();
            ports[name] = new Port(name, new DVec3(t.Origin.X, t.Origin.Y, t.Origin.Z), new DVec3(dir.X, dir.Y, dir.Z));
        }
        return ports;
    }

    /// <summary>Moving parts by progress 0…1. The legs stand unpressed afterwards.</summary>
    public void Pose(double gear, double hatch, double capsule)
    {
        Play(_clips[0], gear);
        Play(_clips[1], hatch);
        Play(_clips[2], capsule);
        for (var i = 0; i < Legs; i++)
        {
            _oleoBase[i] = Rig.GetBonePosePosition(_oleo[i]);
            _footBase[i] = Rig.GetBonePosePosition(_foot[i]);
        }
    }

    private void Play(Clip? clip, double progress)
    {
        if (clip is null) return;
        var time = MathX.Clamp(progress, 0, 1) * clip.Animation.Length * 0.99999;
        foreach (var t in clip.Tracks)
        {
            if (t.Turns) Rig.SetBonePoseRotation(t.Bone, clip.Animation.RotationTrackInterpolate(t.Index, time));
            else Rig.SetBonePosePosition(t.Bone, clip.Animation.PositionTrackInterpolate(t.Index, time));
        }
    }

    /// <summary>Presses the legs in by so many metres of height and turns the plates.</summary>
    public void Press(double[] press, DQuat[] tilt)
    {
        for (var i = 0; i < Legs; i++)
        {
            var d = _legDir[i];
            var move = d * (float)(-press[i] / Math.Max(0.3, -d.Y));
            Rig.SetBonePosePosition(_oleo[i], _oleoBase[i] + move);
            Rig.SetBonePosePosition(_foot[i], _footBase[i] + move);
            Rig.SetBonePoseRotation(_foot[i], tilt[i].ToGodot());
        }
    }

    /// <summary>Corners of a mesh as it stands now, in ship axes, and its triangles.</summary>
    public (Vector3[] Corners, int[] Indices) Triangles(MeshInstance3D mesh)
    {
        var arrays = mesh.Mesh.SurfaceGetArrays(0);
        var corners = arrays[(int)Godot.Mesh.ArrayType.Vertex].AsVector3Array();
        var indices = arrays[(int)Godot.Mesh.ArrayType.Index].AsInt32Array();
        // Godot turns front faces clockwise, three.js counterclockwise.
        for (var i = 0; i < indices.Length; i += 3) (indices[i + 1], indices[i + 2]) = (indices[i + 2], indices[i + 1]);
        if (mesh.Skin is not { } skin)
        {
            var t = InShip(mesh);
            for (var i = 0; i < corners.Length; i++) corners[i] = t * corners[i];
            return (corners, indices);
        }
        var bones = arrays[(int)Godot.Mesh.ArrayType.Bones].AsInt32Array();
        var weights = arrays[(int)Godot.Mesh.ArrayType.Weights].AsFloat32Array();
        var per = bones.Length / corners.Length;
        var rig = InShip(Rig);
        var matrices = new Transform3D[skin.GetBindCount()];
        for (var b = 0; b < matrices.Length; b++)
        {
            var bone = skin.GetBindBone(b);
            if (bone < 0) bone = Rig.FindBone(skin.GetBindName(b));
            // No bone has a parent. GetBoneGlobalPose would be out of date as long as the skeleton is not in the scene.
            matrices[b] = rig * Rig.GetBonePose(bone) * skin.GetBindPose(b);
        }
        for (var i = 0; i < corners.Length; i++)
        {
            var sum = Vector3.Zero;
            for (var k = 0; k < per; k++)
            {
                var w = weights[i * per + k];
                if (w > 0) sum += matrices[bones[i * per + k]] * corners[i] * w;
            }
            corners[i] = sum;
        }
        return (corners, indices);
    }
}
