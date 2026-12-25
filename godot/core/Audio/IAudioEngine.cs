using Echolot.Core.Game;

namespace Echolot.Core.Audio;

/// <summary>What sound has to pass on its way to the ear.</summary>
public enum Medium { Cabin, ChaseVacuum, ChaseAir, SuitVacuum, SuitAir, Water, Menu }

/// <summary>Ground = ground and boots: only carries while one stands (<see cref="IAudioEngine.SetContact"/>).</summary>
public enum Category { Structure, Cabin, Air, Ground, Suit, Water, Ui, Radio, Signal }

public readonly record struct Volumes(double Master, double Music, double Sfx, double Voice);

/// <summary>Air outside: level and cut-off frequency, thin and dull on Mars for example.</summary>
public readonly record struct OutsideAir(double Level, double Cut);

/// <summary>What is missing stays as it is. T: time in which the value is reached (s), 0.25 if missing. Pan only for loops made with Pan.</summary>
public readonly record struct LoopSettings
{
    public double? Gain { get; init; }
    public double? Rate { get; init; }
    public double? Lowpass { get; init; }
    public double? Pan { get; init; }
    public double? T { get; init; }
}

public readonly record struct LoopOptions
{
    /// <summary>Another category than in the manifest.</summary>
    public Category? Bus { get; init; }
    /// <summary>Where the loop begins, 0..1; by chance if missing.</summary>
    public double? Phase { get; init; }
    /// <summary>The direction follows Set(Pan).</summary>
    public bool Pan { get; init; }
}

public readonly record struct PlayOptions
{
    public double? Gain { get; init; }
    public double? Rate { get; init; }
    public double? Pan { get; init; }
    public double? Delay { get; init; }
    /// <summary>Audio time instead of a delay.</summary>
    public double? At { get; init; }
    public double? Lowpass { get; init; }
    /// <summary>Another category than in the manifest.</summary>
    public Category? Bus { get; init; }
    /// <summary>Where to begin in the file (s).</summary>
    public double? From { get; init; }
}

public readonly record struct MusicOptions
{
    /// <summary>s; two bars if missing.</summary>
    public double? Fade { get; init; }
    /// <summary>Bar at which the piece begins.</summary>
    public double? From { get; init; }
    /// <summary>Gains of the stems; those that are missing are silent, except for "base".</summary>
    public IReadOnlyDictionary<string, double>? Stems { get; init; }
}

public readonly record struct OneShotOptions
{
    public double? Gain { get; init; }
    /// <summary>Bar at which it begins.</summary>
    public double? From { get; init; }
}

/// <summary>Curves 0..1 for light and movement, in time with the heartbeat.</summary>
public readonly record struct PulseState(long Bar, double Phase, double Lub, double Dub, double Third, double Deep);

/// <summary>Bytes of sounds and music in memory, and the number of files and loops.</summary>
public readonly record struct AudioMemory(long Music, long Sfx, int Files, int Loops);

public interface ILoop
{
    void Set(in LoopSettings p);
    void Stop(double fade = 0.4);
}

public interface IShot
{
    void Stop(double fade = 0.2);
}

/// <summary>
/// What the sound direction (score, foley, action, heart) asks of the engine: the public side of src/audio/AudioEngine.ts with the
/// same names. Everything belongs to the game thread. Times are in s of audio time (<see cref="Now"/>).
/// </summary>
public interface IAudioEngine : IDisposable
{
    /// <summary>Sound can be played. Also true without a sound card: then time follows the game.</summary>
    bool Running { get; }
    /// <summary>Audio time; 0 before Unlock.</summary>
    double Now { get; }
    /// <summary>Beginning of the common grid of bars.</summary>
    double Epoch { get; }
    /// <summary>Time until a sound reaches the ear.</summary>
    double Latency { get; }
    /// <summary>State of the heartbeat as it comes out of the loudspeakers now (s since the bar began).</summary>
    double Beat { get; }
    PulseState Pulse();
    double NextBar(double min = 0.06, double every = 1);
    double GridPhase(double at, double length);

    /// <summary>Builds everything. True = sound is running.</summary>
    GameTask<bool> Unlock();
    /// <summary>Fades out and lets time stand still; speech, music and game stay together.</summary>
    void Suspend();
    void Resume();
    /// <summary>Once per frame, in the pause too. dt: time that has passed (GameCore.RealDt); it drives the clock when there is no output.</summary>
    void Tick(double dt);

    void SetVolumes(Volumes v);
    Volumes GetVolumes();
    /// <summary>Files being loaded.</summary>
    int Busy { get; }
    AudioMemory Memory { get; }
    /// <summary>Groups: ship, foot, suit, env, dive, creature, signal, ui, machine, build, ice, storm, bolt, stinger; or a piece of music.</summary>
    GameTask Preload(string group, Func<string, bool>? filter = null);
    void Unload(string group);
    /// <summary>A calculated sound, afterwards played by its id like a file. make returns one channel at the given rate.</summary>
    void Define(string id, Category bus, Func<int, float[]> make);

    /// <summary>Length of a piece in bars, 0 if there is none of this name.</summary>
    int TrackBars(string id);
    string? MusicId { get; }
    /// <summary>Scenes and one-shots that are playing.</summary>
    IReadOnlyList<string> Scenes { get; }
    /// <summary>Bars since the present piece began.</summary>
    double MusicBar { get; }
    /// <summary>Loads the next piece and keeps it until another one is named; null = none.</summary>
    void Prefetch(string? id);
    /// <summary>Changes the piece with the next bar; null = fade out.</summary>
    void SetMusic(string? id, MusicOptions o = default);
    void SetStem(string stem, double gain, double fade = 1.5);
    /// <summary>Level (0..1) and openness (0 dull … 1 open) of the piece.</summary>
    void SetMix(double level, double open, double seconds = 2.5);
    /// <summary>Layers danger, awe and life go with every piece, in the same bar.</summary>
    void SetLayer(string id, double gain, double seconds = 2.4);
    /// <summary>A scene (instead of the piece, begins with the bar) or a one-shot (above it, at once). Done when it has ended.</summary>
    GameTask PlayOneShotMusic(string id, OneShotOptions o = default);
    void StopOneShots(double fade = 0.6);

    /// <summary>An id with a number is this variant, a stem ("step_ice") any of them, but never the same twice in a row.</summary>
    IShot Play(string id, in PlayOptions o = default);
    /// <summary>A lasting sound; the same key gives the same loop. Begins silent and follows Set(Gain).</summary>
    ILoop Loop(string id, string? key = null, in LoopOptions o = default);
    void StopAllLoops(double fade = 0.6);
    Medium Medium { get; }
    void SetMedium(Medium m, double fade = 0.6, OutsideAir? air = null);
    /// <summary>Soles on the ground, 0..1: who jumps does not hear the ground any more.</summary>
    void SetContact(double v);
    void Space(SpaceId id, double fade = 0.6);
    /// <summary>The game stands still: sounds are silent, music moves behind the door, a line that is spoken waits.</summary>
    void SetPaused(bool on);

    /// <summary>Length by the index, 0 = there is no recording.</summary>
    double VoiceDuration(string id);
    GameTask PreloadVoice(IReadOnlyList<string> ids);
    /// <summary>Speaks a line; the result comes when it starts: its length in s, 0 if it is missing.</summary>
    GameTask<double> Voice(string id, double gain = 1);
    void StopVoice();
    bool IsVoicePlaying { get; }
    /// <summary>0..1, for lamps</summary>
    double GetVoiceLevel();
    /// <summary>A line has come to its end (not after StopVoice).</summary>
    Action<string>? OnVoiceEnd { get; set; }
    /// <summary>Is a line that waits in the pause still wanted?</summary>
    Func<string, bool> KeepHeld { get; set; }
}
