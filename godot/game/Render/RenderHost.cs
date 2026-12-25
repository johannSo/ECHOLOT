using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Game.Render.Post;
using Godot;

namespace Echolot.Game.Render;

/// <summary>A part of the picture. The host calls all parts in the order in which they were added.</summary>
public interface IRenderPart
{
    /// <summary>The camera of this frame is fixed and the light is computed; runs before all systems' Late.</summary>
    void CameraFixed(double real) { }
    /// <summary>After all systems' Late: terrain, sky, last values for the picture.</summary>
    void FrameDone(double real) { }
    /// <summary>Everything the present view needs is loaded and built. Reference pictures wait for it.</summary>
    bool Ready => true;
}

/// <summary>
/// Draws the state of a <see cref="GameCore"/>. The camera stands at (0, 0, 0) in every frame and only turns; everything
/// else is moved with <see cref="Place"/>. Exactly one light exists in the scene, the sun; lamps are uniforms.
/// </summary>
public sealed partial class RenderHost : Node3D, IFrameHost
{
    private readonly List<IRenderPart> _parts = [];
    private readonly SceneGlobals _globals = new();
    private GameCore g = null!;
    private double _fov, _near;
    private Vector2 _size;
    private PictureSize _picture = null!;
    private float _defaultSplit;

    /// <summary>Everything between the scene and the screen; stages are added there.</summary>
    public EcholotPost Post { get; private set; } = null!;
    /// <summary>Godot's environment: background black (the sky is a stage of its own), light from <see cref="EnvSky"/>.</summary>
    public Godot.Environment Environment { get; private set; } = null!;
    public Camera3D Camera { get; private set; } = null!;
    public DirectionalLight3D Sun { get; private set; } = null!;
    /// <summary>Projection in use, without rotation. Depth in the picture is near/z.</summary>
    public Projection Projection { get; private set; }
    /// <summary>uTime of the shaders in s.</summary>
    public double Seconds { get => _globals.Seconds; set => _globals.Seconds = value; }
    /// <summary>Share of the sunlight left by the shadow of distant mountains, for the light on models.</summary>
    public double SunLit { get; set; } = 1;

    /// <summary>
    /// Half the edge in m of the finest shadow cascade the present view needs (extents[0] in csm.ts): 2.5 in the cockpit.
    /// Null = Godot's own first split. Whoever writes the view sets it in Update.
    /// </summary>
    public double? FineShadow { get; set; }

    public void Setup(GameCore game)
    {
        g = game;
        g.Host = this;
        Camera = new Camera3D { Current = true };
        AddChild(Camera);
        Post = new EcholotPost(game);
        _picture = new PictureSize(game, GetViewport());
        Environment = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = Colors.Black,
            TonemapMode = Godot.Environment.ToneMapper.Linear,
        };
        AddChild(new WorldEnvironment { Environment = Environment, Compositor = Post.Compositor });
        Sun = new DirectionalLight3D
        {
            ShadowEnabled = true,
            LightAngularDistance = 0,
            LightSpecular = 1,
            SkyMode = DirectionalLight3D.SkyModeEnum.LightOnly,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel4Splits,
        };
        AddChild(Sun);
        _defaultSplit = Sun.DirectionalShadowSplit1;
    }

    public void Add(IRenderPart part) => _parts.Add(part);

    /// <summary>All parts have what they need for the present view.</summary>
    public bool AllReady
    {
        get
        {
            foreach (var part in _parts) if (!part.Ready) return false;
            return true;
        }
    }

    /// <summary>Moves a node to a true position. The only way from doubles into the scene.</summary>
    public void Place(Node3D node, in DVec3 truePos) => node.Position = (truePos - g.World.Camera).ToGodot();

    public void Place(Node3D node, in DVec3 truePos, in DQuat orientation) =>
        node.Transform = new Transform3D(orientation.ToGodotBasis(), (truePos - g.World.Camera).ToGodot());

    void IFrameHost.CameraFixed(double real)
    {
        if (!g.Paused || g.Mode == "menu") Seconds += real;
        _picture.Update(real);
        var size = _picture.Window;
        if (g.View.Fov != _fov || g.View.Near != _near || size != _size)
        {
            (_fov, _near, _size) = (g.View.Fov, g.View.Near, size);
            Projection = FarCamera.Apply(Camera, _fov, _near, size);
        }
        Camera.Quaternion = g.View.Quat.ToGodot();
        FirstSplit();
        Lighting.Update(g);
        _globals.Update(g);
        // The light shines along −Z of its node. Its colour is only for foreign materials; ours read uSunColor.
        var toSun = g.Light.SunDir;
        Sun.Quaternion = MathX.LookQuat(-toSun, Math.Abs(toSun.Y) < 0.9 ? DVec3.UnitY : DVec3.UnitX).ToGodot();
        var strongest = Math.Max(g.Light.Sun.X, Math.Max(g.Light.Sun.Y, g.Light.Sun.Z));
        Sun.Visible = strongest > 2e-4 * g.Light.SunRaw.X;
        if (Sun.Visible)
        {
            var c = (g.Light.Sun / strongest).ToGodot();
            Sun.LightColor = new Color(c.X, c.Y, c.Z).LinearToSrgb();
            Sun.LightEnergy = (float)(strongest * SunLit / Math.PI);
        }
        foreach (var part in _parts) part.CameraFixed(real);
    }

    /// <summary>
    /// Godot puts a ball around the part of the view up to the first split, centred in the mean of its eight corners; its
    /// radius is half the edge of the cascade.
    /// </summary>
    private void FirstSplit()
    {
        var split = _defaultSplit;
        if (FineShadow is { } extent)
        {
            var corner = Math.Tan(_fov * Math.PI / 360) * Math.Sqrt(1 + _size.X * _size.X / (_size.Y * _size.Y));
            split = (float)(extent / Math.Sqrt(corner * corner + 0.25) / Sun.DirectionalShadowMaxDistance);
        }
        if (split == Sun.DirectionalShadowSplit1) return;
        Sun.DirectionalShadowSplit1 = split;
    }

    void IFrameHost.FrameDone(double real)
    {
        foreach (var part in _parts) part.FrameDone(real);
        _globals.UpdateLamps(g);
        Post.Seconds = Seconds;
        Post.Delta = real;
        Post.Aspect = _size.X / _size.Y;
    }
}
