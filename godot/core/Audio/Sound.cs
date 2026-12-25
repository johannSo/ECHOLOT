using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Audio;

/// <summary>
/// Port of src/audio/director.ts: the sound direction, system "sound". Listens to state and events of the game and conducts
/// <see cref="Audio.Score"/>, <see cref="Audio.Foley"/>, <see cref="ActionSounds"/> and <see cref="Audio.Heart"/>. Nobody else
/// plays anything: whatever shall be heard is sent as an event (docs/ENGINE.md). Sound.Events holds what follows from which.
/// </summary>
public sealed partial class Sound : ISound, IDisposable
{
    private readonly GameCore g;
    private readonly IAudioEngine e;
    private readonly GameEar _ear;
    private readonly Listeners _listeners;
    private readonly HashSet<string> _loaded = [];
    private double _actionT, _scoreT, _lastT, _womb;
    private bool _recovering;

    /// <param name="rng">Not the generator of the game: the sound draws from it in every frame, and the story must not depend on that.</param>
    /// <param name="ear">Other readings than those of the game (tests).</param>
    public Sound(GameCore game, IAudioEngine engine, Rng rng, GameEar? ear = null)
    {
        g = game;
        e = engine;
        _ear = ear ?? new GameEar(game);
        // The visible beat belongs to one game; the browser version loads its page again.
        ResetBeat();
        Score = new Score(g, e, _ear, rng);
        Foley = new Foley(g, e, _ear, rng);
        Action = new ActionSounds(g, e, Foley, _ear, rng);
        Heart = new Heart(e);
        _listeners = new Listeners(g.Events);
        ApplySettings();
        e.KeepHeld = _ear.Says;
        Listen();
        _ = Unlock();
    }

    public string Name => "sound";
    public IAudioEngine Engine => e;
    public Score Score { get; }
    public Foley Foley { get; }
    public Heart Heart { get; }
    public ActionSounds Action { get; }

    /// <summary>Here no gesture of the player is needed first, as in a browser.</summary>
    private async GameTask Unlock()
    {
        if (!await e.Unlock()) return;
        Need("ui");
        Need("signal", id => id.StartsWith("pulse_", StringComparison.Ordinal) || id == "rx_loop");
    }

    private void Need(string group, Func<string, bool>? filter = null)
    {
        if (!e.Running || !_loaded.Add(group)) return;
        _ = e.Preload(group, filter);
    }

    private void ApplySettings() => e.SetVolumes(new Volumes(g.Settings.Master, g.Settings.Music, g.Settings.Sfx, g.Settings.Voice));

    // ---------- For radio, Listener and story ----------

    public void PreloadVoice(IReadOnlyList<string> ids) => _ = e.PreloadVoice(ids);
    public GameTask<double> Voice(string id) => e.Voice(id);
    public void StopVoice() => e.StopVoice();
    /// <summary>One beat of the Listener. Mostly it has long been planned.</summary>
    public void Pulse(int voices, double level) => Heart.Pulse(voices, level * Score.Beat);
    public void Knocks(in DVec3 pos) => Action.Knocks(pos);

    // ---------- Frame ----------

    /// <param name="dt">0 in the pause.</param>
    public void Update(double dt)
    {
        // Before the beat is looked at: without a sound card this moves the clock.
        e.Tick(g.RealDt);
        var heard = _ear.Tone ? 0 : _ear.Level;
        Heart.Lock(g.Time, dt, heard > 0.02);
        if (!e.Running) return;
        var real = Math.Min(0.25, Math.Max(0, e.Now - _lastT));
        _lastT = e.Now;
        _uiT += g.RealDt;

        Score.Fight = Action.Heat;
        _scoreT += real;
        if (_scoreT >= 0.1)
        {
            Score.Update(_scoreT);
            _scoreT = 0;
        }

        var playing = !g.Paused;
        var world = playing ? dt : 0;
        (Heart.Solo, Heart.SoloVoices) = Score.Heart ?? (0, 1);
        Heart.Mute = Score.Silent;
        Heart.Update(playing ? heard * Score.Beat : 0, _ear.Voices, g.World.Ref.Id);

        Foley.Choir = Score.Choir;
        Foley.Charging = Action.Charge;
        Foley.Hiss = _ear.Tone ? Action.Hiss : -1;
        Foley.Update(world, Score.Ambience);

        Action.Frame(world);
        _actionT += world;
        if (_actionT >= 0.05)
        {
            Action.Update(_actionT, Score.Ambience);
            _actionT = 0;
        }

        // Inside the mother: runs on the same bars as everything else
        if (Score.Womb != _womb)
        {
            _womb = Score.Womb;
            e.Loop("womb_loop").Set(new LoopSettings { Gain = _womb, Lowpass = MediumPaths.Open });
        }
        if (g.Mode == "flight") Need("ship");
        var recovering = _ear.Recovering;
        if (_recovering && !recovering) Score.Release();
        _recovering = recovering;
    }

    private static void ResetBeat()
    {
        Rhythm.Shift = 0;
        Rhythm.Loose = 1;
    }

    /// <summary>Ends listening; the engine belongs to whoever made it.</summary>
    public void Dispose()
    {
        _listeners.Dispose();
        ResetBeat();
    }
}

/// <summary>Subscriptions that end together.</summary>
public sealed class Listeners(Events events) : IDisposable
{
    private readonly List<Action> _off = [];

    /// <summary>With a payload; the event is ignored without one.</summary>
    public void On<T>(string name, Action<T> handler) => _off.Add(events.On(name, payload =>
    {
        if (payload is T typed) handler(typed);
    }));

    public void On(string name, Action handler) => _off.Add(events.On(name, _ => handler()));

    public void Dispose()
    {
        foreach (var off in _off) off();
        _off.Clear();
    }
}
