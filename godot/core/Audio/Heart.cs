using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Audio;

/// <summary>
/// Port of src/audio/heart.ts: the heartbeat as an instrument. Lub-dub as in the recording from inside the mother: warm, low, no
/// treble. Every world adds a voice (times as in <see cref="Rhythm.Voices"/> and in the music). Planned ahead on the bars that
/// also carry the music.
/// </summary>
public sealed class Heart(IAudioEngine engine)
{
    private const double Bar = AudioManifest.BarSeconds;
    /// <summary>s; further away than this the beat is set at once, if nothing can be heard at the moment.</summary>
    private const double Snap = 0.08;

    /// <summary>One sound of the beat. From: number of voices from which on it is heard.</summary>
    private readonly record struct Part(string Id, double At, double Gain, int From, double Pan);

    private static readonly Part[] Parts =
    [
        new("pulse_lub", 0, 1, 1, 0), new("pulse_dub", 0.4, 0.8, 1, 0),
        new("pulse_third", 1.6, 0.75, 2, 0.18), new("pulse_deep", 2.0, 0.8, 3, -0.12),
        new("pulse_fourth", 1.0, 0.6, 4, -0.3), new("pulse_choir", 0.2, 0.75, 5, 0),
    ];

    private readonly IAudioEngine e = engine;
    private long _planned = -1;

    /// <summary>Own level of the direction (a quiet beat below Johanna's voice, for example), whatever the Listener does.</summary>
    public double Solo { get; set; }
    public int SoloVoices { get; set; } = 1;
    /// <summary>Complete silence.</summary>
    public bool Mute { get; set; }

    /// <summary>What the world around does to the beat while one listens there.</summary>
    private static Part? Colour(string place) => place switch
    {
        "jupiter" => new Part("pulse_breath", 0.06, 0.6, 1, 0),
        "europa" => new Part("pulse_sing", 0.02, 0.5, 1, 0),
        "triton" => new Part("pulse_choir", 1.2, 0.3, 1, 0),
        _ => null,
    };

    /// <summary>Pulls the visible beat (game time) gently onto the bars, at most 15 % faster or slower.</summary>
    public void Lock(double time, double dt, bool audible)
    {
        if (!e.Running)
        {
            Rhythm.Loose += (1 - Rhythm.Loose) * Math.Min(1, dt);
            return;
        }
        if (dt <= 0) return;
        Rhythm.Loose += (0.35 - Rhythm.Loose) * Math.Min(1, dt);
        var d = e.Beat / Bar - Rhythm.BeatPhase(time);
        d -= MathX.Round(d);
        d *= Bar;
        if (!audible && Math.Abs(d) > Snap) Rhythm.Shift += d;
        else Rhythm.Shift += Math.Max(-0.15 * dt, Math.Min(0.15 * dt, d * Math.Min(1, dt * 2)));
    }

    /// <summary>Once per frame: plans the next bar as soon as it is less than 0.14 s away.</summary>
    public void Update(double level, int voices, string place)
    {
        if (!e.Running || Mute) return;
        var l = Math.Max(level, Solo);
        if (l < 0.03) return;
        var at = e.NextBar(0.004);
        var bar = (long)MathX.Round((at - e.Epoch) / Bar);
        if (bar == _planned || at - e.Now > 0.14) return;
        Beat(bar, at, level >= Solo ? voices : Math.Max(SoloVoices, 1), l, level > 0.04 ? place : "");
    }

    private void Beat(long bar, double at, int voices, double level, string place)
    {
        _planned = bar;
        var g = Math.Pow(level, 0.8);
        // Bad reception: dull
        var lowpass = 260 + 5200 * level * level;
        foreach (ref readonly var p in Parts.AsSpan()) if (Rhythm.Sounds(voices, p.From)) Play(p);
        if (Colour(place) is { } colour) Play(colour);

        void Play(in Part p) => e.Play(p.Id, new PlayOptions { At = at + p.At, Gain = p.Gain * g, Pan = p.Pan, Lowpass = lowpass, Bus = Category.Signal });
    }

    /// <summary>Call from outside (Listener, places): only adds something if the bar has not been planned anyway.</summary>
    public void Pulse(int voices, double level)
    {
        if (!e.Running || Mute) return;
        var near = (long)MathX.Round((e.Now - e.Epoch) / Bar);
        if (near == _planned) return;
        var at = e.Epoch + near * Bar;
        Beat(near, Math.Max(at, e.Now + 0.005), voices, level, "");
    }
}
