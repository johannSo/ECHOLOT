using Echolot.Core.Game;
using Echolot.Core.World.Lake;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities.Lake;

/// <summary>Draws the shaft the capsule melts through the ice (class Shaft of src/entities/dive/ceiling.ts).</summary>
public sealed class ShaftView
{
    private static readonly StringName Scroll = "uScroll", Day = "uDay";

    private readonly MeshInstance3D _node;
    private readonly Rid _material;

    private ShaftView(LakeKit kit, Node3D root, ArrayMesh mesh, ShaderMaterial material)
    {
        _node = LakeKit.Show(root, "shaft", kit.Keep(mesh), material);
        _material = material.GetRid();
    }

    public static async GameTask<ShaftView> Load(LakeKit kit, Node3D root, LampShadows shadows, IceUnderside ice)
    {
        var color = await kit.Surface("clear_deep_ice_albedo", true);
        var normal = await kit.Surface("ice_fractured_normal", false);
        var material = kit.Material("lake_shaft", new RockPictures(color, normal, null));
        material.SetShaderParameter(ModelMaterials.Roughness, 0.3f);
        material.SetShaderParameter(ModelMaterials.NormalScale, 0.9f);
        var mesh = await Assets.Run(() => LakeKit.Upright(new IceShaft(ice).Mesh).ToGodot());
        return new ShaftView(kit, root, mesh, shadows.Fall(material));
    }

    public void Update(Dive dive)
    {
        if (_node.Visible != dive.ShaftShown) _node.Visible = dive.ShaftShown;
        if (!dive.ShaftShown) return;
        RenderingServer.MaterialSetParam(_material, Scroll, (float)-dive.ShaftScroll);
        RenderingServer.MaterialSetParam(_material, Day, (float)dive.ShaftDay);
    }
}
