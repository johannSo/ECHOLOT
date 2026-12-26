using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Audio;

/// <summary>What moves the audio time.</summary>
public enum ClockSource
{
    /// <summary>No sound card, or it does not take anything: time follows the game (<see cref="AudioEngine.Tick"/>).</summary>
    Game,
    /// <summary>Somebody calls Mixer.Render in real time on a thread.</summary>
    Output,
    /// <summary>Somebody calls Mixer.Render on the game thread, as fast as it goes.</summary>
    Offline,
}

/// <summary>
/// Port of src/audio/AudioEngine.ts: loads and plays sounds, speech and music on the graph of <see cref="Audio.Mixer"/>. What to
/// play is decided by the sound direction. Belongs to the game thread; timers run in audio time in <see cref="Tick"/>.
/// The parts: AudioEngine.Loading, .Music, .Sounds and .Voice.
/// </summary>
public sealed partial class AudioEngine : IAudioEngine
{
    private const double Bar = AudioManifest.BarSeconds;

    /// <summary>Fade in with even power: a quarter of a sine.</summary>
    public static readonly float[] FadeIn = [.. Enumerable.Range(0, 64).Select(i => (float)Math.Sin(i / 63.0 * Math.PI / 2))];

    private readonly IAudioFiles _files;
    private readonly AudioManifest _manifest;
    /// <summary>
    /// Variants and starting points of loops. Not the generator of the game: loading times decide about the order of these calls,
    /// and the story must not depend on them.
    /// </summary>
    private readonly Rng _rng;
    private readonly Action<string, Exception?> _warn;
    private readonly HashSet<string> _warned = [];
    private readonly List<(double Time, Action Do)> _timers = [];
    /// <summary>Everything that plays, to notice when it has ended.</summary>
    private readonly List<Player> _playing = [];

    private volatile Mixer? _mixer;
    private volatile int _clock = (int)ClockSource.Game;
    private bool _disposed, _suspended, _paused;
    private Volumes _volume = new(1, 0.8, 0.9, 1);
    private Medium _medium = Medium.Menu;
    private OutsideAir? _air;
    private double _contact = 1;
    private readonly SpaceId[] _rooms = [SpaceId.None, SpaceId.None];
    private int _room;

    public AudioEngine(IAudioFiles files, AudioManifest manifest, Rng rng, Action<string, Exception?>? warn = null)
    {
        _files = files;
        _manifest = manifest;
        _rng = rng;
        _warn = warn ?? ((_, _) => { });
    }

    /// <summary>For the output; null before Unlock and after Dispose.</summary>
    public Mixer? Mixer => _mixer;

    /// <summary>Set by the output from any thread.</summary>
    public ClockSource Clock
    {
        get => (ClockSource)_clock;
        set => _clock = (int)value;
    }

    /// <summary>Time between Render and the ear (s), set by the output.</summary>
    public double OutputLatency { get; set; }

    private void Warn(string key, string text, Exception? error = null)
    {
        if (_warned.Add(key)) _warn($"[audio] {text}", error);
    }

    // ------------------------------------------------------------------ Building

    private void Build()
    {
        if (_mixer is not null || _disposed) return;
        var mixer = new Mixer(_volume, _level, _medium);
        Epoch = mixer.Now + 0.05;
        _mixer = mixer;
        Space(MediumPaths.SpaceOf(_medium), 0.01);
        // The large rooms take a while: calculated on the side before anybody needs them.
        _files.Run(() =>
        {
            foreach (var id in Enum.GetValues<SpaceId>()) if (id != SpaceId.None) Spaces.Answer(id);
            return true;
        });
    }

    public GameTask<bool> Unlock()
    {
        Build();
        if (_mixer is not null && _index is null) LoadIndex();
        return GameTask.FromResult(Running);
    }

    public bool Running => _mixer is { Standing: false };
    public double Now => _mixer?.Now ?? 0;
    public double Epoch { get; private set; }
    public double Latency => Clock == ClockSource.Output ? Math.Clamp(OutputLatency, 0, 0.35) : 0;

    public void Suspend()
    {
        if (_mixer is not { } mixer || _suspended) return;
        _suspended = true;
        mixer.Ramp(mixer.MasterGain, 0, 0.05);
        After(0.09, () => mixer.Standing = _suspended);
    }

    public void Resume()
    {
        if (_mixer is not { } mixer) return;
        _suspended = false;
        mixer.Standing = false;
        mixer.Ramp(mixer.MasterGain, _volume.Master, 0.4);
    }

    /// <summary>The output has to be stopped before.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var loop in _loops.Values) loop.Dead = true;
        _loops.Clear();
        _cache.Clear();
        _timers.Clear();
        _playing.Clear();
        _track = null;
        _mixer = null;
        foreach (var stream in _streams) stream.Dispose();
        _streams.Clear();
        foreach (var ready in _prepared.Values) DropWhenDone(ready.Task);
        _prepared.Clear();
    }

    public void SetVolumes(Volumes v)
    {
        _volume = v;
        if (_mixer is not { } m) return;
        m.Ramp(m.MasterGain, v.Master, 0.08);
        m.Ramp(m.MusicGain, v.Music * Mixer.MusicTrim, 0.08);
        m.Ramp(m.SfxGain, v.Sfx, 0.08);
        m.Ramp(m.UiGain, v.Sfx, 0.08);
        m.Ramp(m.VoiceGain, v.Voice, 0.08);
    }

    public Volumes GetVolumes() => _volume;

    // ------------------------------------------------------------------ Time

    /// <summary>Something to do in so many seconds of audio time.</summary>
    private void After(double seconds, Action action) => _timers.Add((Now + seconds, action));

    private void Start(Player player)
    {
        _playing.Add(player);
        _mixer!.Add(player);
    }

    public void Tick(double dt)
    {
        if (_mixer is not { } mixer) return;
        if (Clock == ClockSource.Game) mixer.Skip(dt);
        NoticeEnds();
        var t = mixer.Now;
        for (var i = _timers.Count - 1; i >= 0; i--)
        {
            if (i >= _timers.Count || _timers[i].Time > t) continue;
            var action = _timers[i].Do;
            _timers.RemoveAt(i);
            action();
        }
        foreach (var loop in _loops.Values) loop.Tick(t);
        RestLayers(t);
        if (_unduckAt != 0 && t > _unduckAt)
        {
            _unduckAt = 0;
            Duck(false);
        }
        FeedStreams();
    }

    /// <summary>Tells who waits for the end of a sound. Part of Tick; whoever renders offline can call it more often.</summary>
    public void NoticeEnds()
    {
        for (var i = 0; i < _playing.Count; i++)
        {
            var player = _playing[i];
            if (!player.Ended) continue;
            _playing.RemoveAt(i--);
            player.OnEnded?.Invoke();
        }
    }

    public double NextBar(double min = 0.06, double every = 1)
    {
        var bars = Bar * every;
        return Epoch + Math.Ceiling((Now + min - Epoch) / bars) * bars;
    }

    public double GridPhase(double at, double length) => ((at - Epoch) % length + length) % length;

    public double Beat => GridPhase(Now - Latency, Bar);

    public PulseState Pulse()
    {
        var t = Beat;
        var h = _manifest.Heartbeat;
        double Envelope(double from, double fall)
        {
            var x = (t - from + Bar) % Bar;
            return x < 0.03 ? x / 0.03 : Math.Exp(-(x - 0.03) / fall);
        }
        return new PulseState((long)Math.Floor((Now - Epoch) / Bar), t / Bar, Envelope(h.Lub, 0.16), Envelope(h.Dub, 0.12), Envelope(h.Third, 0.12), Envelope(h.Deep, 0.5));
    }

    // ------------------------------------------------------------------ Medium, room, pause

    public Medium Medium => _medium;

    public void SetMedium(Medium m, double fade = 0.6, OutsideAir? air = null)
    {
        var same = m == _medium;
        if (same && air == _air) return;
        _medium = m;
        _air = air;
        if (_mixer is not { } mixer) return;
        for (var k = 0; k < mixer.Paths.Count; k++)
        {
            var category = (Category)k;
            var to = MediumPaths.Of(m, category);
            var path = mixer.Paths[k];
            var outside = category == Category.Air ? air : null;
            mixer.Ramp(path.Out, outside is { } a ? to.Gain * a.Level : category == Category.Ground ? to.Gain * _contact : to.Gain, fade);
            mixer.Ramp(path.Lowpass.Frequency, outside is { } b ? Math.Min(to.Lowpass, b.Cut) : to.Lowpass, fade);
            mixer.Ramp(path.Bone.Gain!, to.Bone, fade);
            mixer.Ramp(path.Send, to.Room, fade);
        }
        if (!same) Space(MediumPaths.SpaceOf(m), fade);
        var suit = m is Medium.SuitVacuum or Medium.SuitAir;
        mixer.Ramp(mixer.VoiceLow, suit ? 170 : 20, fade);
        mixer.Ramp(mixer.VoiceHigh, suit ? 6800 : MediumPaths.Open, fade);
    }

    public void SetContact(double v)
    {
        if (v == _contact) return;
        _contact = v;
        if (_mixer is { } mixer) mixer.Ramp(mixer.Paths[(int)Category.Ground].Out, MediumPaths.Of(_medium, Category.Ground).Gain * v, 0.05);
    }

    /// <summary>The room that rests gets the new answer, then the inputs cross; the old room rings out.</summary>
    public void Space(SpaceId id, double fade = 0.6)
    {
        if (_mixer is not { } mixer || _rooms[_room] == id) return;
        var before = _room;
        _room ^= 1;
        mixer.Ramp(mixer.RoomIn[before], 0, fade);
        if (id != SpaceId.None)
        {
            if (_rooms[_room] != id) mixer.SetRoom(_room, Spaces.Answer(id));
            mixer.Ramp(mixer.RoomIn[_room], 1, fade);
        }
        else
        {
            mixer.Ramp(mixer.RoomIn[_room], 0, fade);
        }
        _rooms[_room] = id;
    }

    public void SetPaused(bool on)
    {
        if (on == _paused) return;
        _paused = on;
        if (_mixer is not { } mixer) return;
        mixer.Ramp(mixer.PlayGain, on ? 0 : 1, on ? 0.25 : 0.5);
        mixer.Ramp(mixer.PauseCut, on ? 620 : MediumPaths.Open, on ? 0.6 : 1.2);
        mixer.Ramp(mixer.PauseGain, on ? 0.62 : 1, 0.8);
        if (on) HoldVoice();
        else ReleaseVoice();
    }
}
