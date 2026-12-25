using System.Globalization;
using System.Text;
using Godot;

namespace Echolot.Game.Spikes;

/// <summary>Base of all spikes: command line, scene basics, printing results, saving the picture, quitting.</summary>
public abstract partial class Spike : Node3D
{
    private readonly Dictionary<string, string> args = [];
    private int frame;
    private bool done;
    private Vector2 lastSize;

    protected Camera3D Cam = null!;
    protected Godot.Environment Env = null!;
    protected SpikeEffect Effect = null!;

    /// <summary>Frames before <see cref="Finish"/> runs.</summary>
    protected int Frames = 12;

    protected bool Failed;

    protected static RenderingDevice Rd => RenderingServer.GetRenderingDevice();

    protected int Frame => frame;

    public override void _Ready()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        string[] a = OS.GetCmdlineUserArgs();
        for (int i = 0; i < a.Length; i++)
        {
            if (!a[i].StartsWith("--"))
            {
                continue;
            }

            bool hasValue = i + 1 < a.Length && !a[i + 1].StartsWith("--");
            args[a[i][2..]] = hasValue ? a[i + 1] : "1";
        }

        SpikeGlobals.Ensure();
        GetViewport().Msaa3D = Int("msaa", 0) switch
        {
            2 => Viewport.Msaa.Msaa2X,
            4 => Viewport.Msaa.Msaa4X,
            _ => Viewport.Msaa.Disabled,
        };

        Env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = Colors.Black,
            AmbientLightSource = Godot.Environment.AmbientSource.Disabled,
            ReflectedLightSource = Godot.Environment.ReflectionSource.Disabled,
            TonemapMode = Godot.Environment.ToneMapper.Linear,
        };
        Effect = new SpikeEffect();
        var compositor = new Compositor { CompositorEffects = [Effect] };
        AddChild(new WorldEnvironment { Environment = Env, Compositor = compositor });
        Cam = new Camera3D { Near = 0.05f, Far = 4000, Fov = 62, Current = true };
        AddChild(Cam);
        Frames = Int("frames", Frames);
        Build();
    }

    public override void _Process(double delta)
    {
        if (done)
        {
            return;
        }

        frame++;

        // The window gets its final size only after _Ready, and the matrix contains the aspect ratio.
        Vector2 size = GetViewport().GetVisibleRect().Size;
        if (size != lastSize && !Has("plain"))
        {
            lastSize = size;
            FarCamera.Apply(Cam, Cam.Fov, Cam.Near, size);
            Say($"viewport {size.X} x {size.Y} from frame {frame} on");
        }

        Step(delta);
        if (frame < Frames)
        {
            return;
        }

        done = true;
        CallDeferred(nameof(End));
    }

    private async void End()
    {
        try
        {
            if (DisplayServer.GetName() != "headless")
            {
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            }

            Finish();
        }
        catch (Exception e)
        {
            Failed = true;
            Say("EXCEPTION " + e);
        }

        GetTree().Quit(Failed ? 1 : 0);
    }

    protected abstract void Build();

    protected virtual void Step(double delta)
    {
    }

    protected abstract void Finish();

    protected bool Has(string key) => args.ContainsKey(key);

    protected string Str(string key, string fallback) => args.GetValueOrDefault(key, fallback);

    protected int Int(string key, int fallback) => args.TryGetValue(key, out string? v) ? int.Parse(v) : fallback;

    protected float Num(string key, float fallback) => args.TryGetValue(key, out string? v) ? float.Parse(v, CultureInfo.InvariantCulture) : fallback;

    protected static void Say(string line) => GD.Print("RESULT " + line);

    protected void Check(string what, bool ok, string detail)
    {
        Failed |= !ok;
        Say($"{(ok ? "ok  " : "FAIL")} {what}: {detail}");
    }

    /// <summary>Saves what is on screen (8 bit, after Godot's sRGB encoding).</summary>
    protected Image Shot(string suffix = "")
    {
        Image img = GetViewport().GetTexture().GetImage();
        string path = Str("out", "");
        if (path != "")
        {
            string file = suffix == "" ? path : path.Replace(".png", "_" + suffix + ".png");
            DirAccess.MakeDirRecursiveAbsolute(System.IO.Path.GetDirectoryName(file)!);
            img.SavePng(file);
        }

        return img;
    }

    protected MeshInstance3D Add(Mesh mesh, Material mat, Vector3 pos, Vector3 rotDeg = default)
    {
        var m = new MeshInstance3D { Mesh = mesh, MaterialOverride = mat, Position = pos, RotationDegrees = rotDeg };
        AddChild(m);
        return m;
    }

    protected static StandardMaterial3D Flat(Color c) => new()
    {
        AlbedoColor = c,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
    };

    protected static ShaderMaterial Mat(string code) => new() { Shader = new Shader { Code = code } };
}

/// <summary>Global uniforms with the names of src/render/shared.ts, added at run time so project.godot stays untouched.</summary>
public static class SpikeGlobals
{
    private static bool added;

    public static void Ensure()
    {
        if (added)
        {
            return;
        }

        added = true;
        Add("uTime", RenderingServer.GlobalShaderParameterType.Float, 0f);
        Add("uSunDir", RenderingServer.GlobalShaderParameterType.Vec3, Vector3.Up);
        Add("uSunColor", RenderingServer.GlobalShaderParameterType.Vec3, new Vector3(10, 10, 10));
        Add("uPlanet", RenderingServer.GlobalShaderParameterType.Vec4, new Vector4(0, 0, 0, 1));
        Add("uTestMat", RenderingServer.GlobalShaderParameterType.Mat4, Projection.Identity);
    }

    private static void Add(string name, RenderingServer.GlobalShaderParameterType type, Variant value) =>
        RenderingServer.GlobalShaderParameterAdd(name, type, value);

    /// <summary>Pass a cached StringName: converting a string on every call costs more than the call.</summary>
    public static void Set(StringName name, Variant value) => RenderingServer.GlobalShaderParameterSet(name, value);
}

/// <summary>Linear HDR colour (rgba) and raw depth of one frame.</summary>
public sealed class Dump
{
    public required int W;
    public required int H;
    public required float[] Rgba;
    public required float[] Depth;

    public Vector4 At(int x, int y)
    {
        int i = (y * W + x) * 4;
        return new Vector4(Rgba[i], Rgba[i + 1], Rgba[i + 2], Rgba[i + 3]);
    }

    public float DepthAt(int x, int y) => Depth[y * W + x];
}

/// <summary>Runs actions at the callbacks of the Forward+ frame and collects GPU timestamps.</summary>
[GlobalClass]
public partial class SpikeEffect : CompositorEffect
{
    public Action<RenderData, RenderSceneBuffersRD>? Render;
    public readonly Dictionary<string, List<double>> Times = [];
    public bool Timing;
    private Dump? dump;
    private bool wantDump;
    private readonly Gpu gpu = new();

    public SpikeEffect()
    {
        EffectCallbackType = EffectCallbackTypeEnum.PostTransparent;
    }

    public void RequestDump() => wantDump = true;

    public Dump? Take()
    {
        Dump? d = dump;
        dump = null;
        return d;
    }

    public override void _RenderCallback(int type, RenderData data)
    {
        var buffers = (RenderSceneBuffersRD)data.GetRenderSceneBuffers();
        Vector2I size = buffers.GetInternalSize();
        if (size.X == 0 || size.Y == 0)
        {
            return;
        }

        if (wantDump)
        {
            wantDump = false;
            (Rid color, Rid depth) = gpu.Resolved(buffers);
            dump = gpu.ReadFrame(color, depth, size);
        }

        Render?.Invoke(data, buffers);
    }
}

/// <summary>Small helpers around RenderingDevice.</summary>
public sealed class Gpu
{
    private readonly Dictionary<string, (Rid Shader, Rid Pipeline)> compute = [];
    private readonly Dictionary<string, Rid> raster = [];
    private readonly Dictionary<(Rid, long), Rid> rasterPipelines = [];
    private Rid nearest;
    private Rid linear;

    private static RenderingDevice Rd => RenderingServer.GetRenderingDevice();

    public Rid Nearest => nearest.IsValid ? nearest : nearest = Rd.SamplerCreate(new RDSamplerState());

    public Rid Linear => linear.IsValid
        ? linear
        : linear = Rd.SamplerCreate(new RDSamplerState
        {
            MagFilter = RenderingDevice.SamplerFilter.Linear,
            MinFilter = RenderingDevice.SamplerFilter.Linear,
        });

    public (Rid Shader, Rid Pipeline) Compute(string source)
    {
        if (compute.TryGetValue(source, out (Rid, Rid) c))
        {
            return c;
        }

        var src = new RDShaderSource { SourceCompute = source };
        RDShaderSpirV spirv = Rd.ShaderCompileSpirVFromSource(src);
        if (spirv.CompileErrorCompute != "")
        {
            throw new InvalidOperationException(spirv.CompileErrorCompute);
        }

        Rid shader = Rd.ShaderCreateFromSpirV(spirv);
        return compute[source] = (shader, Rd.ComputePipelineCreate(shader));
    }

    /// <summary>A pipeline that draws one full-screen triangle into the given framebuffer (any MSAA level).</summary>
    public (Rid Shader, Rid Pipeline) FullScreen(string fragment, Rid framebuffer, RenderingDevice.TextureSamples samples)
    {
        const string vertex = """
            #version 450
            void main() { gl_Position = vec4(vec2(gl_VertexIndex == 1 ? 3. : -1., gl_VertexIndex == 2 ? 3. : -1.), 0., 1.); }
            """;
        if (!raster.TryGetValue(fragment, out Rid shader))
        {
            RDShaderSpirV spirv = Rd.ShaderCompileSpirVFromSource(new RDShaderSource { SourceVertex = vertex, SourceFragment = fragment });
            if (spirv.CompileErrorFragment != "" || spirv.CompileErrorVertex != "")
            {
                throw new InvalidOperationException(spirv.CompileErrorVertex + spirv.CompileErrorFragment);
            }

            raster[fragment] = shader = Rd.ShaderCreateFromSpirV(spirv);
        }

        long format = Rd.FramebufferGetFormat(framebuffer);
        if (!rasterPipelines.TryGetValue((shader, format), out Rid pipeline))
        {
            var blend = new RDPipelineColorBlendState { Attachments = [new RDPipelineColorBlendStateAttachment()] };
            pipeline = Rd.RenderPipelineCreate(shader, format, RenderingDevice.InvalidFormatId, RenderingDevice.RenderPrimitive.Triangles,
                new RDPipelineRasterizationState(), new RDPipelineMultisampleState { SampleCount = samples }, new RDPipelineDepthStencilState(), blend);
            rasterPipelines[(shader, format)] = pipeline;
        }

        return (shader, pipeline);
    }

    public static RDUniform Image(int binding, Rid texture)
    {
        var u = new RDUniform { UniformType = RenderingDevice.UniformType.Image, Binding = binding };
        u.AddId(texture);
        return u;
    }

    public static RDUniform Tex(int binding, Rid sampler, Rid texture)
    {
        var u = new RDUniform { UniformType = RenderingDevice.UniformType.SamplerWithTexture, Binding = binding };
        u.AddId(sampler);
        u.AddId(texture);
        return u;
    }

    public static RDUniform Buf(int binding, Rid buffer, bool uniform = false)
    {
        var u = new RDUniform { UniformType = uniform ? RenderingDevice.UniformType.UniformBuffer : RenderingDevice.UniformType.StorageBuffer, Binding = binding };
        u.AddId(buffer);
        return u;
    }

    public void Dispatch(string source, int groupsX, int groupsY, byte[]? push, params RDUniform[] uniforms)
    {
        (Rid shader, Rid pipeline) = Compute(source);
        Rid set = UniformSetCacheRD.GetCache(shader, 0, [.. uniforms]);
        long list = Rd.ComputeListBegin();
        Rd.ComputeListBindComputePipeline(list, pipeline);
        Rd.ComputeListBindUniformSet(list, set, 0);
        if (push != null)
        {
            Rd.ComputeListSetPushConstant(list, push, (uint)push.Length);
        }

        Rd.ComputeListDispatch(list, (uint)groupsX, (uint)groupsY, 1);
        Rd.ComputeListEnd();
    }

    public static byte[] Bytes(params float[] v)
    {
        var b = new byte[(v.Length * 4 + 15) / 16 * 16];
        Buffer.BlockCopy(v, 0, b, 0, v.Length * 4);
        return b;
    }

    public static Rid Texture(int w, int h, RenderingDevice.DataFormat format, RenderingDevice.TextureUsageBits usage) =>
        Rd.TextureCreate(new RDTextureFormat { Width = (uint)w, Height = (uint)h, Format = format, UsageBits = usage }, new RDTextureView());

    /// <summary>
    /// Colour and depth without multisampling. With MSAA on we resolve the samples ourselves, because Godot's depth is an average.
    /// Always pass the argument of GetColorTexture and GetDepthTexture: without it C# binds to a deprecated overload that
    /// returns the multisampled texture as soon as MSAA is on.
    /// </summary>
    public (Rid Color, Rid Depth) Resolved(RenderSceneBuffersRD b)
    {
        if (b.GetMsaa3D() == RenderingServer.ViewportMsaa.Disabled)
        {
            return (b.GetColorTexture(false), b.GetDepthTexture(false));
        }

        Vector2I size = b.GetInternalSize();
        Rid color = AtmoFx.Target(b, "color1", RenderingDevice.DataFormat.R16G16B16A16Sfloat, size);
        Rid depth = AtmoFx.Target(b, "depth1", RenderingDevice.DataFormat.R32Sfloat, size);
        (Rid shader, Rid pipeline) = Imported("resolve_ms");
        Rid set = UniformSetCacheRD.GetCache(shader, 0, [Tex(0, Nearest, b.GetColorTexture(true)), Tex(1, Nearest, b.GetDepthTexture(true)), Image(2, color), Image(3, depth)]);
        long list = Rd.ComputeListBegin();
        Rd.ComputeListBindComputePipeline(list, pipeline);
        Rd.ComputeListBindUniformSet(list, set, 0);
        Rd.ComputeListDispatch(list, (uint)(size.X + 7) / 8, (uint)(size.Y + 7) / 8, 1);
        Rd.ComputeListEnd();
        return (color, depth);
    }

    /// <summary>A stage from an imported .glsl file: SPIR-V is compiled by the editor, the exported game needs no compiler.</summary>
    public (Rid Shader, Rid Pipeline) Imported(string name)
    {
        if (compute.TryGetValue(name, out (Rid, Rid) c))
        {
            return c;
        }

        RDShaderSpirV spirv = GD.Load<RDShaderFile>($"res://spikes/post/{name}.glsl").GetSpirV();
        if (spirv.CompileErrorCompute != "")
        {
            throw new InvalidOperationException(name + ": " + spirv.CompileErrorCompute);
        }

        Rid shader = Rd.ShaderCreateFromSpirV(spirv);
        return compute[name] = (shader, Rd.ComputePipelineCreate(shader));
    }

    private Rid burnBuffer;

    /// <summary>Work without a purpose, only to keep a desktop GPU at its full clock while small frames are measured.</summary>
    public void Burn(int rounds)
    {
        if (!burnBuffer.IsValid)
        {
            burnBuffer = Rd.StorageBufferCreate(256 * 256 * 4);
        }

        Dispatch("""
            #version 450
            layout(local_size_x = 8, local_size_y = 8) in;
            layout(set = 0, binding = 0, std430) buffer B { float v[]; };
            layout(push_constant, std430) uniform P { float n, a, b, c; };
            void main() { uint i = gl_GlobalInvocationID.y * 256u + gl_GlobalInvocationID.x; float x = v[i]; for (int k = 0; k < int(n); k++) x = fract(sin(x * 1.7 + float(k)) * 43.7); v[i] = x; }
            """, 32, 32, Bytes(rounds, 0, 0, 0), Buf(0, burnBuffer));
    }

    private const string Read = """
        #version 450
        layout(local_size_x = 8, local_size_y = 8) in;
        layout(set = 0, binding = 0) uniform sampler2D uColor;
        layout(set = 0, binding = 1) uniform sampler2D uDepth;
        layout(set = 0, binding = 2, std430) writeonly buffer Out { float v[]; };
        void main() {
            ivec2 s = textureSize(uColor, 0), p = ivec2(gl_GlobalInvocationID.xy);
            if (p.x >= s.x || p.y >= s.y) return;
            vec4 c = texelFetch(uColor, p, 0);
            int i = (p.y * s.x + p.x) * 5;
            v[i] = c.r; v[i + 1] = c.g; v[i + 2] = c.b; v[i + 3] = c.a; v[i + 4] = texelFetch(uDepth, p, 0).r;
        }
        """;

    /// <summary>Copies colour and depth into a buffer and waits for it. The scene textures have no copy-from bit, so a compute pass is needed.</summary>
    public Dump ReadFrame(Rid color, Rid depth, Vector2I size)
    {
        uint bytes = (uint)(size.X * size.Y * 5 * 4);
        Rid buffer = Rd.StorageBufferCreate(bytes);
        Dispatch(Read, (size.X + 7) / 8, (size.Y + 7) / 8, null, Tex(0, Nearest, color), Tex(1, Nearest, depth), Buf(2, buffer));
        byte[] raw = Rd.BufferGetData(buffer);
        Rd.FreeRid(buffer);
        var f = new float[raw.Length / 4];
        Buffer.BlockCopy(raw, 0, f, 0, raw.Length);
        var rgba = new float[size.X * size.Y * 4];
        var d = new float[size.X * size.Y];
        for (int i = 0; i < d.Length; i++)
        {
            Array.Copy(f, i * 5, rgba, i * 4, 4);
            d[i] = f[i * 5 + 4];
        }

        return new Dump { W = size.X, H = size.Y, Rgba = rgba, Depth = d };
    }
}

/// <summary>Reads the engine's timestamps (needs --gpu-profile) or our own ones and averages them per stage.</summary>
public sealed class GpuTimes
{
    private readonly Dictionary<string, List<double>> samples = [];
    private readonly List<string> order = [];
    public readonly List<double> Totals = [];

    /// <summary>Call on the render thread once per frame. Results belong to a frame two or three frames ago.</summary>
    public void Collect()
    {
        RenderingDevice rd = RenderingServer.GetRenderingDevice();
        uint n = rd.GetCapturedTimestampsCount();
        if (n < 2)
        {
            return;
        }

        var sum = new Dictionary<string, double>();
        for (uint i = 0; i + 1 < n; i++)
        {
            string name = rd.GetCapturedTimestampName(i);
            if (name == "burn")
            {
                continue;
            }

            double ms = (rd.GetCapturedTimestampGpuTime(i + 1) - (double)rd.GetCapturedTimestampGpuTime(i)) / 1e6;
            sum[name] = sum.GetValueOrDefault(name) + ms;
        }

        foreach ((string name, double ms) in sum)
        {
            if (!samples.TryGetValue(name, out List<double>? list))
            {
                samples[name] = list = [];
                order.Add(name);
            }

            list.Add(ms);
        }

        Totals.Add(sum.Values.Sum());
    }

    public void Clear()
    {
        samples.Clear();
        order.Clear();
        Totals.Clear();
    }

    public static double Median(List<double> v)
    {
        if (v.Count == 0)
        {
            return double.NaN;
        }

        var s = new List<double>(v);
        s.Sort();
        return s[s.Count / 2];
    }

    public double Of(string name) => samples.TryGetValue(name, out List<double>? l) ? Median(l) : 0;

    public double Total => Median(Totals);

    public string Table(double min = 0.003)
    {
        var sb = new StringBuilder();
        foreach (string name in order)
        {
            double ms = Median(samples[name]);
            if (ms >= min)
            {
                sb.Append(CultureInfo.InvariantCulture, $"  {ms,7:0.000} ms  {name}\n");
            }
        }

        sb.Append(CultureInfo.InvariantCulture, $"  {Total,7:0.000} ms  TOTAL (median of {Totals.Count} frames)");
        return sb.ToString();
    }
}
