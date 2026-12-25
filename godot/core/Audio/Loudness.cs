namespace Echolot.Core.Audio;

/// <summary>
/// Measures finished sound at 48 kHz: port of the measuring part of tests/audio_check.ts, so that the numbers can be compared with
/// goldens/loudness.json. Loudness after ITU-R BS.1770 (LUFS). A sound is one array per channel.
/// </summary>
public static class Loudness
{
    public const double Nothing = -120;
    /// <summary>The momentary loudness has one value per so many samples (100 ms).</summary>
    public const int Step = Dsp.Rate / 10;

    /// <summary>Weighting K of BS.1770: a shelf for the head, a highpass for what the ear hardly hears.</summary>
    public static float[] Weighted(ReadOnlySpan<float> x)
    {
        var y = new float[x.Length];
        double a1 = 0, a2 = 0, b1 = 0, b2 = 0, c1 = 0, c2 = 0, d1 = 0, d2 = 0;
        for (var i = 0; i < x.Length; i++)
        {
            double v = x[i];
            var u = 1.53512485958697 * v - 2.69169618940638 * a1 + 1.19839281085285 * a2 + 1.69065929318241 * b1 - 0.73248077421585 * b2;
            (a2, a1, b2, b1) = (a1, v, b1, u);
            var o = u - 2 * c1 + c2 + 1.99004745483398 * d1 - 0.99007225036621 * d2;
            (c2, c1, d2, d1) = (c1, u, d1, o);
            y[i] = (float)o;
        }
        return y;
    }

    /// <summary>Loudness over the last 400 ms, every 100 ms.</summary>
    public static double[] Momentary(params ReadOnlySpan<float[]> sound)
    {
        var energy = new double[sound[0].Length / Step];
        foreach (var channel in sound)
        {
            var x = Weighted(channel);
            for (var i = 0; i < energy.Length; i++)
            {
                double s = 0;
                for (var j = i * Step; j < (i + 1) * Step; j++) s += (double)x[j] * x[j];
                energy[i] += s / Step;
            }
        }
        var result = new double[energy.Length];
        for (var i = 0; i < result.Length; i++)
        {
            var from = Math.Max(0, i - 3);
            double s = 0;
            for (var j = from; j <= i; j++) s += energy[j];
            result[i] = -0.691 + 10 * Math.Log10(s / (i - from + 1) + 1e-12);
        }
        return result;
    }

    /// <summary>Loudness of a whole passage; quiet moments do not count (gates at -70 LUFS and 10 LU below the mean).</summary>
    public static double Gated(ReadOnlySpan<double> momentary)
    {
        var heard = new List<double>();
        foreach (var m in momentary) if (m > -70) heard.Add(m);
        if (heard.Count == 0) return Nothing;
        var gate = Mean(heard) - 10;
        return Mean(heard.FindAll(m => m > gate));
    }

    private static double Mean(List<double> loudness)
    {
        double s = 0;
        foreach (var m in loudness) s += Math.Pow(10, (m + 0.691) / 10);
        return -0.691 + 10 * Math.Log10(s / loudness.Count);
    }

    /// <summary>Highest sample.</summary>
    public static double Peak(params ReadOnlySpan<float[]> sound)
    {
        double peak = 0;
        foreach (var channel in sound) foreach (var x in channel) peak = Math.Max(peak, Math.Abs(x));
        return peak;
    }

    /// <summary>Highest peak in dBTP, also between the samples (a cubic curve at four places, near loud samples only).</summary>
    public static double TruePeak(params ReadOnlySpan<float[]> sound)
    {
        double sample = Peak(sound), peak = sample;
        foreach (var x in sound)
        {
            for (var i = 1; i < x.Length - 2; i++)
            {
                if (Math.Abs(x[i]) <= sample * 0.7) continue;
                double a = x[i - 1], c = x[i], d = x[i + 1], e = x[i + 2];
                for (var t = 0.25; t < 1; t += 0.25)
                {
                    peak = Math.Max(peak, Math.Abs(c + 0.5 * t * (d - a + t * (2 * a - 5 * c + 4 * d - e + t * (3 * (c - d) + e - a)))));
                }
            }
        }
        return 20 * Math.Log10(peak + 1e-9);
    }

    /// <summary>Clicks (s): a single jump of the second derivative, far above everything 20 ms before and after it.</summary>
    public static List<double> Clicks(ReadOnlySpan<float> x)
    {
        const int around = 960;
        var clicks = new List<double>();
        var bend = new double[x.Length];
        for (var i = 2; i < x.Length; i++) bend[i] = Math.Abs(x[i] - 2.0 * x[i - 1] + x[i - 2]);
        var last = 0;
        for (var i = around; i < x.Length - around; i += 240)
        {
            double m = 0;
            var k = i;
            for (var j = i; j < i + 240; j++)
            {
                if (bend[j] <= m) continue;
                m = bend[j];
                k = j;
            }
            if (m < 0.006) continue;
            double sum = 0, after = 0;
            var n = 0;
            for (var j = k - around; j < k + around; j += 3)
            {
                if (Math.Abs(j - k) < 5 || j >= x.Length) continue;
                sum += bend[j];
                n++;
                if (j > k && j < k + 480) after = Math.Max(after, bend[j]);
            }
            if (m <= sum / n * 26 || after >= m * 0.16 || k - last <= 4800) continue;
            clicks.Add(Math.Round((double)k / Dsp.Rate, 3));
            last = k;
        }
        return clicks;
    }
}
