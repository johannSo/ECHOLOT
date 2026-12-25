using Godot;

namespace Echolot.Game.Spikes;

/// <summary>S3: atmosphere and COMPOSE as compute stages with resolved colour, depth and coverage at MSAA off, 2x and 4x.</summary>
public partial class S3 : Spike
{
    private readonly AtmoFx fx = new();
    private Dump? before;
    private Dump? after;
    private Dump? godotDepth;
    private Dump? reference;
    private bool take;

    protected override void Build()
    {
        Frames = 12;
        fx.Naive = Has("naive");
        fx.GodotResolve = Has("godotresolve");
        fx.Steps = Int("steps", 16);
        bool orbit = Has("orbit");
        SpikeGlobals.Set("uSunColor", fx.SunE * 0.8f);
        AddChild(MakeSun());
        ShaderMaterial ground = Mat(Shaders.Lambert);
        ground.SetShaderParameter("uAlb", new Vector3(0.28f, 0.25f, 0.2f));
        if (orbit)
        {
            fx.CamFromCentre = new Vector3(0, AtmoFx.Rg + 4e5f, 0);
            Cam.RotationDegrees = new Vector3(-20, 0, 0);
            Add(new SphereMesh { Radius = AtmoFx.Rg, Height = 2 * AtmoFx.Rg, RadialSegments = 512, Rings = 256 }, ground, -fx.CamFromCentre);
        }
        else
        {
            Add(GroundMesh(50), ground, Vector3.Zero);
            var rng = new Random(5);
            for (int i = 0; i < 40; i++)
            {
                float dist = 3000 + 17000 * rng.NextSingle();
                float a = (rng.NextSingle() - 0.5f) * 2.2f;
                float h = 0.03f * dist * (0.5f + rng.NextSingle());
                var pos = new Vector3(dist * MathF.Sin(a), -50 - dist * dist / 2 / AtmoFx.Rg + h * 0.4f, -dist * MathF.Cos(a));
                Add(new CylinderMesh { TopRadius = 0, BottomRadius = h * 1.6f, Height = h * 1.1f, RadialSegments = 24 }, ground, pos);
            }

            // Thin things in front of the sky: masts and a ball.
            for (int i = 0; i < (Has("nomasts") ? 0 : 6); i++)
            {
                Add(new CylinderMesh { TopRadius = 0.01f + 0.01f * i, BottomRadius = 0.01f + 0.01f * i, Height = 30 }, ground, new Vector3(-9 + 2.1f * i, 3, -14), new Vector3(0, 0, 4 * i));
            }

            if (!Has("nomasts"))
            {
                Add(new SphereMesh { Radius = 1, Height = 2 }, ground, new Vector3(6, 3, -14));
            }
        }

        Effect.EffectCallbackType = Has("pre") ? CompositorEffect.EffectCallbackTypeEnum.PreTransparent : CompositorEffect.EffectCallbackTypeEnum.PostTransparent;
        Effect.AccessResolvedDepth = true; // only for the comparison with Godot's average
        Effect.AccessResolvedColor = Has("godotresolve");
        Effect.Render = (data, b) =>
        {
            Rid result = fx.Render(data, b);
            if (take)
            {
                take = false;
                Vector2I size = b.GetInternalSize();
                (Rid color, Rid own) = fx.Gpu.Resolved(b);
                before = fx.Gpu.ReadFrame(color, own, size);
                godotDepth = fx.Gpu.ReadFrame(b.GetColorTexture(false), b.GetDepthTexture(false), size);
                after = fx.Gpu.ReadFrame(result, own, size);

                // Reference: scattering at full resolution, so nothing has to be interpolated.
                var full = new AtmoFx { CamFromCentre = fx.CamFromCentre, Steps = fx.Steps, SkyDiv = 1, Naive = true };
                reference = fx.Gpu.ReadFrame(full.Render(data, b), own, size);
                result = fx.Render(data, b);
            }

            fx.WriteBack(b, result, Has("pre"));
        };
    }

    private DirectionalLight3D MakeSun()
    {
        var sun = new DirectionalLight3D { ShadowEnabled = true, DirectionalShadowMaxDistance = 1400 };
        sun.LookAtFromPosition(Vector3.Zero, -fx.ToSun, Vector3.Up);
        return sun;
    }

    /// <summary>Round ground around the camera, curved like the Earth, rings growing with distance.</summary>
    private static ArrayMesh GroundMesh(float height)
    {
        const int seg = 256;
        const int rings = 160;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        for (int i = 0; i <= rings; i++)
        {
            float r = MathF.Pow(1.075f, i) - 1;
            for (int k = 0; k <= seg; k++)
            {
                float a = MathF.Tau * k / seg;
                st.SetNormal(new Vector3(r * MathF.Sin(a) / AtmoFx.Rg, 1, r * MathF.Cos(a) / AtmoFx.Rg).Normalized());
                st.AddVertex(new Vector3(r * MathF.Sin(a), -height - r * r / 2 / AtmoFx.Rg, r * MathF.Cos(a)));
            }
        }

        for (int i = 0; i < rings; i++)
        {
            for (int k = 0; k < seg; k++)
            {
                int p = i * (seg + 1) + k;
                foreach (int q in new[] { p, p + 1, p + seg + 1, p + 1, p + seg + 2, p + seg + 1 })
                {
                    st.AddIndex(q);
                }
            }
        }

        return st.Commit();
    }

    protected override void Step(double delta) => take = Frame == Frames;

    protected override void Finish()
    {
        Shot();
        Dump b = before!;
        Dump a = after!;
        int[] cover = new int[6];
        int covered = 0;
        int depthMiss = 0;
        int averaged = 0;
        for (int i = 0; i < b.W * b.H; i++)
        {
            float alpha = b.Rgba[i * 4 + 3];
            if (alpha is > 0.001f and < 0.999f)
            {
                covered++;
                cover[(int)MathF.Round(alpha * 4)]++;
                if (b.Depth[i] <= 0)
                {
                    depthMiss++;
                }

                if (MathF.Abs(godotDepth!.Depth[i] - b.Depth[i]) > 0.02f * MathF.Max(godotDepth.Depth[i], b.Depth[i]))
                {
                    averaged++;
                }
            }
        }

        Say($"partly covered pixels {covered} (1/4 {cover[1]}, 2/4 {cover[2]}, 3/4 {cover[3]}), sample 0 sees sky in {depthMiss}, Godot's averaged depth is off by over 2 % in {averaged}");

        int edges = 0;
        int dark = 0;
        int bright = 0;
        float worst = 1;
        for (int x = 4; x < a.W - 4; x++)
        {
            for (int y = 5; y < a.H - 5; y++)
            {
                if (a.DepthAt(x, y) > 0 || a.DepthAt(x, y + 1) <= 0 || a.DepthAt(x, y + 4) <= 0 || a.DepthAt(x, y - 4) > 0)
                {
                    continue;
                }

                float sky = Lum(a.At(x, y - 4));
                float ground = Lum(a.At(x, y + 4));
                float lo = float.MaxValue;
                float hi = 0;
                for (int k = -1; k <= 2; k++)
                {
                    float l = Lum(a.At(x, y + k));
                    lo = MathF.Min(lo, l);
                    hi = MathF.Max(hi, l);
                }

                edges++;
                float ratio = lo / MathF.Min(sky, ground);
                worst = MathF.Min(worst, ratio);
                dark += ratio < 0.85f ? 1 : 0;
                if (ratio < 0.85f && lo > 0.85f * RefLow(x, y))
                {
                    dark--; // just as dark at full resolution: an unlit slope, not a seam
                }

                bright += hi > 1.15f * MathF.Max(sky, ground) ? 1 : 0;
            }
        }

        // Outline pixels against the reference: only meaningful without MSAA, where every pixel has one depth.
        double error = 0;
        float most = 0;
        int outline = 0;
        for (int y = 1; y < a.H - 1; y++)
        {
            for (int x = 1; x < a.W - 1; x++)
            {
                bool sky = a.DepthAt(x, y) <= 0;
                if (sky == a.DepthAt(x - 1, y) <= 0 && sky == a.DepthAt(x + 1, y) <= 0 && sky == a.DepthAt(x, y - 1) <= 0 && sky == a.DepthAt(x, y + 1) <= 0)
                {
                    continue;
                }

                // Relative to the brightest neighbour: that is what the eye compares an outline with.
                float around = 1e-6f;
                for (int k = 0; k < 9; k++)
                {
                    around = MathF.Max(around, Lum(reference!.At(x + (k % 3) - 1, y + (k / 3) - 1)));
                }

                float e = MathF.Abs(Lum(a.At(x, y)) - Lum(reference!.At(x, y))) / around;
                outline++;
                error += e;
                most = MathF.Max(most, e);
            }
        }

        Say($"outline against full resolution: mean difference {error / outline * 100:0.0} % over {outline} pixels, largest {most * 100:0} %");
        int bad = 0;
        foreach (float v in a.Rgba)
        {
            bad += float.IsFinite(v) ? 0 : 1;
        }

        Check("no dark seam", dark <= edges / 200 && edges > 200, $"{dark} of {edges} outline pixels darker than 85 % of both sides (darkest {worst:0.00}), {bright} brighter than 115 %");
        Check("finite", bad == 0, $"{bad} NaN or infinite values");
        Vector4 up = a.At(a.W / 2, 30);
        Say($"sky near the top {up.X:0.0000} {up.Y:0.0000} {up.Z:0.0000}");
    }

    private float RefLow(int x, int y)
    {
        float lo = float.MaxValue;
        for (int k = -1; k <= 2; k++)
        {
            lo = MathF.Min(lo, Lum(reference!.At(x, y + k)));
        }

        return lo;
    }

    private static float Lum(Vector4 c) => 0.2126f * c.X + 0.7152f * c.Y + 0.0722f * c.Z;
}
