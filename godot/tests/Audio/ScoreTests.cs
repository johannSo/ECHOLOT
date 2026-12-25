using System.Text.Json;
using Echolot.Core.Audio;
using Echolot.Core.Game;
using Echolot.Core.Story;
using Xunit.Abstractions;

namespace Echolot.Tests.Audio;

/// <summary>Counterpart of tests/score_story.ts: what the sound direction asks of the engine while the bot plays the whole story.</summary>
public class ScoreTests(ITestOutputHelper output)
{
    private sealed record Entry(int Tick, string What, string? Id, params (string Name, object Value)[] Options)
    {
        public override string ToString() => $"[{Tick},{What},{Id},{string.Join(" ", Options.Select(o => $"{o.Name}={(o.Value is double d ? d.ToString("R") : o.Value)}"))}]";
    }

    /// <summary>Writes down the same things as listenIn in godot/tools/goldens/score.ts.</summary>
    private sealed class Listening(GameCore g) : SilentEngine(g)
    {
        public readonly List<Entry> Log = [];
        public int Frame;
        private readonly Dictionary<string, bool> _on = [];
        private string? _music;

        public void Note(string what, string? id, params (string, object)[] options) => Log.Add(new Entry(Frame, what, id, options));

        public override void SetMusic(string? id, MusicOptions o = default)
        {
            base.SetMusic(id, o);
            if (id == _music) return;
            _music = id;
            Note("music", id, [.. Given(("fade", o.Fade), ("from", o.From)), .. (o.Stems ?? new Dictionary<string, double>()).Select(s => ("stems." + s.Key, (object)s.Value))]);
        }

        public override GameTask PlayOneShotMusic(string id, OneShotOptions o = default)
        {
            Note("oneShot", id, Given(("gain", o.Gain), ("from", o.From)));
            return base.PlayOneShotMusic(id, o);
        }

        public override void StopOneShots(double fade = 0.6)
        {
            if (Scenes.Count > 0) Note("oneShotsStop", null);
            base.StopOneShots(fade);
        }

        protected override void OnOneShotEnd(string id) => Note("oneShotEnd", id);

        protected override void OnPlay(string id, in PlayOptions o) => Note("play", id,
        [
            .. Given(("gain", o.Gain), ("rate", o.Rate), ("pan", o.Pan), ("delay", o.Delay), ("at", o.At), ("lowpass", o.Lowpass), ("from", o.From)),
            .. o.Bus is { } bus ? [("bus", (object)Web(bus))] : Array.Empty<(string, object)>(),
        ]);

        protected override void OnLoop(string id, string key, in LoopSettings p)
        {
            var on = p.Gain > 0.02;
            if (on == _on.GetValueOrDefault(id)) return;
            _on[id] = on;
            Note("loop", id, ("on", on));
        }

        public override void SetMedium(Medium m, double fade = 0.6, OutsideAir? air = null)
        {
            base.SetMedium(m, fade, air);
            Note("medium", Web(m));
        }

        private static (string, object)[] Given(params (string Name, double? Value)[] all) => [.. all.Where(x => x.Value is not null).Select(x => (x.Name, (object)x.Value!.Value))];
    }

    /// <summary>Name in the browser version: SuitAir = suit_air.</summary>
    internal static string Web(Enum value) => string.Concat(value.ToString().Select((c, i) => char.IsUpper(c) ? (i > 0 ? "_" : "") + char.ToLowerInvariant(c) : c.ToString()));

    /// <summary>
    /// The whole story, 44 minutes of game time: every piece of music, every one-shot, medium and sound with all its settings, and
    /// every loop that begins or ends, in the same tick and the same order. Random numbers are shared with the game, as there.
    /// </summary>
    [Fact]
    public void Score_MatchesWeb()
    {
        var web = Golden.Load("score");
        Listening engine = null!;
        Sound sound = null!;
        var bench = new StoryBench(sound: g =>
        {
            engine = new Listening(g);
            sound = new Sound(g, engine, g.Rng);
            g.Events.On<StoryStep>("story", e => engine.Note("stage", $"{e.Step}/{e.Stage}"));
            g.Events.On<IdEvent>("cue", e => engine.Note("cue", e.Id));
            return sound;
        });
        try
        {
            bench.Ui.Answer = "answer";
            var result = new Bot(bench.G, bench.Story).Run(new BotOptions { Choice = "answer", Limit = 240 });
            while (!result.IsDone && bench.Tick < web.GetProperty("ticks").GetInt32() + 100)
            {
                engine.Frame = bench.Tick;
                bench.Step();
                engine.EndOneShots();
                bench.G.Tasks.Run();
            }
            var expected = web.Items("log").ToList();
            for (var i = 0; i < Math.Max(expected.Count, engine.Log.Count); i++)
            {
                var want = i < expected.Count ? expected[i].ToString() : "nothing";
                var got = i < engine.Log.Count ? engine.Log[i].ToString() : "nothing";
                var why = i >= expected.Count || i >= engine.Log.Count ? "missing" : Difference(expected[i], engine.Log[i]);
                Assert.True(why is null, $"log[{i}] {why}\nweb  {want}\nport {got}\nbefore: {string.Join("\n", engine.Log.Take(i).TakeLast(4))}\n{string.Join("\n", bench.Warnings)}");
            }
            Assert.True(result.IsDone);
            Assert.Equal(web.GetProperty("ticks").GetInt32(), bench.Tick);
            output.WriteLine($"{expected.Count} calls equal, {bench.Tick} ticks");
        }
        finally
        {
            sound.Dispose();
        }
    }

    private static string? Difference(JsonElement want, Entry got)
    {
        if (want[0].GetInt32() != got.Tick) return "tick";
        if (want[1].GetString() != got.What) return "what";
        if (want.GetArrayLength() > 2 && want[2].GetString() != got.Id) return "id";
        var options = new Dictionary<string, JsonElement>();
        if (want.GetArrayLength() > 3 && want[3].ValueKind is JsonValueKind.True or JsonValueKind.False) options["on"] = want[3];
        else if (want.GetArrayLength() > 3 && want[3].ValueKind == JsonValueKind.Object)
        {
            foreach (var p in want[3].EnumerateObject())
            {
                if (p.Value.ValueKind != JsonValueKind.Object) options[p.Name] = p.Value;
                else foreach (var q in p.Value.EnumerateObject()) options[$"{p.Name}.{q.Name}"] = q.Value;
            }
        }
        if (options.Count != got.Options.Length) return "number of settings";
        foreach (var (name, value) in got.Options)
        {
            if (!options.TryGetValue(name, out var o)) return name;
            var same = value switch
            {
                double d => o.ValueKind == JsonValueKind.Number && Math.Abs(o.GetDouble() - d) <= 1e-6 * Math.Max(1, Math.Abs(d)),
                bool b => o.ValueKind == (b ? JsonValueKind.True : JsonValueKind.False),
                _ => o.GetString() == (string)value,
            };
            if (!same) return name;
        }
        return null;
    }
}
