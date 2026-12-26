using System.Runtime.InteropServices;
using Godot;

namespace Echolot.Game.Render.Post;

/// <summary>How a full-screen draw meets what is already there.</summary>
public enum PassBlend
{
    Replace,
    /// <summary>there + new</summary>
    Add,
    /// <summary>there * second output + first output: light through a haze without reading the picture.</summary>
    Veil,
    /// <summary>there * (1 - alpha) + new: layers of light that already has its share, one over the other.</summary>
    Over,
}

/// <summary>What all passes share: samplers, shaders and the timing of the stages.</summary>
public static class Gpu
{
    private static readonly Dictionary<(string, string), Rid> Shaders = [];
    private static readonly Dictionary<(string, string), RDShaderSpirV> Code = [];
    private static readonly List<Rid> Kept = [];
    private static Rid _nearest, _linear, _repeat, _white, _black;

    public static RenderingDevice Rd => RenderingServer.GetRenderingDevice();
    /// <summary>False with --headless: everything runs, but nothing is drawn.</summary>
    public static bool Present { get; } = RenderingServer.GetRenderingDevice() is not null;

    public static Rid Nearest => _nearest.IsValid ? _nearest : _nearest = Keep(Rd.SamplerCreate(new RDSamplerState()));

    public static Rid Linear => _linear.IsValid ? _linear : _linear = Keep(Rd.SamplerCreate(new RDSamplerState
    {
        MagFilter = RenderingDevice.SamplerFilter.Linear,
        MinFilter = RenderingDevice.SamplerFilter.Linear,
    }));

    /// <summary>Notes something that lives as long as the picture.</summary>
    public static Rid Keep(Rid resource)
    {
        Kept.Add(resource);
        return resource;
    }

    /// <summary>Counts the pictures: what was made for an earlier one must not reach the GPU any more.</summary>
    internal static int Generation { get; private set; }

    /// <summary>Called before everything is freed: materials let go of textures that belong to us.</summary>
    public static event Action? Closing;

    /// <summary>Frees one of them early.</summary>
    public static void Free(Rid resource)
    {
        Kept.Remove(resource);
        Rd.FreeRid(resource);
    }

    /// <summary>Frees everything of ours. A new picture (new session, next check) starts from nothing.</summary>
    public static void Shutdown()
    {
        Closing?.Invoke();
        Closing = null;
        Generation++;
        foreach (var resource in Kept) Rd.FreeRid(resource);   // takes pipelines and uniform sets with it
        Kept.Clear();
        Shaders.Clear();
        GpuPass.ForgetPipelines();
        _nearest = _linear = _repeat = _white = _black = default;
    }

    /// <summary>For pictures with mipmaps that repeat sideways, such as maps of the sky.</summary>
    public static Rid Repeat => _repeat.IsValid ? _repeat : _repeat = Keep(Rd.SamplerCreate(new RDSamplerState
    {
        MagFilter = RenderingDevice.SamplerFilter.Linear,
        MinFilter = RenderingDevice.SamplerFilter.Linear,
        MipFilter = RenderingDevice.SamplerFilter.Linear,
        UseAnisotropy = true,
        AnisotropyMax = 4,
        MaxLod = 16,
        RepeatU = RenderingDevice.SamplerRepeatMode.Repeat,
    }));

    /// <summary>A shader of shaders/post. The editor compiled it, so the exported game needs no compiler.</summary>
    public static Rid Shader(string name, string version)
    {
        if (Shaders.TryGetValue((name, version), out var shader)) return shader;
        var file = Assets.Keep<RDShaderFile>($"res://shaders/post/{name}.glsl");
        // Kept as well, for the same reason as the file (see Assets.Keep)
        if (!Code.TryGetValue((name, version), out var code)) Code[(name, version)] = code = file.GetSpirV(version);
        var error = file.BaseError + code.CompileErrorCompute + code.CompileErrorVertex + code.CompileErrorFragment;
        if (error.Length > 0) throw new InvalidOperationException($"{name}.glsl: {error}");
        return Shaders[(name, version)] = Keep(Rd.ShaderCreateFromSpirV(code, name));
    }

    /// <summary>A single white pixel, for materials whose picture does not exist at the moment.</summary>
    public static Rid White => Pixel(ref _white, Colors.White);
    /// <summary>The same in black, alpha 1: no light, and nothing covered.</summary>
    public static Rid Black => Pixel(ref _black, Colors.Black);

    private static Rid Pixel(ref Rid pixel, Color colour)
    {
        if (pixel.IsValid || !Present) return pixel;
        pixel = Texture(1, 1, RenderingDevice.DataFormat.R8G8B8A8Unorm, RenderingDevice.TextureUsageBits.SamplingBit | RenderingDevice.TextureUsageBits.CanCopyToBit);
        Rd.TextureClear(pixel, colour, 0, 1, 0, 1);
        return pixel;
    }


    /// <summary>One of our textures for use in Godot's materials.</summary>
    public static Texture2Drd ForMaterials(Rid texture)
    {
        var made = new Texture2Drd { TextureRdRid = texture };
        Closing += () => made.TextureRdRid = default;
        return made;
    }

    /// <summary>Makes something that lives as long as the picture; an empty Rid without a device.</summary>
    public static Rid Make(Func<RenderingDevice, Rid> make) => Present ? Keep(make(Rd)) : default;

    /// <summary>A texture that lives as long as the picture.</summary>
    public static Rid Texture(int width, int height, RenderingDevice.DataFormat format, RenderingDevice.TextureUsageBits usage) =>
        Make(rd => rd.TextureCreate(new RDTextureFormat { Width = (uint)width, Height = (uint)height, Format = format, UsageBits = usage }, new RDTextureView()));
}

/// <summary>
/// One shader with its resources (set 0). Resources are named by binding and may be set again in every frame: the uniform
/// set is only rebuilt when one of them really changes, so a steady picture allocates nothing.
/// </summary>
public sealed class GpuPass(string shaderName, PassBlend blend = PassBlend.Replace, string version = "")
{
    internal static void ForgetPipelines()
    {
        Pipelines.Clear();
        ComputePipelines.Clear();
    }

    private struct Slot
    {
        public RenderingDevice.UniformType Type;
        public Rid Sampler, Resource;
    }

    private static readonly Dictionary<(Rid, long, PassBlend, RenderingDevice.RenderPrimitive, bool), Rid> Pipelines = [];
    private static readonly Dictionary<Rid, Rid> ComputePipelines = [];
    private readonly Slot[] _slots = new Slot[8];
    private Rid _shader, _set;
    private bool _changed = true;
    private readonly int _generation = Gpu.Generation;

    /// <summary>How many uniform sets were made so far. Stands still while the picture is steady.</summary>
    internal static long SetsMade { get; private set; }

    /// <summary>Its picture is closed, and its shader freed.</summary>
    private bool Gone => _generation != Gpu.Generation;

    /// <summary>Draws points instead of a triangle, and only where nothing stands in front of infinity.</summary>
    public bool Points { get; init; }
    /// <summary>Drawn only where the depth buffer is empty; needs a frame buffer with depth.</summary>
    public bool OnlySky { get; init; }

    public GpuPass Texture(int binding, Rid sampler, Rid texture) => Put(binding, RenderingDevice.UniformType.SamplerWithTexture, sampler, texture);
    public GpuPass Image(int binding, Rid texture) => Put(binding, RenderingDevice.UniformType.Image, default, texture);
    public GpuPass Storage(int binding, Rid buffer) => Put(binding, RenderingDevice.UniformType.StorageBuffer, default, buffer);
    public GpuPass Uniforms(int binding, Rid buffer) => Put(binding, RenderingDevice.UniformType.UniformBuffer, default, buffer);

    private GpuPass Put(int binding, RenderingDevice.UniformType type, Rid sampler, Rid resource)
    {
        ref var slot = ref _slots[binding];
        if (slot.Resource == resource && slot.Sampler == sampler && slot.Type == type) return this;
        slot = new Slot { Type = type, Sampler = sampler, Resource = resource };
        _changed = true;
        return this;
    }

    private void Prepare()
    {
        if (!_shader.IsValid) _shader = Gpu.Shader(shaderName, version);
        var rd = Gpu.Rd;
        var valid = _set.IsValid && rd.UniformSetIsValid(_set);
        if (valid && !_changed) return;
        if (valid) rd.FreeRid(_set);   // sets of freed textures are gone already
        var uniforms = new Godot.Collections.Array<RDUniform>();
        for (var i = 0; i < _slots.Length; i++)
        {
            if (!_slots[i].Resource.IsValid) continue;
            var uniform = new RDUniform { Binding = i, UniformType = _slots[i].Type };
            if (_slots[i].Sampler.IsValid) uniform.AddId(_slots[i].Sampler);
            uniform.AddId(_slots[i].Resource);
            uniforms.Add(uniform);
        }
        _set = rd.UniformSetCreate(uniforms, _shader, 0);
        GC.KeepAlive(uniforms);   // see MeshArrays
        SetsMade++;
        _changed = false;
    }

    /// <summary>Runs a compute shader over this many work groups.</summary>
    public void Dispatch(int x, int y, ReadOnlySpan<float> constants = default)
    {
        if (Gone) return;
        Prepare();
        var rd = Gpu.Rd;
        if (!ComputePipelines.TryGetValue(_shader, out var pipeline)) ComputePipelines[_shader] = pipeline = rd.ComputePipelineCreate(_shader);
        var list = rd.ComputeListBegin();
        rd.ComputeListBindComputePipeline(list, pipeline);
        rd.ComputeListBindUniformSet(list, _set, 0);
        if (constants.Length > 0) rd.ComputeListSetPushConstant(list, MemoryMarshal.AsBytes(constants), (uint)constants.Length * 4);
        rd.ComputeListDispatch(list, (uint)x, (uint)y, 1);
        rd.ComputeListEnd();
    }

    /// <summary>Work groups of 8 x 8 for every pixel.</summary>
    public void Dispatch(Vector2I size, ReadOnlySpan<float> constants = default) => Dispatch((size.X + 7) / 8, (size.Y + 7) / 8, constants);

    /// <summary>scissor: the only part of the picture that changes, in pixels.</summary>
    public void Draw(Rid framebuffer, ReadOnlySpan<float> constants = default, int vertices = 3, Rect2? scissor = null)
    {
        if (Gone) return;
        var list = Gpu.Rd.DrawListBegin(framebuffer);
        if (scissor is { } part) Gpu.Rd.DrawListEnableScissor(list, part);
        Draw(list, framebuffer, constants, vertices);
        Gpu.Rd.DrawListEnd();
    }

    /// <summary>The same inside a draw list that is already open.</summary>
    public void Draw(long list, Rid framebuffer, ReadOnlySpan<float> constants = default, int vertices = 3)
    {
        if (Gone) return;
        Prepare();
        var rd = Gpu.Rd;
        rd.DrawListBindRenderPipeline(list, Pipeline(framebuffer));
        rd.DrawListBindUniformSet(list, _set, 0);
        if (constants.Length > 0) rd.DrawListSetPushConstant(list, MemoryMarshal.AsBytes(constants), (uint)constants.Length * 4);
        rd.DrawListDraw(list, false, 1, (uint)vertices);
    }

    private Rid Pipeline(Rid framebuffer)
    {
        var rd = Gpu.Rd;
        var format = rd.FramebufferGetFormat(framebuffer);
        var primitive = Points ? RenderingDevice.RenderPrimitive.Points : RenderingDevice.RenderPrimitive.Triangles;
        var key = (_shader, format, blend, primitive, OnlySky);
        if (Pipelines.TryGetValue(key, out var pipeline)) return pipeline;
        var mix = new RDPipelineColorBlendStateAttachment
        {
            EnableBlend = blend != PassBlend.Replace,
            SrcColorBlendFactor = RenderingDevice.BlendFactor.One,
            DstColorBlendFactor = blend switch { PassBlend.Veil => RenderingDevice.BlendFactor.Src1Color, PassBlend.Over => RenderingDevice.BlendFactor.OneMinusSrcAlpha, _ => RenderingDevice.BlendFactor.One },
            SrcAlphaBlendFactor = RenderingDevice.BlendFactor.One,
            DstAlphaBlendFactor = blend switch { PassBlend.Veil => RenderingDevice.BlendFactor.Zero, PassBlend.Over => RenderingDevice.BlendFactor.OneMinusSrcAlpha, _ => RenderingDevice.BlendFactor.One },
        };
        var depth = new RDPipelineDepthStencilState
        {
            EnableDepthTest = OnlySky,
            DepthCompareOperator = RenderingDevice.CompareOperator.GreaterOrEqual,
        };
        pipeline = rd.RenderPipelineCreate(_shader, format, RenderingDevice.InvalidFormatId, primitive, new RDPipelineRasterizationState(),
            new RDPipelineMultisampleState { SampleCount = rd.FramebufferFormatGetTextureSamples(format) }, depth, new RDPipelineColorBlendState { Attachments = [mix] });
        return Pipelines[key] = pipeline;
    }
}

/// <summary>Frame buffers by their textures. They vanish together with a texture when the size of the picture changes.</summary>
public sealed class FramebufferCache
{
    private readonly Dictionary<(Rid, Rid), Rid> _all = [];

    public Rid Get(Rid colour, Rid depth = default)
    {
        if (_all.TryGetValue((colour, depth), out var framebuffer) && Gpu.Rd.FramebufferIsValid(framebuffer)) return framebuffer;
        return _all[(colour, depth)] = Gpu.Rd.FramebufferCreate(depth.IsValid ? [colour, depth] : [colour]);
    }

    /// <summary>Forgets everything: the textures were replaced.</summary>
    public void Clear()
    {
        foreach (var framebuffer in _all.Values)
            if (Gpu.Rd.FramebufferIsValid(framebuffer)) Gpu.Rd.FreeRid(framebuffer);
        _all.Clear();
    }
}
