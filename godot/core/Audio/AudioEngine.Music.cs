using Echolot.Core.Game;

namespace Echolot.Core.Audio;

public sealed partial class AudioEngine
{
    private sealed class Track
    {
        public required string Id;
        public required double At;
        public readonly Param Fade = new(0), Out = new(1);
        public readonly Dictionary<string, Param> Stems = [];
        public readonly List<Player> Players = [];
        public readonly List<MusicStream> Streams = [];
    }

    private sealed class Layer
    {
        public readonly Param Gain = new(0);
        public Player? Player;
        public double Want, Quiet;
        public bool Busy;
    }

    private sealed record Scene(string Id, Player Player, Param Gain, double Duck);

    private Track? _track;
    private int _musicToken;
    private string? _wanted, _next;
    private Dictionary<string, double> _stemWish = [];
    private double _level = 1, _openness = 1;
    private readonly Dictionary<string, Layer> _layers = [];
    private readonly List<Scene> _shots = [];

    public int TrackBars(string id) => _manifest.TrackBars(id);
    public string? MusicId => _wanted;
    public IReadOnlyList<string> Scenes => [.. _shots.Select(s => s.Id)];
    public double MusicBar => _track is { } t ? Math.Max(0, (Now - t.At) / Bar) : 0;

    public void Prefetch(string? id)
    {
        if (id == _next) return;
        _next = id;
        if (id is not null && _mixer is not null && _manifest.Music.ContainsKey(id)) Prepare(id, 0);
        TrimMusic();
    }

    public void SetMusic(string? id, MusicOptions o = default)
    {
        if (o.Stems is not null) foreach (var (stem, gain) in o.Stems) SetStem(stem, gain, o.Fade ?? 2);
        if (id == _wanted || _mixer is null) return;
        _wanted = id;
        var token = ++_musicToken;
        var fade = o.Fade ?? 2 * Bar;
        _stemWish = o.Stems is null ? [] : new Dictionary<string, double>(o.Stems);
        if (id is null)
        {
            FadeOut(fade, Now);
            return;
        }
        if (!_manifest.Music.TryGetValue(id, out var def))
        {
            Warn("m:" + id, $"unknown music {id}");
            return;
        }
        _ = Begin(id, def, fade, (o.From ?? 0) % def.Bars * Bar, token);
    }

    private async GameTask Begin(string id, MusicDef def, double fade, double offset, int token)
    {
        var streams = await Take(id, (long)Math.Round(offset * Dsp.Rate));
        if (_mixer is not { } mixer || token != _musicToken || streams.All(s => s is null))
        {
            Drop(streams);
            return;
        }
        var at = NextBar(0.08);
        FadeOut(fade, at);
        var track = new Track { Id = id, At = at };
        track.Fade.SetAt(0, at, 0);
        if (fade < 0.05) track.Fade.SetAt(1, at, 0);
        else track.Fade.Follow(FadeIn, at, fade, 0);
        var i = 0;
        foreach (var name in def.Stems.Keys)
        {
            if (streams[i++] is not { } stream) continue;
            var gain = new Param(_stemWish.TryGetValue(name, out var wish) ? wish : name == "base" ? 1 : 0);
            var player = new Player(stream, mixer.Track) { Start = at, Gain = gain, Fade = track.Fade, Out = track.Out };
            track.Stems[name] = gain;
            track.Players.Add(player);
            track.Streams.Add(stream);
            _streams.Add(stream);
            Start(player);
        }
        _track = track;
        TrimMusic();
    }

    private void FadeOut(double fade, double at)
    {
        if (_track is not { } track || _mixer is not { } mixer) return;
        _track = null;
        mixer.Ramp(track.Out, 0, fade * 0.95, at);
        var end = at + fade * 1.9 + 0.1;
        foreach (var player in track.Players) mixer.Stop(player, end);
        After(end - Now + 0.1, () =>
        {
            Release(track.Streams);
            TrimMusic();
        });
    }

    public void SetStem(string stem, double gain, double fade = 1.5)
    {
        if (_stemWish.TryGetValue(stem, out var wish) && wish == gain) return;
        _stemWish[stem] = gain;
        if (_track is { } track && track.Stems.TryGetValue(stem, out var p)) _mixer?.Ramp(p, gain, fade);
    }

    public void SetMix(double level, double open, double seconds = 2.5)
    {
        if (_mixer is not { } mixer)
        {
            _level = level;
            _openness = open;
            return;
        }
        if (Math.Abs(level - _level) > 0.004)
        {
            _level = level;
            mixer.Ramp(mixer.LevelGain, level, seconds);
        }
        if (Math.Abs(open - _openness) > 0.004)
        {
            _openness = open;
            mixer.Ramp(mixer.OpenCut, open > 0.985 ? MediumPaths.Open : 320 * Math.Pow(2, open * 5.6), seconds);
        }
    }

    public void SetLayer(string id, double gain, double seconds = 2.4)
    {
        if (_mixer is not { } mixer || !_manifest.Layers.TryGetValue(id, out var def)) return;
        if (!_layers.TryGetValue(id, out var layer))
        {
            if (gain < 0.01) return;
            _layers[id] = layer = new Layer();
        }
        if (gain < 0.01) gain = 0;
        if (Math.Abs(gain - layer.Want) > 0.02 || (gain == 0 && layer.Want != 0))
        {
            layer.Want = gain;
            mixer.Ramp(layer.Gain, gain, seconds);
            if (gain == 0) layer.Quiet = Now;
        }
        if (gain > 0 && layer.Player is null && !layer.Busy) _ = BeginLayer(layer, def);
    }

    private async GameTask BeginLayer(Layer layer, LayerDef def)
    {
        layer.Busy = true;
        var clip = await Load(MusicPath(def), def);
        layer.Busy = false;
        if (clip is null || layer.Player is not null || layer.Want == 0 || _mixer is not { } mixer) return;
        layer.Player = new Player(new ClipSource(clip, def.Start, def.End), mixer.Layers) { Start = NextBar(0.05), Offset = def.Start, Gain = layer.Gain };
        Start(layer.Player);
    }

    /// <summary>A layer that has been silent for a while lets go of its source.</summary>
    private void RestLayers(double now)
    {
        foreach (var layer in _layers.Values)
        {
            if (layer.Player is null || layer.Want != 0 || now - layer.Quiet <= 9) continue;
            _mixer!.Stop(layer.Player);
            layer.Player = null;
        }
    }

    public async GameTask PlayOneShotMusic(string id, OneShotOptions o = default)
    {
        if (!_manifest.Music.TryGetValue(id, out var def))
        {
            Warn("m:" + id, $"unknown music {id}");
            return;
        }
        if (_mixer is null) return;
        // One-shots are short and stay in memory whole; scenes are streamed.
        var from = (o.From ?? 0) * Bar;
        var stem = def.Stems.Values.First();
        SampleSource? source;
        MusicStream? stream = null;
        if (def.Duck > 0)
        {
            var clip = await Load(MusicPath(stem), stem);
            source = clip is null ? null : new ClipSource(clip);
        }
        else
        {
            var streams = await Take(id, (long)Math.Round(from * Dsp.Rate));
            source = stream = streams[0];
            foreach (var other in streams.Skip(1)) other?.Dispose();
        }
        if (source is null || _mixer is not { } mixer)
        {
            stream?.Dispose();
            return;
        }
        var ended = new GameTask();
        var at = def.Duck > 0 ? Now + 0.02 : NextBar(0.06);
        var gain = new Param(o.Gain ?? 1);
        var player = new Player(source, mixer.Shots) { Start = at, Offset = from, Gain = gain, OnEnded = ended.Resolve };
        var scene = new Scene(id, player, gain, def.Duck);
        if (stream is not null) _streams.Add(stream);
        Start(player);
        _shots.Add(scene);
        mixer.Ramp(mixer.ShotDuck, DuckLevel(), def.Duck > 0 ? 0.4 : 1.6, at);
        await ended;
        _shots.Remove(scene);
        if (stream is not null) Release([stream]);
        if (_mixer is null) return;
        mixer.Ramp(mixer.ShotDuck, DuckLevel(), 3);
        TrimMusic();
    }

    private double DuckLevel()
    {
        double level = 1;
        foreach (var s in _shots) level = Math.Min(level, s.Duck);
        return level;
    }

    public void StopOneShots(double fade = 0.6)
    {
        if (_mixer is not { } mixer) return;
        foreach (var s in _shots)
        {
            mixer.Ramp(s.Gain, 0, fade);
            mixer.Stop(s.Player, Now + fade * 1.6);
        }
    }
}
