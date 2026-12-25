using System.Globalization;
using System.Text;
using Godot;

namespace Echolot.Game.Render.Post;

/// <summary>GPU time per stage from time marks of our own. Off unless somebody measures.</summary>
public static class PostProfile
{
    private static readonly Dictionary<string, List<double>> Samples = [];
    private static readonly List<string> Order = [];

    public static bool On { get; set; }

    /// <summary>The stage from here to the next mark.</summary>
    public static void Mark(string name)
    {
        if (On) Gpu.Rd.CaptureTimestamp("e: " + name);
    }

    private const string BurnMark = "e: burn";
    private static Rid _burn, _burnPipeline, _burnSet;

    /// <summary>
    /// Work without a purpose at the start of a picture. A desktop card lowers its clock when pictures cost under a
    /// millisecond, and all times would come out up to four times too long.
    /// </summary>
    public static void Burn()
    {
        if (!On) return;
        var rd = Gpu.Rd;
        if (!_burnSet.IsValid || !rd.UniformSetIsValid(_burnSet))
        {
            const string code = """
                #version 450
                layout(local_size_x = 8, local_size_y = 8) in;
                layout(set = 0, binding = 0, std430) buffer B { float v[]; };
                void main() {
                	uint i = gl_GlobalInvocationID.y * 256u + gl_GlobalInvocationID.x;
                	float x = v[i];
                	for (int k = 0; k < 24000; k++) x = fract(sin(x * 1.7 + float(k)) * 43.7);
                	v[i] = x;
                }
                """;
            _burn = Gpu.Keep(rd.ShaderCreateFromSpirV(rd.ShaderCompileSpirVFromSource(new RDShaderSource { SourceCompute = code })));
            _burnPipeline = rd.ComputePipelineCreate(_burn);
            var buffer = new RDUniform { UniformType = RenderingDevice.UniformType.StorageBuffer };
            buffer.AddId(Gpu.Keep(rd.StorageBufferCreate(256 * 256 * 4, new byte[256 * 256 * 4])));
            _burnSet = rd.UniformSetCreate([buffer], _burn, 0);
        }
        rd.CaptureTimestamp(BurnMark);
        var list = rd.ComputeListBegin();
        rd.ComputeListBindComputePipeline(list, _burnPipeline);
        rd.ComputeListBindUniformSet(list, _burnSet, 0);
        rd.ComputeListDispatch(list, 32, 32, 1);
        rd.ComputeListEnd();
    }

    /// <summary>Takes the times of a picture two or three frames ago; call once per frame while rendering.</summary>
    public static void Collect()
    {
        if (!On) return;
        var rd = Gpu.Rd;
        var count = rd.GetCapturedTimestampsCount();
        var sums = new Dictionary<string, double>();
        for (uint i = 0; i + 1 < count; i++)
        {
            var name = rd.GetCapturedTimestampName(i);
            if (name == BurnMark) continue;
            var ms = ((double)rd.GetCapturedTimestampGpuTime(i + 1) - rd.GetCapturedTimestampGpuTime(i)) / 1e6;
            sums[name] = sums.GetValueOrDefault(name) + ms;
        }
        foreach (var (name, ms) in sums)
        {
            if (!Samples.TryGetValue(name, out var list))
            {
                Samples[name] = list = [];
                Order.Add(name);
            }
            list.Add(ms);
        }
    }

    public static void Clear()
    {
        Samples.Clear();
        Order.Clear();
    }

    private static double Median(List<double> values)
    {
        var sorted = values.Order().ToList();
        return sorted.Count == 0 ? 0 : sorted[sorted.Count / 2];
    }

    /// <summary>Sum of the median times in ms of all stages whose name fits; those of the engine exist with --gpu-profile only.</summary>
    public static double Total(Func<string, bool> fits) => Order.Where(fits).Sum(name => Median(Samples[name]));

    /// <summary>Median time of every stage in ms.</summary>
    public static string Table()
    {
        var text = new StringBuilder();
        double ours = 0, all = 0;
        foreach (var name in Order)
        {
            var ms = Median(Samples[name]);
            all += ms;
            if (name.StartsWith("e: ")) ours += ms;
            if (ms >= 0.002) text.Append(CultureInfo.InvariantCulture, $"  {ms,7:0.000} ms  {name}\n");
        }
        return text.Append(CultureInfo.InvariantCulture, $"  {ours,7:0.000} ms  our stages, {all:0.000} ms all marks").ToString();
    }
}
