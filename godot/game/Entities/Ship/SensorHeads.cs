using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities.Ship;

/// <summary>
/// Port of sensors() in src/entities/ship/exterior.ts: the crew's heads at belly and stern and the lamps on the mast. Each shows
/// where its player looks. Alone nobody makes this, then the ship has neither head and the mast lamps stand still.
/// </summary>
public sealed class SensorHeads
{
    private static readonly DVec3 BellyRest = new(0, 0, -1), SternRest = DVec3.UnitZ;

    private readonly Node3D _belly, _stern, _bellyHead, _sternHead, _mast;
    private readonly Quaternion _mastRest;
    private readonly DQuat _toHolder;

    /// <param name="fixtures">Lamps on the hull; the heads come and go with them.</param>
    /// <param name="mast">Lamps on the mast in their rest position.</param>
    /// <param name="toHolder">From the axes of the ship to those of the mast.</param>
    public SensorHeads(Node3D fixtures, Node3D mast, in DQuat toHolder)
    {
        (_mast, _mastRest, _toHolder) = (mast, mast.Quaternion, toHolder);
        // The same shader and make of points as the other lamps: nothing new to compile.
        var body = ModelMaterials.Plain(0x3a3c3f, 0.55, 0.55);
        var glass = ModelMaterials.Plain(0x0b0f14, 0.2, 0.08);
        var look = Look(body, glass);
        (_belly, _bellyHead) = Make("head_belly", HeadPorts.Of(Head.Belly).Pos, new DVec3(0, 0.38, 0));
        (_stern, _sternHead) = Make("head_stern", HeadPorts.Of(Head.Stern).Pos, new DVec3(0, -0.78, -0.35));

        // foot: where the rod stands on the hull, seen from the head
        (Node3D, Node3D) Make(string name, in DVec3 at, in DVec3 foot)
        {
            var rod = new MeshTools.Builder();
            var up = new Basis(DQuat.FromUnitVectors(DVec3.UnitY, (-foot).Normalized()).ToGodot());
            rod.Add(new CylinderMesh { TopRadius = 0.035f, BottomRadius = 0.05f, Height = (float)foot.Length, RadialSegments = 14, Rings = 1 }, new Transform3D(up, (foot * 0.5).ToGodot()), body);
            var node = new Node3D { Name = name, Position = at.ToGodot() };
            node.AddChild(Part("rod", rod.Build()));
            var head = Part("head", look);
            node.AddChild(head);
            fixtures.AddChild(node);
            return (node, head);
        }

        static MeshInstance3D Part(string name, ArrayMesh mesh) => new() { Name = name, Mesh = mesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
    }

    /// <summary>A ball with a short tube and its lens, looking along z.</summary>
    private static ArrayMesh Look(Material body, Material glass)
    {
        var lying = new Basis(Vector3.Right, Mathf.Pi / 2);
        var parts = new MeshTools.Builder();
        parts.Add(new SphereMesh { Radius = 0.095f, Height = 0.19f, RadialSegments = 20, Rings = 13 }, Transform3D.Identity, body);
        parts.Add(new CylinderMesh { TopRadius = 0.062f, BottomRadius = 0.07f, Height = 0.07f, RadialSegments = 18, Rings = 1 }, new Transform3D(lying, new Vector3(0, 0, 0.085f)), body);
        parts.Add(new CylinderMesh { TopRadius = 0.052f, BottomRadius = 0.052f, Height = 0.012f, RadialSegments = 18, Rings = 1 }, new Transform3D(lying, new Vector3(0, 0, 0.121f)), glass);
        return parts.Build();
    }

    /// <summary>Directions in the axes of the ship, null = nobody sits there.</summary>
    /// <param name="mast">Head on the mast.</param>
    /// <param name="belly">Head at the belly.</param>
    /// <param name="stern">Head at the stern.</param>
    /// <param name="own">The head whose picture is shown: it must not stand in its own way.</param>
    /// <param name="raised">Mast 0…1 extended.</param>
    public void Update(in DVec3? mast, in DVec3? belly, in DVec3? stern, Head? own, double raised)
    {
        Show(_belly, own != Head.Belly);
        Show(_stern, own != Head.Stern);
        Show(_mast, own != Head.Mast);
        _bellyHead.Quaternion = HeadPorts.Turn(belly ?? BellyRest).ToGodot();
        _sternHead.Quaternion = HeadPorts.Turn(stern ?? SternRest).ToGodot();
        // Further out the mast is a lamp for the ground, and its light has a fixed direction.
        _mast.Quaternion = raised < ShipLamps.Raised + 0.02 ? (_toHolder * HeadPorts.Turn(mast ?? ShipLamps.MastDir)).ToGodot() : _mastRest;
    }

    private static void Show(Node3D node, bool visible)
    {
        if (node.Visible != visible) node.Visible = visible;
    }
}
