using Godot;

namespace Echolot.Game.Spikes;

/// <summary>S1: one camera from 5 cm to 1e13 m. Depth order at 1 m, 10 km and 1e9 m, spotlights, sun shadows, culling.</summary>
public partial class S1 : Spike
{
    private const float Gap = 1e-5f;
    private readonly float[] distances = [1f, 1e4f, 1e9f];
    private Dump? dump;

    protected override void Build()
    {
        if (Has("plain"))
        {
            Cam.Far = Num("far", 1e13f);
        }

        Frames = Int("frames", 30);

        // Two parallel squares per distance, the green one in front by Gap * distance. Red pixels would be a depth error.
        for (int i = 0; i < distances.Length; i++)
        {
            float d = distances[i];
            float gap = Num("gap", Gap);
            Vector3 dir = new Vector3(-0.55f + i * 0.55f, 0.32f, -1).Normalized();
            var quad = new QuadMesh { Size = new Vector2(0.3f, 0.3f) * d };
            AddQuad(new QuadMesh { Size = new Vector2(0.29f, 0.29f) * d }, Colour(new Color(1, 0, 0)), dir * d * (1 + gap));
            AddQuad(quad, Colour(new Color(0, 1, 0)), dir * d);
        }

        // Ground with a box, sun shadow and two spotlights.
        Material white = new StandardMaterial3D { AlbedoColor = Colors.White, Roughness = 1, MetallicSpecular = 0 };
        if (Has("ownlamps"))
        {
            SpikeGlobals.Set("uSunColor", Vector3.One * 0.3f * Mathf.Pi);
            ShaderMaterial own = Mat(Shaders.Lambert);
            SetLamp(own, 0, new Vector3(-2.5f, 0.5f, -3), new Vector3(1, 0.1f, 0.01f));
            SetLamp(own, 1, new Vector3(2.5f, 0.5f, -3), new Vector3(0.02f, 0.17f, 1));
            white = own;
        }

        Add(new PlaneMesh { Size = new Vector2(400, 400) }, white, new Vector3(0, -1.6f, 0));
        Add(new BoxMesh { Size = new Vector3(1, 1, 1) }, white, new Vector3(0, -1.1f, -5));
        Add(new BoxMesh { Size = new Vector3(4, 12, 4) }, white, new Vector3(25, 4, -80));
        var sun = new DirectionalLight3D
        {
            ShadowEnabled = true,
            LightEnergy = 0.3f,
            DirectionalShadowMaxDistance = 1400,
            DirectionalShadowSplit1 = 7f / 1400,
            DirectionalShadowSplit2 = 53f / 1400,
            DirectionalShadowSplit3 = 400f / 1400,
            RotationDegrees = new Vector3(-35, 60, 0),
        };
        AddChild(sun);
        if (!Has("ownlamps"))
        {
            AddSpot(new Vector3(-2.5f, 0.5f, -3), new Color(1, 0.35f, 0.1f));
            AddSpot(new Vector3(2.5f, 0.5f, -3), new Color(0.15f, 0.45f, 1));
        }

        // Must be culled: behind the camera, and beside the view.
        for (int i = 0; i < 20; i++)
        {
            Add(new BoxMesh(), white, new Vector3(i, 0, 50));
            Add(new BoxMesh(), white, new Vector3(1000, i * 2, -50));
        }
    }

    private Material Colour(Color c)
    {
        if (!Has("pos"))
        {
            return Flat(c);
        }

        ShaderMaterial m = Mat(Shaders.FlatPosition);
        m.SetShaderParameter("uCol", new Vector3(c.R, c.G, c.B));
        return m;
    }

    private static void SetLamp(ShaderMaterial m, int i, Vector3 pos, Vector3 col)
    {
        m.SetShaderParameter("uLampPos" + i, pos);
        m.SetShaderParameter("uLampDir" + i, (new Vector3(pos.X * 0.35f, -1.6f, -6) - pos).Normalized());
        m.SetShaderParameter("uLampCol" + i, col * 60);
    }

    private void AddQuad(Mesh mesh, Material mat, Vector3 pos)
    {
        MeshInstance3D m = Add(mesh, mat, pos);
        m.LookAtFromPosition(pos, pos * 2, Vector3.Up);
        m.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        if (Has("pos"))
        {
            // Beyond the engine's finite far plane the object must not be culled.
            RenderingServer.InstanceSetIgnoreCulling(m.GetInstance(), true);
        }
    }

    private void AddSpot(Vector3 pos, Color c)
    {
        var s = new SpotLight3D { LightColor = c, LightEnergy = 6, SpotRange = 30, SpotAngle = 28, Position = pos };
        AddChild(s);
        s.LookAtFromPosition(pos, new Vector3(pos.X * 0.35f, -1.6f, -6), Vector3.Up);
    }

    private readonly int[] redAt = new int[3];
    private int worstRed;
    private int greenMin = int.MaxValue;

    protected override void Step(double delta)
    {
        // A turning camera shows flicker that a still one hides.
        Cam.Rotation = new Vector3(0.0007f * Frame, 0.0011f * Frame, 0);
        if (Frame > 3)
        {
            Count(Effect.Take());
            Effect.RequestDump();
        }
    }

    private void Count(Dump? d)
    {
        if (d == null)
        {
            return;
        }

        dump = d;
        int red = 0;
        int green = 0;
        for (int i = 0; i < d.W * d.H; i++)
        {
            float r = d.Rgba[i * 4];
            float g = d.Rgba[i * 4 + 1];
            if (r > 0.9f && g < 0.01f && d.Rgba[i * 4 + 2] < 0.01f)
            {
                red++;
                redAt[Math.Clamp((i % d.W) * 3 / d.W, 0, 2)]++;
            }
            else if (g > 0.9f && r < 0.01f)
            {
                green++;
            }
        }

        worstRed = Math.Max(worstRed, red);
        greenMin = Math.Min(greenMin, green);
    }

    protected override void Finish()
    {
        Shot();
        Dump d = dump!;
        Say($"far={Cam.Far:0.###e0} camera projection z row: {Cam.GetCameraProjection().Z} / {Cam.GetCameraProjection().W}");
        Check("depth order", worstRed == 0 && greenMin > 3000, $"worst frame has {worstRed} red pixels, at least {greenMin} green ones, gap {Num("gap", Gap):0.#e0} of the distance; red over all frames at 1 m {redAt[0]}, 10 km {redAt[1]}, 1e9 m {redAt[2]}");
        for (int i = 0; i < distances.Length; i++)
        {
            Vector3 dir = new Vector3(-0.55f + i * 0.55f, 0.32f, -1).Normalized();
            Vector3 p = dir * distances[i];
            Vector2 s = Cam.UnprojectPosition(p);
            Vector3 local = Cam.GlobalTransform.Inverse() * p;
            float raw = d.DepthAt((int)s.X, (int)s.Y);
            float back = 0.05f / raw;
            Check($"depth at {distances[i]:0.#e0} m", MathF.Abs(back / -local.Z - 1) < 1e-4f, $"buffer {raw:0.#####e0} -> z {back:0.######e0}, expected {-local.Z:0.######e0}");
        }

        Rid vp = GetViewport().GetViewportRid();
        int objects = RenderingServer.ViewportGetRenderInfo(vp, RenderingServer.ViewportRenderInfoType.Visible, RenderingServer.ViewportRenderInfo.ObjectsInFrame);
        Say($"visible objects {objects} (9 meshes in view, 40 outside)");
        Say($"point behind the camera in frustum: {Cam.IsPositionInFrustum(new Vector3(0, 0, 5))}, in front at 1e12 m: {Cam.IsPositionInFrustum(new Vector3(0, 0, -1e12f))}");
        float sum = 0;
        for (int y = d.H / 2; y < d.H; y++)
        {
            for (int x = 0; x < d.W; x++)
            {
                Vector4 c = d.At(x, y);
                sum += c.X + c.Y + c.Z;
            }
        }

        Say($"mean light on the lower half {sum / (d.W * d.H / 2) / 3:0.00000}");
    }
}
