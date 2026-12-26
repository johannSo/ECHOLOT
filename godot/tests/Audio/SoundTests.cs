using Echolot.Core;
using Echolot.Core.Audio;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Xunit.Abstractions;
using static Echolot.Tests.ActionKit;

namespace Echolot.Tests.Audio;

/// <summary>What only the port knows: settings, interface, the generator of the sound, memory.</summary>
public sealed class SoundTests(ITestOutputHelper output) : IDisposable
{
    /// <summary>The next test on this thread finds the beat as it was.</summary>
    public void Dispose() => Rhythm.Reset();

    /// <summary>Remembers ids and makes nothing new when a sound is played.</summary>
    private sealed class Quiet(GameCore g) : SilentEngine(g), IShot
    {
        public readonly List<string> Played = new(4096);
        public override IShot Play(string id, in PlayOptions o = default)
        {
            Played.Add(id);
            return this;
        }
        public void Stop(double fade = 0.2) { }
    }

    [Fact]
    public void Settings_ChangeTheVolumeAtOnce()
    {
        var g = new GameCore(new MemoryStorage(), 1);
        g.Settings.Music = 0.3;
        using var engine = new AudioEngine(new FakeFiles(), new AudioManifest(), new Rng(1));
        using var sound = new Sound(g, engine, new Rng(1));
        Assert.Equal(new Volumes(0.9, 0.3, 0.8, 1), engine.GetVolumes());
        (g.Settings.Master, g.Settings.Music, g.Settings.Sfx, g.Settings.Voice) = (0.5, 0, 0.25, 0.75);
        g.Events.Emit("settings", g.Settings);
        Assert.Equal(new Volumes(0.5, 0, 0.25, 0.75), engine.GetVolumes());
    }

    /// <summary>At most every 70 ms, but what is pressed is always heard. In real time: the menu stops the game.</summary>
    [Fact]
    public void Interface_IsNotHeardMoreOftenThanEvery70Ms()
    {
        var g = new GameCore(new MemoryStorage(), 1);
        var engine = new Quiet(g);
        using var sound = g.Add(new Sound(g, engine, new Rng(1)));
        g.SetMode("menu");
        g.Paused = true;
        for (var i = 0; i < 60; i++)
        {
            g.Step(1 / 60.0);
            sound.UiMove();
        }
        // Every fifth frame of 16.7 ms
        Assert.Equal(12, engine.Played.Count(id => id == "ui_move"));
        sound.UiSelect();
        sound.UiSelect();
        Assert.Equal(2, engine.Played.Count(id => id == "ui_select"));
        sound.UiBack();
        Assert.DoesNotContain("ui_back", engine.Played);
        for (var i = 0; i < 5; i++) g.Step(1 / 60.0);
        sound.UiBack();
        Assert.Contains("ui_back", engine.Played);
    }

    /// <summary>The story must run the same with any sound: it leaves the generator of the game alone.</summary>
    [Fact]
    public void Sound_LeavesTheRandomNumbersOfTheGameAlone()
    {
        uint Next(bool withSound)
        {
            var b = OnFoot("ligeia");
            if (withSound) b.G.Add(new Sound(b.G, new Quiet(b.G), new Rng(5)));
            b.G.Get<Storm>("storm")!.Begin(Off(b, 34, 14));
            b.Tick(60);
            return (uint)(b.G.Rng.Next() * uint.MaxValue);
        }
        Assert.Equal(Next(false), Next(true));
    }

    /// <summary>The visible beat belongs to one game: what the sound of the last one did to it must not go on in the next.</summary>
    [Fact]
    public void NewGame_BeginsWithTheBeatOfTheBrowserVersion()
    {
        Rhythm.Shift = 0.7;
        Rhythm.Loose = 0.2;
        _ = new GameCore(new MemoryStorage(), 1);
        Assert.Equal((0.0, 1.0), (Rhythm.Shift, Rhythm.Loose));
    }

    /// <summary>On foot, in flight, in a fight and in a storm: no new object in any frame in which nothing begins.</summary>
    [Fact]
    public void Update_AllocatesNothing()
    {
        Measure("on foot", OnFoot("candor"), _ => { });
        Measure("flight", OnFoot("candor"), b =>
        {
            b.Eva.Active = false;
            b.G.SetMode("flight");
        });
        Measure("fight", OnFoot("candor"), b =>
        {
            var m = b.G.Get<Machines>("machines")!;
            var p = Off(b, 25, 0);
            m.Spawn(new MachineOrder("m", "mars", 2, At: () => p));
            m.Wake("m");
        });
        Measure("storm", OnFoot("ligeia"), b => b.G.Get<Storm>("storm")!.Begin(Off(b, 34, 14)));
    }

    private void Measure(string what, StoryBench b, Action<StoryBench> prepare)
    {
        using var sound = new Sound(b.G, new Quiet(b.G), new Rng(1));
        prepare(b);
        for (var i = 0; i < 300; i++) Frame();
        long sum = 0;
        var frames = 0;
        for (var i = 0; i < 1500; i++)
        {
            var bytes = Frame();
            sum += bytes;
            if (bytes > 0) frames++;
        }
        output.WriteLine($"{what}: {sum} bytes in {frames} of 1500 frames");
        Assert.Equal(0, sum);

        long Frame()
        {
            b.Step();
            var before = GC.GetAllocatedBytesForCurrentThread();
            sound.Update(Dt);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
    }
}
