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
/// Draws the state of a <see cref="GameCore"/>. The camera stands at (0, 0, 0) in every frame, apart from <see cref="Shift"/>,
/// and only turns; everything else is moved with <see cref="Place"/>. Exactly one light exists in the scene, the sun; lamps are uniforms.
/// </summary>
public sealed partial class RenderHost : Node3D, IFrameHost
{
    private readonly List<IRenderPart> _parts = [];
    private readonly SceneGlobals _globals = new();
    private GameCore g = null!;
    private double _fov, _near;
    private Vector2 _size;
    private PictureSize _picture = null!;
    private bool _closed;
    private static readonly StringName SceneName = "uScene";
    private DVec3 _shift;

    /// <summary>Everything between the scene and the screen; stages are added there.</summary>
    public EcholotPost Post { get; private set; } = null!;
    /// <summary>Godot's environment: background black (the sky is a stage of its own), light from <see cref="EnvSky"/>.</summary>
    public Godot.Environment Environment { get; private set; } = null!;
    /// <summary>Light from the surroundings for models.</summary>
    public EnvSky Sky { get; set; } = null!;

    public Camera3D Camera { get; private set; } = null!;
    public DirectionalLight3D Sun { get; private set; } = null!;
    /// <summary>Projection in use, without rotation. Depth in the picture is near/z.</summary>
    public Projection Projection { get; private set; }
    /// <summary>uTime of the shaders in s.</summary>
    public double Seconds { get => _globals.Seconds; set => _globals.Seconds = value; }
    /// <summary>Share of the sunlight left by the shadow of distant mountains, for the light on models.</summary>
    public double SunLit { get; set; } = 1;

    /// <summary>
    /// Where the camera stands in the scene: up to a few metres beside the origin, so that shadows stand still (ShadowGrid).
    /// Only the scene of the engine knows it. Shaders subtract uScene from places they take from MODEL_MATRIX.
    /// </summary>
    public DVec3 Shift
    {
        get => _shift;
        set
        {
            _shift = value;
            Camera.Position = value.ToGodot();
            RenderingServer.GlobalShaderParameterSet(SceneName, Camera.Position);
        }
    }

    /// <summary>Orientation of the sun's light; it shines along −Z.</summary>
    public DQuat SunTurn { get; private set; } = DQuat.Identity;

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
    }

    public void Add(IRenderPart part) => _parts.Add(part);

    /// <summary>For checks.</summary>
    internal IReadOnlyList<IRenderPart> Parts => _parts;

    /// <summary>Ends drawing for good: parts stop their threads and free what they hold on the GPU, the last one first.</summary>
    public void Close()
    {
        if (_closed) return;
        _closed = true;
        // Nothing may be drawn with the textures that go now.
        Visible = false;
        for (var i = _parts.Count - 1; i >= 0; i--) (_parts[i] as IDisposable)?.Dispose();
        _parts.Clear();
        RenderingServer.GlobalShaderParameterSet(SceneName, Vector3.Zero);
        Post.Close();
    }

    /// <summary>The session ends (back to the main menu): the next one builds a picture of its own.</summary>
    public override void _ExitTree() => Close();

    /// <summary>The part of this kind.</summary>
    public T Part<T>() where T : class, IRenderPart => _parts.OfType<T>().First();

    /// <summary>Share of the parts that have what they need for the present view, 0…1 (loading screen).</summary>
    public double ReadyShare
    {
        get
        {
            var ready = 0;
            foreach (var part in _parts) if (part.Ready) ready++;
            return _parts.Count == 0 ? 1 : (double)ready / _parts.Count;
        }
    }

    /// <summary>All parts have what they need for the present view.</summary>
    public bool AllReady
    {
        get
        {
            foreach (var part in _parts) if (!part.Ready) return false;
            return true;
        }
    }

    /// <summary>Name of the first part that is not ready, for messages; null = all are.</summary>
    public string? FirstNotReady
    {
        get
        {
            foreach (var part in _parts) if (!part.Ready) return part.GetType().Name;
            return null;
        }
    }

    /// <summary>Moves a node to a true position. The only way from doubles into the scene.</summary>
    public void Place(Node3D node, in DVec3 truePos) => node.Position = (truePos - g.World.Camera + _shift).ToGodot();

    public void Place(Node3D node, in DVec3 truePos, in DQuat orientation) =>
        node.Transform = new Transform3D(orientation.ToGodotBasis(), (truePos - g.World.Camera + _shift).ToGodot());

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
        Lighting.Update(g);
        _globals.Update(g);
        // The light shines along −Z of its node. Its colour follows in FrameDone.
        var toSun = g.Light.SunDir;
        SunTurn = MathX.LookQuat(-toSun, Math.Abs(toSun.Y) < 0.9 ? DVec3.UnitY : DVec3.UnitX);
        Sun.Quaternion = SunTurn.ToGodot();
        Sun.Visible = Strongest(g.Light.Sun) > 2e-4 * g.Light.SunRaw.X;
        foreach (var part in _parts) part.CameraFixed(real);
    }

    private static double Strongest(in DVec3 colour) => Math.Max(colour.X, Math.Max(colour.Y, colour.Z));

    /// <summary>Only now, because clouds and water dim the sun in their Late, and the ground sets SunLit (shadows.light in src/core/game.ts).</summary>
    private void ColourSun()
    {
        var strongest = Strongest(g.Light.Sun);
        Sun.LightEnergy = (float)(strongest * SunLit / Math.PI);
        if (strongest <= 0) return;
        var c = (g.Light.Sun / strongest).ToGodot();
        Sun.LightColor = new Color(c.X, c.Y, c.Z).LinearToSrgb();
    }

    void IFrameHost.FrameDone(double real)
    {
        foreach (var part in _parts) part.FrameDone(real);
        ColourSun();
        _globals.UpdateLight(g);
        _globals.UpdateLamps(g);
        Post.Seconds = Seconds;
        Post.Delta = real;
        Post.Aspect = _size.X / _size.Y;
    }
}
