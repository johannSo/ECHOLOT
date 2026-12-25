using Godot;

namespace Echolot.Game.Spikes;

/// <summary>
/// Compares the colour Godot resolves under MSAA with one resolved here from the samples, and measures switching at run time (question e).
/// --glass adds a transparent body, --keep turns off "discardable" for the multisampled textures.
/// </summary>
public partial class Msaa : Spike
{
    private const string Own = """
        #version 450
        layout(local_size_x = 8, local_size_y = 8) in;
        layout(set = 0, binding = 0) uniform sampler2DMS uMs;
        layout(set = 0, binding = 1, rgba16f) writeonly uniform image2D oImg;
        void main() {
            ivec2 p = ivec2(gl_GlobalInvocationID.xy); if (any(greaterThanEqual(p, imageSize(oImg)))) return;
            int n = textureSamples(uMs); vec4 c = vec4(0.);
            for (int i = 0; i < n; i++) c += texelFetch(uMs, p, i);
            imageStore(oImg, p, c / float(n));
        }
        """;

    private readonly Gpu gpu = new();
    private Dump? godot;
    private Dump? own;
    private bool take;
    private bool ok;
    private readonly int[] levels = [0, 2, 4, 2, 0, 4];
    private int level = -1;
    private long last;
    private double worst;
    private readonly List<double> usual = [];

    protected override void Build()
    {
        Frames = levels.Length * 40;
        Add(new CylinderMesh { TopRadius = 5, BottomRadius = 5, Height = 200 }, Flat(new Color(0.8f, 0.5f, 0.2f)), new Vector3(-22, 0, -100), new Vector3(0, 0, 7));
        Add(new PlaneMesh { Size = new Vector2(4000, 4000) }, Flat(new Color(0.2f, 0.5f, 0.3f)), new Vector3(0, -50, 0));
        if (Has("glass"))
        {
            StandardMaterial3D glass = Flat(new Color(0.2f, 0.3f, 1, 0.5f));
            glass.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
            Add(new SphereMesh { Radius = 20, Height = 40 }, glass, new Vector3(20, 0, -100));
        }

        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        Effect.EffectCallbackType = Has("pre") ? CompositorEffect.EffectCallbackTypeEnum.PreTransparent : CompositorEffect.EffectCallbackTypeEnum.PostTransparent;
        Effect.AccessResolvedColor = true;
        Effect.Enabled = !Has("nofx");
        Effect.Render = (_, b) =>
        {
            bool ms = b.GetMsaa3D() != RenderingServer.ViewportMsaa.Disabled;
            if (ms && Has("keep"))
            {
                Rd.TextureSetDiscardable(b.GetColorTexture(true), false);
                Rd.TextureSetDiscardable(b.GetDepthTexture(true), false);
            }

            if (!take)
            {
                return;
            }

            take = false;
            Vector2I size = b.GetInternalSize();
            Rid resolved = b.GetColorTexture(false);
            if (Has("raster"))
            {
                // Reads Godot's texture with a fragment shader instead of a compute shader.
                Rid copy = AtmoFx.Target(b, "copy", RenderingDevice.DataFormat.R16G16B16A16Sfloat, size);
                Rid fb = FramebufferCacheRD.GetCacheMultipass([copy], [], 1);
                (Rid shader, Rid pipeline) = gpu.FullScreen("#version 450\nlayout(set = 0, binding = 0) uniform sampler2D s; layout(location = 0) out vec4 o; void main() { o = texelFetch(s, ivec2(gl_FragCoord.xy), 0); }", fb, RenderingDevice.TextureSamples.Samples1);
                long list = Rd.DrawListBegin(fb);
                Rd.DrawListBindRenderPipeline(list, pipeline);
                Rd.DrawListBindUniformSet(list, UniformSetCacheRD.GetCache(shader, 0, [Gpu.Tex(0, gpu.Nearest, resolved)]), 0);
                Rd.DrawListDraw(list, false, 1, 3);
                Rd.DrawListEnd();
                resolved = copy;
            }

            godot = gpu.ReadFrame(resolved, resolved, size);
            if (ms)
            {
                Rid target = AtmoFx.Target(b, "own", RenderingDevice.DataFormat.R16G16B16A16Sfloat, size);
                gpu.Dispatch(Own, (size.X + 7) / 8, (size.Y + 7) / 8, null, Gpu.Tex(0, gpu.Nearest, b.GetColorTexture(true)), Gpu.Image(1, target));
                own = gpu.ReadFrame(target, target, size);
            }

            ok = true;
        };
    }

    protected override void Step(double delta)
    {
        long now = System.Diagnostics.Stopwatch.GetTimestamp();
        double ms = (now - last) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        last = now;
        int f = (Frame - 1) % 40;
        if (f == 0)
        {
            level++;
            if (level < levels.Length)
            {
                GetViewport().Msaa3D = levels[level] switch { 2 => Viewport.Msaa.Msaa2X, 4 => Viewport.Msaa.Msaa4X, _ => Viewport.Msaa.Disabled };
            }

            worst = 0;
        }
        else if (f < 5)
        {
            worst = Math.Max(worst, ms);
        }
        else if (f < 30)
        {
            usual.Add(ms);
        }

        take = f == 30;
        if (f == 35)
        {
            Compare();
        }
    }

    private void Compare()
    {
        string head = $"switch to {levels[level]}x: slowest of the next 4 frames {worst:0.0} ms, usual {GpuTimes.Median(usual):0.0} ms";
        usual.Clear();
        if (!ok || own == null)
        {
            Say(head);
            return;
        }

        int differ = 0;
        int partly = 0;
        for (int i = 0; i < own.W * own.H; i++)
        {
            float d = 0;
            for (int c = 0; c < 4; c++)
            {
                d = MathF.Max(d, MathF.Abs(own.Rgba[i * 4 + c] - godot!.Rgba[i * 4 + c]));
            }

            differ += d > 0.01f ? 1 : 0;
            partly += own.Rgba[i * 4 + 3] is > 0.01f and < 0.99f ? 1 : 0;
        }

        own = null;
        Check("Godot's resolve equals ours", differ < 50, $"{head}; {differ} pixels differ, {partly} partly covered");
        Shot(levels[level] + "x");
    }

    protected override void Finish() => Shot();
}
