using System.Text.Json;
using Echolot.Core;
using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;

namespace Echolot.Tests.Crew;

/// <summary>
/// Rebuild of the class Voices in tests/crewsim.ts: speech without sound. Every recording takes a moment to load, every fifth one 1.8 s,
/// and lasts as long as the real one. Remembers which line cuts off another.
/// </summary>
internal sealed class Voices(GameCore g) : ISound
{
    public readonly record struct Cutoff(double T, string Id, double Rest, string By);

    private sealed record Waiting(string Id, double T, GameTask<double> Started);

    private static readonly Dictionary<string, double[]> Lengths =
        JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(File.ReadAllBytes(Path.Combine(Golden.Root, "src", "story", "durations.json")))!
            .Where(x => x.Value.ValueKind == JsonValueKind.Array)
            .ToDictionary(x => x.Key, x => x.Value.EnumerateArray().Select(v => v.GetDouble()).ToArray());

    private readonly Dictionary<string, double> _ready = [];
    private (string Id, double End)? _now;
    private Waiting? _wait;
    private double _line;

    public string Name => "sound";
    /// <summary>Slow line: so many seconds for each recording, one after the other; 0 = as with most people.</summary>
    public double Slow { get; set; }
    public List<Cutoff> Cut { get; } = [];
    /// <summary>End of each recording that was started.</summary>
    public Dictionary<string, double> Over { get; } = [];
    /// <summary>Moments of ignition.</summary>
    public List<double> Fire { get; } = [];

    /// <summary>When this recording is there.</summary>
    private double Load(string id)
    {
        if (_ready.TryGetValue(id, out var have)) return have;
        var at = g.Time;
        if (Slow > 0) at = _line = Math.Max(_line, at) + Slow;
        else at += g.Rng.Next() < 0.2 ? 1.8 : 0.2 * g.Rng.Next();
        return _ready[id] = at;
    }

    private void Stop(string by)
    {
        if (_now is { } n && n.End - g.Time > 0.05) Cut.Add(new Cutoff(g.Time, n.Id, n.End - g.Time, by));
        _now = null;
    }

    private void Drop()
    {
        var wait = _wait;
        _wait = null;
        wait?.Started.Resolve(0);
    }

    /// <summary>At most four at a time, as in the game.</summary>
    public void PreloadVoice(IReadOnlyList<string> ids)
    {
        for (var i = 0; i < Math.Min(4, ids.Count); i++) Load(ids[i]);
    }

    public GameTask<double> Voice(string id)
    {
        Drop();
        _wait = new Waiting(id, Math.Max(g.Time, Load(id)), new GameTask<double>());
        // Lines are mostly spoken once.
        _ready.Remove(id);
        return _wait.Started;
    }

    public void StopVoice()
    {
        Drop();
        Stop("broken off");
    }

    public void Pulse(int voices, double level) { }

    public void Update(double dt)
    {
        var t = g.Time;
        if (_now is { } n && t > n.End) _now = null;
        if (_wait is not { } wait || t < wait.T) return;
        _wait = null;
        var length = Lengths.TryGetValue(wait.Id, out var both) ? both[Loc.En ? 1 : 0] : 0;
        Stop(wait.Id);
        Over[wait.Id] = t + length;
        if (length > 0) _now = (wait.Id, t + length);
        wait.Started.Resolve(length);
    }
}

/// <summary>What the player gets to see and what the story asks for, written down (watch in tests/crewsim.ts).</summary>
internal sealed class Watch : IGameSystem
{
    public sealed record Said(double T, string Id, string Base, string At, string? Text);
    public sealed record Played(double T, string Step, string? Stage);

    /// <summary>Lines that not everybody hears: at the window (3.8), the last word, Triton.</summary>
    public static readonly IReadOnlySet<string> Private = new HashSet<string>
    {
        "m0_05", "m0_06", "m0_r", "m0_k", "m0_s", "m1_r", "m1_k", "m1_s", "m8_04", "m8_05", "m8_06", "m8_06_c", "m8_c2", "m8_r1", "m8_r2", "m8_k1", "m8_k2",
        "m8_s1", "m8_s2", "m9_c3", "m9_c4", "m9_c5",
    };

    private static readonly Dictionary<string, string> Bases = Lines.OfCrew.Where(l => l.For is not null).ToDictionary(l => l.Id, l => l.For!);

    private readonly StorySystem _story;
    private readonly GameCore g;
    private int _token;

    public Watch(CrewClient c)
    {
        g = c.G;
        _story = c.Story;
        _token = _story.Token;
        g.Events.On<SayStart>("say", e =>
        {
            Spoken.Add(new Said(g.Time, e.Id, BaseOf(e.Id), $"{_story.Step}/{_story.Stage?.Id}", e.Text));
            Starts.TryAdd(e.Id, g.Time);
        });
        g.Events.On<StoryStep>("story", _ =>
        {
            Role = null;
            Tasks = [];
        });
        g.Events.On<ObjectiveChange>("objective", e => Objective = e);
        c.Crew.Ui = new Display(this, c.Crew.Ui);
        c.Crew.Sound = new Sounds(c.Bench.Sound as Voices, c.G, c.Crew.Sound);
        g.Add(this);
    }

    /// <summary>The line a line of the crew replaces, or the line itself.</summary>
    public static string BaseOf(string id) => Bases.GetValueOrDefault(id, id);

    public string Name => "watch";
    /// <summary>A bot that strolls about presses F without meaning an offer (in the browser version no bot answers by key).</summary>
    public bool Wanders { get; init; }
    public List<Said> Spoken { get; } = [];
    public Dictionary<string, double> Starts { get; } = [];
    public List<Played> Plays { get; } = [];
    public string? Role { get; private set; }
    public IReadOnlyList<CrewTask> Tasks { get; private set; } = [];
    public string? Offer { get; private set; }
    public ObjectiveChange Objective { get; private set; } = new(null, null);

    /// <summary>Every start of the story has a token of its own.</summary>
    public void Update(double dt)
    {
        if (_story.Token == _token || _story.Step is not { } step || !_story.Running) return;
        _token = _story.Token;
        Plays.Add(new Played(g.Time, step, _story.Stage?.Id));
    }

    private sealed class Display(Watch watch, ICrewUi inner) : ICrewUi
    {
        public string Name => inner.Name;
        public string? Asking => inner.Asking;

        public GameTask<bool> Offer(Offer offer)
        {
            watch.Offer = offer.Id;
            var task = inner.Offer(offer);
            _ = Wait(offer.Id, task);
            return task;
        }

        private async GameTask Wait(string id, GameTask<bool> task)
        {
            await task;
            if (watch.Offer == id) watch.Offer = null;
        }

        public void Withdraw(string id)
        {
            watch.Offer = null;
            inner.Withdraw(id);
        }

        public void Role(string? text, string? hint = null)
        {
            watch.Role = text;
            inner.Role(text, hint);
        }

        public void Tasks(IReadOnlyList<CrewTask> list)
        {
            watch.Tasks = [.. list];
            inner.Tasks(list);
        }

        public void Answer(bool yes) => inner.Answer(yes);
        public void Vote(CrewVote? vote) => inner.Vote(vote);
        public void Count(double? seconds) => inner.Count(seconds);
        public void Join(JoinStep? step) => inner.Join(step);
        public string? WhoDid(string key) => inner.WhoDid(key);

        public void Keys(double dt)
        {
            if (!watch.Wanders) inner.Keys(dt);
        }
    }

    private sealed class Sounds(Voices? voices, GameCore g, ICrewSound inner) : ICrewSound
    {
        public string Name => inner.Name;
        public bool Hush => inner.Hush;
        public void Crew(string name, DVec3? pos = null, int? from = null) => inner.Crew(name, pos, from);

        public void Ignition(int holding)
        {
            voices?.Fire.Add(g.Time);
            inner.Ignition(holding);
        }
    }
}
