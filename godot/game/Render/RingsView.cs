using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Godot;

namespace Echolot.Game.Render;

/// <summary>
/// Port of the class Rings in src/render/rings.ts: the rings of one planet as a plane. Dense parts write depth, thin ones only
/// cover a little; faint rings of dust have no dense parts.
/// </summary>
public sealed class RingsView
{
    private static readonly StringName CamB = "uCamB", SunB = "uSunB", E = "uE", Turn = "uTurn", Rc = "uRc", AirBall = "uAirBall";
    private static ArrayMesh? _mesh;

    private readonly GameCore g;
    private readonly MeshInstance3D? _solidNode;
    private readonly MeshInstance3D _softNode;
    private readonly ShaderMaterial _soft;
    private readonly ShaderMaterial? _solid;

    public RingProfile Profile { get; }
    /// <summary>The profile as a picture: albedo, optical depth. The globe reads its shadow from it.</summary>
    public ImageTexture Texture { get; }

    /// <summary>dust: share of dust everywhere, 0 = rings with dense parts. arcs: the bright arcs of Neptune.</summary>
    public RingsView(GameCore game, AirVeil veil, BodyDef body, RingProfile profile, ImageTexture texture, double dust = 0, bool arcs = false)
    {
        g = game;
        (Profile, Texture) = (profile, texture);
        _soft = Material("rings_soft", -29);
        _softNode = Node(_soft);
        if (dust > 0) return;
        _solid = Material("rings_solid", -30);
        _solidNode = Node(_solid);

        ShaderMaterial Material(string shader, int order)
        {
            var material = FarMesh.Material(shader);
            material.RenderPriority = order;
            material.SetShaderParameter("uProf", texture);
            material.SetShaderParameter("uR01", new Vector2((float)profile.R0, (float)profile.R1));
            material.SetShaderParameter("uN", (float)profile.N);
            material.SetShaderParameter("uCol", body.Albedo.ToGodot());
            material.SetShaderParameter("uRad", (float)body.R);
            material.SetShaderParameter("uFl", (float)(1 - body.Flat));
            material.SetShaderParameter("uDust", (float)dust);
            material.SetShaderParameter("uArcs", arcs ? 1f : 0f);
            veil.Attach(material);
            return material;
        }

        MeshInstance3D Node(ShaderMaterial material)
        {
            var node = FarMesh.Create("rings_" + body.Id, _mesh ??= FarMesh.Build(BodyMeshes.Ring()), material);
            node.Visible = true;
            return node;
        }
    }

    /// <summary>Works on every thread.</summary>
    public static ImageTexture Picture(RingProfile profile)
    {
        using var image = Image.CreateFromData(profile.N, 1, true, Image.Format.Rgbah, profile.Bytes());
        return ImageTexture.CreateFromImage(image);
    }

    public void AddTo(Node3D parent)
    {
        if (_solidNode is not null) parent.AddChild(_solidNode);
        parent.AddChild(_softNode);
    }

    public void Update(Globe globe)
    {
        var air = Vector4.Zero;
        if (g.Atmos is { } atmos)
        {
            var centre = (g.World.BodyPos(atmos.Body.Id) - g.World.Camera).Rotate(globe.Back);
            air = new Vector4((float)centre.X, (float)centre.Y, (float)centre.Z, (float)(atmos.Body.R + atmos.Params.Top));
        }
        Update(_soft, globe, air);
        if (_solid is not null) Update(_solid, globe, air);
    }

    private static void Update(ShaderMaterial material, Globe globe, Vector4 air)
    {
        material.SetShaderParameter(CamB, globe.Camera.ToGodot());
        material.SetShaderParameter(Rc, (float)MathX.Hypot(globe.Camera.X, globe.Camera.Z));
        material.SetShaderParameter(SunB, globe.Sun.ToGodot());
        material.SetShaderParameter(E, globe.Light);
        material.SetShaderParameter(Turn, globe.Turn.ToVector4());
        material.SetShaderParameter(AirBall, air);
    }
}
