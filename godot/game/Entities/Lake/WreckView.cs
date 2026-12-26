using Echolot.Core.Game;
using Echolot.Core.World;
using Echolot.Core.World.Lake;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities.Lake;

/// <summary>Draws the wreck of the probe Nereus and the reef on it (src/entities/dive/nereus.ts). <see cref="NereusWreck"/> is its logic.</summary>
public sealed class WreckView
{
    private const string Probe = "props/nereus.glb", Growth = "props/nereus_reef.glb", Led = "ping_led";
    private static readonly string[] Parts = ["nereus_reef", "reef_colony"], Shaders = ["lake_reef", "lake_colony"];

    private readonly Node3D _root;
    private readonly NereusWreck _wreck;
    private readonly Rid _led;

    private WreckView(LakeKit kit, Node3D root, LampShadows shadows, NereusWreck wreck, Node3D probe, ArrayMesh[] reef, RockPictures[][] pictures)
    {
        _wreck = wreck;
        _root = new Node3D { Name = "nereus", Position = wreck.Pos.ToGodot() };
        root.AddChild(_root);
        _root.AddChild(probe);
        var materials = LakeModels.Dress(kit, probe, name => (name == Led ? "lake_thing" : "lake_wreck", 0));
        _led = materials[Led].GetRid();
        shadows.Fall(materials["nereus"]);
        foreach (var node in probe.FindChildren("*", nameof(MeshInstance3D), true, false))
            if (node.Name != Led) shadows.Cast((MeshInstance3D)node);
        for (var i = 0; i < reef.Length; i++)
        {
            var node = LakeKit.Show(_root, Parts[i], kit.Keep(reef[i]), shadows.Fall(kit.Material(Shaders[i], pictures[i][0])));
            shadows.Cast(node, twoSided: i == 1);
        }
    }

    public static async GameTask<WreckView> Load(LakeKit kit, Node3D root, LampShadows shadows, IceUnderside ice, NereusWreck wreck)
    {
        var pictures = await RockPictures.Load(Growth, Parts);
        var reef = await Assets.Run(() =>
        {
            using var file = new GlbFile(Assets.Bytes(Growth));
            return Array.ConvertAll(Parts, name =>
            {
                var mesh = file.Mesh(name);
                Reef.Settle(mesh, ice, wreck);
                return mesh.ToGodot();
            });
        });
        return new WreckView(kit, root, shadows, wreck, await LakeModels.Load(Probe), reef, pictures);
    }

    public void Update(Dive dive)
    {
        if (_root.Visible != dive.WreckShown) _root.Visible = dive.WreckShown;
        if (dive.WreckShown) RenderingServer.MaterialSetParam(_led, ModelMaterials.Emissive, new Vector3(1, 0.42f, 0.12f) * (float)_wreck.LedGlow);
    }
}
