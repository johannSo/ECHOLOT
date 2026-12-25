using Echolot.Core.World;
using Godot;

namespace Echolot.Game.Render;

/// <summary>Port of src/render/aurora.ts: polar light above both magnetic poles of the Earth. The folds are made in the vertex shader.</summary>
public sealed class AuroraView
{
    private static readonly StringName CamB = "uCamB", SunB = "uSunB", Rot = "uRot", K = "uK";
    private static ArrayMesh? _mesh;

    private readonly MeshInstance3D[] _nodes = new MeshInstance3D[AuroraOval.Both.Count];
    private readonly ShaderMaterial[] _materials = new ShaderMaterial[AuroraOval.Both.Count];

    public AuroraView(AirVeil veil)
    {
        for (var i = 0; i < _nodes.Length; i++)
        {
            var oval = AuroraOval.Both[i];
            var material = _materials[i] = FarMesh.Material("aurora");
            material.RenderPriority = -27;
            material.SetShaderParameter("uPole", oval.Pole.ToGodot());
            material.SetShaderParameter("uP1", oval.Side.ToGodot());
            material.SetShaderParameter("uP2", oval.Other.ToGodot());
            veil.Attach(material);
            _nodes[i] = FarMesh.Create("aurora", _mesh ??= FarMesh.Build(BodyMeshes.Aurora()), material);
        }
    }

    public void AddTo(Node3D parent)
    {
        foreach (var node in _nodes) parent.AddChild(node);
    }

    public void Update(Globe globe)
    {
        for (var i = 0; i < _nodes.Length; i++)
        {
            var visible = AuroraOval.Both[i].Visible(globe.Camera, globe.Distance);
            if (_nodes[i].Visible != visible) _nodes[i].Visible = visible;
            if (!visible) continue;
            var material = _materials[i];
            material.SetShaderParameter(CamB, globe.Camera.ToGodot());
            material.SetShaderParameter(SunB, globe.Sun.ToGodot());
            material.SetShaderParameter(Rot, globe.Turn.ToGodotBasis());
            material.SetShaderParameter(K, (float)AuroraOval.Brightness(globe.SunE));
        }
    }
}
