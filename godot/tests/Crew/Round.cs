using System.Collections.Concurrent;
using Echolot.Core;
using Echolot.Core.Crew;
using Echolot.Core.Crew.Net;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Core.Story.Missions;

namespace Echolot.Tests.Crew;

/// <summary>What a round is like. Lists count by the order of joining.</summary>
internal sealed record RoundOptions
{
    public uint Seed { get; init; } = 1;
    public string Choice { get; init; } = "answer";
    /// <summary>What each player wants at the end, if not all want <see cref="Choice"/>.</summary>
    public IReadOnlyList<string> Choices { get; init; } = [];
    /// <summary>Mission or stage ("m3", "m3/hoehle") to start at, with a solo save game; null = a new journey.</summary>
    public string? From { get; init; }
    /// <summary>Mission or stage at which the run ends; null = free exploring.</summary>
    public string? Until { get; init; }
    /// <summary>Seconds of game time that one stage may take.</summary>
    public double Limit { get; init; } = 700;
    public IReadOnlyList<Who> Crew { get; init; } = [Who.Mika, Who.Robin];
    public IReadOnlyList<Style> Style { get; init; } = [Tests.Crew.Style.Normal];
    public IReadOnlyList<Lang> Lang { get; init; } = [Core.Lang.De, Core.Lang.En];
    public IReadOnlyList<double> Fps { get; init; } = [30, 24, 27, 20];
    /// <summary>A net without delay and loss.</summary>
    public bool Calm { get; init; }
    /// <summary>Another delay (s, from and to) and loss than usual.</summary>
    public (double From, double To, double Loss)? Net { get; init; }
    public bool Brave { get; init; }
    /// <summary>More than 20 s with nothing to do is an error.</summary>
    public bool Idle { get; init; }
    /// <summary>Seconds each recording takes to load, by player; 0 = as usual.</summary>
    public IReadOnlyList<double> SlowVoice { get; init; } = [];
    /// <summary>Seconds until the ground of a new place is there, by player.</summary>
    public IReadOnlyList<double> SlowGround { get; init; } = [];
}

/// <summary>How somebody goes.</summary>
internal enum Going
{
    /// <summary>By the menu.</summary>
    Leave,
    /// <summary>The window is closed; the game can still say goodbye.</summary>
    Close,
    /// <summary>The line is closed at once, without the game having said anything.</summary>
    Cut,
    /// <summary>Computer off or crashed: nobody reports anything.</summary>
    Silent,
    /// <summary>Close or Silent, depending on the player.</summary>
    Away,
}

/// <summary>A player of a round.</summary>
internal sealed record Player
{
    public string? Name { get; init; }
    public Who? Who { get; init; }
    public Style Style { get; init; } = Style.Normal;
    public string? Choice { get; init; }
    public double? Fps { get; init; }
    public Lang Lang { get; init; } = Lang.De;
    /// <summary>Survives a new start of the game.</summary>
    public MemoryStorage? Storage { get; init; }
    /// <summary>By this the crew knows who comes back (7.4).</summary>
    public string? Key { get; init; }
    public bool Open { get; init; }
}

/// <summary>A client with everything the round knows about them.</summary>
internal sealed class Mate(CrewClient client, Player player)
{
    public CrewClient C { get; } = client;
    public Player Player { get; } = player;
    public int I => C.Index;
    public GameCore G => C.G;
    public StorySystem Story => C.Story;
    public CrewSystem Crew => C.Crew;
    public Who? Who { get; set; } = player.Who;
    public Watch Watch { get; init; } = null!;
    public Voices Voices => (Voices)C.Bench.Sound!;
    /// <summary>Only with <see cref="Style.Hand"/>.</summary>
    public Hand Hand { get; init; } = null!;
    public double Fps { get; init; }
    public double Joined { get; init; }
    public string Key { get; init; } = "";
    public bool Gone { get => C.Gone; set => C.Gone = value; }
    public bool Frozen { get => C.Frozen; set => C.Frozen = value; }
    /// <summary>Line cut until then.</summary>
    public double CutTill { get; set; }

    /// <summary>When each line began, on the clock of the round: the games do not all count from the same moment.</summary>
    public Dictionary<string, double> Starts { get; } = [];

    // Notes of the checks
    public double Pending, Clock, Astray;
    public int Errors, Plays;
    public readonly IdleMeter Idle = new();

    /// <summary>The same player, for coming back.</summary>
    public Player Again() => Player with { Who = Who, Storage = C.Storage, Key = Key, Open = false };

    public string Describe() => $"Slot {I} ({Who?.Id() ?? "-"})";
}

/// <summary>How long somebody had nothing to do (13.4).</summary>
internal sealed class IdleMeter
{
    public readonly record struct Pause(double Length, string At, double T, string How);

    public double Gap, From;
    public string At = "", How = "";
    /// <summary>Pauses of more than 3 s.</summary>
    public readonly List<Pause> Top = [];
    /// <summary>Seconds by what there was to do.</summary>
    public readonly Dictionary<string, double> Did = [];

    public void Close()
    {
        if (Gap > 3) Top.Add(new Pause(Gap, At, From, How));
        Gap = 0;
    }
}

/// <summary>
/// Port of the class Round in tests/crewsim.mjs: a crew of complete games, each with its own storage, clock, frame rate and language, and
/// everything that may never happen checked along the way. Nothing here is static, so several rounds can run in parallel threads.
/// </summary>
internal sealed partial class Round
{
    public const double Dt = 1 / 30.0;

    public sealed record Failure(string Kind, string Text, double T, string Stage, string? Now);

    private readonly List<(double T, ILink Link)> _ghosts = [];
    private readonly Rng _random;
    private double _next;

    public Round(RoundOptions options)
    {
        O = options;
        _random = new Rng(options.Seed * 77 + 5);
        var net = new LoopOptions { Seed = options.Seed };
        var (from, to, loss) = options.Net ?? (0.05, 0.2, 0.03);
        Hub = new LoopHub(options.Calm ? net : net with { Delay = (from, to), Loss = loss }) { Warn = text => Bad("net", text) };
        Code = string.Concat(Enumerable.Range(0, Codes.Length).Select(_ => Codes.Alphabet[(int)(_random.Next() * Codes.Alphabet.Length)]));
    }

    public RoundOptions O { get; }
    public LoopHub Hub { get; }
    public string Code { get; }
    public List<Mate> All { get; } = [];
    public double T { get; private set; }
    public List<Failure> Fail { get; } = [];
    public List<string> Notes { get; } = [];
    /// <summary>Something goes wrong on purpose: differences may last twice as long.</summary>
    public bool Trouble { get; set; }
    /// <summary>What is being done to the crew, for the messages.</summary>
    public string? Now { get; set; }
    /// <summary>Stage of the host, for example "m3/hoehle", and since when.</summary>
    public string Stage { get; private set; } = "";
    public double Since { get; set; }
    public List<(double T, string Stage)> Path { get; } = [];
    /// <summary>New stage, the one before.</summary>
    public Action<string, string>? OnStage { get; set; }
    /// <summary>Somebody sits down at the table, before their game has taken its first step.</summary>
    public Action<Mate>? OnAdd { get; set; }
    /// <summary>What shall happen later.</summary>
    public List<(double T, Action Run)> Plan { get; } = [];

    public List<Mate> Here => All.FindAll(c => !c.Gone);
    /// <summary>Line cut: plays alone for that long and may decide otherwise.</summary>
    public bool Apart(Mate c) => c.CutTill > T;
    public Mate? Pilot => Here.Find(c => c.Crew.Pilot);

    public Mate? Host
    {
        get
        {
            var hosts = Here.FindAll(c => c.Crew.Host);
            return hosts.Find(c => !c.Frozen && !Apart(c)) ?? hosts.Find(c => !c.Frozen) ?? hosts.FirstOrDefault();
        }
    }

    public void Bad(string kind, string text)
    {
        if (Fail.Count >= 40 || Fail.Exists(f => f.Kind == kind && f.Text == text)) return;
        Fail.Add(new Failure(kind, text, T, Stage, Now));
        Note($"ERROR {kind} {text}");
    }

    public void Note(string text) => Notes.Add(FormattableString.Invariant($"{T:F1} s {Stage}: {text}"));

    // ---------- Who is there ----------

    /// <summary>A computer sits down at the table.</summary>
    public Mate Add(Player p)
    {
        var i = All.Count;
        var key = p.Key ?? $"Sim{O.Seed % 10}{i:00000000}";
        var c = new CrewClient(i, Hub, new ClientOptions
        {
            Name = p.Name ?? Table.Names[i % 4], Open = p.Open, Key = key, Storage = p.Storage, Seed = O.Seed * 100 + (uint)i, Lang = p.Lang, Code = Code, Deep = true,
            Sound = g => new Voices(g) { Slow = O.SlowVoice.ElementAtOrDefault(i) },
        });
        c.Bench.GroundSeconds = O.SlowGround.ElementAtOrDefault(i);
        Watch watch = null!;
        IGameSystem bot = null!;
        c.Run(() =>
        {
            watch = new Watch(c) { Wanders = p.Style == Style.Wanderer };
            bot = Bots.Add(c, p.Style, p.Choice ?? O.Choice, O.Brave);
        });
        var mate = new Mate(c, p)
        {
            Watch = watch, Hand = (bot as Hand)!, Fps = p.Fps ?? O.Fps[i % O.Fps.Count], Joined = T, Key = key, Pending = _random.Next() * 0.03,
        };
        c.G.Events.On<SayStart>("say", e => mate.Starts.TryAdd(e.Id, T));
        c.Told += e =>
        {
            if (e.Kind is "host" or "pilot_lost" or "out" or "end") Note($"{mate.Describe()} reports {e.Kind} {e.Slot}");
        };
        All.Add(mate);
        OnAdd?.Invoke(mate);
        return mate;
    }

    /// <summary>Somebody goes. Their storage stays.</summary>
    public void Drop(Mate c, Going how = Going.Leave)
    {
        if (c.Gone) return;
        if (how == Going.Away) how = c.I % 2 == 1 ? Going.Silent : Going.Close;
        switch (how)
        {
            case Going.Leave:
                Try(c, "leave", () => c.C.Run(c.Crew.Leave));
                // As in the game: 0.3 s after the goodbye the connection is closed; the clock of this player has stopped here already.
                _ghosts.Add((T + 0.3, c.C.Link));
                break;
            case Going.Cut:
                c.C.Link.Leave();
                break;
            default:
                if (how == Going.Close) Try(c, "gone", () => c.C.Run(c.Crew.Gone));
                // Nobody signs them off, they just fall silent; after 8 s the relay also gives the place in the room away.
                Hub.Cut(c.C.Id, 1e9);
                _ghosts.Add((T + 8, c.C.Link));
                break;
        }
        c.Gone = true;
    }

    /// <summary>The line of this player is dead for so long; the game goes on.</summary>
    public void Cut(Mate c, double seconds)
    {
        Hub.Cut(c.C.Id, seconds);
        c.CutTill = T + seconds;
    }

    /// <summary>The computer hangs for so long.</summary>
    public void Freeze(Mate c, double seconds)
    {
        c.Frozen = true;
        Plan.Add((T + seconds, () => c.Frozen = false));
    }

    /// <summary>Comes back after so many seconds with the old storage and key.</summary>
    public void Back(Mate c, double seconds) => Plan.Add((T + seconds, () => Late(c.Again())));

    private void Try(Mate c, string what, Action action)
    {
        try
        {
            action();
        }
        catch (Exception e)
        {
            Bad("exception", $"{c.Describe()} {what}: {e}");
        }
    }

    // ---------- Time ----------

    public void Run(double seconds)
    {
        for (var end = T + seconds; T < end - 1e-9;) Step();
    }

    /// <summary>Runs until it has happened; false and a failure after so many seconds.</summary>
    public bool Until(Func<bool> condition, double limit, string what)
    {
        var end = T + limit;
        while (!condition())
        {
            if (T > end)
            {
                Bad("start", $"{what} (after {limit} s)");
                return false;
            }
            Step();
        }
        return true;
    }

    public void Step()
    {
        T += Dt;
        for (var i = _ghosts.Count - 1; i >= 0; i--)
        {
            if (T < _ghosts[i].T) continue;
            _ghosts[i].Link.Leave();
            _ghosts.RemoveAt(i);
        }
        Hub.Tick(Dt);
        foreach (var c in All.ToArray())
        {
            if (c.Gone) continue;
            if (c.Frozen)
            {
                // The game stands still, the time of day does not.
                c.C.Asleep += Dt;
                continue;
            }
            var d = 1 / c.Fps;
            for (c.Pending += Dt; c.Pending >= d - 1e-9 && !c.Gone; c.Pending -= d)
            {
                Try(c, "in the frame", () => c.C.Step(d));
                if (c.C.Lefts == 0) continue;
                c.Gone = true;
                Note($"{c.Describe()} is back at the title screen");
            }
        }
        Sane();
        if ((_next -= Dt) > 0) return;
        _next = 0.25;
        Look();
    }

    /// <summary>Does what is planned. Not in <see cref="Step"/>, for somebody who joins late needs steps of their own.</summary>
    public void DoPlan()
    {
        foreach (var x in Plan.ToArray())
        {
            if (T < x.T) continue;
            Plan.Remove(x);
            x.Run();
        }
    }

    // ---------- Start and late players ----------

    /// <summary>Lobby up to casting off, as in the menu. save = solo journey of the host.</summary>
    public bool Start(IReadOnlyList<Player> crew, CastOff how, string? save = null)
    {
        foreach (var p in crew)
        {
            var storage = p.Storage ?? new MemoryStorage();
            if (save is not null && how == CastOff.Solo && All.Count == 0) storage.Set(SaveGame.Key, save);
            var c = Add(p with { Open = All.Count == 0, Storage = storage });
            if (!Until(() => !c.Crew.Lobby.Waiting || c.Crew.Lobby.Refused is not null, 15, $"{c.Describe()} is not taken in")) return false;
            if (c.Crew.Lobby.Refused is { } why)
            {
                Bad("start", $"{c.Describe()} refused: {why}");
                return false;
            }
        }
        var n = crew.Count;
        if (!Until(() => Here.TrueForAll(c => c.Crew.Members.Count == n), 15, "The players do not see each other")) return false;
        foreach (var c in Here) if (c.Who is not null) c.C.Run(() => c.Crew.Lobby.Pick(c.Who));
        if (!Until(() => Here.TrueForAll(c => Here.TrueForAll(d => d.Who is not { } who || c.Crew.Who(who)?.Name == d.Crew.My.Name)), 15, "Cards differ")) return false;
        foreach (var c in Here) c.C.Run(() => c.Crew.Lobby.Ready(true));
        if (!Until(() => Host is { } h && h.Crew.Members.All(m => m.Ready), 15, "Ready does not arrive")) return false;
        var host = Host!;
        host.C.Run(() => host.Crew.Lobby.CastOff(how));
        if (!Until(() => Here.TrueForAll(c => c.Crew.Lobby.Started), 15, "Casting off does not arrive")) return false;
        return Until(() => Here.TrueForAll(c => c.Story.Running || c.Story.Done), 40, "The story does not run everywhere");
    }

    /// <summary>Joins in the middle of the journey, new or with the old storage.</summary>
    public Mate Late(Player p)
    {
        var c = Add(p);
        var lobby = c.Crew.Lobby;
        Until(() => !lobby.Waiting || lobby.Refused is not (null or Refusal.Asleep), 25, $"{c.Describe()}, late, is not taken in");
        if (p.Key is not null && lobby.Refused == Refusal.Full)
        {
            // Gets the slot back only after some seconds and reads "full" until then.
            var t0 = T;
            Until(() => lobby.Refused is null || !lobby.Waiting, 25, $"{c.Describe()} comes back and stays in front of a full ship");
            Note($"{c.Describe()} came back and read \"full\" for {T - t0:F1} s");
        }
        if (lobby.Refused is { } why)
        {
            // A stranger may stand in front of a full ship (the fourth slot is still kept free), somebody who comes back never.
            if (p.Key is not null || why != Refusal.Full) Bad("start", $"{c.Describe()}, late, refused: {why}");
            Note($"{c.Describe()} refused: {why}");
            Drop(c);
            return c;
        }
        c.Who ??= CrewTables.Everybody.Cast<Who?>().FirstOrDefault(w => !c.Crew.Session.Roster.Whos.Contains(w));
        if (c.Who is not null && !(c.Crew.My.Picked && c.Crew.My.Who == c.Who)) c.C.Run(() => lobby.Pick(c.Who));
        c.C.Run(() => lobby.Ready(true));
        if (Until(() => c.Crew.My.Picked || c.Gone, 15, $"{c.Describe()}, late, gets no card"))
            Until(() => c.Story.Running || c.Story.Done || c.Gone, 40, $"{c.Describe()}, late, does not come aboard");
        return c;
    }

    // ---------- A whole run ----------

    /// <summary>All stages in order, "mission/stage".</summary>
    public static readonly IReadOnlyList<string> Order = [.. MissionList.All.SelectMany(m => m.Stages.Select(s => $"{m.Id}/{s.Id}"))];

    private static readonly ConcurrentDictionary<string, Lazy<IReadOnlyDictionary<string, string>>> Journeys = new();

    /// <summary>Save games of solo play, one for each stage: a crew that takes the own journey along gets anywhere with them.</summary>
    public static IReadOnlyDictionary<string, string> SoloSaves(string choice) => Journeys.GetOrAdd(choice, c => new(() => PlayAlone(c))).Value;

    private static Dictionary<string, string> PlayAlone(string choice)
    {
        var before = (Loc.Here, TaskQueue.Current, Rhythm.Shift, Rhythm.Loose);
        Loc.Here = Lang.De;
        try
        {
            var bench = new StoryBench(record: false);
            var saves = new Dictionary<string, string>();
            bench.G.Events.On<SaveEvent>("save", e => saves.TryAdd($"{e.Step}/{e.Stage}", bench.G.Storage.Get(SaveGame.Key)!));
            bench.Play(new BotOptions { Choice = choice });
            return saves;
        }
        finally
        {
            (Loc.Here, TaskQueue.Current, Rhythm.Shift, Rhythm.Loose) = before;
        }
    }

    /// <summary>Save game to start at a mission or stage; the last one before if the stage has none.</summary>
    public static string SaveAt(string from, string choice)
    {
        var saves = SoloSaves(choice);
        if (from == "free/") return saves[from];
        var stage = from.Contains('/') ? from : Order.First(x => x.StartsWith(from + "/"));
        return Order.TakeWhile(x => x != stage).Append(stage).Reverse().Select(saves.GetValueOrDefault).First(x => x is not null)!;
    }

    /// <summary>A run from casting off to its end with all checks. each = before every step.</summary>
    public static Round Play(RoundOptions o, Action<Round>? setup = null, Action<Round>? each = null, Action<Round>? judge = null)
    {
        var r = new Round(o);
        var crew = o.Crew.Select((who, i) => new Player
        {
            Who = who, Name = Table.Names[(int)who], Style = o.Style[Math.Min(i, o.Style.Count - 1)], Lang = o.Lang[i % o.Lang.Count],
            Choice = o.Choices.ElementAtOrDefault(i),
        }).ToList();
        var save = o.From is null ? null : SaveAt(o.From, o.Choice);
        setup?.Invoke(r);
        var ok = r.Start(crew, save is null ? CastOff.New : CastOff.Solo, save);
        if (ok) ok = r.Sail(each);
        if (ok && crew.Count > 1 && r.Here.Count > 1 && (r.Hub.Sent == 0 || r.Here.Exists(c => c.Crew.Members.Count(m => !m.Lost) < 2)))
            r.Bad("net", $"The games ran side by side instead of together: {r.Hub.Sent} packets");
        if (ok) r.Settle();
        judge?.Invoke(r);
        if (!o.Idle) return r;
        foreach (var c in r.All)
        {
            c.Idle.Close();
            foreach (var x in c.Idle.Top) if (x.Length > 20) r.Bad("idle", $"{c.Describe()}: {x.Length:F1} s with nothing to do from {x.At} ({x.T:F1} s) [{x.How}]");
        }
        return r;
    }

    private bool Sail(Action<Round>? each)
    {
        Since = T;
        while (!(Stage == "free/" || (O.Until is { } until && (Stage == until || Stage.StartsWith(until + "/")))))
        {
            if (T - Since > O.Limit)
            {
                Bad("stuck", $"{Stage} takes more than {O.Limit} s");
                return false;
            }
            if (Here.Count == 0)
            {
                Bad("stuck", "nobody left");
                return false;
            }
            if (Fail.Count >= 25) return false;
            DoPlan();
            each?.Invoke(this);
            Step();
        }
        return true;
    }

    /// <summary>What still evens out gets its time, at most 60 s.</summary>
    private void Settle()
    {
        var end = T + 20;
        while (T < end) Step();
        // Compared afresh: the last comparison may have met the very frame in which the players change over one after the other.
        Even();
        while (_differences.Count > 0 && T < end + 40) Step();
        Even(true);
        if (Stage != "free/" && O.Until is not null) return;
        foreach (var c in Here) if (!c.Story.Done) Bad("end", $"{c.Describe()} is not exploring freely but at {c.Story.Step}/{c.Story.Stage?.Id}");
    }

    /// <summary>Fails the test with the first errors and where it is stuck.</summary>
    public void AssertClean() =>
        Assert.True(Fail.Count == 0, string.Join("\n", Fail.Take(8).Select(f => $"{f.T:F1} s {f.Stage} {f.Kind}: {f.Text}")) + "\n" + Cause());
}
