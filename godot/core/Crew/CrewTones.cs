using Echolot.Core.Audio;
using Echolot.Core.Maths;

namespace Echolot.Core.Crew;

/// <summary>Port of the tables and generators in src/crew/sound.ts: the calculated sounds of the crew. They are made on a loading thread.</summary>
internal static class CrewTones
{
    /// <param name="At">Begins after so many seconds.</param>
    /// <param name="Fall">Time in which it dies away, s.</param>
    /// <param name="To">Pitch at the end if the tone glides; 0 = it does not.</param>
    private readonly record struct Tone(double At, double Hz, double Gain, double Fall, double To = 0);

    private const double D = 293.66, E = 329.63, G = 392, A = 440, D5 = 587.33, E5 = 659.26, A5 = 880;
    private const double Top = 0.2, Tau = Math.PI * 2;

    /// <summary>Tones by the name of the sign, and its level, measured against the voice (tests/audio_check.ts, scenes mannschaft_*).</summary>
    private static readonly Dictionary<string, (double Gain, Tone[] Tones)> Signs = new()
    {
        ["join"] = (0.55, [new(0, D, 0.8, 0.5), new(0.17, A, 1, 0.8)]),
        ["leave"] = (0.55, [new(0, A, 0.8, 0.45), new(0.2, D, 1, 0.9)]),
        ["mark"] = (0.4, [new(0, A5, 0.7, 0.09), new(0.075, A5, 0.35, 0.14)]),
        ["vote"] = (0.4, [new(0, G, 0.8, 0.12)]),
        ["ready"] = (0.45, [new(0, G, 0.7, 0.16), new(0.09, D5, 0.9, 0.35)]),
        ["offer"] = (0.5, [new(0, E, 0.8, 0.22), new(0.14, A, 0.9, 0.4)]),
        ["tick"] = (0.45, [new(0, D5, 0.9, 0.07)]),
        ["tick_last"] = (0.55, [new(0, A5, 0.8, 0.3), new(0, A, 0.5, 0.45)]),
        ["power_give"] = (0.4, [new(0, D, 0.8, 0.5, A)]),
        ["power_get"] = (0.45, [new(0, A, 0.7, 0.5, D5), new(0.1, A5, 0.25, 0.5)]),
        ["repair_hit"] = (0.45, [new(0, A5, 0.6, 0.12), new(0.012, E5, 0.8, 0.28)]),
        ["repair_miss"] = (0.6, [new(0, D / 2, 1, 0.13), new(0.015, 155.56, 0.6, 0.1)]),
        ["help"] = (0.5, [new(0, D, 0.7, 0.35), new(0.16, G, 0.8, 0.4), new(0.32, A, 1, 0.8)]),
        ["phrase_0"] = (Usual, [new(0, A, 0.8, 0.12), new(0.1, D5, 1, 0.35)]),
        ["phrase_1"] = (Usual, [new(0, E, 0.8, 0.16), new(0.15, G, 0.8, 0.16), new(0.3, A, 0.9, 0.4)]),
        ["phrase_2"] = (Usual, [new(0, G, 0.55, 0.2), new(0.2, D, 0.6, 0.55)]),
        ["phrase_3"] = (Usual, [new(0, D, 0.9, 0.14), new(0.12, G, 1, 0.35)]),
        ["phrase_4"] = (Usual, [new(0, E5, 1, 0.13), new(0.16, E5, 1, 0.13), new(0.32, E5, 1, 0.3)]),
        ["phrase_5"] = (Usual, [new(0, A, 0.8, 0.2), new(0.15, G, 0.8, 0.45)]),
        ["phrase_6"] = (Usual, [new(0, D, 0.7, 0.4), new(0, A, 0.8, 0.4)]),
        ["phrase_7"] = (Usual, [new(0, D5, 0.7, 0.12), new(0.1, E5, 0.8, 0.12), new(0.2, A5, 0.8, 0.4)]),
    };

    private const double Usual = 0.42;

    public static double Gain(string sign) => Signs.TryGetValue(sign, out var s) ? s.Gain : Usual;

    public static void Define(IAudioEngine engine)
    {
        foreach (var (name, sign) in Signs) engine.Define("crew_" + name, Category.Ui, rate => Felt(rate, sign.Tones));
        engine.Define("crew_air", Category.Suit, rate => Hiss(rate, 1.5, 1900));
        engine.Define("crew_private", Category.Radio, Click);
    }

    /// <summary>Soft stroke as on felt: ground tone, some octave that dies away faster.</summary>
    private static float[] Felt(int rate, Tone[] tones)
    {
        double length = 0;
        foreach (var t in tones) length = Math.Max(length, t.At + t.Fall * 3.2);
        var x = new float[(int)Math.Ceiling((length + 0.05) * rate)];
        foreach (var (at, hz, gain, fall, to) in tones)
        {
            double p = 0;
            var glides = to != 0;
            var start = (int)Math.Floor(at * rate);
            for (var i = 0; start + i < x.Length; i++)
            {
                var t = i / (double)rate;
                var k = glides ? MathX.Saturate(t / (fall * 0.8)) : 0;
                var f = glides ? hz * Math.Pow(to / hz, k * k * (3 - 2 * k)) : hz;
                p += Tau * f / rate;
                var a = Math.Min(1, t / (glides ? 0.12 : 0.008));
                var hold = glides ? Math.Min(1, Math.Exp(-(t - fall * 0.8) / (fall * 0.5))) : Math.Exp(-t / fall);
                var tone = Math.Sin(p) + 0.2 * Math.Sin(2 * p) * Math.Exp(-t / (fall * 0.35)) + 0.05 * Math.Sin(3.01 * p) * Math.Exp(-t / 0.05);
                x[start + i] = (float)(x[start + i] + Top * gain * a * a * (3 - 2 * a) * hold * tone);
            }
        }
        return Shut(x, rate);
    }

    /// <summary>Noise through a valve: a band around hz, rises and falls.</summary>
    private static float[] Hiss(int rate, double length, double hz)
    {
        var x = new float[(int)Math.Ceiling(length * rate)];
        var w = Tau * hz / rate;
        long seed = 7;
        double a = 0, b = 0;
        for (var i = 0; i < x.Length; i++)
        {
            seed = seed * 16807 % 2147483647;
            double n = seed / 1073741823.5 - 1, t = i / (double)rate;
            a += w * (n - a - b * 0.9);
            b += w * a;
            x[i] = (float)(a * 0.16 * Math.Min(1, t / 0.06) * Math.Exp(-Math.Max(0, t - 0.35) / 0.28));
        }
        return Shut(x, rate);
    }

    /// <summary>Click on the radio: only for you.</summary>
    private static float[] Click(int rate)
    {
        var x = new float[(int)Math.Ceiling(0.07 * rate)];
        for (var i = 0; i < x.Length; i++)
        {
            var t = i / (double)rate;
            x[i] = (float)(0.2 * Math.Min(1, t / 0.0012) * (Math.Exp(-t / 0.006) * Math.Sin(Tau * 1500 * t) + 0.6 * Math.Exp(-t / 0.013) * Math.Sin(Tau * 620 * t)));
        }
        return Shut(x, rate);
    }

    /// <summary>Draws the last 12 ms to zero.</summary>
    private static float[] Shut(float[] x, int rate)
    {
        var n = Math.Min(x.Length, (int)MathX.Round(0.012 * rate));
        for (var i = 0; i < n; i++) x[x.Length - 1 - i] = (float)(x[x.Length - 1 - i] * ((double)i / n));
        return x;
    }
}
