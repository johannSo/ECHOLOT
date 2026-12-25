namespace Echolot.Core.Audio;

/// <summary>Room for the single buses next to the sum, for measurements: left and right each.</summary>
public sealed class MixerTaps(int samples)
{
    public readonly float[][] Music = [new float[samples], new float[samples]];
    /// <summary>Sounds and interface together.</summary>
    public readonly float[][] Sfx = [new float[samples], new float[samples]];
    public readonly float[][] Voice = [new float[samples], new float[samples]];
    /// <summary>Samples written so far.</summary>
    public int At;
}

/// <summary>What one category of sounds goes through: medium (lowpass, bones, level) and its share in the room.</summary>
public sealed class CategoryPath
{
    public readonly Bus In = new();
    public required Biquad Lowpass { get; init; }
    public required Biquad Bone { get; init; }
    public required Param Out { get; init; }
    public required Param Send { get; init; }
}

/// <summary>
/// The sound graph of src/audio/AudioEngine.ts with fixed wiring, in blocks of 128 samples like WebAudio:
/// <code>
///   pieces of music ─ openness (lowpass) ─ level ─┐
///   layers danger/awe/life ───────────────────────┤ shotDuck ─┐
///   scenes, one-shots ───────────────────────────────────────── ┴ dip for speech ─ voiceDuck ─ pause ─ music ─┐
///   sounds ─ category (medium) ┬ dry ─ sfxDuck ┬ pause ─ sfx ─────────────────────────────────────────────────┼─ master ─ limiter
///                              └ room A/B ─────┘                                                              │
///   interface ─ ui ───────────────────────────────────────────────────────────────────────────────────────────┤
///   speech ─ (helmet, radio) ─ meter ─ voice ─────────────────────────────────────────────────────────────────┘
/// </code>
/// The game thread never touches what sounds: it puts commands into a list, and the audio thread carries them out before the next
/// block. Render allocates nothing.
/// </summary>
public sealed class Mixer
{
    private const double Openest = MediumPaths.Open;
    private const int MostPlayers = 256;

    private enum Op { Cancel, Set, Linear, Approach, Curve, Add, Stop, Room }

    private struct Command
    {
        public Op Op;
        public object Target;
        public object? Extra;
        public double A, B, C;
    }

    // ---- between the threads
    private readonly Lock _gate = new();
    /// <summary>Held while time moves on: normally only the audio thread takes it.</summary>
    private readonly Lock _turn = new();
    private List<Command> _asked = new(256), _doing = new(256);
    private long _frame;
    private volatile bool _standing;

    // ---- values the engine moves
    public Param MasterGain { get; }
    public Param MusicGain { get; }
    public Param SfxGain { get; }
    public Param UiGain { get; }
    public Param VoiceGain { get; }
    public Param VoiceDuck { get; } = new(1);
    public Param VoiceDip { get; } = new(0);
    public Param ShotDuck { get; } = new(1);
    public Param PauseCut { get; } = new(Openest);
    public Param PauseGain { get; } = new(1);
    public Param OpenCut { get; } = new(Openest);
    public Param LevelGain { get; }
    public Param SfxDuck { get; } = new(1);
    /// <summary>What comes through the ground hardly gives way to speech: one jumps after the blows of the hammer.</summary>
    public Param GroundDuck { get; } = new(1);
    public Param PlayGain { get; } = new(1);
    public Param VoiceLow { get; } = new(20);
    public Param VoiceHigh { get; } = new(Openest);
    public IReadOnlyList<Param> RoomIn { get; } = [new(0), new(0)];
    public IReadOnlyList<CategoryPath> Paths => _paths;

    // ---- where players go
    public Bus Track { get; } = new();
    public Bus Layers { get; } = new();
    public Bus Shots { get; } = new();
    public Bus Speech { get; } = new();

    // ---- the audio thread's
    private readonly CategoryPath[] _paths;
    private readonly Convolver[] _rooms = [new(Spaces.Longest), new(Spaces.Longest)];
    private readonly Bus[] _roomBus = [new(), new()];
    private readonly Bus _ducked = new(), _ground = new(), _play = new(), _ui = new(), _send = new(), _roomSum = new(), _master = new();
    private readonly Biquad _open, _dip, _pause, _voiceHp, _voiceLp;
    private readonly Limiter _limiter = new();
    private readonly List<Player> _players = new(MostPlayers);
    private readonly PlayerScratch _scratch = new();
    /// <summary>The last 1024 samples of speech, for the meter.</summary>
    private readonly float[] _spoken = new float[1024];
    private int _spokenAt;
    /// <summary>What is left of the last block, if fewer samples were asked for.</summary>
    private int _rest;
    /// <summary>Part of a sample left over by the last Skip, so that the clock does not drift.</summary>
    private double _skipped;

    public Mixer(Volumes volume, double level, Medium medium)
    {
        MasterGain = new Param(volume.Master);
        MusicGain = new Param(volume.Music * MusicTrim);
        SfxGain = new Param(volume.Sfx);
        UiGain = new Param(volume.Sfx);
        VoiceGain = new Param(volume.Voice);
        LevelGain = new Param(level);
        _open = new Biquad(FilterKind.Lowpass, OpenCut, 0.3);
        _dip = new Biquad(FilterKind.Peaking, new Param(1500), 0.55, VoiceDip);
        _pause = new Biquad(FilterKind.Lowpass, PauseCut, 0.5);
        _voiceHp = new Biquad(FilterKind.Highpass, VoiceLow, 0.5);
        _voiceLp = new Biquad(FilterKind.Lowpass, VoiceHigh, 0.5);
        _paths = [.. Enum.GetValues<Category>().Select(k =>
        {
            var path = MediumPaths.Of(medium, k);
            return new CategoryPath
            {
                Lowpass = new Biquad(FilterKind.Lowpass, new Param(path.Lowpass), 0.5),
                Bone = new Biquad(FilterKind.Peaking, new Param(140), 0.8, new Param(path.Bone)),
                Out = new Param(path.Gain),
                Send = new Param(path.Room),
            };
        })];
    }

    /// <summary>Brings the quietly mixed pieces to the level of sounds and speech.</summary>
    public const double MusicTrim = 1.25;

    /// <summary>Time of the next block (s). Like currentTime of an AudioContext.</summary>
    public double Now => (double)Volatile.Read(ref _frame) / Dsp.Rate;
    /// <summary>Time stands still and nothing sounds.</summary>
    public bool Standing
    {
        get => _standing;
        set => _standing = value;
    }

    // ------------------------------------------------------------------ Game thread

    private void Ask(in Command c)
    {
        lock (_gate) _asked.Add(c);
    }

    public void Cancel(Param p, double at) => Ask(new Command { Op = Op.Cancel, Target = p, A = at });
    public void Set(Param p, double value, double at) => Ask(new Command { Op = Op.Set, Target = p, A = value, B = at });
    public void Linear(Param p, double value, double at) => Ask(new Command { Op = Op.Linear, Target = p, A = value, B = at });
    public void Curve(Param p, float[] curve, double at, double duration) => Ask(new Command { Op = Op.Curve, Target = p, Extra = curve, A = at, B = duration });
    private void Approach(Param p, double value, double at, double timeConstant) => Ask(new Command { Op = Op.Approach, Target = p, A = value, B = at, C = timeConstant });

    /// <summary>
    /// Exponential approach; after `seconds` about 95 % of the way is done. Begins at the present value, so it never clicks.
    /// Numbers that are none (WebAudio throws) are ignored: they would stay in the filters and silence everything from then on.
    /// </summary>
    public void Ramp(Param p, double value, double seconds, double at = 0)
    {
        if (!double.IsFinite(value + seconds + at)) return;
        var t = Math.Max(at, Now);
        Cancel(p, t);
        Approach(p, value, t, Math.Max(0.004, seconds / 3));
    }

    public void Add(Player player) => Ask(new Command { Op = Op.Add, Target = player });
    /// <summary>at 0 = at once</summary>
    public void Stop(Player player, double at = 0) => Ask(new Command { Op = Op.Stop, Target = player, A = at });
    /// <summary>Gives one of the two rooms its answer. It should be silent then.</summary>
    public void SetRoom(int room, RoomAnswer answer) => Ask(new Command { Op = Op.Room, Target = _rooms[room], Extra = answer });

    /// <summary>Loudness of speech right now (root mean square over 21 ms). The audio thread may be writing: that does not matter for a lamp.</summary>
    public double SpeechLevel()
    {
        double s = 0;
        foreach (var x in _spoken) s += x * x;
        return Math.Sqrt(s / _spoken.Length);
    }

    /// <summary>
    /// Without a sound card: time moves on, sounds reach their end and values their goal, but nothing is calculated.
    /// </summary>
    public void Skip(double seconds)
    {
        if (_standing || seconds <= 0) return;
        lock (_turn)
        {
            _skipped += seconds * Dsp.Rate;
            var count = (long)_skipped;
            _skipped -= count;
            Obey();
            for (var i = _players.Count - 1; i >= 0; i--)
            {
                _players[i].Skip(_frame, count);
                if (_players[i].Ended) _players.RemoveAt(i);
            }
            _rest = 0;
            Volatile.Write(ref _frame, _frame + count);
        }
    }

    // ------------------------------------------------------------------ Audio thread

    private void Obey()
    {
        lock (_gate)
        {
            if (_asked.Count == 0) return;
            (_asked, _doing) = (_doing, _asked);
        }
        foreach (var c in _doing)
        {
            switch (c.Op)
            {
                case Op.Cancel: ((Param)c.Target).Cancel(c.A, _frame); break;
                case Op.Set: ((Param)c.Target).SetAt(c.A, c.B, _frame); break;
                case Op.Linear: ((Param)c.Target).LinearTo(c.A, c.B, _frame); break;
                case Op.Approach: ((Param)c.Target).Approach(c.A, c.B, c.C, _frame); break;
                case Op.Curve: ((Param)c.Target).Follow((float[])c.Extra!, c.A, c.B, _frame); break;
                case Op.Add: _players.Add((Player)c.Target); break;
                case Op.Stop: ((Player)c.Target).Stop = c.A; break;
                case Op.Room: ((Convolver)c.Target).Load((RoomAnswer)c.Extra!); break;
            }
        }
        _doing.Clear();
    }

    /// <summary>Fills left and right in turn with what comes next. Any length.</summary>
    public void Render(Span<float> stereo, MixerTaps? taps = null)
    {
        lock (_turn)
        {
            if (_standing)
            {
                stereo.Clear();
                return;
            }
            for (var i = 0; i < stereo.Length;)
            {
                if (_rest == 0)
                {
                    RenderBlock(taps);
                    _rest = Dsp.Block;
                }
                var n = Math.Min(_rest, (stereo.Length - i) / 2);
                var from = Dsp.Block - _rest;
                for (var k = 0; k < n; k++)
                {
                    stereo[i + 2 * k] = _master.Left[from + k];
                    stereo[i + 2 * k + 1] = _master.Right[from + k];
                }
                _rest -= n;
                i += 2 * n;
            }
        }
    }

    private void RenderBlock(MixerTaps? taps)
    {
        Obey();
        var frame = _frame;
        Track.Clear();
        Layers.Clear();
        Shots.Clear();
        Speech.Clear();
        foreach (var path in _paths) path.In.Clear();
        _master.Clear();
        for (var i = _players.Count - 1; i >= 0; i--)
        {
            _players[i].Render(frame, _scratch);
            if (_players[i].Ended) _players.RemoveAt(i);
        }
        Music(frame);
        Tap(taps?.Music, taps, Track);
        Sounds(frame, taps);
        Voice(frame);
        Tap(taps?.Voice, taps, Speech);
        if (taps is not null) taps.At += Dsp.Block;
        _master.Apply(MasterGain, frame, _scratch.A);
        _limiter.Process(_master);
        Volatile.Write(ref _frame, frame + Dsp.Block);
    }

    private static void Tap(float[][]? to, MixerTaps? taps, Bus bus)
    {
        if (to is null || bus.Silent) return;
        var n = Math.Min(Dsp.Block, to[0].Length - taps!.At);
        if (n <= 0) return;
        Dsp.Add(to[0].AsSpan(taps.At, n), bus.Left.AsSpan(0, n));
        Dsp.Add(to[1].AsSpan(taps.At, n), bus.Right.AsSpan(0, n));
    }

    private void Music(long frame)
    {
        Span<float> a = _scratch.A, b = _scratch.B;
        _open.Process(Track, frame, a, b);
        Track.Apply(LevelGain, frame, a);
        Track.Add(Layers);
        Track.Apply(ShotDuck, frame, a);
        Track.Add(Shots);
        _dip.Process(Track, frame, a, b);
        Track.Apply(VoiceDuck, frame, a);
        _pause.Process(Track, frame, a, b);
        Track.Apply(PauseGain, frame, a);
        Track.Apply(MusicGain, frame, a);
        _master.Add(Track);
    }

    private void Sounds(long frame, MixerTaps? taps)
    {
        Span<float> a = _scratch.A, b = _scratch.B;
        _ducked.Clear();
        _ground.Clear();
        _play.Clear();
        _ui.Clear();
        _roomSum.Clear();
        for (var k = 0; k < _paths.Length; k++)
        {
            var path = _paths[k];
            var bus = path.In;
            path.Lowpass.Process(bus, frame, a, b);
            path.Bone.Process(bus, frame, a, b);
            bus.Apply(path.Out, frame, a);
            (((Category)k) switch
            {
                Category.Ui => _ui,
                Category.Signal or Category.Radio => _play,
                Category.Ground => _ground,
                _ => _ducked,
            }).Add(bus);
            if (bus.Silent) continue;
            _send.CopyFrom(bus);
            _send.Apply(path.Send, frame, a);
            _roomSum.Add(_send);
        }
        for (var i = 0; i < _rooms.Length; i++)
        {
            _roomBus[i].CopyFrom(_roomSum);
            _roomBus[i].Apply(RoomIn[i], frame, a);
            _rooms[i].Process(_roomBus[i]);
            _ducked.Add(_roomBus[i]);
        }
        _ducked.Apply(SfxDuck, frame, a);
        _ground.Apply(GroundDuck, frame, a);
        _play.Add(_ducked);
        _play.Add(_ground);
        _play.Apply(PlayGain, frame, a);
        _play.Apply(SfxGain, frame, a);
        _ui.Apply(UiGain, frame, a);
        _master.Add(_play);
        _master.Add(_ui);
        Tap(taps?.Sfx, taps, _play);
        Tap(taps?.Sfx, taps, _ui);
    }

    private void Voice(long frame)
    {
        Span<float> a = _scratch.A, b = _scratch.B;
        _voiceHp.Process(Speech, frame, a, b);
        _voiceLp.Process(Speech, frame, a, b);
        for (var i = 0; i < Dsp.Block; i++) _spoken[_spokenAt + i] = 0.5f * (Speech.Left[i] + Speech.Right[i]);
        _spokenAt = (_spokenAt + Dsp.Block) & (_spoken.Length - 1);
        Speech.Apply(VoiceGain, frame, a);
        _master.Add(Speech);
    }
}
