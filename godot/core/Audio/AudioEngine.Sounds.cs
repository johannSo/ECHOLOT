using Echolot.Core.Game;

namespace Echolot.Core.Audio;

public sealed partial class AudioEngine
{
    /// <summary>The same id sounds at most so many times at once.</summary>
    private const int MostAtOnce = 8;
    /// <summary>A sound that was loaded so much too late (s) is left out.</summary>
    private const double TooLate = 0.7;

    private sealed class Nothing : IShot, ILoop
    {
        public void Set(in LoopSettings p) { }
        public void Stop(double fade) { }
    }

    private static readonly Nothing Silence = new();

    private readonly Dictionary<string, LoopSound> _loops = [];
    private readonly Dictionary<string, int> _lastVariant = [], _atOnce = [];

    private SfxDef? Resolve(string id)
    {
        if (_manifest.Variants.TryGetValue(id, out var variants))
        {
            var k = (int)Math.Floor(_rng.Next() * variants.Length);
            if (variants.Length > 1 && _lastVariant.TryGetValue(id, out var last) && k == last) k = (k + 1) % variants.Length;
            _lastVariant[id] = k;
            id = variants[k];
        }
        if (_manifest.Sfx.TryGetValue(id, out var def)) return def;
        Warn("s:" + id, $"unknown sound {id}");
        return null;
    }

    private sealed class Shot(AudioEngine engine) : IShot
    {
        public Player? Player;
        public Param? Gain;
        public bool Off;

        public void Stop(double fade = 0.2)
        {
            Off = true;
            if (Player is null || engine._mixer is not { } mixer) return;
            mixer.Ramp(Gain!, 0, fade);
            mixer.Stop(Player, engine.Now + fade * 1.6);
        }
    }

    public IShot Play(string id, in PlayOptions o = default)
    {
        var def = Resolve(id);
        if (def is null || !Running) return Silence;
        var n = _atOnce.GetValueOrDefault(id);
        if (n >= MostAtOnce) return Silence;
        _atOnce[id] = n + 1;
        var shot = new Shot(this);
        _ = Play(id, def, o, shot, o.At ?? Now + (o.Delay ?? 0));
        return shot;
    }

    private async GameTask Play(string id, SfxDef def, PlayOptions o, Shot shot, double due)
    {
        var clip = await Load(SfxPath(def), def);
        if (clip is null || shot.Off || _mixer is not { } mixer || (Clock != ClockSource.Offline && Now - due > TooLate))
        {
            _atOnce[id]--;
            return;
        }
        var start = Math.Max(Now, due);
        double level = def.Gain * (o.Gain ?? 1), pan = o.Pan ?? 0, lowpass = o.Lowpass ?? MediumPaths.Open, from = Math.Max(0, o.From ?? 0), rate = Math.Clamp(o.Rate ?? 1, 0.1, 4);
        if (!double.IsFinite(level + rate + start + from))
        {
            // WebAudio throws here. A number that is none would stay in the filters and silence everything from then on.
            Warn("n:" + id, $"{id}: gain {level}, rate {rate}, start {start}, from {from}");
            _atOnce[id]--;
            return;
        }
        shot.Gain = new Param(level);
        if (from > 0)
        {
            shot.Gain.SetAt(0, start, 0);
            shot.Gain.LinearTo(level, start + 0.03, 0);
        }
        shot.Player = new Player(new ClipSource(clip), mixer.Paths[(int)(o.Bus ?? def.Bus)].In)
        {
            Start = start,
            Offset = def.Start + from,
            Rate = new Param(rate),
            Lowpass = lowpass < MediumPaths.Open ? new Biquad(FilterKind.Lowpass, new Param(lowpass), 0.4) : null,
            Gain = shot.Gain,
            Pan = pan != 0 && !double.IsNaN(pan) ? new Param(Math.Clamp(pan, -1, 1)) : null,
            OnEnded = () => _atOnce[id]--,
        };
        Start(shot.Player);
    }

    public ILoop Loop(string id, string? key = null, in LoopOptions o = default)
    {
        key ??= id;
        if (_loops.TryGetValue(key, out var known)) return known;
        if (_mixer is not { } mixer || Resolve(id) is not { } def) return Silence;
        return _loops[key] = new LoopSound(this, key, def, mixer.Paths[(int)(o.Bus ?? def.Bus)].In, o.Phase, o.Pan);
    }

    public void StopAllLoops(double fade = 0.6)
    {
        foreach (var loop in _loops.Values.ToList()) loop.Stop(fade);
    }

    /// <summary>A lasting sound: begins silent, and lets go of its source when it has been silent for a while.</summary>
    private sealed class LoopSound(AudioEngine e, string key, SfxDef def, Bus to, double? phase, bool pan) : ILoop
    {
        private readonly Param _gain = new(0), _cut = new(MediumPaths.Open);
        private readonly Param? _pan = pan ? new Param(0) : null;
        private Param? _speed;
        private Player? _player;
        private double _want, _rate = 1, _lowpass = MediumPaths.Open, _side, _quiet;
        private bool _loading;
        public bool Dead;

        public void Set(in LoopSettings p)
        {
            if (Dead || e._mixer is not { } mixer) return;
            var t = p.T ?? 0.25;
            if (p.Gain is { } gain)
            {
                var v = gain < 0.0008 ? 0 : gain;
                if (Math.Abs(v - _want) > _want * 0.015 + 1e-4 || (v == 0 && _want != 0))
                {
                    _want = v;
                    mixer.Ramp(_gain, def.Gain * v, t);
                    if (v <= 0) _quiet = e.Now;
                    else if (_player is null && !_loading) _ = Begin();
                }
            }
            if (p.Rate is { } rate)
            {
                var v = Math.Clamp(rate, 0.1, 4);
                if (Math.Abs(v - _rate) > 0.004)
                {
                    _rate = v;
                    if (_player is not null) mixer.Ramp(_speed!, v, 0.3);
                }
            }
            if (p.Lowpass is { } lowpass)
            {
                var v = Math.Clamp(lowpass, 20, MediumPaths.Open);
                if (Math.Abs(v - _lowpass) > _lowpass * 0.02)
                {
                    _lowpass = v;
                    mixer.Ramp(_cut, v, t);
                }
            }
            if (p.Pan is { } side && _pan is not null && Math.Abs(side - _side) > 0.02)
            {
                _side = side;
                mixer.Ramp(_pan, Math.Clamp(side, -1, 1), 0.12);
            }
        }

        private async GameTask Begin()
        {
            _loading = true;
            var clip = await e.Load(SfxPath(def), def);
            _loading = false;
            if (clip is null || Dead || _player is not null || _want <= 0 || e._mixer is null) return;
            double length = def.End - def.Start, at = e.Now + 0.02;
            // Signals run on the grid of bars.
            var offset = def.Group == "signal" ? e.GridPhase(at, length) : (phase ?? e._rng.Next() * 0.9) * length;
            _speed = new Param(_rate);
            _player = new Player(new ClipSource(clip, def.Start, def.End), to)
            {
                Start = at, Offset = def.Start + offset, Rate = _speed, Lowpass = new Biquad(FilterKind.Lowpass, _cut, 0.4), Gain = _gain, Pan = _pan,
            };
            e.Start(_player);
        }

        public void Tick(double now)
        {
            if (_player is null || _want != 0 || now - _quiet <= 2.5) return;
            e._mixer!.Stop(_player);
            _player = null;
        }

        public void Stop(double fade = 0.4)
        {
            if (Dead || e._mixer is not { } mixer) return;
            Dead = true;
            mixer.Ramp(_gain, 0, fade);
            if (_player is not null) mixer.Stop(_player, e.Now + fade * 1.6 + 0.05);
            _player = null;
            if (e._loops.TryGetValue(key, out var now) && now == this) e._loops.Remove(key);
        }
    }
}
