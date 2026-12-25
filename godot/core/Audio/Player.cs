namespace Echolot.Core.Audio;

/// <summary>Work space of one block, shared by all players.</summary>
public sealed class PlayerScratch
{
    public readonly float[] Left = new float[Dsp.Block], Right = new float[Dsp.Block], A = new float[Dsp.Block], B = new float[Dsp.Block];
}

/// <summary>
/// One sound that is played: source, filter, up to three gains, direction, and the bus it goes to. A handful of WebAudio nodes in a
/// row. Set up by the game, then handed to the mixer (<see cref="Mixer.Add"/>). Params and filter may outlive it (loops).
/// </summary>
public sealed class Player(SampleSource source, Bus to)
{
    private bool _begun;
    private bool _ended;

    public SampleSource Source => source;
    /// <summary>When it starts (s), and how far into the source.</summary>
    public double Start { get; init; }
    public double Offset { get; init; }
    /// <summary>When it ends at the latest (s).</summary>
    public double Stop { get; set; } = double.PositiveInfinity;
    public Param? Rate { get; init; }
    public Biquad? Lowpass { get; init; }
    public Param? Gain { get; init; }
    /// <summary>Gains of the piece of music this belongs to: fade in and fade out.</summary>
    public Param? Fade { get; init; }
    public Param? Out { get; init; }
    public Param? Pan { get; init; }
    /// <summary>Game thread: told once when it has ended.</summary>
    public Action? OnEnded { get; set; }
    /// <summary>The source is at its end or was stopped. Set by the audio thread.</summary>
    public bool Ended => Volatile.Read(ref _ended);

    private void End() => Volatile.Write(ref _ended, true);

    private static double Clamped(double rate) => Math.Clamp(rate, 0, 1024);

    /// <summary>Samples to leave out at the beginning of this span, or -1 if there is nothing in it.</summary>
    private long Before(long frame, long count, double rate)
    {
        if (_begun) return 0;
        var start = Dsp.Frames(Start);
        var first = (long)Math.Ceiling(start);
        if (first >= frame + count) return -1;
        _begun = true;
        // As in Chromium: at normal speed the offset is rounded to a whole sample, which keeps the sound clear. If the start lies
        // between two samples, the first one is taken a bit further into the source.
        var offset = rate == 1 ? Math.Round(Offset * Dsp.Rate, MidpointRounding.AwayFromZero) : Dsp.Frames(Offset);
        source.Begin(offset + (first >= frame ? (first - start) * rate : 0));
        return Math.Max(0, first - frame);
    }

    /// <summary>Samples until it is stopped, counted from this one.</summary>
    private long Left(long frame) => double.IsPositiveInfinity(Stop) ? long.MaxValue : Math.Max(0, (long)Math.Ceiling(Dsp.Frames(Stop)) - frame);

    /// <summary>Audio thread: adds one block.</summary>
    public void Render(long frame, PlayerScratch s)
    {
        if (_ended) return;
        var rate = Clamped(Rate?.At(frame) ?? 1);
        var from = (int)Before(frame, Dsp.Block, rate);
        var until = (int)Math.Min(Dsp.Block, Left(frame));
        if (from < 0)
        {
            if (until == 0) End();
            return;
        }
        var stereo = source.Channels > 1;
        Span<float> left = s.Left, right = stereo ? s.Right : default;
        left.Clear();
        right.Clear();
        var asked = Math.Max(0, until - from);
        var got = asked == 0 ? 0 : source.Read(left.Slice(from, asked), stereo ? right.Slice(from, asked) : default, rate);
        if (got < asked || until < Dsp.Block) End();
        Lowpass?.Process(left, right, frame, s.A, s.B);
        Apply(Gain, left, right, frame, s.A);
        Apply(Fade, left, right, frame, s.A);
        Apply(Out, left, right, frame, s.A);
        if (Pan is not null)
        {
            Panner.Add(to, left, right, Pan, frame, s.A);
            return;
        }
        Dsp.Add(to.Left, left);
        Dsp.Add(to.Right, stereo ? right : left);
        to.Silent = false;
    }

    private static void Apply(Param? gain, Span<float> left, Span<float> right, long frame, Span<float> scratch)
    {
        if (gain is null) return;
        if (gain.Fill(frame, scratch) is { } k)
        {
            Dsp.Scale(left, k);
            Dsp.Scale(right, k);
            return;
        }
        Dsp.Multiply(left, scratch);
        if (!right.IsEmpty) Dsp.Multiply(right, scratch);
    }

    /// <summary>Audio thread or, without output, the game: time passes without sound.</summary>
    public void Skip(long frame, long count)
    {
        if (_ended) return;
        var rate = Clamped(Rate?.At(frame) ?? 1);
        var from = Before(frame, count, rate);
        var until = Math.Min(count, Left(frame));
        if (from >= 0 && until > from && !source.Skip(until - from, rate)) End();
        if (until < count) End();
    }
}
