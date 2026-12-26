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
            Note("music", id, WebCalls.Of(o));
        }

        public override GameTask PlayOneShotMusic(string id, OneShotOptions o = default)
        {
            Note("oneShot", id, WebCalls.Of(o));
            return base.PlayOneShotMusic(id, o);
        }

        public override void StopOneShots(double fade = 0.6)
        {
            if (Scenes.Count > 0) Note("oneShotsStop", null);
            base.StopOneShots(fade);
        }

        protected override void OnOneShotEnd(string id) => Note("oneShotEnd", id);

        protected override void OnPlay(string id, in PlayOptions o) => Note("play", id, WebCalls.Of(o));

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
            Note("medium", WebCalls.Name(m));
        }
    }

    /// <summary>
    /// The whole story, 44 minutes of game time: every piece of music, every one-shot, medium and sound with all its settings, and
    /// every loop that begins or ends, in the same tick and the same order. Random numbers are shared with the game, as there.
    /// </summary>
    /// <param name="file">score-fights: the other ending, and with the fight on the Moon.</param>
    [Theory]
    [InlineData("score")]
    [InlineData("score-fights")]
    public void Score_MatchesWeb(string file)
    {
        var web = Golden.Load(file);
        var choice = web.S("choice");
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
            bench.Ui.Answer = choice;
            var result = new Bot(bench.G, bench.Story).Run(new BotOptions { Choice = choice, Brave = web.GetProperty("brave").GetBoolean(), Limit = 240 });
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
        if (want.GetArrayLength() <= 3) return got.Options.Length == 0 ? null : "number of settings";
        if (want[3].ValueKind is JsonValueKind.True or JsonValueKind.False) return got.Options is [(_, bool on)] && on == want[3].GetBoolean() ? null : "on";
        return WebCalls.Difference(want[3], got.Options);
    }
}
