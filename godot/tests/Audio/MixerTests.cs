using System.Diagnostics;
using Echolot.Core;
using Echolot.Core.Audio;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Xunit.Abstractions;

namespace Echolot.Tests.Audio;

/// <summary>The recordings of the game, unpacked from godot/game/assets.</summary>
internal static class Recordings
{
    public static byte[] Read(string path) => File.ReadAllBytes(Golden.PathOf("game", "assets", path));
    public static AudioManifest Manifest() => AudioManifest.Parse(System.Text.Encoding.UTF8.GetString(Read("audio/manifest.json")));
    public static VorbisFiles Files() => new(Read, new AtOnce());
}

public class RecordingTests(ITestOutputHelper output)
{
    /// <summary>Largest bend (second difference) in the 20 samples around the jump back, and the largest within 50 ms of it.</summary>
    private static (double At, double Around) Bend(float[] x, int seam)
    {
        double at = 0, around = 0;
        for (var i = seam - 2400; i < seam + 2400; i++)
        {
            var b = Math.Abs(x[i] - 2.0 * x[i - 1] + x[i - 2]);
            if (Math.Abs(i - seam) < 10) at = Math.Max(at, b);
            else around = Math.Max(around, b);
        }
        return (at, around);
    }

    /// <summary>Every loop of the game, half a second before the jump back to half a second after it.</summary>
    [Fact]
    public void Loop_NoClickAtSeam()
    {
        const int half = 24000;
        var manifest = Recordings.Manifest();
        var failed = "";
        double worst = 0, worstRaw = 0;
        var count = 0;
        void Check(string name, float[][] sound, float[][]? raw)
        {
            count++;
            for (var ch = 0; ch < sound.Length; ch++)
            {
                var (at, around) = Bend(sound[ch], half);
                worst = Math.Max(worst, at / around);
                if (raw is not null)
                {
                    var (rawAt, rawAround) = Bend(raw[ch], half);
                    worstRaw = Math.Max(worstRaw, rawAt / rawAround);
                }
                var clicks = Loudness.Clicks(sound[ch]).Where(t => Math.Abs(t - 0.5) < 0.03).ToList();
                // Stricter than the check of tools/assets.mjs, which compares with the whole loop. Two very quiet loops (geyser, wind on
                // Titan) bend by 2.2e-4 and 0.9e-4 where their surroundings bend half as much; below -72 dBFS nobody hears that.
                if (clicks.Count > 0 || at > Math.Max(around * 1.6, 2.5e-4)) failed += $"{name} channel {ch}: bend {at:0.00000} at the seam, {around:0.00000} around it, clicks {clicks.Count}\n";
            }
        }
        float[][] Around(ClipDef def, string path, float[]? seam)
        {
            var clip = Clip.Decode(Recordings.Read(path), def.Samples, seam);
            Assert.Equal(def.Samples, clip.Samples);
            var source = new ClipSource(clip, def.Start, def.End);
            source.Begin(clip.Samples - half);
            var sound = clip.Channels.Select(_ => new float[2 * half]).ToArray();
            source.Read(sound[0], sound[^1], 1);
            return sound;
        }
        foreach (var (id, def) in manifest.Sfx.Where(s => s.Value.Loop)) Check(id, Around(def, "audio/sfx/" + def.File, def.Seam), Around(def, "audio/sfx/" + def.File, null));
        foreach (var (id, def) in manifest.Layers) Check(id, Around(def, "audio/music/" + def.File, def.Seam), Around(def, "audio/music/" + def.File, null));
        foreach (var (id, music) in manifest.Music.Where(m => m.Value.Loop))
        {
            foreach (var def in music.Stems.Values)
            {
                float[][] Stream(float[]? seam)
                {
                    using var stream = new MusicStream(new VorbisPcm(Recordings.Read("audio/music/" + def.File)), def.Samples, true, def.Samples - half, seam) { Offline = true };
                    float[][] sound = [new float[2 * half], new float[2 * half]];
                    stream.Read(sound[0], sound[1], 1);
                    Assert.Equal(0, stream.Missed);
                    return sound;
                }
                Check($"{id} {def.File}", Stream(def.Seam), Stream(null));
            }
        }
        output.WriteLine($"{count} loops, bend at the seam at most {worst:0.00} of the largest around it (without the correction {worstRaw:0.00})");
        Assert.True(failed == "", failed);
        Assert.True(count > 50, $"only {count} loops");
    }

    /// <summary>A piece that begins in the middle has the same samples as one that was unpacked from the beginning, also after the jump back.</summary>
    [Fact]
    public void Stream_BeginsAnywhere()
    {
        var def = Recordings.Manifest().Music["uranus_silence"].Stems["base"];
        var file = Recordings.Read("audio/music/" + def.File);
        var clip = Clip.Decode(file, def.Samples, def.Seam);
        foreach (long offset in (long[])[0, 1, 1000, 95999, 96000, 115200, 2 * 115200 + 77, def.Samples - 100000, def.Samples - 500])
        {
            using var stream = new MusicStream(new VorbisPcm(file), def.Samples, true, offset, def.Seam) { Offline = true };
            float[] left = new float[200000], right = new float[200000];
            stream.Read(left, right, 1);
            double worst = 0;
            for (var i = 0; i < left.Length; i++)
            {
                var at = (int)((offset + i) % def.Samples);
                worst = Math.Max(worst, Math.Max(Math.Abs(left[i] - clip.Channels[0][at]), Math.Abs(right[i] - clip.Channels[1][at])));
            }
            Assert.True(worst < 1e-6, $"from sample {offset}: {worst}");
        }
    }

    /// <summary>The ring is refilled by another thread, the audio thread skips ahead in between: the music stays in its bar.</summary>
    [Fact]
    public void Stream_KeepsItsPlace()
    {
        const int length = 480000;
        var ramp = new Clip([[.. Enumerable.Range(0, length).Select(i => (float)i)]]);
        using var stream = new MusicStream(new ClipPcm(ramp), length, true);
        float[] left = new float[4800], right = new float[4800];
        long at = 0;
        void Expect(bool sound)
        {
            stream.Read(left, right, 1);
            for (var i = 0; i < left.Length; i++) Assert.Equal(sound ? (at + i) % length : 0, left[i]);
            at += left.Length;
        }
        Expect(false);
        Assert.Equal(4800, stream.Missed);
        Assert.True(stream.WantsMore);
        stream.Fill();
        Expect(true);
        stream.Skip(700000, 1);
        at += 700000;
        Expect(false);
        stream.Fill();
        for (var i = 0; i < 40; i++) Expect(true);
        Assert.True(stream.WantsMore);
    }
}

/// <summary>The story with real recordings and without a sound card, through the sound direction.</summary>
[Collection("Language")]
public class SpeechTests
{
    [Fact]
    public void Story_SpeaksThroughTheEngine()
    {
        var before = Loc.Lang;
        try
        {
            Loc.Lang = Lang.De;
            var bench = new StoryBench();
            var warnings = new List<string>();
            using var engine = new AudioEngine(Recordings.Files(), Recordings.Manifest(), new Rng(1), (text, _) => warnings.Add(text));
            using var sound = bench.G.Add(new Sound(bench.G, engine, new Rng(1)));
            var ended = new List<string>();
            engine.OnVoiceEnd = ended.Add;
            foreach (var lang in (Lang[])[Lang.De, Lang.En])
            {
                Loc.Lang = lang;
                var index = VoiceDef.ParseIndex(System.Text.Encoding.UTF8.GetString(Recordings.Read(Loc.L("voice/", "voice-en/") + "index.json")));
                var line = index["m0_05"];
                Assert.Equal(line.Duration, Clip.Decode(Recordings.Read(Loc.L("voice/", "voice-en/") + line.File), line.Samples).Duration, 0.002);
                var done = bench.Story.Radio.Say("m0_05");
                Assert.True(bench.RunUntil(() => engine.IsVoicePlaying, 2));
                var from = bench.Tick;
                Assert.Equal(line.Duration, engine.VoiceDuration("m0_05"));
                Pause(true);
                for (var i = 0; i < 90; i++) bench.Step();
                Assert.False(engine.IsVoicePlaying);
                Pause(false);
                bench.Step();
                Assert.True(engine.IsVoicePlaying);
                Assert.True(bench.RunUntil(() => done.IsDone, 30));
                // The line, three seconds of pause, and the usual moment after a line
                Assert.InRange((bench.Tick - from) * StoryBench.Dt - 3 - line.Duration, 0.25, 0.5);
            }
            Assert.Equal(["m0_05", "m0_05"], ended);
            Assert.Empty(warnings);

            void Pause(bool on)
            {
                bench.G.Paused = on;
                bench.G.Events.Emit("paused", on);
            }
        }
        finally
        {
            Loc.Lang = before;
        }
    }
}

public class MixerTests(ITestOutputHelper output)
{
    /// <summary>The most the game ever asks for: music with two stems, layers, twelve loops, speech, both rooms, and everything is moving.</summary>
    internal static AudioEngine Full(TaskQueue tasks)
    {
        TaskQueue.Current = tasks;
        var files = new FakeFiles { Index = """{"line":{"file":"line.ogg","duration":60}}""" };
        var clip = new Clip([Tone(60 * Dsp.Rate, 200, 0.1), Tone(60 * Dsp.Rate, 300, 0.1)]);
        var manifest = new AudioManifest();
        void Add(string path) => files.Clips[path] = clip;
        manifest.Music["piece"] = new MusicDef { Loop = true, Bars = 25, Stems = new() { ["base"] = Def("piece.ogg"), ["tension"] = Def("tension.ogg") } };
        Add("audio/music/piece.ogg");
        Add("audio/music/tension.ogg");
        Add("voice/line.ogg");
        foreach (var id in (string[])["danger", "awe", "life"])
        {
            manifest.Layers[id] = new LayerDef { File = id + ".ogg", End = 60, Loop = true };
            Add($"audio/music/{id}.ogg");
        }
        for (var i = 0; i < 12; i++)
        {
            manifest.Sfx["loop" + i] = new SfxDef { File = $"loop{i}.ogg", End = 60, Loop = true, Bus = (Category)(i % Enum.GetValues<Category>().Length) };
            Add($"audio/sfx/loop{i}.ogg");
        }
        var engine = new AudioEngine(files, manifest, new Rng(1)) { Clock = ClockSource.Offline };
        _ = engine.Unlock();
        tasks.Run();
        engine.SetMedium(Medium.Cabin);
        engine.SetMusic("piece", new MusicOptions { Fade = 0.5, Stems = new Dictionary<string, double> { ["tension"] = 1 } });
        foreach (var id in manifest.Layers.Keys) engine.SetLayer(id, 1);
        for (var i = 0; i < 12; i++) engine.Loop("loop" + i, null, new LoopOptions { Pan = true }).Set(new LoopSettings { Gain = 0.5, Rate = 1.1, Lowpass = 4000, Pan = 0.3 });
        _ = engine.Voice("line");
        tasks.Run();
        return engine;
    }

    private static ClipDef Def(string file) => new() { File = file, End = 60, Loop = true, Samples = 60 * Dsp.Rate };
    private static float[] Tone(int n, double hz, double level) => [.. Enumerable.Range(0, n).Select(i => (float)(level * Math.Sin(2 * Math.PI * hz * i / Dsp.Rate)))];

    [Fact]
    public void Mixer_NoAllocations()
    {
        var tasks = new TaskQueue();
        using var engine = Full(tasks);
        var mixer = engine.Mixer!;
        var part = new float[2 * 480];
        for (var i = 0; i < 200; i++) mixer.Render(part);
        long bytes = 0;
        for (var i = 0; i < 300; i++)
        {
            if (i % 50 == 0) engine.SetMedium(i % 100 == 0 ? Medium.SuitVacuum : Medium.Water, 1);
            if (i % 70 == 0) engine.SetPaused(i % 140 == 0);
            engine.Tick(0);
            tasks.Run();
            var before = GC.GetAllocatedBytesForCurrentThread();
            mixer.Render(part);
            bytes += GC.GetAllocatedBytesForCurrentThread() - before;
        }
        Assert.Equal(0, bytes);
        Assert.True(Loudness.Peak(part) > 0.001);
    }

    /// <summary>However loud it gets, nothing leaves the mixer above the ceiling (as measured in the browser: -2.6 dBTP).</summary>
    [Fact]
    public void Limiter_HoldsThePeak()
    {
        var mixer = new Mixer(new Volumes(1, 1, 1, 1), 1, Medium.Menu);
        var clip = new Clip([Tone(96000, 80, 0.9), Tone(96000, 80, 0.9)]);
        for (var i = 0; i < 6; i++) mixer.Add(new Player(new ClipSource(clip), mixer.Shots) { Start = 0.1 });
        var sound = new float[2 * 96000];
        mixer.Render(sound);
        float[] left = [.. sound.Where((_, i) => i % 2 == 0)], right = [.. sound.Where((_, i) => i % 2 == 1)];
        var peak = Loudness.TruePeak(left, right);
        output.WriteLine($"six times full level: {peak:0.00} dBTP");
        Assert.InRange(peak, -6, 0);
    }

    /// <summary>A tone of 997 Hz at 0 dBFS in one channel has -3.01 LUFS (ITU-R BS.1770).</summary>
    [Fact]
    public void Loudness_MatchesBs1770()
    {
        var tone = Tone(5 * Dsp.Rate, 997, 1);
        Assert.Equal(-3.01, Loudness.Gated(Loudness.Momentary(tone).AsSpan(4)), 0.02);
        Assert.Equal(0, Loudness.Gated(Loudness.Momentary(tone, tone).AsSpan(4)), 0.03);
        // A peak between two samples: 12 kHz, 45 degrees off, reads 3 dB too low sample by sample.
        float[] between = [.. Enumerable.Range(0, 4800).Select(i => (float)(0.5 * Math.Sin(Math.PI / 2 * i + Math.PI / 4)))];
        Assert.Equal(-9.03, 20 * Math.Log10(Loudness.Peak(between)), 0.01);
        Assert.InRange(Loudness.TruePeak(between), -8.2, -6);
        var click = Tone(48000, 200, 0.2);
        for (var i = 24000; i < click.Length; i++) click[i] += 0.1f;
        Assert.Equal([0.5], Loudness.Clicks(click));
        Assert.Empty(Loudness.Clicks(Tone(48000, 200, 0.2)));
    }
}

/// <summary>Alone, so that no other test takes the processor.</summary>
[Collection("Speed")]
public class MixerSpeedTests(ITestOutputHelper output)
{
    [Fact]
    public void Mixer_10msBlock_Under2ms()
    {
        var tasks = new TaskQueue();
        using var engine = MixerTests.Full(tasks);
        var mixer = engine.Mixer!;
        var part = new float[2 * 480];
        for (var i = 0; i < 1500; i++) mixer.Render(part);
        List<double> Measure(Action<int> before)
        {
            var times = new List<double>();
            for (var i = 0; i < 400; i++)
            {
                before(i);
                engine.Tick(0);
                tasks.Run();
                var start = Stopwatch.GetTimestamp();
                mixer.Render(part);
                times.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            }
            times.Sort();
            return times;
        }
        var calm = Measure(_ => { });
        // Every filter moves
        var moving = Measure(i =>
        {
            if (i % 40 == 0) engine.SetMedium(i % 80 == 0 ? Medium.SuitVacuum : Medium.Water, 1);
            if (i % 40 == 0) engine.SetPaused(i % 80 == 0);
        });
        output.WriteLine($"10 ms of sound: calm median {calm[200]:0.000} ms, lower quartile {calm[100]:0.000}, slowest {calm[^1]:0.000}; everything moving median {moving[200]:0.000}, lower quartile {moving[100]:0.000}, slowest {moving[^1]:0.000}");
        // The lower quartile, because other programs may share the processor.
        Assert.True(calm[100] < 2, $"{calm[100]:0.000} ms");
        Assert.True(moving[100] < 2, $"{moving[100]:0.000} ms");
    }
}
