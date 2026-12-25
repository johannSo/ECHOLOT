using Echolot.Core.Game;
using Godot;

namespace Echolot.Game.Render.Post;

/// <summary>
/// A full-screen stage between the scene and the final picture. Order as in the browser version: sky -10, atmosphere 0,
/// water 5, plumes 8, squall 9, clouds 10 | Godot's transparent objects | ship effects 14, visor 90.
/// </summary>
public interface IPostStage
{
    bool Enabled { get; }
    void Render(PostFrame frame);
}

/// <summary>
/// The picture while the stages work on it. A stage draws into <see cref="Target"/>. Whoever only dims what is there and
/// adds light uses PassBlend.Veil and never reads the picture; that saves a copy. The others ask for <see cref="Copy"/>.
/// </summary>
public sealed class PostFrame
{
    private const string Context = "echolot";
    private const RenderingDevice.TextureUsageBits Usage = RenderingDevice.TextureUsageBits.SamplingBit | RenderingDevice.TextureUsageBits.StorageBit
        | RenderingDevice.TextureUsageBits.ColorAttachmentBit | RenderingDevice.TextureUsageBits.CanCopyToBit;
    public const RenderingDevice.DataFormat Half = RenderingDevice.DataFormat.R16G16B16A16Sfloat;

    private static readonly StringName ContextName = Context;
    private readonly Dictionary<string, StringName> _names = [];
    private readonly FramebufferCache _framebuffers = new();
    private readonly GpuPass _resolveDepth = new("resolve_depth"), _copy = new("copy");
    private RenderSceneBuffersRD _buffers = null!;
    private bool _depthDone, _multisampled;

    public GameCore Game { get; internal set; } = null!;
    /// <summary>Uniform buffer of common.glslinc, binding 0.</summary>
    public Rid Uniforms { get; internal set; }
    /// <summary>Size of the scene picture, and of the pictures of sky and clouds.</summary>
    public Vector2I Size { get; private set; }
    public Vector2I LowSize { get; internal set; }
    /// <summary>The scene has several samples per pixel at this point. After the transparent pass it never has.</summary>
    public bool Multisampled => _multisampled;
    /// <summary>Scattered light and transmission of the atmosphere at low size, for objects drawn after it. Invalid without air.</summary>
    public Rid AirLight { get; internal set; }
    public Rid AirTransmission { get; internal set; }

    internal void Begin(RenderSceneBuffersRD buffers, bool beforeTransparent)
    {
        _buffers = buffers;
        var size = buffers.GetInternalSize();
        if (size != Size) _framebuffers.Clear();
        Size = size;
        _multisampled = beforeTransparent && buffers.GetMsaa3D() != RenderingServer.ViewportMsaa.Disabled;
        if (beforeTransparent) _depthDone = false;
    }

    /// <summary>Colour of the scene, the texture that is drawn into. Do not read it while drawing.</summary>
    public Rid Colour => _buffers.GetColorTexture(_multisampled);

    /// <summary>Frame buffer of the scene.</summary>
    public Rid Target => _framebuffers.Get(Colour);
    /// <summary>The same with the depth of the scene, for tests against it.</summary>
    public Rid TargetWithDepth => _framebuffers.Get(Colour, _buffers.GetDepthTexture(_multisampled));

    public Rid Framebuffer(Rid texture) => _framebuffers.Get(texture);

    /// <summary>The scene was drawn with several samples per pixel; so is <see cref="RawDepth"/>, also after the transparent pass.</summary>
    public bool DepthMultisampled => _buffers.GetMsaa3D() != RenderingServer.ViewportMsaa.Disabled;
    /// <summary>Depth as it was drawn, for shaders with depth.glslinc. Costs nothing.</summary>
    public Rid RawDepth => _buffers.GetDepthTexture(DepthMultisampled);

    /// <summary>
    /// Depth with one sample per pixel: near/z, 0 = infinity. With multisampling this is the first sample, and the first stage
    /// of a picture that asks for it pays for a full-screen pass.
    /// </summary>
    public Rid Depth
    {
        get
        {
            if (!DepthMultisampled) return RawDepth;
            var depth = Texture("depth", RenderingDevice.DataFormat.R32Sfloat, Size);
            if (_depthDone) return depth;
            _depthDone = true;
            PostProfile.Mark("resolve depth");
            _resolveDepth.Texture(0, Gpu.Nearest, RawDepth).Image(1, depth).Dispatch(Size);
            return depth;
        }
    }

    /// <summary>A copy of the scene as it is now, one sample per pixel. Costs a full-screen pass each time.</summary>
    public Rid Copy()
    {
        var copy = Texture("copy", Half, Size);
        if (_multisampled) Gpu.Rd.TextureResolveMultisample(Colour, copy);
        else _copy.Texture(1, Gpu.Nearest, Colour).Draw(Framebuffer(copy));
        return copy;
    }

    /// <summary>A texture of the picture's own. Godot frees it when size or multisampling change.</summary>
    public Rid Texture(string name, RenderingDevice.DataFormat format, Vector2I size)
    {
        if (!_names.TryGetValue(name, out var key)) _names[name] = key = name;
        return _buffers.HasTexture(ContextName, key)
            ? _buffers.GetTexture(ContextName, key)
            : _buffers.CreateTexture(ContextName, key, format, (uint)Usage, RenderingDevice.TextureSamples.Samples1, size, 1, 1, true, false);
    }
}
