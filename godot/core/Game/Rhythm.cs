namespace Echolot.Core.Game;

/// <summary>
/// Port of src/entities/creatures/rhythm.ts: the one rhythm of ECHOLOT, lub - dub - pause. Everything that beats
/// (creatures, sound, display) uses this class. Every world that passes the song on adds a voice.
/// </summary>
public static class Rhythm
{
    /// <summary>Length of one beat in s.</summary>
    public const double Period = 2.4;
    public const double Lub = 0, Dub = 0.4;

    /// <summary>From is the number of voices from which on this one is heard: 1 heart, 2 Enceladus, 3 Titan, 4 Uranus, 5 Triton.</summary>
    public readonly record struct Voice(double At, double Attack, double Release, double Gain, int From)
    {
        /// <summary>Scales the peak of the envelope to 1.</summary>
        public double Norm { get; } = Scale(Attack, Release);

        private static double Scale(double attack, double release)
        {
            var x = attack * Math.Log(1 + release / attack);
            return 1 / ((1 - Math.Exp(-x / attack)) * Math.Exp(-x / release));
        }
    }

    public static readonly Voice[] Voices =
    [
        new(Lub, 0.05, 0.2, 1.0, 1),
        new(Dub, 0.045, 0.17, 0.72, 1),
        new(1.6, 0.09, 0.24, 0.34, 2),
        new(2.0, 0.3, 0.42, 0.26, 3),
        new(1.0, 0.03, 0.06, 0.2, 4),
        new(1.14, 0.03, 0.08, 0.16, 4),
        new(0.2, 0.7, 0.9, 0.2, 5),
    ];

    // One game runs on one thread; several run side by side only in tests.
    [ThreadStatic] private static double _shift, _tight;

    /// <summary>Set by the sound only: moves the visible beat onto the bars of the music, in s.</summary>
    public static double Shift { get => _shift; set => _shift = value; }
    /// <summary>Set by the sound only: scales the drift, 0…1.</summary>
    public static double Loose { get => 1 - _tight; set => _tight = 1 - value; }

    /// <summary>The beat of a new game, before any music has moved it.</summary>
    public static void Reset()
    {
        Shift = 0;
        Loose = 1;
    }

    /// <summary>
    /// Is the voice that joins at "from" heard? A number below 0 picks single ones: −(1 heart + 2 Enceladus + 4 Titan +
    /// 8 Uranus + 16 Triton).
    /// </summary>
    public static bool Sounds(int voices, int from) => voices < 0 ? ((-voices >> (from - 1)) & 1) != 0 : from <= voices;

    /// <summary>Phase in beats, not wrapped. Living hearts are never exact: the beat drifts by a few percent.</summary>
    public static double BeatCount(double t) =>
        (t + Shift) / Period + Loose * (0.021 * Math.Sin(t * 0.37) + 0.013 * Math.Sin(t * 0.83 + 1.3));

    /// <summary>Place within the current beat, 0…1.</summary>
    public static double BeatPhase(double t)
    {
        var b = BeatCount(t);
        return b - Math.Floor(b);
    }

    /// <summary>Envelope 0…1 for a phase in beats.</summary>
    public static double PulseAtPhase(double phase, int voices = 1)
    {
        var s = (phase - Math.Floor(phase)) * Period;
        double sum = 0;
        foreach (ref readonly var v in Voices.AsSpan())
        {
            if (!Sounds(voices, v.From)) continue;
            var x = s - v.At;
            if (x < 0) x += Period;
            sum += v.Gain * v.Norm * (1 - Math.Exp(-x / v.Attack)) * Math.Exp(-x / v.Release);
        }
        return Math.Min(1, sum);
    }

    /// <summary>Heartbeat 0…1 at a time in s.</summary>
    public static double Pulse(double t, int voices = 1) => PulseAtPhase(BeatCount(t), voices);
}
