using Echolot.Core.World;
using Godot;

namespace Echolot.Game.Render;

/// <summary>
/// One draw call: a mesh as often as a group of <see cref="DrawRows"/> has rows. Casters are only drawn into the shadow
/// maps; their box follows the group, so that the engine leaves the group out of splits it does not reach.
/// </summary>
public sealed class DrawGroup : IDisposable
{
    private static readonly StringName Base = "uBase";
    /// <summary>For groups that are chosen for the view already: never culled again.</summary>
    private static readonly Aabb Everywhere = new(-Vector3.One * 1e7f, Vector3.One * 2e7f);

    private readonly DrawRows _rows;
    private readonly int _group;
    private readonly bool _caster;
    private readonly MultiMesh _multi;
    private readonly MultiMeshInstance3D _node;
    private readonly Rid _instance;
    private int _count = -1, _start = -1;

    public DrawGroup(Node3D parent, string name, DrawRows rows, int group, Mesh mesh, Material material, int most, bool caster)
    {
        (_rows, _group, _caster) = (rows, group, caster);
        _multi = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = mesh, InstanceCount = most, VisibleInstanceCount = 0 };
        // The transforms are never looked at, but have to be valid.
        var transforms = new float[most * 12];
        for (var i = 0; i < most; i++) transforms[i * 12] = transforms[i * 12 + 5] = transforms[i * 12 + 10] = 1;
        _multi.Buffer = transforms;
        _node = new MultiMeshInstance3D
        {
            Name = name,
            Multimesh = _multi,
            MaterialOverride = material,
            CustomAabb = Everywhere,
            CastShadow = caster ? GeometryInstance3D.ShadowCastingSetting.ShadowsOnly : GeometryInstance3D.ShadowCastingSetting.Off,
            GIMode = GeometryInstance3D.GIModeEnum.Disabled,
            Visible = false,
        };
        parent.AddChild(_node);
        _instance = _node.GetInstance();
    }

    /// <summary>Takes over number, first row and box. offset = where the origin of the rows lies relative to the camera.</summary>
    public void Update(Vector3 offset = default)
    {
        int count = Math.Min(_rows.Count[_group], _multi.InstanceCount), start = _rows.Start[_group];
        if (count != _count)
        {
            if (count > 0 != _count > 0) _node.Visible = count > 0;
            _multi.VisibleInstanceCount = _count = count;
        }
        if (count == 0) return;
        if (start != _start) RenderingServer.InstanceGeometrySetShaderParameter(_instance, Base, _start = start);
        if (!_caster) return;
        ref readonly var box = ref _rows.Box[_group];
        RenderingServer.InstanceSetCustomAabb(_instance, new Aabb(box.Min.ToGodot() + offset, (box.Max - box.Min).ToGodot()));
    }

    /// <summary>The node goes with its parent; the numbers of the MultiMesh at once.</summary>
    public void Dispose()
    {
        _node.Multimesh = null;
        _multi.Dispose();
    }
}
