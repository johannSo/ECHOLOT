using System.Diagnostics;
using Echolot.Core.Game;
using Echolot.Core.Audio;
using Echolot.Game.AudioOut;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Checks;

/// <summary>
/// The whole way of the sound with real files: threads, streams, output, end. Works without a sound card, because Godot then plays
/// into nothing in real time. On a computer with loudspeakers it is heard: a piece of music, a line, a loop and some knocks.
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

    private async Task End(MixerOutput output)
    {
        var clock = Stopwatch.StartNew();
        output.QueueFree();
        for (var i = 0; i < 100 && !Assets.AllEnded; i++) await Root.ToSignal(Root.GetTree(), SceneTree.SignalName.ProcessFrame);
        Expect(Assets.AllEnded, "the thread of the sound is still running");
        GD.Print($"info ended after {clock.ElapsedMilliseconds} ms");
    }
}
