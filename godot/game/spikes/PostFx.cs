using Godot;

namespace Echolot.Game.Spikes;

/// <summary>Bloom, exposure meter, AgX and FXAA of src/render/pipeline.ts as full-screen triangles.</summary>
public sealed class PostFx
{
    private const RenderingDevice.DataFormat Half = RenderingDevice.DataFormat.R16G16B16A16Sfloat;
    private readonly Dictionary<string, Rid> shaders = [];
    private readonly Dictionary<(string, long), Rid> pipelines = [];
    private readonly Gpu gpu;
    private readonly Rid[] exposure = new Rid[2];
    private int current;
    private bool reset = true;

    public float RefLum = 3;
    public bool Stamps;

    /// <summary>Exposure as it reached the CPU, and how many frames old it is.</summary>
    public float Exposure;
    public int Latency = -1;
    private int frame;
    private int pending;

    public PostFx(Gpu gpu)
    {
        this.gpu = gpu;
    }

    private static RenderingDevice Rd => RenderingServer.GetRenderingDevice();

    private void Draw(string name, Rid target, byte[] push, bool add, params Rid[] textures)
    {
        if (!shaders.TryGetValue(name, out Rid shader))
        {
            RDShaderSpirV spirv = GD.Load<RDShaderFile>($"res://spikes/post/{name}.glsl").GetSpirV();
            if (spirv.CompileErrorFragment != "")
            {
                throw new InvalidOperationException(name + ": " + spirv.CompileErrorFragment);
            }

            shaders[name] = shader = Rd.ShaderCreateFromSpirV(spirv);
        }

        Rid fb = FramebufferCacheRD.GetCacheMultipass([target], [], 1);
        long format = Rd.FramebufferGetFormat(fb);
        if (!pipelines.TryGetValue((name, format), out Rid pipeline))
        {
            var blend = new RDPipelineColorBlendStateAttachment
            {
                EnableBlend = add,
                SrcColorBlendFactor = RenderingDevice.BlendFactor.One,
                DstColorBlendFactor = RenderingDevice.BlendFactor.One,
                SrcAlphaBlendFactor = RenderingDevice.BlendFactor.One,
                DstAlphaBlendFactor = RenderingDevice.BlendFactor.One,
            };
            pipeline = Rd.RenderPipelineCreate(shader, format, RenderingDevice.InvalidFormatId, RenderingDevice.RenderPrimitive.Triangles,
                new RDPipelineRasterizationState(), new RDPipelineMultisampleState(), new RDPipelineDepthStencilState(), new RDPipelineColorBlendState { Attachments = [blend] });
            pipelines[(name, format)] = pipeline;
        }

        var uniforms = new Godot.Collections.Array<RDUniform>();
        for (int i = 0; i < textures.Length; i++)
        {
            uniforms.Add(Gpu.Tex(i, IsDepth(name, i) ? gpu.Nearest : gpu.Linear, textures[i]));
        }

        long list = Rd.DrawListBegin(fb);
        Rd.DrawListBindRenderPipeline(list, pipeline);
        Rd.DrawListBindUniformSet(list, UniformSetCacheRD.GetCache(shader, 0, uniforms), 0);
        Rd.DrawListSetPushConstant(list, push, (uint)push.Length);
        Rd.DrawListDraw(list, false, 1, 3);
        Rd.DrawListEnd();
    }

    private static bool IsDepth(string name, int slot) => (name == "final" && slot >= 2) || (name == "fxaa" && slot == 1) || (name == "meter" && slot == 1);

    private void Stamp(string name)
    {
        if (Stamps)
        {
            Rd.CaptureTimestamp(name);
        }
    }

    /// <summary>src → screen colour. src must not be the scene colour itself.</summary>
    public void Render(RenderSceneBuffersRD b, Rid src, Rid depth, Rid target)
    {
        frame++;
        Vector2I size = b.GetInternalSize();
        Stamp("post: bloom down");
        var chain = new List<(Rid Tex, Vector2I Size)>();
        Vector2I s = size / 2;
        for (int i = 0; i < 6 && s.Y > 6; i++, s /= 2)
        {
            chain.Add((AtmoFx.Target(b, "bloom" + i, Half, s), s));
        }

        Rid from = src;
        Vector2I fromSize = size;
        for (int i = 0; i < chain.Count; i++)
        {
            Draw("down", chain[i].Tex, Gpu.Bytes(1f / fromSize.X, 1f / fromSize.Y, i == 0 ? 1 / (RefLum * 40) : 0, 0), false, from);
            (from, fromSize) = chain[i];
        }

        Stamp("post: meter");
        if (!exposure[0].IsValid)
        {
            const RenderingDevice.TextureUsageBits usage = RenderingDevice.TextureUsageBits.SamplingBit | RenderingDevice.TextureUsageBits.ColorAttachmentBit | RenderingDevice.TextureUsageBits.CanCopyFromBit | RenderingDevice.TextureUsageBits.CanCopyToBit;
            exposure[0] = Gpu.Texture(1, 1, RenderingDevice.DataFormat.R32G32B32A32Sfloat, usage);
            exposure[1] = Gpu.Texture(1, 1, RenderingDevice.DataFormat.R32G32B32A32Sfloat, usage);
            Rd.TextureClear(exposure[0], Colors.Black, 0, 1, 0, 1);
            Rd.TextureClear(exposure[1], Colors.Black, 0, 1, 0, 1);
        }

        Rid small = chain[Math.Min(2, chain.Count - 1)].Tex;
        Draw("meter", exposure[1 - current], Gpu.Bytes(0, 0, 0, RefLum, 0.02f, 0.1f / RefLum, 60 / RefLum, reset ? 1 : 0, 0.6f, 1, 0, 0), false, small, exposure[current], small);
        reset = false;
        current = 1 - current;
        if (pending == 0)
        {
            // Never waits: the callback comes when that frame has left the GPU.
            pending = frame;
            Rd.TextureGetDataAsync(exposure[current], 0, Callable.From<byte[]>(OnExposure));
        }

        Stamp("post: bloom up");
        for (int i = chain.Count - 1; i > 0; i--)
        {
            Draw("up", chain[i - 1].Tex, Gpu.Bytes(1f / chain[i].Size.X, 1f / chain[i].Size.Y, 1, 0), true, chain[i].Tex);
        }

        Stamp("post: final");
        Rid ldr = AtmoFx.Target(b, "ldr", RenderingDevice.DataFormat.R8G8B8A8Unorm, size);
        Draw("final", ldr, Gpu.Bytes(0.5f, 0.3f, 1, 1, 10, 9.85f, 9.55f, 0, 0, 0, 0, 1, size.X, size.Y, 1, 0.045f, 0, 0.42f, 0.0016f, 1, 0, 1.12f, 1.09f, 0), false, src, chain[0].Tex, exposure[current], depth);
        Stamp("post: fxaa");
        Draw("fxaa", target, Gpu.Bytes(1f / size.X, 1f / size.Y, 0.18f, 0, 0.05f, 0, 0, 0), false, ldr, depth);
    }

    private void OnExposure(byte[] data)
    {
        Exposure = BitConverter.ToSingle(data, 0);
        Latency = frame - pending;
        pending = 0;
    }
}
