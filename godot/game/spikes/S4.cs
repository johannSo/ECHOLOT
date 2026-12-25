using Godot;

namespace Echolot.Game.Spikes;

/// <summary>
/// S4: transparent things after the clouds. Atmosphere and clouds run before Godot's transparent pass, which then draws on top of them,
/// depth-tested against the scene. "--late" runs the effect after the transparent pass instead, "--rd" draws one body in the effect itself.
/// </summary>
public partial class S4 : Spike
{
    private readonly AtmoFx fx = new();
    private readonly List<ShaderMaterial> hazy = [];
    private readonly Texture2Drd texL = new();
    private readonly Texture2Drd texT = new();
    private Dump? result;
    private MeshInstance3D ringEarly = null!;
    private MeshInstance3D ringLate = null!;
    private Rid quadShader;
    private Rid quadPipeline;
    private bool rdDraw;

    /// <summary>
    /// Creature that glows by itself. Blending is premultiplied, so it can cover, glow or both.
    /// uFar = 1: beyond the haze. It is drawn over the finished atmosphere and still looks as if it were behind it:
    /// (bg·T + L)·(1−a) + (c·T + L)·a = (bg·(1−a) + c·a)·T + L.
    /// </summary>
    private const string Creature = """
        shader_type spatial;
        render_mode unshaded, fog_disabled, shadows_disabled, blend_premul_alpha, depth_draw_never, cull_back;
        uniform vec3 uCol; uniform float uAlpha = .6; uniform float uFar = 0.;
        uniform sampler2D uAtmoL : filter_linear, repeat_disable; uniform sampler2D uAtmoT : filter_linear, repeat_disable;
        void fragment() {
            vec3 c = uCol;
            if (uFar > .5) c = c * texture(uAtmoT, SCREEN_UV).rgb + texture(uAtmoL, SCREEN_UV).rgb;
            ALBEDO = c * uAlpha; ALPHA = uAlpha; PREMUL_ALPHA_FACTOR = 1.;
        }
        """;

    protected override void Build()
    {
        Frames = 20;
        rdDraw = Has("rd");
        fx.ToSun = new Vector3(0.5f, 0.5f, 0.6f).Normalized();
        SpikeGlobals.Set("uSunColor", fx.SunE * 0.8f);
        var sun = new DirectionalLight3D();
        AddChild(sun);
        sun.LookAtFromPosition(Vector3.Zero, -fx.ToSun, Vector3.Up);
        ShaderMaterial solid = Mat(Shaders.Lambert);
        solid.SetShaderParameter("uAlb", new Vector3(0.3f, 0.27f, 0.22f));
        Add(new CylinderMesh { TopRadius = 5, BottomRadius = 5, Height = 200 }, solid, new Vector3(-22, 0, -100));
        Add(new PlaneMesh { Size = new Vector2(4000, 4000) }, solid, new Vector3(0, -50, 0));

        if (!rdDraw)
        {
            Body(new Vector3(-30, 25, -150), 12, new Vector3(0.1f, 2.5f, 0.6f), 0); // in front of the cloud, half behind the pillar
            Body(new Vector3(0, 40, -290), 18, new Vector3(3, 0.3f, 0.2f), 0); // inside
            Body(new Vector3(60, 60, -420), 25, new Vector3(0.2f, 0.5f, 4), 0); // behind
        }

        // A ring far outside the atmosphere: once drawn before the effect as an opaque body (truth), once after it with uFar.
        var quad = new QuadMesh { Size = new Vector2(1.2e8f, 1.2e8f) };
        ringEarly = Add(quad, Mat("shader_type spatial; render_mode unshaded, fog_disabled, shadows_disabled; void fragment() { ALBEDO = vec3(3., 2., 1.); }"), new Vector3(6e8f, 3e8f, -1e9f));
        ringLate = Body(new Vector3(6e8f, 3e8f, -1e9f), 1, new Vector3(3, 2, 1), 1);
        ringLate.Mesh = quad;
        ((ShaderMaterial)ringLate.MaterialOverride).SetShaderParameter("uAlpha", 1f);

        fx.More.Add((f, b, src, dst, depth) => f.Run("cloud", b.GetInternalSize(), Gpu.Buf(0, f.Ubo, true), Gpu.Image(1, dst), Gpu.Tex(2, f.Gpu.Linear, src), Gpu.Tex(3, f.Gpu.Nearest, depth)));
        bool late = Has("late");
        Effect.EffectCallbackType = late ? CompositorEffect.EffectCallbackTypeEnum.PostTransparent : CompositorEffect.EffectCallbackTypeEnum.PreTransparent;
        Effect.Render = (data, b) =>
        {
            Rid r = fx.Render(data, b);
            fx.WriteBack(b, r, !late);
            if (rdDraw)
            {
                DrawInEffect(data, b, !late);
            }
        };
        var last = new SpikeEffect { EffectCallbackType = CompositorEffect.EffectCallbackTypeEnum.PostTransparent };
        last.Render = (_, b) =>
        {
            if (Frame == 9 || Frame >= Frames)
            {
                (Rid color, Rid depth) = (b.GetColorTexture(false), b.GetDepthTexture(false));
                result = fx.Gpu.ReadFrame(color, depth, b.GetInternalSize());
                if (Frame == 9)
                {
                    early = result;
                }
            }
        };
        Compositor c = Cam.Compositor ?? new Compositor();
        c.CompositorEffects = [Effect, last];
        Cam.Compositor = c;
    }

    private Dump? early;

    private MeshInstance3D Body(Vector3 pos, float r, Vector3 col, float far)
    {
        ShaderMaterial m = Mat(Creature);
        m.SetShaderParameter("uCol", col);
        m.SetShaderParameter("uFar", far);
        m.SetShaderParameter("uAtmoL", texL);
        m.SetShaderParameter("uAtmoT", texT);
        hazy.Add(m);
        return Add(new SphereMesh { Radius = r, Height = 2 * r }, m, pos);
    }

    protected override void Step(double delta)
    {
        // The low-resolution textures are recreated with the render buffers, so hand over the current ones.
        if (fx.SkyL.IsValid && texL.TextureRdRid != fx.SkyL)
        {
            texL.TextureRdRid = fx.SkyL;
            texT.TextureRdRid = fx.SkyT;
        }

        ringEarly.Visible = Frame <= 9;
        ringLate.Visible = Frame > 9;
    }

    /// <summary>Option "in the effect": own pipeline, own vertex data, scene depth as attachment.</summary>
    private void DrawInEffect(RenderData data, RenderSceneBuffersRD b, bool beforeTransparent)
    {
        bool ms = b.GetMsaa3D() != RenderingServer.ViewportMsaa.Disabled && beforeTransparent;
        Rid fb = FramebufferCacheRD.GetCacheMultipass([b.GetColorTexture(ms), b.GetDepthTexture(ms)], [], 1);
        if (!quadPipeline.IsValid)
        {
            RDShaderSpirV spirv = Rd.ShaderCompileSpirVFromSource(new RDShaderSource
            {
                SourceVertex = """
                    #version 450
                    layout(push_constant) uniform P { mat4 vp; vec4 pos; } p; layout(location = 0) out vec2 q;
                    void main() { q = vec2(gl_VertexIndex & 1, gl_VertexIndex >> 1) * 2. - 1.; gl_Position = p.vp * vec4(p.pos.xyz + vec3(q, 0.) * p.pos.w, 1.); }
                    """,
                SourceFragment = """
                    #version 450
                    layout(location = 0) in vec2 q; layout(location = 0) out vec4 o;
                    void main() { if (dot(q, q) > 1.) discard; o = vec4(vec3(3., .3, .2) * .6, .6); }
                    """,
            });
            quadShader = Rd.ShaderCreateFromSpirV(spirv);
            var blend = new RDPipelineColorBlendStateAttachment
            {
                EnableBlend = true,
                SrcColorBlendFactor = RenderingDevice.BlendFactor.One,
                DstColorBlendFactor = RenderingDevice.BlendFactor.OneMinusSrcAlpha,
                SrcAlphaBlendFactor = RenderingDevice.BlendFactor.One,
                DstAlphaBlendFactor = RenderingDevice.BlendFactor.OneMinusSrcAlpha,
            };
            quadPipeline = Rd.RenderPipelineCreate(quadShader, Rd.FramebufferGetFormat(fb), RenderingDevice.InvalidFormatId, RenderingDevice.RenderPrimitive.TriangleStrips,
                new RDPipelineRasterizationState(), new RDPipelineMultisampleState { SampleCount = ms ? b.GetTextureSamples() : RenderingDevice.TextureSamples.Samples1 },
                new RDPipelineDepthStencilState { EnableDepthTest = true, DepthCompareOperator = RenderingDevice.CompareOperator.GreaterOrEqual },
                new RDPipelineColorBlendState { Attachments = [blend] });
        }

        Vector2I size = b.GetInternalSize();
        float f = 1 / MathF.Tan(Mathf.DegToRad(Cam.Fov) / 2);
        var proj = new Projection(new Vector4(f * size.Y / size.X, 0, 0, 0), new Vector4(0, -f, 0, 0), new Vector4(0, 0, 0, -1), new Vector4(0, 0, 0.05f, 0));
        Projection vp = proj * new Projection(data.GetRenderSceneData().GetCamTransform().Inverse());
        byte[] push = Gpu.Bytes(vp.X.X, vp.X.Y, vp.X.Z, vp.X.W, vp.Y.X, vp.Y.Y, vp.Y.Z, vp.Y.W, vp.Z.X, vp.Z.Y, vp.Z.Z, vp.Z.W, vp.W.X, vp.W.Y, vp.W.Z, vp.W.W, 0, 40, -290, 18);
        long list = Rd.DrawListBegin(fb);
        Rd.DrawListBindRenderPipeline(list, quadPipeline);
        Rd.DrawListSetPushConstant(list, push, (uint)push.Length);
        Rd.DrawListDraw(list, false, 1, 4);
        Rd.DrawListEnd();
    }

    private Vector4 Px(Dump d, Vector3 world)
    {
        Vector2 s = Cam.UnprojectPosition(world);
        return d.At((int)s.X, (int)s.Y);
    }

    protected override void Finish()
    {
        Shot();
        Dump d = result!;
        Vector4 inside = Px(d, new Vector3(0, 40, -290));
        Check("creature inside the cloud visible", inside.X > inside.Y * 1.25f, $"rgb {inside.X:0.00} {inside.Y:0.00} {inside.Z:0.00}");
        if (rdDraw)
        {
            return;
        }

        Vector4 open = Px(d, new Vector3(-21, 25, -150));
        Vector4 hidden = Px(d, new Vector3(-22, 17, -100));
        Vector4 pillar = Px(d, new Vector3(-22, -10, -100));
        Check("creature before the cloud visible", open.Y > open.X * 1.5f, $"rgb {open.X:0.00} {open.Y:0.00} {open.Z:0.00}");
        Check("hidden by the nearer pillar", MathF.Abs(hidden.Y - pillar.Y) < 0.05f * pillar.Y + 0.01f, $"rgb {hidden.X:0.000} {hidden.Y:0.000} {hidden.Z:0.000}, pillar elsewhere {pillar.X:0.000} {pillar.Y:0.000} {pillar.Z:0.000}");
        var ring = new Vector3(6e8f, 3e8f, -1e9f);
        Vector4 a = Px(early!, ring);
        Vector4 l = Px(d, ring);
        Vector3 diff = new((l.X - a.X) / a.X, (l.Y - a.Y) / a.Y, (l.Z - a.Z) / a.Z);
        Check("ring beyond the haze", Has("late") || diff.Abs().Length() < 0.01f, $"drawn before {a.X:0.000} {a.Y:0.000} {a.Z:0.000}, after with L and T {l.X:0.000} {l.Y:0.000} {l.Z:0.000}");
    }
}
