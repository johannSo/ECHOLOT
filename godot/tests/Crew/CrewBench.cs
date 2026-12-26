using System.Text.Json.Nodes;
using Echolot.Core;
using Echolot.Core.Crew;
using Echolot.Core.Crew.Net;
using Echolot.Core.Game;
using Echolot.Core.Story;

namespace Echolot.Tests.Crew;

/// <summary>How a player joins the bench.</summary>
internal sealed record ClientOptions
{
    public required string Name { get; init; }
    public bool Open { get; init; }
    public string? Key { get; init; }
    /// <summary>Null = an empty one; two clients with the same one are two games on one computer.</summary>
    public MemoryStorage? Storage { get; init; }
    public uint Seed { get; init; } = 1;
    public Lang Lang { get; init; } = Lang.De;
    /// <summary>"lan": the key for coming back is stored, and real clocks count.</summary>
    public string Kind { get; init; } = "loop";
    public string Code { get; init; } = "ABCDE";
    /// <summary>Stands in the main menu, as in the real game; otherwise in flight.</summary>
    public bool Menu { get; init; } = true;
    /// <summary>Instead of the silent game.</summary>
    public Func<GameCore, ISound>? Sound { get; init; }
    /// <summary>The dive counts from the centre of Europa, as the game does.</summary>
    public bool Deep { get; init; }
}

/// <summary>A connection the tests can listen to and forge.</summary>
internal sealed class TestLink(ILink inner, string kind) : ILink
{
    /// <summary>Changes what is sent.</summary>
    public Func<JsonObject, JsonObject>? Forge { get; set; }
    /// <summary>Changes what is seen of the others.</summary>
    public Func<IReadOnlyList<PeerInfo>, IReadOnlyList<PeerInfo>>? Bend { get; set; }

    public string Kind => kind;
    public string Me => inner.Me;
    public bool Up => inner.Up;
    public void Set(JsonObject patch) => inner.Set(Forge?.Invoke(patch) ?? patch);
    public IReadOnlyList<PeerInfo> Peers() => Bend?.Invoke(inner.Peers()) ?? inner.Peers();
    public void OnEnd(Action<LinkEnd> handler) => inner.OnEnd(handler);
    public void Leave() => inner.Leave();
}

/// <summary>
/// One player with a complete game of their own: the systems of <see cref="StoryBench"/> and a crew. Several of them run in one process
/// and on one thread, so everything that belongs to a thread is set for the one whose turn it is (<see cref="Run"/>).
/// </summary>
internal sealed class CrewClient
{
    /// <summary>Time of day when a test begins: 1 January 2030.</summary>
    private const double Begin = 1893456000000;

    private readonly Lang _lang;
    private double _shift, _loose = 1;

    public CrewClient(int index, LoopHub hub, ClientOptions options)
    {
        Index = index;
        _lang = options.Lang;
        Storage = options.Storage ?? new MemoryStorage();
        Link = new TestLink(hub.Net().Join(options.Code).Value, options.Kind);
        StoryBench bench = null!;
        CrewSystem crew = null!;
        Run(() =>
        {
            bench = new StoryBench(Storage, sound: options.Sound, seed: options.Seed, record: false, deep: options.Deep);
            bench.G.Warn = (text, e) => Errors.Add(e is null ? text : $"{text}: {e}");
            if (options.Menu) bench.G.SetMode("menu");
            bench.G.Events.On<CrewEvent>("crew", e =>
            {
                Heard.Add(e.Kind);
                Told?.Invoke(e);
            });
            var installed = CrewSystem.Install(bench.G, Link, new JoinOptions(
                options.Code, options.Name, options.Open, options.Key, () => T * 1000, () => Begin + (T + Asleep) * 1000));
            bench.G.Tasks.Run();
            crew = installed.Value;
            crew.Left = () => Lefts++;
        });
        Bench = bench;
        Crew = crew;
    }

    public int Index { get; }
    public StoryBench Bench { get; }
    public CrewSystem Crew { get; }
    public TestLink Link { get; }
    public MemoryStorage Storage { get; }
    public GameCore G => Bench.G;
    public StorySystem Story => Bench.Story;
    public Session Session => Crew.Session;
    public string Id => Link.Me;

    /// <summary>Warnings of the game.</summary>
    public List<string> Errors { get; } = [];
    /// <summary>Kinds of the events "crew".</summary>
    public List<string> Heard { get; } = [];
    public Action<CrewEvent>? Told { get; set; }
    /// <summary>How often the game was told to go back to the title screen.</summary>
    public int Lefts { get; private set; }
    /// <summary>Is not there any more.</summary>
    public bool Gone { get; set; }
    /// <summary>The computer hangs: connected, but does nothing.</summary>
    public bool Frozen { get; set; }
    /// <summary>Own clock in s, runs with the game.</summary>
    public double T { get; private set; }
    /// <summary>So long the computer slept: counts in the time of day only.</summary>
    public double Asleep { get; set; }

    /// <summary>Does something in the game of this player; then everything queued by it.</summary>
    public void Run(Action action)
    {
        var (lang, queue, shift, loose) = (Loc.Here, TaskQueue.Current, Rhythm.Shift, Rhythm.Loose);
        Loc.Here = _lang;
        if (Bench is not null) TaskQueue.Current = G.Tasks;
        (Rhythm.Shift, Rhythm.Loose) = (_shift, _loose);
        try
        {
            action();
            if (Bench is not null) G.Tasks.Run();
        }
        finally
        {
            (_shift, _loose) = (Rhythm.Shift, Rhythm.Loose);
            (Loc.Here, TaskQueue.Current, Rhythm.Shift, Rhythm.Loose) = (lang, queue, shift, loose);
        }
    }

    public T Run<T>(Func<T> action)
    {
        T result = default!;
        Run(() => { result = action(); });
        return result;
    }

    public void Step(double dt) => Run(() =>
    {
        T += dt;
        Bench.Step(dt);
    });
}

/// <summary>Rebuild of the class Table in tests/crewunit.mjs: several games at one table, 30 frames per second.</summary>
internal sealed class Table
{
    public const double Dt = 1 / 30.0;
    public static readonly string[] Names = ["Lea", "Jo", "Ümit", "Ann"];

    private readonly uint _seed;
    private readonly string _kind;

    /// <param name="kind">"lan": keys for coming back are stored as in the real game.</param>
    public Table(uint seed, string kind = "loop", LoopOptions? net = null)
    {
        _seed = seed;
        _kind = kind;
        Hub = new LoopHub((net ?? new LoopOptions { Delay = (0.04, 0.2), Loss = 0.05 }) with { Seed = seed }) { Warn = text => HubErrors.Add(text) };
    }

    public LoopHub Hub { get; }
    public List<string> HubErrors { get; } = [];
    public List<CrewClient> All { get; } = [];
    public double T { get; private set; }
    public List<CrewClient> Here => All.FindAll(c => !c.Gone);
    public List<CrewClient> Leads => All.FindAll(c => !c.Gone && c.Session.Lead);

    public CrewClient Add(bool open = false, string? key = null, MemoryStorage? storage = null, string? name = null)
    {
        var i = All.Count;
        var c = new CrewClient(i, Hub, new ClientOptions
        {
            Name = name ?? Names[i % 4], Open = open, Key = key, Storage = storage, Seed = _seed * 10 + (uint)i, Kind = _kind,
        });
        All.Add(c);
        return c;
    }

    /// <summary>Lets all games run for so long, or until something has happened (then true). until is asked after every frame.</summary>
    public bool Run(double seconds, Func<bool>? until = null)
    {
        for (var end = T + seconds; T < end - 1e-9;)
        {
            T += Dt;
            Hub.Tick(Dt);
            foreach (var c in All) if (!c.Gone && !c.Frozen) c.Step(Dt);
            if (until?.Invoke() == true) return true;
        }
        return false;
    }

    /// <summary>The computer is switched off: nobody says goodbye.</summary>
    public void Off(CrewClient c)
    {
        Hub.Cut(c.Id, 1e9);
        c.Gone = true;
    }

    /// <summary>The game is closed, as with F5 in the browser version.</summary>
    public static void Close(CrewClient c)
    {
        c.Link.Leave();
        c.Gone = true;
    }

    /// <summary>Casts off together with n players.</summary>
    public Table Start(int n, CastOff how = CastOff.New, MemoryStorage? storage = null)
    {
        for (var i = 0; i < n; i++) Add(i == 0, "schluesselN" + i, i == 0 ? storage : null);
        return Go(n, how);
    }

    /// <summary>Three at the table with keys stored as in the real game; on the way unless lobby.</summary>
    public Table Crewed(int n = 3, bool lobby = false)
    {
        for (var i = 0; i < n; i++) Add(i == 0);
        return Go(n, CastOff.New, lobby);
    }

    private Table Go(int n, CastOff how, bool lobby = false)
    {
        Run(8, () => Here.TrueForAll(c => c.Crew.Members.Count == n));
        for (var i = 0; i < Here.Count; i++)
        {
            var c = Here[i];
            c.Run(() => c.Crew.Lobby.Pick((Who)c.Index));
        }
        Run(8, () => Here.TrueForAll(c => c.Crew.Members.All(m => m.Picked)));
        if (lobby) return this;
        All[0].Run(() => All[0].Crew.Lobby.CastOff(how));
        Run(20, () => Here.TrueForAll(c => c.Crew.At.No > 0 && c.Story.Running && c.Session.Entered == c.Crew.At.No));
        return this;
    }

    /// <summary>Where the players know different things; "" = all the same.</summary>
    public string Differences()
    {
        var all = Here.ConvertAll(Known);
        return all.TrueForAll(x => x == all[0]) ? "" : string.Join(" | ", all);
    }

    private static string Known(CrewClient c)
    {
        var (r, at) = (c.Session.Roster, c.Crew.At);
        var done = c.Crew.Keys.Done.Select(x => $"{x.Key}:{x.Value.Slot}:{string.Join(',', x.Value.V)}").Order(StringComparer.Ordinal);
        return $"{r.Epoch} [{string.Join(',', r.Peers)}] [{string.Join(',', r.Whos)}] {r.Pilot} {at.No} {at.I}/{at.J} {string.Join(';', done)}";
    }

    /// <summary>No game has complained, and nobody has changed what belongs to all.</summary>
    public void AssertClean()
    {
        var errors = All.SelectMany(c => c.Errors.Where(x => !x.StartsWith("Mission ")).Select(x => $"Slot {c.Index}: {x}")).Concat(HubErrors).ToList();
        Assert.True(errors.Count == 0, string.Join("\n", errors.Take(3)));
        Assert.False(Hub.Touched, "Somebody has changed a received packet");
    }

    public void AssertSame() => Assert.Equal("", Differences());
}
