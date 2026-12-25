using Echolot.Core.Game;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities.Lake;

/// <summary>
/// Shadows of the capsule's lamps on ice, ground and wreck: always of the first lamp, at "hoch" of both (enter() in
/// src/game/dive.ts). The lamps are no lights of the engine, so each one gets a small view of its own that draws how far away
/// things are; lake_shadow.gdshaderinc compares. Copies of the meshes in a layer of their own cast the shadows.
/// </summary>
public sealed class LampShadows : IDisposable
{
    public const uint Layer = 1 << 4;
    private const int Size = 1024;
    private const float Near = 0.35f, Far = 45;
    private static readonly StringName[] Names = ["uLampShadow0", "uLampShadow1"];

    private readonly RenderHost _host;
    private readonly SubViewport[] _views;
    private readonly Camera3D[] _cameras;
    private readonly List<ShaderMaterial> _receivers = [];
    private readonly Godot.Environment _far;
    private readonly Compositor _plain = new();
    private readonly ShaderMaterial _solid, _leaves;
    private int _used;

    public LampShadows(LakeKit kit, RenderHost host)
    {
        _host = host;
        _solid = kit.Material("lake_cast");
        _leaves = kit.Material("lake_cast_double");
        _far = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = Colors.White, AmbientLightSource = Godot.Environment.AmbientSource.Disabled };
        _views = new SubViewport[Names.Length];
        _cameras = new Camera3D[Names.Length];
        for (var i = 0; i < Names.Length; i++)
        {
            _views[i] = new SubViewport
            {
                Name = $"lamp_{i}",
                Size = new Vector2I(Size, Size),
                UseHdr2D = true,
                PositionalShadowAtlasSize = 0,
                RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
                HandleInputLocally = false,
                GuiDisableInput = true,
            };
            _cameras[i] = new Camera3D { CullMask = Layer, Near = Near, Far = Far, Environment = _far, Compositor = _plain, Current = true };
            _views[i].AddChild(_cameras[i]);
            host.AddChild(_views[i]);
        }
    }

    /// <summary>This mesh casts a shadow from now on. The copy hangs on it, so it moves and hides together with it.</summary>
    /// <param name="mesh">What casts it.</param>
    /// <param name="twoSided">Leaves without thickness.</param>
    /// <param name="own">A material that bends the points as the visible one does.</param>
    public MeshInstance3D Cast(MeshInstance3D mesh, bool twoSided = false, ShaderMaterial? own = null)
    {
        var copy = LakeKit.Show(mesh, "shadow", mesh.Mesh, own ?? (twoSided ? _leaves : _solid));
        copy.Layers = Layer;
        return copy;
    }

    /// <summary>Shadows fall on things of this material; its shader defines LAKE_SHADOW.</summary>
    public ShaderMaterial Fall(ShaderMaterial on)
    {
        _receivers.Add(on);
        return on;
    }

    /// <summary>The dive begins with this quality level, or it is over (null).</summary>
    public void Begin(string? quality)
    {
        _used = quality switch { null => 0, "hoch" => 2, _ => 1 };
        for (var i = 0; i < _views.Length; i++)
        {
            _views[i].RenderTargetUpdateMode = i < _used ? SubViewport.UpdateMode.Always : SubViewport.UpdateMode.Disabled;
            var picture = i < _used ? Variant.From(_views[i].GetTexture()) : default;
            foreach (var material in _receivers) material.SetShaderParameter(Names[i], picture);
        }
    }

    public void Update(Lamp[] lamps)
    {
        for (var i = 0; i < _used; i++)
        {
            var l = lamps[i];
            // The same axes as in lsRead of the shader.
            var axis = (l.Target - l.Position).Normalized();
            var right = axis.Cross(Core.Maths.DVec3.UnitY).Normalized();
            var up = right.Cross(axis);
            _cameras[i].Transform = new Transform3D(new Basis(right.ToGodot(), up.ToGodot(), (-axis).ToGodot()), (l.Position + _host.Shift).ToGodot());
            var fov = (float)(l.Angle * 360 / Math.PI);
            if (_cameras[i].Fov != fov) _cameras[i].Fov = fov;
        }
    }

    public void Dispose()
    {
        _receivers.Clear();   // the kit has freed them already
        _used = 0;
        foreach (var view in _views) if (GodotObject.IsInstanceValid(view)) view.Free();
        _far.Dispose();
        _plain.Dispose();
    }
}
