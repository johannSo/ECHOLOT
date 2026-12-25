using Godot;

namespace Echolot.Game.Spikes;

/// <summary>
/// Question a and b: terrain tiles after the plan. All heights and normals lie in two texture arrays with 1536 layers, the per-tile
/// vectors in a small data texture. One MultiMesh per mesh step draws them; a second, shadow-only one carries the tiles outside the view.
/// </summary>
public sealed class TileField
{
    public const int Layers = 1536;
    private const int Pn = 35;
    private const int Nn = 65;
    private const int DataW = 5;
    private const int DataH = 4096;
    private const RenderingDevice.TextureUsageBits Usage = RenderingDevice.TextureUsageBits.SamplingBit | RenderingDevice.TextureUsageBits.CanUpdateBit | RenderingDevice.TextureUsageBits.CanCopyFromBit;

    public readonly Node3D Root = new();
    public readonly List<MultiMeshInstance3D> Main = [];
    public readonly List<MultiMeshInstance3D> Casters = [];
    public Rid Pos;
    public Rid Nrm;
    private Rid data;
    private readonly float[] table = new float[DataW * DataH * 4];
    private readonly byte[] tableBytes = new byte[DataW * DataH * 16];
    private readonly List<(Vector3 Centre, float Size, int Layer, int Step)> tiles = [];

    public int Triangles { get; private set; }

    public int TileCount => tiles.Count;

    private static RenderingDevice Rd => RenderingServer.GetRenderingDevice();

    private const string Code = """
        shader_type spatial;
        render_mode ambient_light_disabled, fog_disabled, specular_disabled, skip_vertex_transform, cull_back;
        uniform sampler2DArray uPos : filter_nearest, repeat_disable;
        uniform sampler2DArray uNrm : filter_linear, repeat_disable;
        uniform sampler2D uData : filter_nearest, repeat_disable;
        uniform int uBase = 0;
        global uniform vec3 uSunColor;
        varying vec2 g; varying flat int lay; varying vec3 rel;
        void vertex() {
            int row = uBase + INSTANCE_ID;
            vec4 off = texelFetch(uData, ivec2(0, row), 0); // centre relative to the camera, layer
            vec4 par = texelFetch(uData, ivec2(1, row), 0);
            lay = int(off.w + .5);
            vec4 P = texelFetch(uPos, ivec3(ivec2(VERTEX.xz + .5), lay), 0);
            rel = off.xyz + P.xyz;
            g = clamp(VERTEX.xz - 1., 0., 32.) + par.x * 0.;
            // Not VERTEX = MODEL_MATRIX …: the instance transforms stay identity and are never uploaded again.
            VERTEX = (VIEW_MATRIX * vec4(rel, 1.)).xyz;
            NORMAL = mat3(VIEW_MATRIX) * vec3(0., 1., 0.);
        }
        void fragment() {
            vec3 n = normalize(textureLod(uNrm, vec3((g * 2. + .5) / 65., float(lay)), 0.).xyz);
            NORMAL = normalize(mat3(VIEW_MATRIX) * n);
            ALBEDO = vec3(0.); SPECULAR = 0.; ROUGHNESS = 1.; EMISSION = vec3(0.);
        }
        void light() {
            if (LIGHT_IS_DIRECTIONAL) SPECULAR_LIGHT += uSunColor * .12 / PI * max(dot(NORMAL, LIGHT), 0.) * ATTENUATION;
        }
        """;

    public static float Height(float x, float z)
    {
        float h = 0;
        float a = 220;
        float f = 1 / 5000f;
        for (int i = 0; i < 9; i++)
        {
            h += a * MathF.Sin(x * f + 1.7f * i + 1.3f * MathF.Sin(z * f * 0.7f)) * MathF.Cos(z * f * 1.1f + 0.6f * i);
            a *= 0.45f;
            f *= 2.3f;
        }

        return h;
    }

    public void Build()
    {
        // Rings of tiles, each ring twice as coarse: the same distribution as a quadtree around the camera.
        for (int level = 0; level < 13; level++)
        {
            float size = 12 * MathF.Pow(2, level);
            const int n = 6;
            for (int j = -n; j < n; j++)
            {
                for (int i = -n; i < n; i++)
                {
                    bool inner = i >= -n / 2 && i < n / 2 && j >= -n / 2 && j < n / 2;
                    if (inner && level > 0)
                    {
                        continue;
                    }

                    tiles.Add((new Vector3((i + 0.5f) * size, 0, (j + 0.5f) * size), size, tiles.Count, level < 2 ? 0 : 1 + (i + j + level & 1)));
                }
            }
        }

        var pos = new Godot.Collections.Array<byte[]>();
        var nrm = new Godot.Collections.Array<byte[]>();
        for (int l = 0; l < Layers; l++)
        {
            pos.Add(l < tiles.Count ? Heights(tiles[l].Centre, tiles[l].Size) : new byte[Pn * Pn * 16]);
            nrm.Add(l < tiles.Count ? Normals(tiles[l].Centre, tiles[l].Size) : new byte[Nn * Nn * 8]);
        }

        Pos = ArrayTexture(Pn, RenderingDevice.DataFormat.R32G32B32A32Sfloat, pos);
        Nrm = ArrayTexture(Nn, RenderingDevice.DataFormat.R16G16B16A16Sfloat, nrm);
        data = Rd.TextureCreate(new RDTextureFormat { Width = DataW, Height = DataH, Format = RenderingDevice.DataFormat.R32G32B32A32Sfloat, UsageBits = Usage }, new RDTextureView());

        var texPos = new Texture2DArrayRD { TextureRdRid = Pos };
        var texNrm = new Texture2DArrayRD { TextureRdRid = Nrm };
        var texData = new Texture2Drd { TextureRdRid = data };
        var shader = new Shader { Code = Code };
        for (int kind = 0; kind < 2; kind++)
        {
            for (int k = 0; k < 3; k++)
            {
                var mat = new ShaderMaterial { Shader = shader };
                mat.SetShaderParameter("uPos", texPos);
                mat.SetShaderParameter("uNrm", texNrm);
                mat.SetShaderParameter("uData", texData);
                mat.SetShaderParameter("uBase", kind * 2048 + k * 640);
                var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = Grid(1 << k), InstanceCount = 640, VisibleInstanceCount = 0 };
                for (int i = 0; i < 640; i++)
                {
                    mm.SetInstanceTransform(i, Transform3D.Identity);
                }

                var node = new MultiMeshInstance3D
                {
                    Multimesh = mm,
                    MaterialOverride = mat,
                    CustomAabb = new Aabb(-Vector3.One * 1e6f, Vector3.One * 2e6f),
                    CastShadow = kind == 0 ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.ShadowsOnly,
                };
                Root.AddChild(node);
                (kind == 0 ? Main : Casters).Add(node);
            }
        }
    }

    private static Rid ArrayTexture(int n, RenderingDevice.DataFormat format, Godot.Collections.Array<byte[]> layers) =>
        Rd.TextureCreate(new RDTextureFormat
        {
            Width = (uint)n,
            Height = (uint)n,
            ArrayLayers = Layers,
            TextureType = RenderingDevice.TextureType.Type2DArray,
            Format = format,
            UsageBits = Usage,
        }, new RDTextureView(), layers);

    public static byte[] Heights(Vector3 c, float size)
    {
        var f = new float[Pn * Pn * 4];
        for (int j = 0; j < Pn; j++)
        {
            for (int i = 0; i < Pn; i++)
            {
                float x = (Math.Clamp(i - 1, 0, 32) / 32f - 0.5f) * size;
                float z = (Math.Clamp(j - 1, 0, 32) / 32f - 0.5f) * size;
                bool skirt = i == 0 || j == 0 || i == Pn - 1 || j == Pn - 1;
                int k = (j * Pn + i) * 4;
                f[k] = x;
                f[k + 1] = Height(c.X + x, c.Z + z) - (skirt ? size * 0.05f : 0);
                f[k + 2] = z;
            }
        }

        var b = new byte[f.Length * 4];
        Buffer.BlockCopy(f, 0, b, 0, b.Length);
        return b;
    }

    public static byte[] Normals(Vector3 c, float size)
    {
        var b = new byte[Nn * Nn * 8];
        float e = size / 64;
        for (int j = 0; j < Nn; j++)
        {
            for (int i = 0; i < Nn; i++)
            {
                float x = c.X + (i / 64f - 0.5f) * size;
                float z = c.Z + (j / 64f - 0.5f) * size;
                float h = Height(x, z);
                Vector3 n = new Vector3(h - Height(x + e, z), e, h - Height(x, z + e)).Normalized();
                int k = (j * Nn + i) * 8;
                BitConverter.TryWriteBytes(b.AsSpan(k), (Half)n.X);
                BitConverter.TryWriteBytes(b.AsSpan(k + 2), (Half)n.Y);
                BitConverter.TryWriteBytes(b.AsSpan(k + 4), (Half)n.Z);
                BitConverter.TryWriteBytes(b.AsSpan(k + 6), (Half)1);
            }
        }

        return b;
    }

    /// <summary>Grid of vertex numbers (0…34); the coarser ones leave out lines but keep the skirt.</summary>
    private static ArrayMesh Grid(int step)
    {
        var lines = new List<int> { 0 };
        for (int i = 1; i <= 33; i += step)
        {
            lines.Add(i);
        }

        lines.Add(34);
        int n = lines.Count;
        var v = new Vector3[n * n];
        for (int j = 0; j < n; j++)
        {
            for (int i = 0; i < n; i++)
            {
                v[j * n + i] = new Vector3(lines[i], 0, lines[j]);
            }
        }

        var ix = new List<int>();
        for (int j = 0; j < n - 1; j++)
        {
            for (int i = 0; i < n - 1; i++)
            {
                int p = j * n + i;
                ix.AddRange([p, p + 1, p + n, p + 1, p + n + 1, p + n]);
            }
        }

        var a = new Godot.Collections.Array();
        a.Resize((int)Mesh.ArrayType.Max);
        a[(int)Mesh.ArrayType.Vertex] = v;
        a[(int)Mesh.ArrayType.Index] = ix.ToArray();
        var m = new ArrayMesh();
        m.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, a);
        return m;
    }

    /// <summary>Chooses the visible tiles and uploads their vectors. Runs every frame.</summary>
    public void Update(Vector3 cam, Vector3 forward, float cosHalf)
    {
        Span<int> n = stackalloc int[6];
        Triangles = 0;
        foreach ((Vector3 centre, float size, int layer, int step) in tiles)
        {
            Vector3 c = centre - cam;
            float dist = c.Length();
            bool visible = dist < size * 1.5f + 50 || c.Dot(forward) > cosHalf * dist - size;
            int list = visible ? step : 3 + step;
            if ((!visible && dist > 3000) || n[list] >= 640)
            {
                continue;
            }

            int row = (visible ? 0 : 2048) + step * 640 + n[list]++;
            int k = row * DataW * 4;
            table[k] = c.X;
            table[k + 1] = c.Y;
            table[k + 2] = c.Z;
            table[k + 3] = layer;
            int lines = (32 >> step) + 3;
            Triangles += visible ? (lines - 1) * (lines - 1) * 2 : 0;
        }

        for (int k = 0; k < 3; k++)
        {
            Main[k].Multimesh.VisibleInstanceCount = n[k];
            Casters[k].Multimesh.VisibleInstanceCount = n[3 + k];
        }

        Buffer.BlockCopy(table, 0, tableBytes, 0, tableBytes.Length);
        Rd.TextureUpdate(data, 0, tableBytes);
    }
}
