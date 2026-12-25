using System.Diagnostics;
using Echolot.Core.Game;
using Echolot.Core.Audio;
using Echolot.Core.Story;
using Echolot.Game.AudioOut;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Checks;

/// <summary>
/// The whole way of the sound with real files: threads, streams, output, end. Works without a sound card, because Godot then plays
/// into nothing in real time. On a computer with loudspeakers it is heard: a piece of music, a line, a loop and some knocks, then
/// half a minute of the game itself on the Moon.
/// </summary>
public sealed class SoundPlays : Check
{
    private readonly List<string> _warnings = [];

    private MixerOutput Open()
    {
        var output = new MixerOutput(1, (text, error) => _warnings.Add($"{text} {error?.Message}")) { Name = "Output" };
        _ = output.Engine.Unlock();
        Root.AddChild(output);
        return output;
    }

    /// <summary>Frames in real time; returns how long they took.</summary>
    private async Task<double> Frames(MixerOutput output, double seconds, TaskQueue tasks, Action? each = null)
    {
        var clock = Stopwatch.StartNew();
        var last = 0.0;
        while (clock.Elapsed.TotalSeconds < seconds)
        {
            await Root.ToSignal(Root.GetTree(), SceneTree.SignalName.ProcessFrame);
            TaskQueue.Current = tasks;
            output.Engine.Tick(clock.Elapsed.TotalSeconds - last);
            last = clock.Elapsed.TotalSeconds;
            tasks.Run();
            each?.Invoke();
            System.Threading.Thread.Sleep(2);
        }
        return clock.Elapsed.TotalSeconds;
    }

    protected override async Task Run()
    {
        var before = MixerOutput.UseDummy;
        MixerOutput.UseDummy = true;
        try
        {
            await Listen();
            await Vanish();
            await Repeat();
            await PlayTheGame();
        }
        finally
        {
            MixerOutput.UseDummy = before;
        }
        foreach (var warning in _warnings) Fail(warning);
    }

    private async Task Listen()
    {
        var tasks = new TaskQueue();
        TaskQueue.Current = tasks;
        var output = Open();
        var e = output.Engine;
        await Frames(output, 1, tasks);
        Expect(e.Clock == ClockSource.Output, $"the clock follows {e.Clock}, driver {AudioServer.GetDriverName()}");
        var ended = 0;
        var loudest = 0.0;
        e.OnVoiceEnd = _ => ended++;
        e.SetMedium(Medium.Cabin);
        e.SetMusic("cruise", new MusicOptions { Fade = 0.5, From = 58, Stems = new Dictionary<string, double> { ["tension"] = 1 } });
        e.Loop("cabin_loop").Set(new LoopSettings { Gain = 0.6 });
        var line = e.Voice("m0_01");
        var start = e.Now;
        var knocks = 0;
        var real = await Frames(output, 10.5, tasks, () =>
        {
            loudest = Math.Max(loudest, e.GetVoiceLevel());
            if (e.Now - start > 1.5 * (knocks + 1) && ++knocks < 5) e.Play("creak");
        });
        var sound = e.Now - start;
        GD.Print($"info {AudioServer.GetDriverName()} at {AudioServer.GetMixRate()} Hz: {sound:0.00} s of sound in {real:0.00} s, {output.Shortages} shortages, {output.Ahead} samples ahead, delay {e.Latency * 1000:0} ms, bar {e.MusicBar:0.0}, line {(line.IsDone ? line.Value : -1):0.0} s, meter up to {loudest:0.00}, {e.Memory}");
        Expect(Math.Abs(sound - real) < 0.35, $"{sound:0.00} s of sound in {real:0.00} s");
        Expect(output.Shortages < 8, "the sound breaks off again and again");
        Expect(e.MusicBar > 2.5, "the music has not gone on past its jump back");
        Expect(line is { IsDone: true, Value: > 0 } && loudest > 0.3, "the line was not spoken");
        Expect(ended == 1, "the line has not ended");
        Expect(e.Missed == 0, $"{e.Missed} samples of music came too late");
        await End(output);
    }

    /// <summary>The output stops taking sound and comes back: the clock goes on all the time.</summary>
    private async Task Vanish()
    {
        var tasks = new TaskQueue();
        TaskQueue.Current = tasks;
        var output = Open();
        var e = output.Engine;
        await Frames(output, 1, tasks);
        output.StreamPaused = true;
        await Frames(output, 0.8, tasks);
        Expect(e.Clock == ClockSource.Game, "nobody has noticed that the output is gone");
        var at = e.Now;
        var real = await Frames(output, 1, tasks);
        Near(real, e.Now - at, 0.1, "time without output");
        output.StreamPaused = false;
        await Frames(output, 0.5, tasks);
        Expect(e.Clock == ClockSource.Output, "nobody has noticed that the output is back");
        await End(output);
    }

    /// <summary>Sessions that end in the middle of loading, music and speech leave no engine, stream or thread behind.</summary>
    private async Task Repeat()
    {
        const int times = 4;
        var engines = new List<WeakReference>();
        double first = 0, last = 0;
        for (var i = 0; i < times; i++)
        {
            await Briefly(engines, 0.05 + 0.4 * i);
            for (var round = 0; round < 3; round++)
            {
                await NextFrame(3);
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
            last = Performance.GetMonitor(Performance.Monitor.ObjectCount);
            if (i == 0) first = last;
        }
        // The last one may still hang on this frame.
        var alive = engines.Count(e => e.IsAlive);
        GD.Print($"info after {times} sessions {alive} in memory, {first} objects of the engine after the first, {last} after the last");
        Expect(alive <= 1, $"{alive} of {times} engines are still in memory");
        Expect(last <= first + 2, $"{last - first} objects of the engine are left over");
    }

    private async Task Briefly(List<WeakReference> engines, double seconds)
    {
        var tasks = new TaskQueue();
        TaskQueue.Current = tasks;
        var output = Open();
        var e = output.Engine;
        engines.Add(new WeakReference(e));
        e.SetMedium(Medium.Cabin);
        e.SetMusic("cruise", new MusicOptions { Fade = 0.1 });
        e.Prefetch("moon");
        e.Loop("cabin_loop").Set(new LoopSettings { Gain = 0.5 });
        _ = e.Voice("m0_01");
        _ = e.PlayOneShotMusic("discovery");
        await Frames(output, seconds, tasks);
        await End(output);
    }

    /// <summary>The real sound of a real game: the bot walks to the station on the Moon. Pause, hidden window and end belong to it.</summary>
    private async Task PlayTheGame()
    {
        var sessions = new List<WeakReference>();
        await Walk(sessions);
        await Walk(sessions, 1.5);
        for (var round = 0; round < 3; round++)
        {
            await NextFrame(3);
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        string[] parts = ["game", "sound", "engine"];
        var alive = Enumerable.Range(0, sessions.Count).Where(i => sessions[i].IsAlive).Select(i => $"{parts[i % 3]} {i / 3 + 1}").ToList();
        GD.Print($"info still in memory after two games: {(alive.Count > 0 ? string.Join(", ", alive) : "nothing")}");
        // The last one may still hang on this frame.
        Expect(!sessions.Take(3).Any(e => e.IsAlive), "the first game is still in memory");
    }

    private async Task Walk(List<WeakReference> sessions, double seconds = 26)
    {
        var session = new SoundSession(Root, new BotOptions { From = "m1", Stage = "station", Fresh = true }, (text, error) => _warnings.Add($"{text} {error?.Message}"));
        var (g, e) = (session.G, session.Engine);
        sessions.AddRange([new WeakReference(g), new WeakReference(session.Sound), new WeakReference(e)]);
        if (seconds > 10)
        {
            // The flight to the Moon and the landing as fast as possible, then in real time from the first step on.
            for (var frame = 0; frame < 600 && session.Steps == 0; frame++)
            {
                await NextFrame();
                for (var i = 0; i < 60 && session.Steps == 0; i++) g.Step(1 / 30.0);
            }
            session.Forget();
        }
        double loudest = 0, bar = 0;
        await Go(seconds, () =>
        {
            loudest = Math.Max(loudest, e.GetVoiceLevel());
            bar = Math.Max(bar, e.MusicBar);
        });
        if (seconds > 10)
        {
            var steps = session.Played.Where(p => p.Key.StartsWith("step_", StringComparison.Ordinal)).Sum(p => p.Value);
            GD.Print($"info game: {session.Steps} steps, {steps} heard, music {e.MusicId} up to bar {bar:0.0}, voice up to {loudest:0.00}, {session.Output.Shortages} shortages, {e.Memory}; {string.Join(" ", session.Played.Select(p => $"{p.Key} {p.Value}"))}");
            Expect(session.Steps > 5 && steps == session.Steps, $"{session.Steps} steps, {steps} of them heard");
            Expect(e.MusicId == "moon" && bar > 2, $"the music of the Moon does not play: {e.MusicId}, bar {bar:0.0}");
            Expect(loudest > 0.3, "nobody speaks");
            Expect(e.Missed == 0, $"{e.Missed} samples of music came too late");

            // The engine stands still behind a closed window, and time with it.
            e.Suspend();
            await Go(0.6, step: false);
            var stood = e.Now;
            await Go(0.4, step: false);
            Expect(!e.Running && e.Now == stood, "the sound goes on behind a closed window");
            e.Resume();
            await Go(0.6);
            Expect(e.Running && e.Now > stood + 0.2, "the sound does not come back");
        }
        session.Close();
        await Gone();

        async Task Go(double time, Action? each = null, bool step = true)
        {
            var clock = Stopwatch.StartNew();
            var last = 0.0;
            while (clock.Elapsed.TotalSeconds < time)
            {
                await Root.ToSignal(Root.GetTree(), SceneTree.SignalName.ProcessFrame);
                var now = clock.Elapsed.TotalSeconds;
                if (step) g.Step(Math.Clamp(now - last, 0.0005, 0.1));
                else e.Tick(now - last);
                last = now;
                each?.Invoke();
                System.Threading.Thread.Sleep(5);
            }
        }
    }

    private async Task End(MixerOutput output)
    {
        output.QueueFree();
        await Gone();
    }

    private async Task Gone()
    {
        var clock = Stopwatch.StartNew();
        for (var i = 0; i < 100 && !Assets.AllEnded; i++) await Root.ToSignal(Root.GetTree(), SceneTree.SignalName.ProcessFrame);
        Expect(Assets.AllEnded, "the thread of the sound is still running");
        GD.Print($"info ended after {clock.ElapsedMilliseconds} ms");
    }
}
