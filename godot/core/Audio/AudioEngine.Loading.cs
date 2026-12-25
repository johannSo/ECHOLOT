using System.Diagnostics;
using Echolot.Core.Game;

namespace Echolot.Core.Audio;

public sealed partial class AudioEngine
{
    /// <summary>Bytes of unpacked sounds that may stay in memory.</summary>
    private const long SfxBudget = 80_000_000;
    /// <summary>A file that could not be loaded is not asked for again for so many seconds.</summary>
    private const double Patience = 30;
    /// <summary>Samples of music that are ready before a piece starts.</summary>
    private const int FirstFill = 48000;

    private sealed class Entry
    {
        public required GameTask<Clip?> Task;
        public Clip? Clip;
        public double Used;
    }

    private sealed record Prepared(GameTask<MusicStream?[]> Task, long Offset);

    private readonly Dictionary<string, Entry> _cache = [];
    private readonly Dictionary<string, double> _missing = [];
    private readonly Dictionary<string, Func<int, float[]>> _made = [];
    /// <summary>Pieces that are open and filled, but do not play yet.</summary>
    private readonly Dictionary<string, Prepared> _prepared = [];
    /// <summary>Pieces that play.</summary>
    private readonly List<MusicStream> _streams = [];

    public int Busy { get; private set; }

    private static string MusicPath(ClipDef d) => "audio/music/" + d.File;
    private static string SfxPath(ClipDef d) => "audio/sfx/" + d.File;
    private static double WallClock => (double)Stopwatch.GetTimestamp() / Stopwatch.Frequency;

    /// <summary>A sound, whole. Null if it could not be loaded.</summary>
    private GameTask<Clip?> Load(string path, ClipDef? def)
    {
        if (_mixer is null) return GameTask.FromResult<Clip?>(null);
        if (_cache.TryGetValue(path, out var known))
        {
            known.Used = Now;
            return known.Task;
        }
        if (_missing.TryGetValue(path, out var until) && WallClock < until) return GameTask.FromResult<Clip?>(null);
        var entry = new Entry { Task = null!, Used = Now };
        _cache[path] = entry;
        entry.Task = LoadNow(path, def, entry);
        return entry.Task;
    }

    private async GameTask<Clip?> LoadNow(string path, ClipDef? def, Entry entry)
    {
        Busy++;
        try
        {
            var make = def is not null && _made.TryGetValue(def.File, out var m) ? m : null;
            var clip = await _files.Run(() => make is not null ? new Clip([make(Dsp.Rate)]) : _files.Clip(path, def?.Samples ?? 0, def?.Seam));
            entry.Clip = clip;
            Trim();
            return clip;
        }
        catch (Exception e)
        {
            Failed(path, e);
            if (_cache.TryGetValue(path, out var now) && now == entry) _cache.Remove(path);
            return null;
        }
        finally
        {
            Busy--;
        }
    }

    private void Failed(string path, Exception e)
    {
        if (!_disposed && e is not StageCancelled) Warn(path, $"cannot load {path}", e);
        _missing[path] = WallClock + Patience;
    }

    /// <summary>Lets go of the sounds that have not been used for the longest time. What plays holds its samples itself.</summary>
    private void Trim()
    {
        var sum = _cache.Values.Sum(e => e.Clip?.Bytes ?? 0);
        if (sum < SfxBudget) return;
        foreach (var (path, entry) in _cache.Where(e => e.Value.Clip is not null).OrderBy(e => e.Value.Used).ToList())
        {
            if (sum < SfxBudget * 0.8) break;
            sum -= entry.Clip!.Bytes;
            _cache.Remove(path);
        }
    }

    public void Define(string id, Category bus, Func<int, float[]> make)
    {
        var file = "made:" + id;
        _made[file] = make;
        _manifest.Sfx[id] = new SfxDef { File = file, Bus = bus, Group = "made" };
    }

    public AudioMemory Memory => new(
        _streams.Sum(s => s.Bytes) + _prepared.Values.Sum(p => p.Task is { IsDone: true, IsFailed: false } t ? t.Value.Sum(s => s?.Bytes ?? 0) : 0),
        _cache.Values.Sum(e => e.Clip?.Bytes ?? 0), _cache.Count + _streams.Count + _prepared.Count, _loops.Count);

    public async GameTask Preload(string group, Func<string, bool>? filter = null)
    {
        if (_mixer is null) return;
        var jobs = new List<GameTask>();
        if (group == "stinger")
        {
            foreach (var m in _manifest.Music.Values) if (m.Duck > 0) foreach (var s in m.Stems.Values) jobs.Add(Load(MusicPath(s), s));
        }
        else if (_manifest.Music.TryGetValue(group, out var music))
        {
            if (music.Duck > 0) foreach (var s in music.Stems.Values) jobs.Add(Load(MusicPath(s), s));
            else jobs.Add(Prepare(group, 0));
        }
        else
        {
            foreach (var (id, s) in _manifest.Sfx) if (s.Group == group && filter?.Invoke(id) != false) jobs.Add(Load(SfxPath(s), s));
        }
        await GameTask.All(jobs);
    }

    public void Unload(string group)
    {
        foreach (var s in _manifest.Sfx.Values) if (s.Group == group) _cache.Remove(SfxPath(s));
    }

    // ------------------------------------------------------------------ Music: streams instead of whole recordings

    /// <summary>Opens a piece so that it can start at once. A stream plays only once.</summary>
    private GameTask<MusicStream?[]> Prepare(string id, long offset)
    {
        if (_prepared.TryGetValue(id, out var known))
        {
            if (known.Offset == offset) return known.Task;
            DropWhenDone(known.Task);
        }
        var task = Open(id, offset);
        _prepared[id] = new Prepared(task, offset);
        return task;
    }

    /// <summary>The streams of all stems, in the order of the manifest. Whoever asks owns them.</summary>
    private GameTask<MusicStream?[]> Take(string id, long offset)
    {
        var task = Prepare(id, offset);
        _prepared.Remove(id);
        return task;
    }

    private async GameTask<MusicStream?[]> Open(string id, long offset)
    {
        var def = _manifest.Music[id];
        var jobs = def.Stems.Values.Select(s => OpenStem(s, def.Loop, offset)).ToArray();
        await GameTask.All(jobs);
        return [.. jobs.Select(j => j.Value)];
    }

    private async GameTask<MusicStream?> OpenStem(ClipDef s, bool loop, long offset)
    {
        var path = MusicPath(s);
        if (_missing.TryGetValue(path, out var until) && WallClock < until) return null;
        Busy++;
        try
        {
            var offline = Clock == ClockSource.Offline;
            return await _files.Run(() =>
            {
                var reader = _files.Open(path);
                try
                {
                    var stream = new MusicStream(reader, s.Samples > 0 ? s.Samples : reader.Samples, loop, offset, loop ? s.Seam : null) { Offline = offline };
                    stream.Fill(FirstFill);
                    return stream;
                }
                catch
                {
                    reader.Dispose();
                    throw;
                }
            });
        }
        catch (Exception e)
        {
            Failed(path, e);
            return null;
        }
        finally
        {
            Busy--;
        }
    }

    private static void Drop(MusicStream?[] streams)
    {
        foreach (var s in streams) s?.Dispose();
    }

    private static void DropWhenDone(GameTask<MusicStream?[]> task) => task.Finally(() =>
    {
        if (!task.IsFailed) Drop(task.Value);
    });

    /// <summary>Lets go of pieces that wait and that nobody wants any more.</summary>
    private void TrimMusic()
    {
        foreach (var (id, ready) in _prepared.ToList())
        {
            if (id == _next || id == _wanted) continue;
            _prepared.Remove(id);
            DropWhenDone(ready.Task);
        }
    }

    /// <summary>Samples of music that came too late from the disk since the beginning.</summary>
    public long Missed => _missed + _streams.Sum(s => s.Missed);
    private long _missed;

    private void Release(IEnumerable<MusicStream> streams)
    {
        foreach (var s in streams)
        {
            _missed += s.Missed;
            _streams.Remove(s);
            s.Dispose();
        }
    }

    /// <summary>Asks a loading thread for more music where it runs short. Without output nobody listens, so nothing is unpacked.</summary>
    private void FeedStreams()
    {
        if (Clock != ClockSource.Output) return;
        foreach (var s in _streams) if (!s.Asked && s.WantsMore) _ = Feed(s);
    }

    private async GameTask Feed(MusicStream stream)
    {
        stream.Asked = true;
        try
        {
            await _files.Run(() =>
            {
                stream.Fill();
                return true;
            });
            stream.Asked = false;
        }
        catch (Exception e) when (e is not StageCancelled)
        {
            // It stays asked: a broken file is not tried again and again. The piece goes on in silence.
            Warn("stream", "music breaks off", e);
        }
    }
}
