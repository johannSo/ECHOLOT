using System.Runtime.InteropServices;
using System.Text.Json;
using Echolot.Core.Audio;

namespace Echolot.Tests.Audio;

/// <summary>Reads what tools/audioweb.mjs has recorded, and makes the same sounds as its page.</summary>
internal static class AudioGolden
{
    public static readonly Lazy<JsonElement> Nodes = new(() => Golden.Load("webaudio"));

    public static float[] Floats(this JsonElement e) => MemoryMarshal.Cast<byte, float>(e.GetBytesFromBase64()).ToArray();

    /// <summary>White noise, Lehmer generator</summary>
    public static float[] Noise(int n, long seed)
    {
        var x = new float[n];
        for (var i = 0; i < n; i++)
        {
            seed = seed * 16807 % 2147483647;
            x[i] = (float)(seed / 1073741823.5 - 1);
        }
        return x;
    }

    /// <summary>`sound` of the page: tone and noise per channel</summary>
    public static Clip Sound(JsonElement d)
    {
        int frames = d.GetProperty("frames").GetInt32(), channels = d.GetProperty("channels").GetInt32();
        var x = new float[channels][];
        for (var ch = 0; ch < channels; ch++)
        {
            var noise = Noise(frames, d.GetProperty("seed").GetInt32() + ch);
            x[ch] = new float[frames];
            for (var i = 0; i < frames; i++) x[ch][i] = (float)(d.D("tone") * Math.Sin(2 * Math.PI * (d.D("hz") + 10 * ch) * i / Dsp.Rate) + d.D("noise") * noise[i]);
        }
        return new Clip(x);
    }

    /// <summary>Largest difference between recorded samples and every step-th of ours.</summary>
    public static double Compare(float[] expected, ReadOnlySpan<float> actual, int step, double tolerance, string what)
    {
        double worst = 0;
        var at = 0;
        for (var i = 0; i < expected.Length; i++)
        {
            var d = Math.Abs(expected[i] - actual[i * step]);
            if (!(d > worst)) continue;
            worst = d;
            at = i;
        }
        Assert.True(worst <= tolerance, $"{what}: sample {at * step} is {actual[at * step]} instead of {expected[at]}, difference {worst:0.0e0}");
        return worst;
    }
}
