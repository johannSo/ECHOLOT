namespace Echolot.Core.Audio;

public enum SpaceId { None, Cabin, Helmet, Water, Open, Cave }

/// <summary>
/// Port of src/audio/spaces.ts: answers of the rooms, calculated and not recorded. Early reflections, then a tail of noise whose
/// high tones die faster. Energy 1 = 0 dB.
/// </summary>
public static class Spaces
{
    /// <summary>Reverberation (s), delay before it (ms), lowpass at the beginning and end of the tail (Hz), early reflections (ms, level).</summary>
    private sealed record Def(double Rt, double Pre, double Hi, double Lo, double Tail, (double Ms, double Level)[] Early);

    private static readonly Def Cabin = new(0.24, 3, 5200, 1200, 0.6, [(3.1, 0.5), (4.9, -0.42), (7.3, 0.34), (10.6, 0.25), (15.1, -0.2)]); // padded and crammed
    private static readonly Def Helmet = new(0.07, 0.6, 7000, 2500, 0.35, [(0.8, 0.6), (1.45, -0.5), (2.2, 0.42), (3.3, -0.3), (4.6, 0.2)]); // a bowl 15 cm in front of the face
    private static readonly Def Water = new(2.9, 18, 2400, 260, 1, [(22, 0.35), (41, 0.28), (67, -0.2)]); // ice above and ground below reflect, high tones vanish
    private static readonly Def Open = new(1.5, 45, 1800, 300, 1, [(60, 0.2), (130, -0.14)]); // wide land: only far, dull scatter
    private static readonly Def Cave = new(1.1, 7, 2600, 500, 0.9, [(9, 0.4), (14, -0.35), (23, 0.3), (31, 0.2)]);

    private static readonly Lazy<RoomAnswer>[] Answers = [.. Enum.GetValues<SpaceId>().Select(id => new Lazy<RoomAnswer>(() => Build(id)))];

    /// <summary>Samples of the longest answer (water).</summary>
    public static int Longest => LengthOf(Water);

    /// <summary>Calculated at the first call (some 10 ms for the largest). Works on every thread.</summary>
    public static RoomAnswer Answer(SpaceId id) => Answers[(int)id].Value;

    private static RoomAnswer Build(SpaceId id)
    {
        var (left, right) = Impulse(id);
        return new RoomAnswer(left, right);
    }

    private static (Def Def, int NameLength) Find(SpaceId id) => id switch
    {
        SpaceId.Cabin => (Cabin, 5),
        SpaceId.Helmet => (Helmet, 6),
        SpaceId.Water => (Water, 5),
        SpaceId.Open => (Open, 4),
        SpaceId.Cave => (Cave, 4),
        _ => throw new ArgumentOutOfRangeException(nameof(id)),
    };

    private static int LengthOf(Def d) => (int)Math.Ceiling((d.Pre / 1000 + d.Rt * 1.15) * Dsp.Rate);

    public static (float[] Left, float[] Right) Impulse(SpaceId id)
    {
        var (d, nameLength) = Find(id);
        var n = LengthOf(d);
        float[][] channels = [new float[n], new float[n]];
        long seed = 7 + nameLength * 131;
        for (var ch = 0; ch < 2; ch++)
        {
            var x = channels[ch];
            var p = (int)Math.Round(d.Pre / 1000 * Dsp.Rate);
            double y1 = 0, y2 = 0, e = 0;
            for (var i = p; i < n; i++)
            {
                double t = (double)(i - p) / Dsp.Rate, u = Math.Min(1, t / d.Rt);
                var k = 1 - Math.Exp(-2 * Math.PI * d.Hi * Math.Pow(d.Lo / d.Hi, u) / Dsp.Rate);
                seed = seed * 16807 % 2147483647;
                var noise = seed / 1073741823.5 - 1;
                y1 += (noise - y1) * k;
                y2 += (y1 - y2) * k;
                var v = y2 * Math.Pow(10, -3 * u * (t / d.Rt > 1 ? t / d.Rt : 1)) * Math.Min(1, t / (0.004 + d.Rt * 0.03));
                x[i] = (float)v;
                e += v * v;
            }
            var g = d.Tail / Math.Sqrt(e == 0 ? 1 : e);
            var f = Math.Round(0.02 * Dsp.Rate);
            for (var i = p; i < n; i++) x[i] = (float)(x[i] * (g * Math.Min(1, (n - i) / f)));
            foreach (var (ms, a) in d.Early)
            {
                var o = (int)Math.Round(ms * (ch != 0 ? 1.07 : 1) / 1000 * Dsp.Rate);
                for (var i = 0; i < 24 && o + i < n; i++) x[o + i] = (float)(x[o + i] + a * (1 - Math.Cos(2 * Math.PI * i / 24)) / 24);
            }
        }
        return (channels[0], channels[1]);
    }
}
