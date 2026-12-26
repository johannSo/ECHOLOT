using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Game.Entities.Crew;
using Echolot.Game.Entities.Ship;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities.Lake;

/// <summary>
/// Draws the capsules of the others below the ice (make() in src/crew/capsules.ts): copies of the own hull with lenses of their
/// own and a position light in the colour of the suit, so that one sees in the dark who is coming. They are made together
/// with the lake, for every seat of the crew: somebody may still come down later.
/// </summary>
public sealed class FriendCapsules
{
    private static readonly Vector3 LensColour = new(0.86f, 0.95f, 1);
    /// <summary>On top of the hull, in the axes of the capsule.</summary>
    private static readonly Vector3 MarkPlace = new(0, 1.62f, 0.2f);

    private sealed class Boat(Node3D root, ShaderMaterial lens, ShaderMaterial mark)
    {
        public readonly Node3D Root = root;
        public readonly Glow Lens = new(lens, LensColour), Mark = new(mark);
        /// <summary>The colour as it was given, and as light.</summary>
        public string Colour = "";
        public DVec3 Light;
    }

    private readonly RenderHost _host;
    private readonly Boat?[] _boats = new Boat?[CrewTables.Max];

    /// <param name="kit">Frees everything.</param>
    /// <param name="host">Places the copies.</param>
    /// <param name="hull">The own capsule from outside, dressed for the water.</param>
    /// <param name="shadows">The own headlights throw the shadows of the others.</param>
    /// <param name="me">Own seat: that one stays free.</param>
    public FriendCapsules(LakeKit kit, RenderHost host, Node3D hull, LampShadows shadows, int me)
    {
        _host = host;
        var ball = kit.Keep(new SphereMesh { Radius = 0.055f, Height = 0.11f, RadialSegments = 12, Rings = 7 });
        for (var slot = 0; slot < _boats.Length; slot++)
        {
            if (slot == me) continue;
            // Node by node: made anew from its file, the model would have its first materials and its collider again.
            var root = (Node3D)hull.Duplicate(0);
            root.Name = "capsule_of_" + slot;
            kit.Root(root);
            _boats[slot] = Make(kit, root, ball, shadows);
        }
    }

    private static Boat Make(LakeKit kit, Node3D root, SphereMesh ball, LampShadows shadows)
    {
        ShaderMaterial? lens = null;
        foreach (var node in root.FindChildren("*", nameof(MeshInstance3D), true, false))
        {
            var mesh = (MeshInstance3D)node;
            var name = mesh.Mesh.SurfaceGetMaterial(0).ResourceName;
            if (name == "lamp_lens")
            {
                lens ??= kit.Wet((ShaderMaterial)mesh.MaterialOverride.Duplicate());
                mesh.MaterialOverride = lens;
            }
            else if (!name.Contains("acrylic") && !name.Contains("screen"))
            {
                shadows.Cast(mesh);
            }
        }
        var mark = kit.Material("lake_thing");
        var dark = new Color(0x050505ff).SrgbToLinear();
        mark.SetShaderParameter(ModelMaterials.Color, new Vector4(dark.R, dark.G, dark.B, 1));
        mark.SetShaderParameter(ModelMaterials.Metalness, 0f);
        mark.SetShaderParameter(ModelMaterials.Roughness, 0.3f);
        var light = LakeKit.Show(root, "position_light", ball, mark);
        light.Position = MarkPlace;
        shadows.Cast(light);
        return new Boat(root, lens ?? throw new InvalidDataException("the capsule has no lenses"), mark);
    }

    public void Update(Capsules capsules)
    {
        for (var slot = 0; slot < _boats.Length; slot++)
        {
            if (_boats[slot] is not { } boat) continue;
            var view = capsules.Shown(slot);
            var on = view is { On: true };
            if (boat.Root.Visible != on) boat.Root.Visible = on;
            if (!on) continue;
            _host.Place(boat.Root, view!.P + new DVec3(0, DiveLayout.RY, 0), view.Quat);
            if (boat.Colour != view.Color)
            {
                boat.Colour = view.Color;
                var light = CrewModels.Linear(view.Color);
                boat.Light = new DVec3(light.X, light.Y, light.Z);
            }
            boat.Lens.Set(view.Lens);
            boat.Mark.Set(boat.Light * view.Mark);
        }
    }
}
