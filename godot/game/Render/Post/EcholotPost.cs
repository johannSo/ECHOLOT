using Echolot.Core.Game;
using Godot;

namespace Echolot.Game.Render.Post;

/// <summary>
/// Port of src/render/pipeline.ts: everything between the scene and the screen. Two effects, because Godot's transparent
/// objects have to lie in front of haze and clouds: stages below order 14 run before them, the rest after them.
/// All knobs come from <see cref="PipelineState"/>; the measured exposure goes back there without waiting for the GPU.
/// </summary>
public sealed class EcholotPost
{
    /// <summary>First order of the stages after Godot's transparent pass.</summary>
    public const int AfterTransparent = 14;
    private const int BloomSteps = 6;

    private readonly record struct Entry(int Order, IPostStage Stage);

    private readonly GameCore g;
    private readonly List<Entry> _stages = [];
    private readonly PostFrame _frame;
    private readonly PostUniforms _uniforms = new();
    private readonly ExposureMeter _meter = new();
    private readonly GpuPass[] _down = new GpuPass[BloomSteps], _up = new GpuPass[BloomSteps];
    private readonly Rid[] _bloom = new Rid[BloomSteps];
    private readonly Vector2I[] _bloomSize = new Vector2I[BloomSteps];
    private readonly string[] _bloomNames = ["bloom0", "bloom1", "bloom2", "bloom3", "bloom4", "bloom5"];
    private bool _closed;
    private readonly GpuPass[] _final = Both("final"), _fxaa = Both("fxaa");

    /// <summary>A shader for scenes with one and with several samples per pixel.</summary>
    internal static GpuPass[] Both(string shader, PassBlend blend = PassBlend.Replace) => [new(shader, blend, "single"), new(shader, blend, "multisampled")];

    public Compositor Compositor { get; }
    public AirStage Air { get; } = new();
    /// <summary>uTime of the shaders and the time since the last picture, set by the host in every frame.</summary>
    public double Seconds { get; set; }
    public double Delta { get; set; }
    /// <summary>Width of the window by its height, as in the projection (the picture itself is rounded to whole pixels).</summary>
    public double Aspect { get; set; } = 16 / 9.0;
    /// <summary>Exposure to use instead of the measured one, 0 = measure (comparison with recorded views).</summary>
    public double FixedExposure { get; set; }
    /// <summary>
    /// Transmission of the air at low size, for objects drawn after it that lie behind it (airglow, rings, aurora): they
    /// multiply their light by it. Invalid without air and before the first picture.
    /// </summary>
    public Rid AirTransmission => _frame.AirTransmission;
    public Rid AirLight => _frame.AirLight;
    /// <summary>
    /// Clouds in front of everything distant: their light, alpha = share they let through. Whoever draws clouds as a volume sets
    /// it for the same objects (AirVeil), and takes it back when there are none. Rows run downwards.
    /// </summary>
    public Rid CloudVeil { get; set; }
    /// <summary>How far away they are in m, at a smaller size. For what stands inside them (cloud_haze.gdshaderinc).</summary>
    public Rid CloudDistance { get; set; }
    /// <summary>Leaves out the stages of this order (a check compares the picture with and without).</summary>
    internal int? Without { get; set; }
    /// <summary>
    /// If set, only this stage runs before bloom and exposure: under the ice there is neither sky nor air (Dive.late() of the
    /// browser version turns the other passes off in every frame).
    /// </summary>
    public IPostStage? Only { get; set; }
    /// <summary>With <see cref="Only"/>: this one runs as well.</summary>
    public IPostStage? AndThen { get; set; }
    /// <summary>What the meter found last: exposure without protection of the highlights, and their luminance.</summary>
    public ExposureMeter Measured => _meter;

    public EcholotPost(GameCore game)
    {
        g = game;
        _frame = new PostFrame { Game = game };
        for (var i = 0; i < BloomSteps; i++)
        {
            _down[i] = new GpuPass("down");
            _up[i] = new GpuPass("up", PassBlend.Add);
        }
        AddStage(0, Air);
        Compositor = new Compositor
        {
            CompositorEffects =
            [
                new PostEffect(BeforeTransparent) { EffectCallbackType = CompositorEffect.EffectCallbackTypeEnum.PreTransparent },
                new PostEffect(AfterTransparentPass) { EffectCallbackType = CompositorEffect.EffectCallbackTypeEnum.PostTransparent },
            ],
        };
    }

    /// <summary>Ends drawing for good and frees what the stages hold on the GPU.</summary>
    public void Close()
    {
        _closed = true;
        // The engine holds the effects, they hold this object, and this holds the compositor: no garbage collector sees such a
        // circle, and the whole session with all its pictures would stay in memory.
        Compositor.CompositorEffects = [];
        Gpu.Shutdown();
    }

    /// <summary>Stages with the same order run in the order in which they were added.</summary>
    public void AddStage(int order, IPostStage stage)
    {
        var at = _stages.FindIndex(e => e.Order > order);
        _stages.Insert(at < 0 ? _stages.Count : at, new Entry(order, stage));
    }

    private void RunStages(bool before)
    {
        foreach (var (order, stage) in _stages)
            if (order < AfterTransparent == before && order != Without && (Only is null || Only == stage || AndThen == stage) && stage.Enabled) stage.Render(_frame);
    }

    private void BeforeTransparent(RenderSceneBuffersRD buffers)
    {
        if (_closed) return;
        PostProfile.Collect();
        PostProfile.Burn();
        _frame.Begin(buffers, true);
        var tier = QualityTier.Of(g.Settings);
        _frame.LowSize = new Vector2I(Math.Max(1, _frame.Size.X / tier.SkyDiv), Math.Max(1, _frame.Size.Y / tier.SkyDiv));
        Air.Locate(g, _frame.LowSize, Aspect);
        _uniforms.Update(g, Aspect, _frame.Size, _frame.LowSize, Air.Region.Position, Air.Strength, Air.SoftRim, Seconds, Delta, FixedExposure);
        g.Pipeline.ResetExposure = false;
        _frame.Uniforms = _uniforms.Buffer;
        _frame.AirLight = _frame.AirTransmission = default;
        RunStages(true);
        PostProfile.Mark("(godot, transparent)");
    }

    private void AfterTransparentPass(RenderSceneBuffersRD buffers)
    {
        if (_closed) return;
        _frame.Begin(buffers, false);
        RunStages(false);
        var steps = BloomDown();
        PostProfile.Mark("meter");
        _meter.Render(_frame, _bloom[Math.Min(2, steps - 1)], g.Pipeline);
        PostProfile.Mark("bloom up");
        Span<float> constants = stackalloc float[4];
        for (var i = steps - 1; i > 0; i--)
        {
            (constants[0], constants[1]) = (1f / _bloomSize[i].X, 1f / _bloomSize[i].Y);
            _up[i].Texture(1, Gpu.Linear, _bloom[i]).Draw(_frame.Framebuffer(_bloom[i - 1]), constants);
        }
        PostProfile.Mark("final");
        var encoded = _frame.Texture("ldr", RenderingDevice.DataFormat.R8G8B8A8Unorm, _frame.Size);
        var version = _frame.DepthMultisampled ? 1 : 0;
        _final[version].Uniforms(0, _frame.Uniforms).Storage(1, _meter.Buffer).Texture(2, Gpu.Nearest, _frame.RawDepth)
            .Texture(3, Gpu.Linear, _frame.Colour).Texture(4, Gpu.Linear, _bloom[0]).Draw(_frame.Framebuffer(encoded));
        PostProfile.Mark("fxaa");
        _fxaa[version].Uniforms(0, _frame.Uniforms).Texture(1, Gpu.Linear, encoded).Texture(2, Gpu.Nearest, _frame.RawDepth).Draw(_frame.Target);
        PostProfile.Mark("(godot, screen)");
    }

    private int BloomDown()
    {
        PostProfile.Mark("bloom down");
        var (source, sourceSize) = (_frame.Colour, _frame.Size);
        double w = sourceSize.X / 2.0, h = sourceSize.Y / 2.0;
        Span<float> constants = stackalloc float[4];
        var steps = 0;
        for (; steps < BloomSteps && h > 6; steps++, w /= 2, h /= 2)
        {
            var size = new Vector2I(Math.Max(1, (int)w), Math.Max(1, (int)h));
            var target = _frame.Texture(_bloomNames[steps], PostFrame.Half, size);
            (constants[0], constants[1]) = (1f / sourceSize.X, 1f / sourceSize.Y);
            constants[2] = steps == 0 ? (float)(1 / Math.Max(1e-6, g.Pipeline.RefLum * 40)) : 0;
            _down[steps].Texture(1, Gpu.Linear, source).Draw(_frame.Framebuffer(target), constants);
            (source, sourceSize) = (target, size);
            (_bloom[steps], _bloomSize[steps]) = (target, size);
        }
        return steps;
    }
}

/// <summary>Calls back at one point of Godot's frame.</summary>
public sealed partial class PostEffect(Action<RenderSceneBuffersRD> render) : CompositorEffect
{
    // Godot wants a way to create every resource class without arguments.
    public PostEffect() : this(_ => { }) { }

    public override void _RenderCallback(int effectCallbackType, RenderData renderData)
    {
        if (renderData.GetRenderSceneBuffers() is not RenderSceneBuffersRD buffers) return;
        var size = buffers.GetInternalSize();
        if (size is { X: > 1, Y: > 1 }) render(buffers);
    }
}
