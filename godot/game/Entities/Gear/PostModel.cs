using Echolot.Core.Game;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities.Gear;

/// <summary>
/// The picture of one listening post: port of dress and pose in src/game/posts.ts. While it is set up or taken down its
/// vertices follow <see cref="PostShape.Bend"/> in the shader post_bend; the web version bends copies of the meshes.
/// </summary>
public sealed class PostModel : IDisposable
{
    private static readonly StringName Kind = "uKind", Legs = "uLegs", Tube = "uTube", Beat = "uK", Bright = "uBright";

    private readonly Node3D _body;
    private readonly List<MeshInstance3D> _bent = [];
    private readonly ShaderMaterial _lamp = new() { Shader = ModelMaterials.Shader("post_lamp") };
    private readonly MeshInstance3D _led;
    private readonly bool _added;
    private readonly List<ShaderMaterial> _bending = [];
    private bool _folded;

    public PostView View { get; }
    public Node3D Root { get; } = new();
    public bool Seen { get; set; }

    /// <param name="body">A copy of the post's node at the origin; it is taken over.</param>
    /// <param name="view">What it shows.</param>
    public PostModel(Node3D body, PostView view)
    {
        (_body, View) = (body, view);
        Root.Name = "Post_" + view.Id;
        Root.AddChild(body);
        var at = PostShape.LampAt(view.Kind);
        _added = at is not null;
        if (at is { } place)
        {
            _led = new MeshInstance3D
            {
                Name = "led", Position = place.ToGodot(), Mesh = new SphereMesh { Radius = 0.015f, Height = 0.015f, IsHemisphere = true, RadialSegments = 10, Rings = 4 },
            };
            body.AddChild(_led);
        }
        else _led = body.FindChild("led", true, false) as MeshInstance3D ?? throw new InvalidOperationException("the post has no lamp");
        _led.MaterialOverride = _lamp;
        _led.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
    }

    /// <summary>A material that bends like this kind of post, with the maps of the model's own one.</summary>
    public static ShaderMaterial Bending(ShaderMaterial own, string kind)
    {
        var made = (ShaderMaterial)own.Duplicate();
        made.Shader = ModelMaterials.Shader("post_bend");
        made.SetShaderParameter(Kind, kind switch { "antenne" => 0, "mast" => 2, _ => 1 });
        return made;
    }

    /// <param name="time">Time of the game in s.</param>
    /// <param name="bright">Luminance that looks equally bright at every exposure.</param>
    public void Update(double time, double bright)
    {
        var stands = View.Build >= 1;
        if (stands && _folded) Unbend();
        if (!stands)
        {
            if (!_folded) Bend();
            var shape = View.Shape;
            _body.Quaternion = new Quaternion(Vector3.Right, (float)shape.Lean);
            _body.Position = new Vector3(0, (float)shape.Rise, 0);
            foreach (var material in _bending)
            {
                material.SetShaderParameter(Legs, (float)shape.Legs);
                material.SetShaderParameter(Tube, (float)shape.Tube);
            }
        }
        // The lamps that are added appear only once the post is up.
        if (_added) _led.Visible = stands;
        _lamp.SetShaderParameter(Beat, (float)View.Lamp(time));
        _lamp.SetShaderParameter(Bright, (float)bright);
    }

    private void Bend()
    {
        _folded = true;
        foreach (var mesh in Meshes(_body))
        {
            if (mesh == _led || mesh.GetActiveMaterial(0) is not ShaderMaterial own) continue;
            var bending = Bending(own, View.Kind);
            mesh.MaterialOverride = bending;
            _bent.Add(mesh);
            _bending.Add(bending);
        }
    }

    private void Unbend()
    {
        _folded = false;
        foreach (var mesh in _bent) mesh.MaterialOverride = null;
        foreach (var material in _bending) material.Dispose();
        _bent.Clear();
        _bending.Clear();
        _body.Transform = Transform3D.Identity;
    }

    /// <summary>All meshes of a node and below it.</summary>
    public static IEnumerable<MeshInstance3D> Meshes(Node node)
    {
        if (node is MeshInstance3D self) yield return self;
        foreach (var below in node.FindChildren("*", nameof(MeshInstance3D), true, false)) yield return (MeshInstance3D)below;
    }

    public void Dispose()
    {
        if (GodotObject.IsInstanceValid(Root)) Root.Free();
        foreach (var material in _bending) material.Dispose();
        _lamp.Dispose();
    }
}
