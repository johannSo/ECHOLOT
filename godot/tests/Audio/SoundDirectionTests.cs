using System.Text.Json;
using Echolot.Core.Audio;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Xunit.Abstractions;

namespace Echolot.Tests.Audio;

/// <summary>The whole sound direction (director, score, foley, action, heart) against the browser version, call by call.</summary>
public class SoundDirectionTests(ITestOutputHelper output)
{
    private readonly record struct Call(string What, object?[] Values, (string, object)[]? Options = null)
    {
        public override string ToString() => $"{What}({string.Join(", ", Values.Concat((Options ?? []).Select(o => (object?)$"{o.Item1}={o.Item2}")))})";
    }

    /// <summary>The silent engine of godot/tools/goldens/sound.ts.</summary>
    private sealed class TapeEngine(GameCore g) : SilentEngine(g)
    {
        public readonly Queue<Call> Calls = new();
        public readonly Dictionary<string, LoopSettings> Loops = [];
        public readonly Dictionary<string, double[]> Layers = [];
        public double[] Mix = [];
        public double Time;
        public bool Speaks;
        private readonly Dictionary<string, object?[]> _last = [];
        private readonly List<(string Id, GameTask Done)> _shots = [];

        public override double Now => Time;
        public override double Epoch => 0.05;
        public override bool IsVoicePlaying => Speaks && !Game.Paused;

        private void Ask(string what, params object?[] values) => Calls.Enqueue(new Call(what, values));

        private void AskOnChange(string what, params object?[] values)
        {
            var key = what == "stem" ? $"stem {values[0]}" : what;
            if (_last.TryGetValue(key, out var last) && last.SequenceEqual(values)) return;
            _last[key] = values;
            Ask(what, values);
        }

        public override void SetVolumes(Volumes v) => Ask("volumes", v.Master, v.Music, v.Sfx, v.Voice);
        public override void Prefetch(string? id) => AskOnChange("prefetch", id);
        public override void SetStem(string stem, double gain, double fade = 1.5) => AskOnChange("stem", stem, gain, fade);
        public override void SetContact(double v) => AskOnChange("contact", v);
        public override void SetPaused(bool on) => Ask("paused", on);
        public override void SetMix(double level, double open, double seconds = 2.5) => Mix = [level, open, seconds];
        public override void SetLayer(string id, double gain, double seconds = 2.4) => Layers[id] = [gain, seconds];
        public override void StopOneShots(double fade = 0.6) => Ask("stopOneShots", fade);
        public override void SetMusic(string? id, MusicOptions o = default) => Calls.Enqueue(new Call("music", [id], WebCalls.Of(o)));
        public override void SetMedium(Medium m, double fade = 0.6, OutsideAir? air = null) => Ask("medium", WebCalls.Name(m), fade, air is { } a ? new[] { a.Level, a.Cut } : null);
        protected override void OnPlay(string id, in PlayOptions o) => Calls.Enqueue(new Call("play", [id], WebCalls.Of(o)));
        protected override void OnShotStop(string id, double fade) => Ask("stop", id, fade);

        public override GameTask Preload(string group, Func<string, bool>? filter = null)
        {
            Ask("preload", group);
            return GameTask.Completed;
        }

        public override GameTask PlayOneShotMusic(string id, OneShotOptions o = default)
        {
            Calls.Enqueue(new Call("oneShot", [id], WebCalls.Of(o)));
            var done = new GameTask();
            _shots.Add((id, done));
            return done;
        }

        public void End(string id)
        {
            var i = _shots.FindLastIndex(s => s.Id == id);
            var done = _shots[i].Done;
            _shots.RemoveAt(i);
            done.Resolve();
        }

        protected override void OnLoop(string id, string key, in LoopSettings p)
        {
            var was = Loops.GetValueOrDefault(key);
            Loops[key] = new LoopSettings { Gain = p.Gain ?? was.Gain, Rate = p.Rate ?? was.Rate, Lowpass = p.Lowpass ?? was.Lowpass, Pan = p.Pan ?? was.Pan, T = p.T ?? was.T };
        }
    }

    public static TheoryData<string> Scenes => [.. SoundTape.Story, .. SoundTape.Action];

    /// <summary>
    /// All scenes of tests/audio_check.ts (story, dive, fights, storm, lightning, pause) and one with everything they leave out: every
    /// call of the engine with all its settings and in the same order, and every 2 s all loops, layers and the mix.
    /// </summary>
    [Theory]
    [MemberData(nameof(Scenes))]
    public void Sound_MatchesWeb(string scene)
    {
        TapeEngine engine = null!;
        SoundTape tape = null!;
        int calls = 0, samples = 0;
        using (tape = new SoundTape(scene, g => engine = new TapeEngine(g), new Rng(12345))
        {
            Clock = block => engine.Time = block * 128 / 48000.0,
            Line = id => engine.Speaks = id is not null,
            OneShotEnd = id => engine.End(id),
            Scene = () => Assert.True(engine.Calls.Count == 0, $"{scene}: the browser version does not ask for {(engine.Calls.Count > 0 ? engine.Calls.Peek() : "")}{tape.Around()}"),
            Asked = want =>
            {
                calls++;
                Assert.True(engine.Calls.TryDequeue(out var got), $"{scene}: nobody asks for {want}{tape.Around()}");
                Assert.True(Difference(want, got) is not { } why, $"{scene}: {Difference(want, got)}\nweb  {want}\nport {got}{tape.Around()}");
            },
            Lasting = want =>
            {
                samples++;
                Assert.True(Difference(want, engine) is not { } why, $"{scene}: {Difference(want, engine)}{tape.Around()}");
            },
        }) tape.Play();
        output.WriteLine($"{scene}: {calls} calls and {samples} times all loops equal");
        Assert.True(calls > 10 && samples > 10);
    }

    private static string? Difference(JsonElement want, in Call got)
    {
        if (want[1].GetString() != got.What) return "another call";
        for (var i = 0; i < got.Values.Length; i++) if (!Same(want[i + 2], got.Values[i])) return $"value {i}";
        if (got.Options is { } options) return WebCalls.Difference(want[2 + got.Values.Length], options);
        return want.GetArrayLength() == 2 + got.Values.Length ? null : "number of values";
    }

    private static bool Same(JsonElement want, object? got) => got switch
    {
        null => want.ValueKind == JsonValueKind.Null,
        double d => want.ValueKind == JsonValueKind.Number && WebCalls.Same(want.GetDouble(), d),
        bool b => want.ValueKind == (b ? JsonValueKind.True : JsonValueKind.False),
        double[] a => want.ValueKind == JsonValueKind.Array && want.GetArrayLength() == a.Length && a.Select((x, i) => WebCalls.Same(want[i].GetDouble(), x)).All(x => x),
        _ => want.ValueKind == JsonValueKind.String && want.GetString() == (string)got,
    };

    private static string? Difference(JsonElement want, TapeEngine e)
    {
        var loops = want.GetProperty("loops");
        foreach (var p in loops.EnumerateObject())
        {
            var got = e.Loops.GetValueOrDefault(p.Name);
            double?[] values = [got.Gain, got.Rate, got.Lowpass, got.Pan, got.T];
            for (var i = 0; i < values.Length; i++) if (!Same(p.Value[i], values[i])) return $"loop {p.Name}: web {p.Value}, port [{string.Join(", ", values)}]";
        }
        foreach (var (key, p) in e.Loops) if (p.Gain > 1e-6 && !loops.TryGetProperty(key, out _)) return $"loop {key} is silent in the browser version, here {p.Gain}";
        var layers = want.GetProperty("layers");
        foreach (var p in layers.EnumerateObject()) if (!Same(p.Value, e.Layers.GetValueOrDefault(p.Name))) return $"layer {p.Name}: web {p.Value}, port {string.Join(", ", e.Layers.GetValueOrDefault(p.Name) ?? [])}";
        if (!Same(want.GetProperty("mix"), e.Mix)) return $"mix: web {want.GetProperty("mix")}, port {string.Join(", ", e.Mix)}";
        double[] beat = [Rhythm.Shift, Rhythm.Loose];
        return Same(want.GetProperty("beat"), beat) ? null : $"beat: web {want.GetProperty("beat")}, port {string.Join(", ", beat)}";
    }
}
