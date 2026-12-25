using System.Diagnostics;
using Godot;

namespace Echolot.Game.Spikes;

/// <summary>
/// b: replacing single layers of the 1536-layer arrays every frame. c: reading the exposure without waiting.
/// d: do 8-bit values survive "inverse sRGB in our last stage, then Godot's sRGB encoding"?
/// </summary>
public partial class Extras : Spike
{
    private const int PerFrame = 16;
    private const string Ramp = """
        #version 450
        layout(local_size_x = 8, local_size_y = 8) in;
        layout(set = 0, binding = 0, rgba16f) writeonly uniform image2D oImg;
        vec3 toLinear(vec3 c) { return mix(pow((c + .055) / 1.055, vec3(2.4)), c / 12.92, lessThan(c, vec3(.04045))); }
        void main() {
            ivec2 p = ivec2(gl_GlobalInvocationID.xy); float v = float((p.x / 4) % 256) / 255.;
            vec3 c = p.y < 100 ? vec3(v) : p.y < 200 ? vec3(v, 1. - v, .5) : vec3(1. - v, v * v, sqrt(v));
            imageStore(oImg, p, vec4(toLinear(c), 1.));
        }
        """;

    private readonly Gpu gpu = new();
    private TileField tiles = null!;
    private byte[] heights = [];
    private byte[] normals = [];
    private readonly List<double> quiet = [];
    private readonly List<double> busy = [];
    private readonly List<double> upload = [];
    private readonly List<double> syncRead = [];
    private readonly List<double> asyncRead = [];
    private readonly List<int> latency = [];
    private Rid counter;
    private long last;
    private int asked = -1;
    private int wrong;
    private int layer;

    protected override void Build()
    {
        Frames = 700;
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        tiles = new TileField();
        tiles.Build();
        AddChild(tiles.Root);
        AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-30, 40, 0) });
        var c = new Vector3(5, 0, 7);
        heights = TileField.Heights(c, 100);
        normals = TileField.Normals(c, 100);
        counter = Rd.StorageBufferCreate(16);
        Effect.EffectCallbackType = CompositorEffect.EffectCallbackTypeEnum.PostTransparent;
        Effect.Render = (_, b) =>
        {
            Vector2I size = b.GetInternalSize();
            gpu.Dispatch(Ramp, (size.X + 7) / 8, (size.Y + 7) / 8, null, Gpu.Image(0, b.GetColorTexture(false)));
            Exposure();
        };
    }

    /// <summary>Writes the frame number on the GPU and asks for it, in turns with and without waiting.</summary>
    private void Exposure()
    {
        gpu.Dispatch("""
            #version 450
            layout(local_size_x = 1) in;
            layout(set = 0, binding = 0, std430) buffer B { vec4 v; };
            layout(push_constant, std430) uniform P { vec4 n; };
            void main() { v = n; }
            """, 1, 1, Gpu.Bytes(Frame, 0, 0, 0), Gpu.Buf(0, counter));
        long t = Stopwatch.GetTimestamp();
        if (Frame is > 500 and < 560)
        {
            Rd.BufferGetData(counter);
            syncRead.Add(Stopwatch.GetElapsedTime(t).TotalMilliseconds);
        }
        else if (asked < 0)
        {
            asked = Frame;
            Rd.BufferGetDataAsync(counter, Callable.From<byte[]>(data =>
            {
                latency.Add(Frame - asked);
                wrong += (int)BitConverter.ToSingle(data, 0) == asked ? 0 : 1;
                asked = -1;
            }));
            asyncRead.Add(Stopwatch.GetElapsedTime(t).TotalMilliseconds);
        }
    }

    protected override void Step(double delta)
    {
        for (int i = 0; i < 4; i++)
        {
            One();
            RenderingServer.ForceDraw(false, 0.016);
        }
    }

    private void One()
    {
        long now = Stopwatch.GetTimestamp();
        double ms = Stopwatch.GetElapsedTime(last, now).TotalMilliseconds;
        last = now;
        bool stream = Frame is > 250 and <= 450;
        if (Frame is > 50 and <= 250)
        {
            quiet.Add(ms);
        }
        else if (stream)
        {
            busy.Add(ms);
            long t = Stopwatch.GetTimestamp();
            for (int i = 0; i < PerFrame; i++)
            {
                int l = tiles.TileCount + layer++ % (TileField.Layers - tiles.TileCount);
                Rd.TextureUpdate(tiles.Pos, (uint)l, heights);
                Rd.TextureUpdate(tiles.Nrm, (uint)l, normals);
            }

            upload.Add(Stopwatch.GetElapsedTime(t).TotalMilliseconds);
        }

        tiles.Update(new Vector3(0, 300, 0), Vector3.Forward, 0.7f);
    }

    private static string Spread(List<double> v)
    {
        var s = new List<double>(v);
        s.Sort();
        return $"median {s[s.Count / 2]:0.00}, 99 % {s[(int)(s.Count * 0.99)]:0.00}, longest {s[^1]:0.00} ms";
    }

    protected override void Finish()
    {
        Say($"max array layers {Rd.LimitGet(RenderingDevice.Limit.MaxTextureArrayLayers)}");
        byte[] same = Rd.TextureGetData(tiles.Pos, (uint)tiles.TileCount);
        byte[] other = Rd.TextureGetData(tiles.Pos, 3);
        Check("b: layer replaced", same.AsSpan().SequenceEqual(heights), "layer read back from the GPU equals the upload");
        Check("b: other layers untouched", !other.AsSpan().SequenceEqual(heights) && other.AsSpan(0, 64).ToArray().Any(x => x != 0), "a visible tile still has its own data");
        Say($"b: frames without uploads {Spread(quiet)}");
        Say($"b: frames with {PerFrame} tiles ({PerFrame * (heights.Length + normals.Length) / 1024} KB) {Spread(busy)}; the calls take {Spread(upload)}");
        Check("c: async values", wrong == 0 && latency.Count > 50, $"{latency.Count} read, {wrong} wrong, {latency.Min()} to {latency.Max()} process frames old");
        Say($"c: asking takes {Spread(asyncRead)}; waiting instead takes {Spread(syncRead)}");
        Image img = Shot();
        int most = 0;
        int off = 0;
        for (int x = 0; x < 1024; x++)
        {
            int v = x / 4;
            float f = v / 255f;
            Vector3[] want = [Vector3.One * f, new Vector3(f, 1 - f, 0.5f), new Vector3(1 - f, f * f, MathF.Sqrt(f))];
            for (int row = 0; row < 3; row++)
            {
                Color c = img.GetPixel(x, 50 + 100 * row);
                for (int k = 0; k < 3; k++)
                {
                    int d = Math.Abs(c[k] is var got ? (int)MathF.Round(got * 255) - (int)MathF.Round(want[row][k] * 255) : 0);
                    most = Math.Max(most, d);
                    off += d > 0 ? 1 : 0;
                }
            }
        }

        Check("d: 8-bit values after our inverse sRGB and Godot's encoding", most <= 1, $"largest difference {most}/255, {off} of {1024 * 9} values not identical");
    }
}
