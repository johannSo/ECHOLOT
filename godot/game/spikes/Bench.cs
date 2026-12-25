using System.Diagnostics;
using Godot;

namespace Echolot.Game.Spikes;

/// <summary>
/// S6: GPU cost per stage. Runs a list of set-ups in one process and prints the medians.
/// Without "--gpu-profile" only our own time marks exist, which is enough for the laptop.
/// </summary>
public partial class Bench : Spike
{
    private sealed record Setup(string Name, Action Apply);

    private const int WarmUp = 40;
    private readonly List<Setup> setups = [];
    private readonly GpuTimes times = new();
    private readonly List<double> cpu = [];
    private readonly AtmoFx atmo = new();
    private PostFx post = null!;
    private TileField tiles = null!;
    private DirectionalLight3D sun = null!;
    private SubViewport second = null!;
    private int index = -1;
    private int count;
    private int collect;
    private bool fxOn;
    private long lastTick;
    private readonly System.Text.StringBuilder report = new();

    protected override void Build()
    {
        Frames = int.MaxValue;
        collect = Int("collect", 200);
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        if (Has("window"))
        {
            // On a real desktop: exactly 1280x720, whatever the monitor has.
            GetWindow().Mode = Window.ModeEnum.Windowed;
            GetWindow().Borderless = true;
            GetWindow().Size = new Vector2I(1280, 720);
        }
        else
        {
            GetWindow().Mode = Window.ModeEnum.Fullscreen;
        }

        post = new PostFx(atmo.Gpu);
        atmo.CamFromCentre = new Vector3(0, AtmoFx.Rg + 300, 0);
        atmo.Stamps = true;
        post.Stamps = true;
        Effect.EffectCallbackType = CompositorEffect.EffectCallbackTypeEnum.PostTransparent;
        Effect.Render = (data, b) =>
        {
            Rid r = atmo.Render(data, b);
            post.Render(b, r, atmo.Depth, b.GetColorTexture(false));
            Rd.CaptureTimestamp("post: end");
        };

        // Marks at the other callbacks give the stages of the engine even without --gpu-profile.
        var marks = new Godot.Collections.Array<CompositorEffect>();
        foreach (CompositorEffect.EffectCallbackTypeEnum t in new[] { CompositorEffect.EffectCallbackTypeEnum.PreOpaque, CompositorEffect.EffectCallbackTypeEnum.PostOpaque, CompositorEffect.EffectCallbackTypeEnum.PreTransparent, CompositorEffect.EffectCallbackTypeEnum.PostTransparent })
        {
            string name = "mark: " + t;
            bool first = t == CompositorEffect.EffectCallbackTypeEnum.PreOpaque;
            int burn = Int("burn", 0);
            marks.Add(new SpikeEffect
            {
                EffectCallbackType = t,
                Render = (_, _) =>
                {
                    if (first && burn > 0)
                    {
                        Rd.CaptureTimestamp("burn");
                        atmo.Gpu.Burn(burn);
                    }

                    Rd.CaptureTimestamp(name);
                },
            });
        }

        marks.Add(Effect);
        Cam.Compositor = new Compositor { CompositorEffects = marks };
        Cam.RotationDegrees = new Vector3(-6, 0, 0);

        tiles = new TileField();
        tiles.Build();
        AddChild(tiles.Root);
        sun = new DirectionalLight3D
        {
            LightAngularDistance = 0,
            DirectionalShadowMaxDistance = 1400,
            DirectionalShadowSplit1 = 7f / 1400,
            DirectionalShadowSplit2 = 53f / 1400,
            DirectionalShadowSplit3 = 400f / 1400,
        };
        AddChild(sun);
        sun.LookAtFromPosition(Vector3.Zero, -atmo.ToSun, Vector3.Up);
        SpikeGlobals.Set("uSunColor", atmo.SunE);

        // Fallback of S4: a second view of the same world, only for the things after the clouds.
        second = new SubViewport { Size = new Vector2I(1280, 720), TransparentBg = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled };
        AddChild(second);
        second.AddChild(new Camera3D { CullMask = 2, Current = true, Compositor = new Compositor() });

        string only = Str("only", "");
        void Case(string name, int msaa, bool fx, bool land, int splits, Action? extra = null)
        {
            if (only != "" && !only.Split('|').Contains(name.Replace(' ', '_')))
            {
                return;
            }

            setups.Add(new Setup(name, () =>
            {
                GetViewport().Msaa3D = msaa switch { 2 => Viewport.Msaa.Msaa2X, 4 => Viewport.Msaa.Msaa4X, _ => Viewport.Msaa.Disabled };
                fxOn = fx;
                Effect.Enabled = fx;
                tiles.Root.Visible = land;
                sun.Visible = land;
                sun.ShadowEnabled = splits > 0;
                sun.DirectionalShadowMode = splits switch { 1 => DirectionalLight3D.ShadowMode.Orthogonal, 2 => DirectionalLight3D.ShadowMode.Parallel2Splits, _ => DirectionalLight3D.ShadowMode.Parallel4Splits };
                atmo.Steps = 16;
                atmo.SkyDiv = 2;
                RenderingServer.DirectionalShadowAtlasSetSize(Int("atlas", 4096), true);
                Env.BackgroundMode = Godot.Environment.BGMode.Color;
                Env.AmbientLightSource = Godot.Environment.AmbientSource.Disabled;
                second.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
                extra?.Invoke();
            }));
        }

        Case("empty", 0, false, false, 0);
        Case("empty, MSAA 2x", 2, false, false, 0);
        Case("empty, MSAA 4x", 4, false, false, 0);
        Case("empty + post", 0, true, false, 0);
        Case("empty + post, MSAA 2x", 2, true, false, 0);
        Case("empty + post, MSAA 4x", 4, true, false, 0);
        Case("empty + post, low", 0, true, false, 0, () => { atmo.Steps = 8; atmo.SkyDiv = 3; });
        Case("land, no shadow", 0, false, true, 0);
        Case("land, 1 split", 0, false, true, 1);
        Case("land, 2 splits", 0, false, true, 2);
        Case("land, 4 splits", 0, false, true, 4);
        Case("land, 4 splits, 2048 atlas", 0, false, true, 4, () => RenderingServer.DirectionalShadowAtlasSetSize(2048, true));
        Case("land, 4 splits + post, MSAA 2x", 2, true, true, 4);
        Case("land, 4 splits + post, MSAA 4x", 4, true, true, 4);
        Case("empty + second viewport", 0, false, false, 0, () => second.RenderTargetUpdateMode = SubViewport.UpdateMode.Always);
        Case("empty + sky light 256, updated every frame", 0, false, false, 0, () => SkyLight(Sky.ProcessModeEnum.Realtime));
        Case("empty + sky light 64, not updated", 0, false, false, 0, () => SkyLight(Sky.ProcessModeEnum.Quality));
    }

    private void SkyLight(Sky.ProcessModeEnum mode)
    {
        var mat = new ShaderMaterial { Shader = new Shader { Code = $"shader_type sky; void sky() {{ COLOR = vec3(.2, .3, .5) * max(EYEDIR.y, 0.) {(mode == Sky.ProcessModeEnum.Realtime ? "* (1. + .1 * sin(TIME))" : "")}; }}" } };
        Env.Sky = new Sky { SkyMaterial = mat, RadianceSize = mode == Sky.ProcessModeEnum.Realtime ? Sky.RadianceSizeEnum.Size256 : Sky.RadianceSizeEnum.Size64, ProcessMode = mode };
        Env.AmbientLightSource = Godot.Environment.AmbientSource.Sky;
        Env.BackgroundMode = Godot.Environment.BGMode.Color;
    }

    protected override void Step(double delta)
    {
        // The invisible display lets one picture through per 16.7 ms. Extra draws without presenting are not held back.
        for (int i = Int("extra", 0); i > 0; i--)
        {
            One();
            RenderingServer.ForceDraw(false, 0.016);
        }

        One();
    }

    private void One()
    {
        long now = Stopwatch.GetTimestamp();
        if (index >= setups.Count)
        {
            return;
        }

        if (index >= 0 && count > WarmUp)
        {
            times.Collect();
            cpu.Add(Stopwatch.GetElapsedTime(lastTick, now).TotalMilliseconds);
        }

        lastTick = now;
        if (tiles.Root.Visible)
        {
            Vector3 cam = new(3 * MathF.Sin(Frame * 0.01f), TileField.Height(0, 0) + 40, 0);
            tiles.Update(cam, -Cam.GlobalBasis.Z, 0.72f);
        }

        count++;
        if (index < 0 || count > WarmUp + collect)
        {
            if (index >= 0)
            {
                Print(setups[index].Name);
            }

            index++;
            if (index >= setups.Count)
            {
                Frames = 0;
                return;
            }

            setups[index].Apply();
            count = 0;
            times.Clear();
            cpu.Clear();
        }
    }

    private void Print(string name)
    {
        Rid vp = GetViewport().GetViewportRid();
        int draws = RenderingServer.ViewportGetRenderInfo(vp, RenderingServer.ViewportRenderInfoType.Visible, RenderingServer.ViewportRenderInfo.DrawCallsInFrame);
        int tris = RenderingServer.ViewportGetRenderInfo(vp, RenderingServer.ViewportRenderInfoType.Visible, RenderingServer.ViewportRenderInfo.PrimitivesInFrame);
        int sdraws = RenderingServer.ViewportGetRenderInfo(vp, RenderingServer.ViewportRenderInfoType.Shadow, RenderingServer.ViewportRenderInfo.DrawCallsInFrame);
        int stris = RenderingServer.ViewportGetRenderInfo(vp, RenderingServer.ViewportRenderInfoType.Shadow, RenderingServer.ViewportRenderInfo.PrimitivesInFrame);
        cpu.Sort();
        double p95 = cpu[(int)(cpu.Count * 0.95)];
        double mb = RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.VideoMemUsed) / 1e6;
        string head = $"## {name}: {mb:0} MB video memory, GPU {times.Total:0.000} ms, frame {GpuTimes.Median(cpu):0.00} ms (95 % {p95:0.00}), draws {draws}/{tris / 1000} k tris, shadow draws {sdraws}/{stris / 1000} k tris";
        Say(head + "\n" + times.Table(0.001));
        report.AppendLine(head).AppendLine(times.Table(0.001)).AppendLine();
        if (fxOn && index == setups.Count - 1)
        {
            Say($"exposure read back {post.Exposure}, {post.Latency} frames old");
        }

        Shot($"{index:00}");
    }

    protected override void Finish()
    {
        string gpu = RenderingServer.GetVideoAdapterName();
        Vector2I size = GetWindow().Size;
        string text = $"# Bench: {gpu}, {RenderingServer.GetCurrentRenderingMethod()}, {size.X}x{size.Y}, driver {RenderingServer.GetVideoAdapterApiVersion()}\n\n{report}";
        string file = Str("report", "");
        if (file != "")
        {
            System.IO.File.WriteAllText(file, text);
            Say("written to " + file);
        }
    }
}
