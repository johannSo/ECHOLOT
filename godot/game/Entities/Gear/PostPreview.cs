using Echolot.Core.Game;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities.Gear;

/// <summary>
/// The preview of a post while a place is looked for (ghost in src/game/posts.ts): first only its depth, then its colour, so
/// that nothing inside shines through.
/// </summary>
public sealed class PostPreview : IDisposable
{
    private const int DepthOrder = 30, ColorOrder = 31;
    private static readonly StringName Ok = "uOk", Time = "uT", Bright = "uBright";

    private readonly ShaderMaterial _depth, _color;
    private Node3D? _node;

    public PostPreview()
    {
        _color = new ShaderMaterial { Shader = ModelMaterials.Shader("post_ghost"), RenderPriority = ColorOrder };
        _depth = new ShaderMaterial { Shader = ModelMaterials.Shader("post_ghost_depth"), RenderPriority = DepthOrder, NextPass = _color };
    }

    public string? Kind { get; private set; }
    public Node3D? Node => _node;

    /// <summary>Puts the material of the preview on a node.</summary>
    public Node3D Dress(Node3D node)
    {
        foreach (var mesh in PostModel.Meshes(node))
        {
            mesh.MaterialOverride = _depth;
            mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        }
        return node;
    }

    public void Update(GameCore g, RenderHost host, Posts posts, Func<string, Node3D?> copy, double bright)
    {
        if (posts.Session is not { } session || !posts.PreviewShown)
        {
            if (_node is not null) _node.Visible = false;
            return;
        }
        if (session.Kind != Kind)
        {
            _node?.QueueFree();
            _node = copy(session.Kind) is { } made ? Dress(made) : null;
            Kind = session.Kind;
            if (_node is not null) host.AddChild(_node);
        }
        if (_node is null) return;
        _node.Visible = true;
        host.Place(_node, session.Pos, session.Quat);
        _color.SetShaderParameter(Ok, (float)session.Ok);
        _color.SetShaderParameter(Time, (float)g.Time);
        _color.SetShaderParameter(Bright, (float)bright);
    }

    public void Dispose()
    {
        if (GodotObject.IsInstanceValid(_node)) _node?.Free();
        _depth.Dispose();
        _color.Dispose();
    }
}
