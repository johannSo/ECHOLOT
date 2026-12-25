using System.Diagnostics;
using Godot;

namespace Echolot.Game.Spikes;

/// <summary>S2: our own sun light in light() with Godot's shadow, the same level for standard materials, and global uniforms.</summary>
public partial class S2 : Spike
{
    private static readonly float[] Distances = [4f, 30f, 200f, 900f];
    private readonly Vector3 toSun = new Vector3(0.3f, 0.5f, 1).Normalized();
    private readonly Vector3 sunE = new(10, 9.85f, 9.55f);
    private readonly List<(string Name, Vector3 Pos, Vector3 Expected, float Tolerance)> probes = [];
    private static readonly StringName PlanetName = "uPlanet";
    private static readonly StringName MatName = "uTestMat";
    private static readonly StringName TimeName = "uTime";
    private static readonly StringName SunName = "uSunDir";
    private DirectionalLight3D sun = null!;
    private MeshInstance3D globals = null!;
    private double setUs;
    private int setFrames;

    protected override void Build()
    {
        Frames = 60;
        sun = new DirectionalLight3D
        {
            ShadowEnabled = true,
            LightAngularDistance = 0,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel4Splits,
            DirectionalShadowMaxDistance = 1400,
            DirectionalShadowSplit1 = 7f / 1400,
            DirectionalShadowSplit2 = 53f / 1400,
            DirectionalShadowSplit3 = 400f / 1400,
            DirectionalShadowBlendSplits = Has("blend"),
        };
        AddChild(sun);
        sun.LookAtFromPosition(Vector3.Zero, -toSun, Vector3.Up);
        Calibrate(sun, sunE);
        SpikeGlobals.Set("uSunColor", sunE);

        ShaderMaterial own = Mat(Shaders.Lambert);
        for (int i = 0; i < Distances.Length; i++)
        {
            float d = Distances[i];
            float x = (i - 1.5f) * 0.44f * d;
            Panel($"own light(), {d} m", own, new Vector3(x, 0.32f * d, -d), toSun, d, 0.002f);
            Panel($"standard, {d} m", White(), new Vector3(x, -0.32f * d, -d), toSun, d, 0.002f);
        }

        // 60 degrees between normal and sun: half the light.
        Vector3 side = toSun.Cross(Vector3.Up).Normalized();
        Vector3 tilted = toSun.Rotated(side, Mathf.DegToRad(60));
        Panel("own light(), 60 deg", own, new Vector3(-0.6f, 0, -3), tilted, 0.7f, 0.004f, 0.5f, 0.07f);
        Panel("standard, 60 deg", White(), new Vector3(0.6f, 0, -3), tilted, 0.7f, 0.004f, 0.5f, 0.07f);

        // Shows what a default standard material would do instead.
        Add(new QuadMesh { Size = Vector2.One * 0.3f }, new StandardMaterial3D { AlbedoColor = Colors.White, Roughness = 1 }, Vector3.Zero)
            .LookAtFromPosition(new Vector3(0, 0, -3), new Vector3(0, 0, -3) - toSun, Vector3.Up);

        // vec4 and mat4 global uniforms, read back as a colour.
        globals = Add(new QuadMesh { Size = Vector2.One * 0.2f }, Mat("""
            shader_type spatial;
            render_mode unshaded, fog_disabled, shadows_disabled;
            global uniform vec4 uPlanet; global uniform mat4 uTestMat;
            void fragment() { ALBEDO = (uTestMat * vec4(uPlanet.xyz, 1.)).xyz * uPlanet.w; }
            """), new Vector3(0, -0.45f, -3));
    }

    private static StandardMaterial3D White() => new()
    {
        AlbedoColor = Colors.White,
        Roughness = 1,
        MetallicSpecular = 0,
        DiffuseMode = BaseMaterial3D.DiffuseModeEnum.Lambert,
    };

    /// <summary>
    /// Gives Godot's sun the irradiance E, so that a white standard material reads E/π.
    /// The engine multiplies by π and converts the colour from sRGB.
    /// </summary>
    public static void Calibrate(DirectionalLight3D light, Vector3 e)
    {
        float max = Mathf.Max(e.X, Mathf.Max(e.Y, e.Z));
        light.LightColor = new Color(e.X / max, e.Y / max, e.Z / max).LinearToSrgb();
        light.LightEnergy = max / Mathf.Pi;
    }

    private void Panel(string name, Material mat, Vector3 pos, Vector3 normal, float d, float tolerance, float cos = 1, float ball = 0.03f)
    {
        MeshInstance3D m = Add(new QuadMesh { Size = Vector2.One * 0.36f * d }, mat, pos);
        m.LookAtFromPosition(pos, pos - normal, Vector3.Up);
        Vector3 right = m.GlobalBasis.X.Normalized();
        Add(new SphereMesh { Radius = ball * d, Height = 2 * ball * d }, White(), pos + toSun * 0.3f * d);
        probes.Add((name + " lit", pos - right * 0.12f * d, sunE / Mathf.Pi * cos, tolerance));
        probes.Add((name + " shadow", pos, Vector3.Zero, 1e-5f));
    }

    protected override void Step(double delta)
    {
        // About 40 global values change per frame in the game.
        var planet = new Vector4(Frame, 2, 3, 0.5f);
        var mat = new Projection(new Vector4(1, 0, 0, 0), new Vector4(0, 2, 0, 0), new Vector4(0, 0, 3, 0), new Vector4(0, 0, Frame, 1));
        long t0 = Stopwatch.GetTimestamp();
        for (int i = 0; i < 10; i++)
        {
            SpikeGlobals.Set(PlanetName, planet);
            SpikeGlobals.Set(MatName, mat);
            SpikeGlobals.Set(TimeName, 0.1f * Frame);
            SpikeGlobals.Set(SunName, toSun);
        }

        if (Frame > 10)
        {
            setUs += Stopwatch.GetElapsedTime(t0).TotalMicroseconds;
            setFrames++;
        }

        if (Frame == Frames)
        {
            Effect.RequestDump();
        }
    }

    protected override void Finish()
    {
        Shot();
        Dump d = Effect.Take()!;
        foreach ((string name, Vector3 pos, Vector3 want, float tolerance) in probes)
        {
            Vector2 s = Cam.UnprojectPosition(pos);
            Vector4 c = d.At((int)s.X, (int)s.Y);
            Vector3 got = new(c.X, c.Y, c.Z);
            float err = want == Vector3.Zero ? got.Length() : ((got - want) / want).Abs().Length();
            Check(name, err <= tolerance, $"{got.X:0.0000} {got.Y:0.0000} {got.Z:0.0000}, expected {want.X:0.0000} {want.Y:0.0000} {want.Z:0.0000}, alpha {c.W:0.###}");
        }

        Vector2 q = Cam.UnprojectPosition(new Vector3(0, 0, -3));
        Say($"info default StandardMaterial3D (Burley, specular 0.5): {d.At((int)q.X, (int)q.Y).X:0.0000} instead of {sunE.X / Mathf.Pi:0.0000}");
        q = Cam.UnprojectPosition(globals.Position);
        Vector4 g = d.At((int)q.X, (int)q.Y);
        Vector3 e = new Vector3(Frame, 4, 9 + Frame) * 0.5f;
        Check("global vec4 and mat4 arrive in the same frame", (new Vector3(g.X, g.Y, g.Z) - e).Length() < 0.05f, $"{g.X} {g.Y} {g.Z}, expected {e}");
        Say($"40 GlobalShaderParameterSet calls: {setUs / setFrames:0.0} us per frame on the CPU");
        PrintSplits();
    }

    /// <summary>Half extents Godot gives each split (bounding ball of the view slice), for comparison with 9 / 70 / 900 m.</summary>
    private void PrintSplits()
    {
        Vector2 size = GetViewport().GetVisibleRect().Size;
        float ty = MathF.Tan(Mathf.DegToRad(Cam.Fov) / 2);
        float tx = ty * size.X / size.Y;
        float[] split = [0.05f, 7, 53, 400, 1400];
        for (int i = 0; i < 4; i++)
        {
            float a = split[i];
            float b = split[i + 1];
            float mid = (a + b) / 2;
            float r = MathF.Sqrt(b * b * (tx * tx + ty * ty) + (b - mid) * (b - mid));
            Say($"split {i + 1}: {a:0.##} to {b} m, half extent {r:0.0} m, texel {r * 2 / 2048 * 100:0.0} cm at 2048");
        }
    }
}
