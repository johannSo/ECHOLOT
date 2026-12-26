using Echolot.Core;
using Echolot.Core.Audio;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Ui;
using Xunit.Abstractions;

namespace Echolot.Tests.Audio;

/// <summary>Situations of the engine that the scene of the browser does not contain.</summary>
public class EngineStateTests(ITestOutputHelper output)
{
    private readonly TaskQueue _tasks = new();
    private readonly FakeFiles _files = new() { Index = """{"one":{"file":"one.ogg","duration":2},"two":{"file":"two.ogg","duration":1},"gone":{"file":"gone.ogg","duration":1}}""" };
    private readonly AudioManifest _manifest = new();
    private readonly List<string> _warnings = [];

    private static float[] Tone(double seconds, double hz, double level) => [.. Enumerable.Range(0, (int)(seconds * Dsp.Rate)).Select(i => (float)(level * Math.Sin(2 * Math.PI * hz * i / Dsp.Rate)))];

    private AudioEngine Engine(ClockSource clock)
    {
        TaskQueue.Current = _tasks;
        void Sound(string path, double seconds, double hz) => _files.Clips[path] = new Clip([Tone(seconds, hz, 0.2)]);
        Sound("voice/one.ogg", 2, 300);
        Sound("voice/two.ogg", 1, 400);
        Sound("audio/music/piece.ogg", 4.8, 1000);
        Sound("audio/music/found.ogg", 1.5, 500);
        Sound("audio/sfx/knock.ogg", 0.2, 100);
        Sound("audio/sfx/hum.ogg", 1, 100);
        _manifest.Music["piece"] = new MusicDef { Loop = true, Bars = 2, Stems = new() { ["base"] = new ClipDef { File = "piece.ogg", End = 4.8, Loop = true, Samples = 230400 } } };
        _manifest.Music["found"] = new MusicDef { Bars = 1, Duck = 0.3, Stems = new() { ["base"] = new ClipDef { File = "found.ogg", End = 1.5 } } };
        _manifest.Sfx["knock"] = new SfxDef { File = "knock.ogg", End = 0.2, Bus = Category.Structure, Group = "test" };
        _manifest.Sfx["hum"] = new SfxDef { File = "hum.ogg", End = 1, Loop = true, Bus = Category.Cabin, Group = "test" };
        _manifest.Sfx["lost"] = new SfxDef { File = "lost.ogg", End = 1, Bus = Category.Cabin, Group = "test" };
        var engine = new AudioEngine(_files, _manifest, new Rng(1), (text, _) => _warnings.Add(text)) { Clock = clock };
        _ = engine.Unlock();
        _tasks.Run();
        return engine;
    }

    /// <summary>Frames of 1/60 s; unless the clock is the game's, the sound is returned.</summary>
    private float[] Run(AudioEngine e, double seconds)
    {
        var frames = (int)Math.Round(seconds * 60);
        var all = new float[frames * 1600];
        for (var i = 0; i < frames; i++)
        {
            e.Tick(1 / 60.0);
            _tasks.Run();
            if (e.Clock != ClockSource.Game) e.Mixer!.Render(all.AsSpan(i * 1600, 1600));
        }
        return [.. all.Where((_, i) => i % 2 == 0)];
    }

    private static double Level(ReadOnlySpan<float> x, double hz)
    {
        double re = 0, im = 0;
        for (var i = 0; i < x.Length; i++)
        {
            re += x[i] * Math.Cos(2 * Math.PI * hz * i / Dsp.Rate);
            im += x[i] * Math.Sin(2 * Math.PI * hz * i / Dsp.Rate);
        }
        return 20 * Math.Log10(2 * Math.Sqrt(re * re + im * im) / x.Length + 1e-9);
    }

    /// <summary>No sound card: time follows the game, lines have their length and end, music has its bar.</summary>
    [Fact]
    public void NoDevice_ClockKeepsRunning()
    {
        using var e = Engine(ClockSource.Game);
        var ended = new List<string>();
        e.OnVoiceEnd = ended.Add;
        Assert.Equal((2, 0), (e.TrackBars("piece"), e.TrackBars("")));
        e.SetMusic("piece");
        var line = e.Voice("one");
        var shot = e.PlayOneShotMusic("found");
        e.Play("knock");
        e.Loop("hum").Set(new LoopSettings { Gain = 1 });
        _tasks.Run();
        Assert.True(e.Running);
        Assert.Equal(2, line.Value, 1e-9);
        Assert.True(e.IsVoicePlaying);
        Run(e, 1.9);
        Assert.Equal(1.9, e.Now, 0.001);
        Assert.Empty(ended);
        Assert.True(shot.IsDone);
        Run(e, 0.3);
        Assert.Equal(["one"], ended);
        Assert.False(e.IsVoicePlaying);
        Run(e, 97.8);
        Assert.Equal(100, e.Now, 0.001);
        Assert.InRange(e.MusicBar, 40.5, 41.7);
        // A frame rate that does not divide 48000 must not make the clock drift.
        for (var i = 0; i < 14400; i++) e.Tick(1 / 144.0);
        Assert.Equal(200, e.Now, 0.001);
        Assert.Empty(_warnings);
        // A device appears: the music goes on in its bar, and the first sound comes at once.
        e.Clock = ClockSource.Output;
        Assert.True(Loudness.Peak(Run(e, 0.5)) > 0.01);
        Assert.Equal(200.5, e.Now, 0.01);
    }

    /// <summary>
    /// The game stands still for 8 s, for example while the driver compiles shaders: in the browser the music goes on, because it is
    /// in memory whole. Here enough of it has to be ready at every moment.
    /// </summary>
    [Fact]
    public void Music_OutlastsAStandstill()
    {
        using var e = Engine(ClockSource.Output);
        e.SetMusic("piece");
        Run(e, 0.1);
        for (var i = 0; i < 12; i++)
        {
            e.Mixer!.Render(new float[2 * 8 * Dsp.Rate]);
            Assert.True(e.Missed == 0, $"standstill {i}: {e.Missed} samples were missing");
            Run(e, 0.1 + 0.3 * i);
        }
        Assert.True(e.MusicBar > 40);
    }

    /// <summary>
    /// WebAudio refuses numbers that are none. A single one that got into a filter would stay there and silence everything until the
    /// end of the session.
    /// </summary>
    [Fact]
    public void BadNumbers_DoNotSilenceTheRest()
    {
        using var e = Engine(ClockSource.Offline);
        e.SetMedium(Medium.Cabin, 0.01);
        var loop = e.Loop("hum", null, new LoopOptions { Pan = true });
        loop.Set(new LoopSettings { Gain = 0.5 });
        Run(e, 0.2);
        foreach (var bad in (double[])[double.NaN, double.PositiveInfinity, double.NegativeInfinity])
        {
            e.Play("knock", new PlayOptions { Gain = bad });
            e.Play("knock", new PlayOptions { Rate = bad });
            e.Play("knock", new PlayOptions { Lowpass = bad });
            e.Play("knock", new PlayOptions { At = bad });
            e.Play("knock", new PlayOptions { From = bad });
            Run(e, 0.3);
            loop.Set(new LoopSettings { Gain = bad, Rate = bad, Lowpass = bad, Pan = bad });
            e.SetMix(bad, bad);
            e.SetMedium(Medium.SuitAir, 0.1, new OutsideAir(bad, bad));
            Run(e, 0.3);
            e.SetMedium(Medium.Cabin, 0.1);
            Assert.All(Run(e, 0.3), x => Assert.True(float.IsFinite(x)));
        }
        loop.Set(new LoopSettings { Gain = 0 });
        Run(e, 2);
        // A direction that is none is no direction, as in the browser; the sound itself is played.
        e.Play("knock", new PlayOptions { Pan = double.NaN });
        Assert.True(Loudness.Peak(Run(e, 0.2)) > 0.05);
        Assert.Single(_warnings);
    }

    /// <summary>Speech lowers the music by 5 dB, at 1500 Hz by up to 11, and gives it back afterwards; a line that is missing changes nothing.</summary>
    [Fact]
    public void Voice_DucksTheMusic()
    {
        using var e = Engine(ClockSource.Offline);
        var ended = new List<string>();
        e.OnVoiceEnd = ended.Add;
        e.SetMusic("piece", new MusicOptions { Fade = 0.01 });
        var before = Level(Run(e, 4).AsSpan(^24000), 1000);
        Assert.Equal(0, e.GetVoiceLevel());
        _ = e.Voice("one");
        var with = Run(e, 1.5);
        var during = Level(with.AsSpan(^24000), 1000);
        Assert.InRange(Level(with.AsSpan(^24000), 300), -25, -8);
        Assert.InRange(e.GetVoiceLevel(), 0.5, 1);
        Run(e, 1);
        Assert.Equal(["one"], ended);
        var after = Level(Run(e, 6).AsSpan(^24000), 1000);
        output.WriteLine($"music {before:0.0} dB, under speech {during - before:0.0} dB, afterwards {after - before:0.00} dB");
        Assert.InRange(during - before, -11.5, -6);
        Assert.Equal(0, after - before, 0.1);

        var missing = e.Voice("gone");
        _tasks.Run();
        Assert.Equal(0, missing.Value);
        var unknown = e.Voice("nobody");
        _tasks.Run();
        Assert.Equal(0, unknown.Value);
        Assert.False(e.IsVoicePlaying);
        Assert.Single(_warnings);
    }

    /// <summary>A second line cuts the first, which then does not report its end. StopVoice leaves nothing.</summary>
    [Fact]
    public void Voice_OnlyOneSpeaks()
    {
        using var e = Engine(ClockSource.Offline);
        var ended = new List<string>();
        e.OnVoiceEnd = ended.Add;
        _ = e.Voice("one");
        Run(e, 0.5);
        _ = e.Voice("two");
        var sound = Run(e, 0.8);
        Assert.True(Level(sound.AsSpan(^9600), 300) < -60);
        Assert.True(Level(sound.AsSpan(^9600), 400) > -25);
        Run(e, 0.5);
        Assert.Equal(["two"], ended);
        _ = e.Voice("one");
        Run(e, 0.5);
        e.StopVoice();
        Assert.True(Loudness.Peak(Run(e, 0.6).AsSpan(^4800).ToArray()) < 1e-3);
        Run(e, 2);
        Assert.Equal(["two"], ended);
    }

    /// <summary>The pause holds a line and goes on just before the place; if nobody wants it any more, it stays away.</summary>
    [Fact]
    public void Pause_HoldsTheLine()
    {
        using var e = Engine(ClockSource.Offline);
        var ended = new List<string>();
        e.OnVoiceEnd = ended.Add;
        _ = e.Voice("one");
        Run(e, 1);
        e.SetPaused(true);
        Run(e, 5);
        Assert.False(e.IsVoicePlaying);
        Assert.Empty(ended);
        e.SetPaused(false);
        Assert.True(e.IsVoicePlaying);
        Run(e, 1.05);
        Assert.Empty(ended);
        Run(e, 0.2);
        Assert.Equal(["one"], ended);

        _ = e.Voice("one");
        Run(e, 1);
        e.SetPaused(true);
        Run(e, 1);
        e.KeepHeld = _ => false;
        e.SetPaused(false);
        Assert.False(e.IsVoicePlaying);
    }

    private sealed class Recordings(AudioEngine e) : IScreen
    {
        public bool Pauses => true;
        public bool KeepHud => false;
        public void Closed() => e.StopVoice();
    }

    /// <summary>In the pause the logbook plays a recording; closed in the middle of it, the story's line goes on.</summary>
    [Fact]
    public void Pause_LineSurvivesARecordingOfTheLogbook()
    {
        // The game brings its own queue; the engine is the one that takes the tasks here.
        var g = new GameCore(new MemoryStorage(), 1);
        using var e = Engine(ClockSource.Offline);
        var ui = new UiState(g);
        g.Events.On<bool>("paused", e.SetPaused);
        var ended = new List<string>();
        e.OnVoiceEnd = ended.Add;
        _ = e.Voice("one");
        Run(e, 1);
        var log = new Recordings(e);
        ui.Push(log);
        Run(e, 1);
        _ = e.Voice("two");
        Run(e, 0.5);
        Assert.True(e.IsVoicePlaying, "the recording does not play");
        ui.Pop(log);
        Assert.True(e.IsVoicePlaying, "the line does not go on");
        Run(e, 1.3);
        Assert.Equal(["one"], ended);
    }

    /// <summary>The same sound at most eight times at once, and again as soon as they have ended.</summary>
    [Fact]
    public void Play_EightAtOnce()
    {
        double Peak(int times, int before)
        {
            using var e = Engine(ClockSource.Offline);
            e.SetMedium(Medium.Cabin, 0.01);
            for (var i = 0; i < before; i++) e.Play("knock");
            Run(e, 1);
            for (var i = 0; i < times; i++) e.Play("knock");
            return Loudness.Peak(Run(e, 0.1));
        }
        var eight = Peak(8, 0);
        output.WriteLine($"one {Peak(1, 0):0.000}, seven {Peak(7, 0):0.000}, eight {eight:0.000}, twenty {Peak(20, 0):0.000}");
        Assert.Equal(eight, Peak(20, 0));
        Assert.NotEqual(eight, Peak(7, 0));
        Assert.InRange(Peak(8, 20) / eight, 0.8, 1.25);
    }

    /// <summary>A file that cannot be loaded is reported once and not asked for again at once; another one is loaded once.</summary>
    [Fact]
    public void Play_ReportsMissingFiles()
    {
        using var e = Engine(ClockSource.Offline);
        var loaded = _files.Loaded;
        for (var i = 0; i < 5; i++)
        {
            e.Play("lost");
            e.Play("knock");
            _tasks.Run();
        }
        Assert.Single(_warnings);
        Assert.Equal(loaded + 2, _files.Loaded);
        e.Play("nothing");
        Assert.Equal(2, _warnings.Count);
    }

    /// <summary>Suspended, time stands still and nothing sounds; afterwards everything goes on.</summary>
    [Fact]
    public void Suspend_StopsTheClock()
    {
        using var e = Engine(ClockSource.Offline);
        e.SetMusic("piece");
        Run(e, 5);
        e.Suspend();
        Run(e, 0.2);
        Assert.False(e.Running);
        var now = e.Now;
        Assert.Equal(0, Loudness.Peak(Run(e, 1)));
        Assert.Equal(now, e.Now);
        e.Resume();
        Assert.True(e.Running);
        Assert.True(Loudness.Peak(Run(e, 1)) > 0.01);
        Assert.Equal(now + 1, e.Now, 0.01);
    }

    /// <summary>Dispose while files are being loaded and while music plays: nothing is left behind and nothing throws.</summary>
    [Fact]
    public void Dispose_AtAnyTime()
    {
        var e = Engine(ClockSource.Offline);
        e.SetMusic("piece");
        _ = e.Voice("one");
        e.Dispose();
        _tasks.Run();
        Assert.Null(e.Mixer);
        Assert.Equal(0, e.Now);
        e.Tick(1);
        e.Play("knock");
        e.SetMedium(Medium.Water);
        e.SetPaused(true);
        e.Dispose();
        var other = Engine(ClockSource.Offline);
        other.SetMusic("piece");
        Run(other, 1);
        other.Dispose();
        Assert.Equal(0, other.Memory.Music);
        Assert.Empty(_warnings);
    }
}
