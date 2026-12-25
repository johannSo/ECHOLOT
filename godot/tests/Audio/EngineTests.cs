using System.Text.Json;
using Echolot.Core.Audio;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Xunit.Abstractions;

namespace Echolot.Tests.Audio;

/// <summary>Files that exist only in memory; `Missing` fail to load.</summary>
internal sealed class FakeFiles : IAudioFiles
{
    public Dictionary<string, Clip> Clips = [];
    public string Index = "{}";
    public IWorkRunner Runner = new AtOnce();
    public int Loaded;

    public string Text(string path) => path.EndsWith("index.json") ? Index : throw new FileNotFoundException(path);

    public Clip Clip(string path, int samples, float[]? seam)
    {
        Loaded++;
        return Clips.TryGetValue(path, out var clip) ? clip : throw new FileNotFoundException(path);
    }

    public IPcmReader Open(string path) => new ClipPcm(Clip(path, 0, null));
    public GameTask<T> Run<T>(Func<T> work) => Runner.Run(work);
}

/// <summary>The whole engine: against the engine of the browser version, and in the situations that only the port knows.</summary>
public class EngineTests(ITestOutputHelper output)
{
    private readonly TaskQueue _tasks = new();

    /// <summary>
    /// 11 s with music, layers, speech, pause, rooms and media, calculated by the real AudioEngine in the browser
    /// (goldens/audioengine.json.gz). The same calls at the same times must give the same samples on every bus.
    /// </summary>
    [Fact]
    public void Scene_MatchesTheWebEngine()
    {
        var data = Golden.Load("audioengine");
        var stepFrames = data.GetProperty("stepFrames").GetInt32();
        var every = data.GetProperty("every").GetInt32();
        var script = data.Items("script").ToList();
        var steps = script[^1][0].GetInt32();
        var files = new FakeFiles { Index = data.GetProperty("voices").GetRawText().Replace(".webm", ".ogg") };
        foreach (var sound in data.GetProperty("sounds").EnumerateObject())
        {
            var path = sound.Name.Replace(".webm", ".ogg");
            files.Clips[path.StartsWith("voice/") ? path : "audio/" + path] = AudioGolden.Sound(sound.Value);
        }
        var manifest = AudioManifest.Parse(data.GetProperty("manifest").GetRawText().Replace(".webm", ".ogg"));
        TaskQueue.Current = _tasks;
        var warnings = new List<string>();
        using var engine = new AudioEngine(files, manifest, new Rng(7), (text, _) => warnings.Add(text)) { Clock = ClockSource.Offline };
        _ = engine.Unlock();
        _tasks.Run();
        Assert.Equal(data.D("epoch"), engine.Epoch, 1e-12);

        var total = steps * stepFrames;
        var taps = new MixerTaps(total);
        var sum = new float[2 * total];
        var notes = new List<(int Step, string What)>();
        var now = 0;
        var levels = new List<double>();
        engine.OnVoiceEnd = id => notes.Add((now, $"voiceEnd {id}"));
        IShot? shot = null;
        for (var step = 0; step < steps; step++)
        {
            now = step;
            engine.Tick(0);
            _tasks.Run();
            foreach (var call in script) if (call[0].GetInt32() == step) Do(engine, call, ref shot, what => notes.Add((now, what)));
            _tasks.Run();
            if (step % 10 == 0) levels.AddRange([engine.GetVoiceLevel(), engine.MusicBar]);
            // The browser reports the end of a sound at once, not with the next step.
            for (var at = 0; at < stepFrames; at += Dsp.Block)
            {
                engine.Mixer!.Render(sum.AsSpan(2 * (step * stepFrames + at), 2 * Dsp.Block), taps);
                engine.NoticeEnds();
                _tasks.Run();
            }
        }
        Assert.Empty(warnings);
        var web = data.Items("notes").Select(n => (Step: n[0].GetInt32(), What: $"{n[1].GetString()} {n[2]}")).OrderBy(n => n.What, StringComparer.Ordinal).ToList();
        notes.Sort((a, b) => string.CompareOrdinal(a.What, b.What));
        output.WriteLine(string.Join(", ", notes));
        Assert.Equal(web.Select(n => n.What), notes.Select(n => n.What));
        for (var i = 0; i < web.Count; i++) Assert.InRange(notes[i].Step - web[i].Step, -1, 1);

        var both = new float[][] { new float[total], new float[total] };
        for (var i = 0; i < total; i++) (both[0][i], both[1][i]) = (sum[2 * i], sum[2 * i + 1]);
        float[][][] buses = [both, taps.Music, taps.Sfx, taps.Voice];
        string[] names = ["master", "music", "sfx", "voice"];
        var failed = "";
        for (var i = 0; i < 8; i++)
        {
            var expected = data.GetProperty("out")[i].Floats();
            var actual = buses[i / 2][i % 2];
            double worst = 0, energy = 0, off = 0;
            var at = 0;
            for (var k = 0; k < expected.Length; k++)
            {
                double d = Math.Abs(expected[k] - actual[k * every]);
                energy += expected[k] * expected[k];
                off += d * d;
                if (d > worst) (worst, at) = (d, k);
            }
            var line = $"{names[i / 2]} {i % 2}: difference {10 * Math.Log10(off / energy + 1e-20):0.0} dB below the sound, at most {worst:0.0e0} in step {(double)at * every / stepFrames:0.0}";
            output.WriteLine(line);
            // The music gets louder again when the browser notices the end of a short piece: up to 1.9e-3 lie between two of its own runs.
            if (worst > (i < 4 ? 2.5e-3 : 2e-4)) failed += line + "\n";
        }
        var meter = data.Items("levels").Select(x => x.GetDouble()).ToList();
        for (var i = 0; i < meter.Count; i++) if (Math.Abs(meter[i] - levels[i]) > 2e-3) failed += $"{(i % 2 == 0 ? "voice level" : "bar")} in step {i / 2 * 10}: {levels[i]} instead of {meter[i]}\n";
        Assert.True(failed == "", failed);
    }

    private static void Do(AudioEngine e, JsonElement call, ref IShot? shot, Action<string> note)
    {
        double? Get(JsonElement o, string key) => o.ValueKind == JsonValueKind.Object && o.TryGetProperty(key, out var v) ? v.GetDouble() : null;
        double A(int i) => call[i + 2].GetDouble();
        string S(int i) => call[i + 2].GetString()!;
        Category? Bus(JsonElement o) => o.TryGetProperty("bus", out var b) ? Enum.Parse<Category>(b.GetString()!, true) : null;
        switch (call[1].GetString())
        {
            case "end": break;
            case "setVolumes": e.SetVolumes(new Volumes(call[2].D("master"), call[2].D("music"), call[2].D("sfx"), call[2].D("voice"))); break;
            case "setMedium":
                var medium = Enum.GetValues<Medium>().Single(m => MediumPaths.IdOf(m) == S(0));
                e.SetMedium(medium, A(1), call[4].ValueKind == JsonValueKind.Null ? null : new OutsideAir(call[4][0].GetDouble(), call[4][1].GetDouble()));
                break;
            case "setMusic":
                var stems = call[3].TryGetProperty("stems", out var all) ? all.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetDouble()) : null;
                e.SetMusic(call[2].GetString(), new MusicOptions { Fade = Get(call[3], "fade"), From = Get(call[3], "from"), Stems = stems });
                break;
            case "loop":
                var o = call[4];
                var p = call[5];
                e.Loop(S(0), S(1), new LoopOptions { Phase = Get(o, "phase"), Pan = o.TryGetProperty("pan", out _), Bus = Bus(o) })
                    .Set(new LoopSettings { Gain = Get(p, "gain"), Rate = Get(p, "rate"), Lowpass = Get(p, "lowpass"), Pan = Get(p, "pan"), T = Get(p, "t") });
                break;
            case "play":
                var q = call[3];
                shot = e.Play(S(0), new PlayOptions
                {
                    Gain = Get(q, "gain"), Rate = Get(q, "rate"), Pan = Get(q, "pan"), Delay = Get(q, "delay"), Lowpass = Get(q, "lowpass"), From = Get(q, "from"), Bus = Bus(q),
                });
                break;
            case "stopShot": shot!.Stop(0.2); break;
            case "voice": _ = Speak(e, S(0), Get(call[3], "gain") ?? 1, note); break;
            case "playOneShotMusic": _ = OneShot(e, S(0), new OneShotOptions { Gain = Get(call[3], "gain") }, note); break;
            case "setLayer": e.SetLayer(S(0), A(1), A(2)); break;
            case "setStem": e.SetStem(S(0), A(1), A(2)); break;
            case "setMix": e.SetMix(A(0), A(1), A(2)); break;
            case "setContact": e.SetContact(A(0)); break;
            case "setPaused": e.SetPaused(call[2].GetBoolean()); break;
            case "stopVoice": e.StopVoice(); break;
            case "stopOneShots": e.StopOneShots(A(0)); break;
            case "stopAllLoops": e.StopAllLoops(A(0)); break;
            default: throw new ArgumentException(call[1].GetString());
        }
    }

    private static async GameTask Speak(AudioEngine e, string id, double gain, Action<string> note) => note(FormattableString.Invariant($"voice {await e.Voice(id, gain)}"));

    private static async GameTask OneShot(AudioEngine e, string id, OneShotOptions o, Action<string> note)
    {
        await e.PlayOneShotMusic(id, o);
        note("oneShotEnd " + id);
    }
}
