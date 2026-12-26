using Echolot.Core.Audio;
using Echolot.Core.Game;

namespace Echolot.Tests.Audio;

/// <summary>
/// The silent engine of godot/tools/goldens/score.ts and sound.ts: its time is the time of the game, a one-shot lasts as long as
/// its bars say, no line has a recording. Whoever wants to know what is asked of it derives from it.
/// </summary>
internal class SilentEngine(GameCore g) : IAudioEngine
{
    private const double Bar = AudioManifest.BarSeconds;
    private static readonly AudioManifest Manifest = Recordings.Manifest();
    private readonly List<(string Id, double End, GameTask Done)> _shots = [];
    private readonly Dictionary<string, SilentLoop> _loops = [];

    protected GameCore Game => g;

    private sealed class SilentLoop(SilentEngine e, string id, string key) : ILoop
    {
        public void Set(in LoopSettings p) => e.OnLoop(id, key, p);
        public void Stop(double fade = 0.4) { }
    }

    private sealed class SilentShot(SilentEngine e, string id) : IShot
    {
        public void Stop(double fade = 0.2) => e.OnShotStop(id, fade);
    }

    protected virtual void OnLoop(string id, string key, in LoopSettings p) { }
    protected virtual void OnShotStop(string id, double fade) { }
    protected virtual void OnPlay(string id, in PlayOptions o) { }
    protected virtual void OnOneShotEnd(string id) { }

    public bool IsRunning { get; set; } = true;
    public bool Running => IsRunning;
    public virtual double Now => g.Time;
    public virtual double Epoch => 0;
    public double Latency => 0;
    public double Beat => GridPhase(Now, Bar);
    public PulseState Pulse() => default;
    public double NextBar(double min = 0.06, double every = 1) => Epoch + Math.Ceiling((Now + min - Epoch) / Bar) * Bar;
    public double GridPhase(double at, double length) => ((at - Epoch) % length + length) % length;

    public GameTask<bool> Unlock() => GameTask.FromResult(IsRunning);
    public virtual void Suspend() { }
    public virtual void Resume() { }
    public virtual void Tick(double dt) { }
    public virtual void SetVolumes(Volumes v) { }
    public Volumes GetVolumes() => default;
    public int Busy => 0;
    public AudioMemory Memory => default;
    public virtual GameTask Preload(string group, Func<string, bool>? filter = null) => GameTask.Completed;
    public void Unload(string group) { }
    public virtual void Define(string id, Category bus, Func<int, float[]> make) { }

    public virtual int TrackBars(string id) => Manifest.TrackBars(id);
    public string? MusicId { get; private set; }
    public IReadOnlyList<string> Scenes => [.. _shots.Select(s => s.Id)];
    public double MusicBar => 0;
    public virtual void Prefetch(string? id) { }
    public virtual void SetMusic(string? id, MusicOptions o = default) => MusicId = id;
    public virtual void SetStem(string stem, double gain, double fade = 1.5) { }
    public virtual void SetMix(double level, double open, double seconds = 2.5) { }
    public virtual void SetLayer(string id, double gain, double seconds = 2.4) { }

    public virtual GameTask PlayOneShotMusic(string id, OneShotOptions o = default)
    {
        var done = new GameTask();
        _shots.Add((id, Now + TrackBars(id) * Bar, done));
        return done;
    }

    public virtual void StopOneShots(double fade = 0.6)
    {
        var all = _shots.ToArray();
        _shots.Clear();
        foreach (var (_, _, done) in all) done.Resolve();
    }

    /// <summary>After every step: one-shots that have reached their end.</summary>
    public void EndOneShots()
    {
        for (var i = _shots.Count - 1; i >= 0; i--)
        {
            var (id, end, done) = _shots[i];
            if (Now <= end) continue;
            _shots.RemoveAt(i);
            OnOneShotEnd(id);
            done.Resolve();
        }
    }

    public virtual IShot Play(string id, in PlayOptions o = default)
    {
        OnPlay(id, o);
        return new SilentShot(this, id);
    }

    public virtual ILoop Loop(string id, string? key = null, in LoopOptions o = default)
    {
        key ??= id;
        if (!_loops.TryGetValue(key, out var loop)) _loops[key] = loop = new SilentLoop(this, id, key);
        return loop;
    }

    public void StopAllLoops(double fade = 0.6) { }
    public Medium Medium { get; private set; }
    public virtual void SetMedium(Medium m, double fade = 0.6, OutsideAir? air = null) => Medium = m;
    public virtual void SetContact(double v) { }
    public void Space(SpaceId id, double fade = 0.6) { }
    public virtual void SetPaused(bool on) { }
    public double VoiceDuration(string id) => 0;
    public GameTask PreloadVoice(IReadOnlyList<string> ids) => GameTask.Completed;
    public GameTask<double> Voice(string id, double gain = 1) => GameTask.FromResult(0.0);
    public void StopVoice() { }
    public virtual bool IsVoicePlaying => false;
    public double GetVoiceLevel() => 0;
    public Action<string>? OnVoiceEnd { get; set; }
    public Func<string, bool> KeepHeld { get; set; } = _ => true;
    public void Dispose() => GC.SuppressFinalize(this);
}
