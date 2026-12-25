using Godot;

namespace Echolot.Game.Spikes;

/// <summary>A minimal version of the later post effect: Earth's atmosphere at low resolution, then COMPOSE at full resolution.</summary>
public sealed class AtmoFx
{
    private const string Ctx = "spike";
    private readonly Gpu gpu = new();
    private Rid ubo;
    private Rid tLut;
    private Rid mLut;

    // Earth, src/world/bodies.ts
    public const float Rg = 6.371e6f;
    private const float Top = 1e5f;

    public Vector3 CamFromCentre = new(0, Rg + 50, 0);
    public Vector3 ToSun = new Vector3(0.4f, 0.35f, -1).Normalized();
    public Vector3 SunE = new(10, 9.85f, 9.55f);
    public float Fov = 62;
    public float Near = 0.05f;
    public int SkyDiv = 2;
    public int Steps = 16;
    public bool Naive;
    public bool GodotResolve;
    public bool Stamps;

    /// <summary>Extra stages after COMPOSE: source, target, depth. Each returns true if it wrote the target.</summary>
    public readonly List<Action<AtmoFx, RenderSceneBuffersRD, Rid, Rid, Rid>> More = [];

    /// <summary>The scattering of the last frame, for materials that want haze themselves (S4).</summary>
    public Rid SkyL;
    public Rid SkyT;

    /// <summary>Depth without multisampling, for the later stages.</summary>
    public Rid Depth;

    private static RenderingDevice Rd => RenderingServer.GetRenderingDevice();

    public Rid Ubo => ubo;

    public Gpu Gpu => gpu;

    public void Run(string stage, Vector2I size, params RDUniform[] uniforms)
    {
        (Rid shader, Rid pipeline) = gpu.Imported(stage);
        Rid set = UniformSetCacheRD.GetCache(shader, 0, [.. uniforms]);
        long list = Rd.ComputeListBegin();
        Rd.ComputeListBindComputePipeline(list, pipeline);
        Rd.ComputeListBindUniformSet(list, set, 0);
        Rd.ComputeListDispatch(list, (uint)(size.X + 7) / 8, (uint)(size.Y + 7) / 8, 1);
        Rd.ComputeListEnd();
    }

    /// <summary>A texture that lives as long as the render buffers: Godot frees it when size or MSAA change.</summary>
    public static Rid Target(RenderSceneBuffersRD b, string name, RenderingDevice.DataFormat format, Vector2I size)
    {
        if (b.HasTexture(Ctx, name))
        {
            return b.GetTexture(Ctx, name);
        }

        const RenderingDevice.TextureUsageBits usage = RenderingDevice.TextureUsageBits.SamplingBit | RenderingDevice.TextureUsageBits.StorageBit
            | RenderingDevice.TextureUsageBits.ColorAttachmentBit | RenderingDevice.TextureUsageBits.CanCopyFromBit;
        return b.CreateTexture(Ctx, name, format, (uint)usage, RenderingDevice.TextureSamples.Samples1, size, 1, 1, true, false);
    }

    private void Fill(Vector2I full, Vector2I low, Transform3D cam)
    {
        float f = 1 / MathF.Tan(float.DegreesToRadians(Fov) / 2);

        // Row y is negative: texture rows run downwards in Vulkan. This is the only place that knows it.
        var proj = new Projection(new Vector4(f * full.Y / full.X, 0, 0, 0), new Vector4(0, -f, 0, 0), new Vector4(0, 0, 0, -1), new Vector4(0, 0, Near, 0));
        Projection inv = new Projection(new Transform3D(cam.Basis, Vector3.Zero)) * proj.Inverse();
        var v = new List<float>();
        foreach (Vector4 c in new[] { inv.X, inv.Y, inv.Z, inv.W })
        {
            v.AddRange([c.X, c.Y, c.Z, c.W]);
        }

        v.AddRange([CamFromCentre.X, CamFromCentre.Y, CamFromCentre.Z, Near]);
        v.AddRange([ToSun.X, ToSun.Y, ToSun.Z, Rg]);
        v.AddRange([SunE.X, SunE.Y, SunE.Z, Rg + Top]);
        v.AddRange([4.9e-6f, 11.4e-6f, 27.6e-6f, 8000]);
        v.AddRange([3.996e-6f, 3.996e-6f, 3.996e-6f, 1200]);
        v.AddRange([4.4e-7f, 4.4e-7f, 4.4e-7f, 0.8f]);
        v.AddRange([0.55e-6f, 1.3e-6f, 0.085e-6f, 25e3f]);
        v.AddRange([0.1f, 0.12f, 0.15f, 15e3f]);
        v.AddRange([full.X, full.Y, low.X, low.Y]);
        v.AddRange([Steps, Naive ? 1 : 0, 0, 0]);
        byte[] raw = Gpu.Bytes([.. v]);
        if (!ubo.IsValid)
        {
            ubo = Rd.UniformBufferCreate((uint)raw.Length, raw);
        }
        else
        {
            Rd.BufferUpdate(ubo, 0, (uint)raw.Length, raw);
        }
    }

    private void Stamp(string name)
    {
        if (Stamps)
        {
            Rd.CaptureTimestamp(name);
        }
    }

    /// <summary>Atmosphere, compose and the extra stages. Returns the texture that holds the result.</summary>
    public Rid Render(RenderData data, RenderSceneBuffersRD b)
    {
        Vector2I full = b.GetInternalSize();
        Vector2I low = new(Math.Max(1, full.X / SkyDiv), Math.Max(1, full.Y / SkyDiv));
        Fill(full, low, data.GetRenderSceneData().GetCamTransform());
        const RenderingDevice.DataFormat half = RenderingDevice.DataFormat.R16G16B16A16Sfloat;
        if (!tLut.IsValid)
        {
            const RenderingDevice.TextureUsageBits u = RenderingDevice.TextureUsageBits.SamplingBit | RenderingDevice.TextureUsageBits.StorageBit;
            tLut = Gpu.Texture(256, 64, half, u);
            mLut = Gpu.Texture(32, 32, half, u);
            Run("lut_t", new Vector2I(256, 64), Gpu.Buf(0, ubo, true), Gpu.Image(1, tLut));
            Run("lut_m", new Vector2I(32, 32), Gpu.Buf(0, ubo, true), Gpu.Image(1, mLut), Gpu.Tex(2, gpu.Linear, tLut));
        }

        Stamp("post: resolve");
        (Rid color, Rid depth) = GodotResolve ? (b.GetColorTexture(false), b.GetDepthTexture(false)) : gpu.Resolved(b);
        Depth = depth;

        Stamp("post: sky");
        SkyL = Target(b, "skyL" + SkyDiv, half, low);
        SkyT = Target(b, "skyT" + SkyDiv, half, low);
        Run("sky", low, Gpu.Buf(0, ubo, true), Gpu.Image(1, SkyL), Gpu.Image(2, SkyT), Gpu.Tex(3, gpu.Nearest, depth), Gpu.Tex(4, gpu.Linear, tLut), Gpu.Tex(5, gpu.Linear, mLut));

        Stamp("post: compose");
        Rid a = Target(b, "ping0", half, full);
        Run("compose", full, Gpu.Buf(0, ubo, true), Gpu.Image(1, a), Gpu.Tex(2, gpu.Linear, color), Gpu.Tex(3, gpu.Linear, SkyL), Gpu.Tex(4, gpu.Linear, SkyT), Gpu.Tex(5, gpu.Nearest, depth));
        Rid c = More.Count > 0 ? Target(b, "ping1", half, full) : default;
        foreach (Action<AtmoFx, RenderSceneBuffersRD, Rid, Rid, Rid> stage in More)
        {
            stage(this, b, a, c, depth);
            (a, c) = (c, a);
        }

        return a;
    }

    private const string Copy = """
        #version 450
        layout(set = 0, binding = 0) uniform sampler2D uSrc;
        layout(location = 0) out vec4 o;
        void main() { o = texelFetch(uSrc, ivec2(gl_FragCoord.xy), 0); }
        """;

    /// <summary>
    /// Writes the result into the scene colour. Before the transparent pass with MSAA this must be the multisampled texture,
    /// because Godot resolves it again afterwards and would overwrite the resolved one. That one cannot be a storage image, hence the triangle.
    /// </summary>
    public void WriteBack(RenderSceneBuffersRD b, Rid result, bool beforeTransparent)
    {
        Stamp("post: write back");
        bool ms = beforeTransparent && b.GetMsaa3D() != RenderingServer.ViewportMsaa.Disabled;
        Rid target = b.GetColorTexture(ms);
        Rid fb = FramebufferCacheRD.GetCacheMultipass([target], [], 1);
        (Rid shader, Rid pipeline) = gpu.FullScreen(Copy, fb, ms ? b.GetTextureSamples() : RenderingDevice.TextureSamples.Samples1);
        long list = Rd.DrawListBegin(fb);
        Rd.DrawListBindRenderPipeline(list, pipeline);
        Rd.DrawListBindUniformSet(list, UniformSetCacheRD.GetCache(shader, 0, [Gpu.Tex(0, gpu.Nearest, result)]), 0);
        Rd.DrawListDraw(list, false, 1, 3);
        Rd.DrawListEnd();
    }
}
