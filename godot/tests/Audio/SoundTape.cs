using System.Text.Json;
using Echolot.Core;
using Echolot.Core.Audio;
using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Tests.Audio;

/// <summary>
/// Plays a scene of goldens/sound-story.json.gz or sound-action.json.gz to the sound direction: the same readings, events and steps
/// in the same order as in the browser version. What it asked of the engine there comes out by <see cref="Asked"/> and its kin.
/// </summary>
internal sealed class SoundTape : IDisposable
{
    /// <summary>Length of a step of the scenes in s.</summary>
    public const double Step = 1.0 / 30;
    public static readonly string[] Story = ["beginn", "mond", "landung", "venus", "mars", "jupiter", "tauchen", "wendepunkt", "ringe", "titan", "uranus", "triton", "heimkehr", "reise", "atempause", "pause"];
    public static readonly string[] Action = ["kampf_mond", "kampf_mars", "kampf_titan", "antenne", "eiskampf", "sturm", "blitz", "zaehlrohr", "alles"];
    private static readonly Lazy<JsonElement> StoryFile = new(() => Golden.Load("sound-story")), ActionFile = new(() => Golden.Load("sound-action"));

    private readonly JsonElement _tape;
    private readonly IAudioEngine _engine;
    private readonly Rng _rng;
    private int _steps;

    public GameCore G { get; } = new(new MemoryStorage(), 1);
    public ScriptedEar Ear { get; }
    public Sound? Sound { get; private set; }
    /// <summary>Entry that is being played.</summary>
    public int At { get; private set; }

    /// <summary>A step begins at this block of 128 samples; also called once at the end.</summary>
    public Action<long> Clock { get; init; } = _ => { };
    /// <summary>The scene does something now. Everything it was asked before must have been heard.</summary>
    public Action Scene { get; init; } = () => { };
    /// <summary>["c", method, …]</summary>
    public Action<JsonElement> Asked { get; init; } = _ => { };
    /// <summary>["l", {…}]</summary>
    public Action<JsonElement> Lasting { get; init; } = _ => { };
    public Action<string> OneShotEnd { get; init; } = _ => { };
    /// <summary>A line begins (id) or is over (null).</summary>
    public Action<string?> Line { get; init; } = _ => { };

    private static JsonElement TapeOf(string scene) => (Story.Contains(scene) ? StoryFile : ActionFile).Value.GetProperty("scenes").GetProperty(scene).GetProperty("tape");

    /// <summary>Number of the last step; the first has the number 0.</summary>
    public static int Steps(string scene) => (int)Math.Round(TapeOf(scene).EnumerateArray().Last(e => e[0].GetString() == "t")[1].GetInt64() * 128 / 48000.0 / Step);

    public SoundTape(string scene, Func<GameCore, IAudioEngine> engine, Rng rng)
    {
        _tape = TapeOf(scene);
        Ear = new ScriptedEar(G);
        _engine = engine(G);
        _rng = rng;
    }

    /// <summary>The entries up to the present one, for messages.</summary>
    public string Around()
    {
        var text = "";
        for (var i = Math.Max(0, At - 8); i <= Math.Min(At, _tape.GetArrayLength() - 1); i++) text += $"\n  [{i}] {_tape[i]}";
        return text;
    }

    public void Play()
    {
        foreach (var entry in _tape.EnumerateArray())
        {
            var what = entry[0].GetString();
            if (what is not ("c" or "l")) Scene();
            Do(what, entry);
            // Whatever waited for this goes on.
            G.Tasks.Run();
            At++;
        }
        Scene();
    }

    private void Do(string? what, JsonElement entry)
    {
        switch (what)
        {
            case "t":
                Clock(entry[1].GetInt64());
                for (; _steps < entry[2].GetInt32(); _steps++) G.Time += Step;
                break;
            case "s":
                foreach (var p in entry[1].EnumerateObject()) Ear.Set(p.Name, p.Value);
                break;
            case "start": Sound = new Sound(G, _engine, _rng, Ear); break;
            case "k": Sound!.Score.Breaks = (entry[1].GetDouble(), entry[2].GetDouble(), entry[3].GetDouble()); break;
            case "u": Sound!.Update(G.Paused ? 0 : Step); break;
            case "p": Sound!.Pulse(entry[1].GetInt32(), entry[2].GetDouble()); break;
            case "n": Sound!.Knocks(entry[1].V()); break;
            case "v": Line(entry[1].GetString()); break;
            case "o": OneShotEnd(entry[1].GetString()!); break;
            case "e": Emit(entry[1].GetString()!, entry[2]); break;
            case "c": Asked(entry); break;
            case "l": Lasting(entry[1]); break;
            default: throw new InvalidOperationException($"unknown entry {entry}");
        }
    }

    private void Emit(string name, JsonElement p)
    {
        if (name == "say:end") Line(null);
        if (name == "settings")
        {
            var s = G.Settings;
            (s.Master, s.Music, s.Sfx, s.Voice) = (p.D("master"), p.D("music"), p.D("sfx"), p.D("voice"));
        }
        G.Events.Emit(name, Payload(name, p));
    }

    /// <summary>As the systems of the port send it.</summary>
    private object? Payload(string name, JsonElement p)
    {
        return name switch
        {
            "mode" => new ModeChange(p.S("from"), p.S("to")),
            "ref" => new RefChange(p.S("from"), p.S("to")),
            "story" => new StoryStep(p.S("step"), p.S("stage"), p.S("title")),
            "cue" or "say:end" or "interact" => new IdEvent(p.S("id")),
            "step" => new StepEvent { Kind = Enum.Parse<StepKind>(p.S("kind"), true), Foot = Enum.Parse<Foot>(p.S("foot")), Surface = Enum.Parse<Surface>(p.S("surface"), true), Power = p.D("power") },
            "machine" => new MachineEvent(p.S("id"), p.S("kind"), Int("n"), p.V("pos")),
            "ice" => new IceEvent(p.S("kind"), Bool("big"), Place("pos"), Int("n"), null, Bool("calm")),
            "storm" => new StormEvent(p.S("kind"), Int("n")),
            "post" => new PostEvent(p.S("id"), p.S("kind"), Place("pos")),
            "prop" => new PropEvent(p.S("kind"), p.S("n"), null, Place("pos")),
            "jolt" => new JoltEvent(p.GetProperty("n").GetInt32()),
            "lightning" => new LightningEvent(p.D("distance"), p.D("power"), Bool("near") == true),
            "touchdown" => new Touchdown(p.D("v"), p.GetProperty("hard").GetBoolean()),
            "bump" => new Bump(p.S("reason"), p.D("v")),
            "crash" or "eva:hardland" or "dive:bump" => new SpeedEvent(p.D("v")),
            "dive:ping" => new DivePingEvent(p.D("d")),
            "dive:answer" => new DiveAnswerEvent(p.V("pos")),
            "scanned" => new Scanned(p.S("id"), p.GetProperty("life").GetBoolean()),
            "scan:start" or "scan:stop" => new BeamEvent(p.S("id")),
            "objective" => new ObjectiveChange(p.GetProperty("text").GetString(), null),
            "photo" => new PhotoTaken(1),
            "settings" => G.Settings,
            "gear" => p.GetDouble(),
            "hatch" or "lights" or "autoland" or "receiver" or "visor" or "paused" => p.GetBoolean(),
            "scan:jam" or "cruiseEnd" or "liftoff" or "floor" or "decouple" or "dive:breakthrough" or "dive:water" or "dive:end" or "dive:surface" => null,
            _ => throw new InvalidOperationException($"no payload for {name}"),
        };

        int? Int(string key) => p.TryGetProperty(key, out var v) ? v.GetInt32() : null;
        bool? Bool(string key) => p.TryGetProperty(key, out var v) ? v.GetBoolean() : null;
        DVec3? Place(string key) => p.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Array ? v.V() : null;
    }

    public void Dispose()
    {
        Sound?.Dispose();
        _engine.Dispose();
    }
}
