using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Noise = Echolot.Core.World.Noise;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities;

/// <summary>
/// Draws a set of boot prints with one call (bootTexture, PV and PF in src/entities/footprints.ts): the fresh ones of the
/// figure and the old ones at places. Rows as described in shaders/footprints.gdshader.
/// </summary>
public sealed class BootPrints : IDisposable
{
    private const int Width = 256, Height = 448;
    private const double SizeX = 0.25, SizeY = 0.44, Low = -0.040, High = 0.014;
    /// <summary>Order among the transparent marks: tracks 5, prints 6, contact shadow 7.</summary>
    private const int Priority = 6;
    private static readonly StringName T = "uT", Look = "uLook", Dist = "uDist";
    /// <summary>Not a GameTask: that one would never finish if the session that began it has gone meanwhile.</summary>
    private static Task<Image>? _picture;
    private static ImageTexture? _relief;

    private readonly MultiMesh _multi;
    private readonly ShaderMaterial _material;
    private double _time = -1;

    public RingTexture Rows { get; }
    public MultiMeshInstance3D Node { get; }

    /// <summary>The relief of the sole; made once, on a thread.</summary>
    public static async GameTask<ImageTexture> Relief()
    {
        var picture = await GameTask.From(_picture ??= Task.Run(ReliefPicture));
        return _relief ??= ImageTexture.CreateFromImage(picture);
    }

    public BootPrints(string name, int capacity, ImageTexture relief)
    {
        Rows = new RingTexture(capacity);
        _material = new ShaderMaterial { Shader = ModelMaterials.Shader("footprints"), RenderPriority = Priority };
        _material.SetShaderParameter("uTex", relief);
        _material.SetShaderParameter("uRing", Rows.Texture);
        _multi = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = Quad(), InstanceCount = capacity, VisibleInstanceCount = 0 };
        // The transforms are never looked at, but have to be valid.
        var transforms = new float[capacity * 12];
        for (var i = 0; i < capacity; i++) transforms[i * 12] = transforms[i * 12 + 5] = transforms[i * 12 + 10] = 1;
        _multi.Buffer = transforms;
        Node = new MultiMeshInstance3D
        {
            Name = name, Multimesh = _multi, MaterialOverride = _material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            GIMode = GeometryInstance3D.GIModeEnum.Disabled,
        };
    }

    private static ArrayMesh Quad()
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = new Vector3[] { new(-0.5f, -0.5f, 0), new(0.5f, -0.5f, 0), new(0.5f, 0.5f, 0), new(-0.5f, 0.5f, 0) };
        arrays[(int)Mesh.ArrayType.Index] = new[] { 0, 1, 2, 0, 2, 3 };
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    /// <summary>How the ground of this body scatters light, and the colour of churned ground.</summary>
    public void SetGround(SurfaceLook look, in DVec3 churned)
    {
        _material.SetShaderParameter(Look, new Vector2((float)look.Lunar, (float)look.Sss));
        _material.SetShaderParameter(Dist, churned.ToGodot());
    }

    /// <summary>Number of prints, and the ball around them for leaving them out of the picture.</summary>
    public void SetCount(int count, float radius)
    {
        _multi.VisibleInstanceCount = count;
        Node.CustomAabb = new Aabb(-Vector3.One * radius, Vector3.One * radius * 2);
    }

    /// <summary>Fresh prints fade in; only while that happens the material hears of the time.</summary>
    public void SetTime(double seconds)
    {
        if (seconds == _time) return;
        _time = seconds;
        RenderingServer.MaterialSetParam(_material.GetRid(), T, (float)seconds);
    }

    public void Dispose()
    {
        if (GodotObject.IsInstanceValid(Node)) Node.Free();
        _multi.Dispose();
        _material.Dispose();
        Rows.Dispose();
    }

    /// <summary>Relief of an overshoe (measured on AS11-40-5877): rim, nine ribs across, raised edge. rg = normal, b = height, a = coverage.</summary>
    private static Image ReliefPicture()
    {
        const double px = SizeX / Width, py = SizeY / Height, length = 0.166, round = 0.062;
        var heights = new double[Width * Height];
        var cover = new double[Width * Height];
        for (var j = 0; j < Height; j++)
        {
            for (var i = 0; i < Width; i++)
            {
                double x0 = (i + 0.5) * px - SizeX / 2, y = (j + 0.5) * py - SizeY / 2, x = x0 - 0.007 * MathX.Smoothstep(-0.02, 0.16, y);
                var half = 0.0655 + 0.0085 * MathX.Smoothstep(-0.02, 0.09, y) - 0.004 * MathX.Smoothstep(-0.05, 0, y) * (1 - MathX.Smoothstep(0, 0.06, y));
                // Distance to the outline, negative inside, with rounded ends
                var end = Math.Abs(y) - (length - round);
                var d = end > 0 ? MathX.Hypot(Math.Max(0, Math.Abs(x) - (half - round)), end) - round : Math.Abs(x) - half;
                double n1 = Noise.Sample(x0 * 95, y * 95, 1.3, 5), n2 = Noise.Sample(x0 * 260, y * 260, 4.1, 6), n3 = Noise.Sample(x0 * 32, y * 32, 7.7, 9);
                d += 0.0013 * n1 + 0.0007 * n2 + 0.0018 * n3;
                double z;
                if (d < 0)
                {
                    double tilt = -0.0035 * Math.Cos(y / length * 3), inner = MathX.Smoothstep(-0.0105, -0.0135, d), p = (y + length) / 0.0345, f = p - Math.Floor(p);
                    var rib = MathX.Smoothstep(0, 0.07, f) - MathX.Smoothstep(0.70, 0.76, f);
                    z = -0.026 + tilt - inner * (1 - rib) * 0.0085 + 0.0006 * n2 + 0.0012 * n3 * inner + 0.0265 * MathX.Smoothstep(-0.0052, 0, d);
                    if (n3 > 0.38 && y > 0.09) z += 0.006 * (n3 - 0.38);
                }
                else
                {
                    var crumb = Math.Max(0, n1 * 0.6 + n2 * 0.5 + 0.25);
                    z = 0.0085 * Math.Exp(-d / 0.011) * (0.3 + 1.5 * crumb) + 0.0040 * crumb * Math.Exp(-d / 0.022);
                }
                heights[j * Width + i] = z;
                var edge = i < 3 || j < 3 || i > Width - 4 || j > Height - 4;
                cover[j * Width + i] = edge ? 0 : d < 0 ? 1 : Math.Exp(-Math.Max(0, d - 0.004) / 0.012) * MathX.Smoothstep(0.045, 0.02, d);
            }
        }
        double At(int i, int j) => heights[Math.Clamp(j, 0, Height - 1) * Width + Math.Clamp(i, 0, Width - 1)];
        var pixels = new byte[Width * Height * 4];
        for (var j = 0; j < Height; j++)
        {
            for (var i = 0; i < Width; i++)
            {
                double sx = (At(i + 1, j) - At(i - 1, j)) / (2 * px), sy = (At(i, j + 1) - At(i, j - 1)) / (2 * py), l = MathX.Hypot(sx, sy, 1);
                var k = (j * Width + i) * 4;
                pixels[k] = (byte)(127.5 - 127.5 * sx / l);
                pixels[k + 1] = (byte)(127.5 - 127.5 * sy / l);
                pixels[k + 2] = (byte)(MathX.Saturate((heights[j * Width + i] - Low) / (High - Low)) * 255);
                pixels[k + 3] = (byte)(cover[j * Width + i] * 255);
            }
        }
        var image = Image.CreateFromData(Width, Height, false, Image.Format.Rgba8, pixels);
        image.GenerateMipmaps();
        return image;
    }
}
