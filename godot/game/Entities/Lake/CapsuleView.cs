using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Echolot.Core.World.Lake;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities.Lake;

/// <summary>
/// Draws the capsule "Lot" (class Cabin of src/entities/dive/cabin.ts): the cabin around the eye, or the hull from outside.
/// From inside, the booms with the lamps are seen through the window.
/// </summary>
public sealed class CapsuleView
{
    private const string Cabin = "props/capsule_interior.glb", Hull = "props/capsule.glb";

    private readonly RenderHost _host;
    private readonly Node3D _inside, _outside, _booms;
    private readonly Rid _lens;
    private readonly DiveLight _light = new(new DVec3(1, 0.62, 0.36), 1.45, 1.6);

    private CapsuleView(LakeKit kit, RenderHost host, CabinScreens screens, Node3D cabin, Node3D hull, ArrayMesh booms)
    {
        _host = host;
        _inside = kit.Root(new Node3D { Name = "cabin" });
        _outside = kit.Root(new Node3D { Name = "capsule" });
        _booms = kit.Root(new Node3D { Name = "booms" });

        _inside.AddChild(cabin);
        Furnish(LakeModels.Dress(kit, cabin, name => name switch
        {
            "screen" => ("cabin_screen", 0),
            "window" => ("cabin_glass", 40),
            "condensation" => ("cabin_glass", 41),
            _ => ("cabin", 0),
        }));
        Switch(kit, cabin, screens);

        _outside.AddChild(hull);
        var skin = LakeModels.Dress(kit, hull, name => name == "acrylic" ? ("lake_glass", 30) : ("lake_thing", 0));
        skin["cabin_screen"].SetShaderParameter(ModelMaterials.Emissive, new Vector3(0.288f, 0.44f, 0.496f) * 1.2f);
        _lens = skin["lamp_lens"].GetRid();
        LakeKit.Show(_booms, "booms", kit.Keep(booms), skin["capsule"]);
    }

    /// <summary>The hull as it is drawn from outside.</summary>
    public Node3D Outside => _outside;

    private static void Furnish(Dictionary<string, ShaderMaterial> cabin)
    {
        var window = cabin["window"];
        window.SetShaderParameter(ModelMaterials.Color, new Vector4(0, 0, 0, 0.02f));
        window.SetShaderParameter(ModelMaterials.Roughness, 0.05f);
        cabin["condensation"].SetShaderParameter(ModelMaterials.Color, new Vector4(1, 1, 1, 0.16f));
        cabin["cabin_lamp"].SetShaderParameter(ModelMaterials.Emissive, new Vector3(1, 0.72f, 0.42f) * 0.35f);
        cabin["indicator"].SetShaderParameter(ModelMaterials.Emissive, new Vector3(1, 0.48f, 0.16f) * 0.5f);
    }

    /// <summary>Each display gets a material of its own.</summary>
    private static void Switch(LakeKit kit, Node3D cabin, CabinScreens screens)
    {
        for (var i = 0; i < CapsulePages.Count; i++)
        {
            var node = (MeshInstance3D)cabin.FindChild($"screen_{i}", true, false);
            var glass = kit.Material("cabin_screen");
            var dark = new Color(0x020303ff).SrgbToLinear();
            glass.SetShaderParameter(ModelMaterials.Color, new Vector4(dark.R, dark.G, dark.B, 1));
            glass.SetShaderParameter(ModelMaterials.Roughness, 0.25f);
            if (screens.Picture(i) is { } picture) glass.SetShaderParameter("uPicture", picture);
            node.MaterialOverride = glass;
        }
    }

    public static async GameTask<CapsuleView> Load(LakeKit kit, RenderHost host, CabinScreens screens)
    {
        var booms = await Assets.Run(() =>
        {
            using var file = new GlbFile(Assets.Bytes(Hull));
            var mesh = file.Mesh("capsule");
            var kept = CapsuleBooms.Pick(mesh);
            mesh.Indices.Clear();
            mesh.Indices.AddRange(kept);
            return mesh.ToGodot();
        });
        var cabin = await LakeModels.Load(Cabin);
        var hull = await LakeModels.Load(Hull);
        return new CapsuleView(kit, host, screens, cabin, hull, booms);
    }

    /// <summary>Before the numbers of the frame are handed over.</summary>
    public void Light(LakeRows rows, Dive dive)
    {
        var inside = dive.View == "inside";
        _light.Intensity = 0.62;
        _light.Position = (Dive.Eye + new DVec3(0, 0.36, 0.12)).Rotate(dive.Quat) + dive.Local - dive.Water.Camera;
        rows.Light(LakeRows.Cabin, _light, inside);
    }

    public void Update(Dive dive)
    {
        var inside = dive.View == "inside";
        if (_inside.Visible != inside) _inside.Visible = inside;
        if (_booms.Visible != inside) _booms.Visible = inside;
        if (_outside.Visible == inside) _outside.Visible = !inside;
        _host.Place(_inside, dive.Pos + Dive.Eye.Rotate(dive.Quat), dive.Quat);
        _host.Place(_outside, dive.Pos, dive.Quat);
        _host.Place(_booms, dive.Pos, dive.Quat);
        RenderingServer.MaterialSetParam(_lens, ModelMaterials.Emissive, new Vector3(0.86f, 0.95f, 1) * (float)(0.02 + 9 * dive.LampLevel));
    }

    public void Hide()
    {
        _inside.Visible = false;
        _outside.Visible = false;
        _booms.Visible = false;
    }
}
