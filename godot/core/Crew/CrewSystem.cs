using System.Diagnostics;
using Echolot.Core.Crew.Net;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;

namespace Echolot.Core.Crew;

/// <summary>How somebody joins.</summary>
/// <param name="Code">Five letters.</param>
/// <param name="Open">This player opens the ship and becomes its host.</param>
/// <param name="Key">Secret key by which the own slot is found again; null = a new one.</param>
/// <param name="Real">Running time in ms; null = the clock of the computer. Only for tests; a loop link never asks it.</param>
/// <param name="Wall">Time of day in ms since 1970; null = the clock of the computer, or none with a loop link.</param>
public sealed record JoinOptions(string Code, string Name, bool Open = false, string? Key = null, Func<double>? Real = null, Func<double>? Wall = null);

/// <summary>
/// Payload of the event "crew". Kinds: join, back, lost, host (Slot leads now), seat (Free = nobody has it), pilot_lost, out (removed),
/// end (Why = how the connection ended).
/// </summary>
public sealed record CrewEvent(string Kind, int Slot, bool? Free = null, LinkEnd? Why = null);

/// <summary>
/// Port of src/crew/index.ts: holds slots, clock, keys and the parts together (CREW.md 3.3). The order of the systems stands only here.
/// The network and the order of the stages are in <see cref="Session"/>.
/// </summary>
public sealed class CrewSystem : ICrew
{
    private readonly GameCore g;
    private readonly Clock _clock;
    private readonly Keys _keys = new();
    private Scale? _scale;
    private int _scaleOf;
    private bool _left;

    private CrewSystem(GameCore game, ILink link, JoinOptions options)
    {
        g = game;
        // With a loop link the time of the game counts, and the time of day only if the bench has one.
        _clock = link.Kind == "loop" ? new Clock(null, options.Wall) : new Clock(options.Real ?? RunningTime, options.Wall ?? Session.TimeOfDay);
        _keys.Warn = text => g.Warn(text, null);
        Session = new Session(game, link, options, _clock, _keys);
        Heads = new Heads(game);
        Seats = new Seats(game);
        Finds = new Finds(game);
        Mark = new Mark(game);
        Figures = new Figures(game);
        Cabin = new CabinCrew(game);
        Tags = new Tags(game);
        Pings = new Pings(game);
        Help = new Help(game);
        Capsules = new Capsules(game);
        Brawl = new Brawl(game);
        IceCrew = new IceCrew(game);
        Ropes = new Ropes(game);
        Repair = new Repair(game);
        Ui = new CrewHud(game);
        Sound = new CrewSound(game);
    }

    private static double RunningTime() => Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;

    /// <summary>Creates the crew, enters it as g.Crew and hooks in all parts; there is no way back to solo play in this game.</summary>
    public static async GameTask<CrewSystem> Install(GameCore g, ILink link, JoinOptions options)
    {
        if (g.Crew is not null) throw new InvalidOperationException("There is a crew already");
        var c = new CrewSystem(g, link, options);
        g.Crew = c;
        // What was received counts before anything moves.
        g.AddFirst(c);
        // Without a picture (tests) there is no system for the ship's.
        g.InsertAfter(g.Get<IGameSystem>("shipView") is null ? "flight" : "shipView", c.Heads);
        // The story sees everything finished.
        g.InsertBefore("story", c.Seats, c.Finds, c.Mark, c.Brawl, c.IceCrew, c.Ropes, c.Repair, c.Capsules, c.Figures, c.Cabin, c.Help, c.Pings, c.Sound);
        g.Add(c.Tags);
        g.Add(c.Ui);
        IGameSystem[] parts =
        [
            c.Heads, c.Seats, c.Finds, c.Mark, c.Brawl, c.IceCrew, c.Ropes, c.Repair, c.Capsules, c.Figures, c.Cabin, c.Help, c.Pings, c.Sound, c.Tags, c.Ui,
        ];
        foreach (var part in parts) await part.Init();
        return c;
    }

    public string Name => "crew";
    internal Session Session { get; }
    internal Keys Keys => _keys;
    internal Clock Clock => _clock;

    public IHeads Heads { get; }
    public ISeats Seats { get; }
    public IFinds Finds { get; }
    public IMark Mark { get; }
    public IFigures Figures { get; }
    public ICabinCrew Cabin { get; }
    public ITags Tags { get; }
    public IPings Pings { get; }
    public IHelp Help { get; }
    public ICapsules Capsules { get; }
    public IBrawl Brawl { get; }
    public IIceCrew IceCrew { get; }
    public IRopes Ropes { get; }
    /// <summary>Tests put a listener around it.</summary>
    public IRepair Repair { get; internal set; }
    /// <summary>Tests put a listener around it.</summary>
    public ICrewUi Ui { get; internal set; }
    /// <summary>Tests put a listener around it.</summary>
    public ICrewSound Sound { get; internal set; }
    public Radio Radio => g.Get<StorySystem>("story")!.Radio;

    public int Me => Session.Me;
    public bool Host => Session.Host;
    public int? Boss => Session.HostSlot;
    public bool Pilot => Session.Pilot;
    public int N => Math.Max(1, Active.Count);
    public IReadOnlyList<Member> Members => Session.Members;
    public IReadOnlyList<Member> Active => Session.Active;
    public Member My => Session.My;
    public ILobby Lobby => Session.Lobby;
    public Run At => Session.Run;
    public CrewSave Book => Session.Book;
    public bool Quiet { get; set; }
    /// <summary>Mission of the save game that is being loaded ("m3", "free"), for the lobby.</summary>
    public string? Loads => Session.Loads;
    public Action? Left { get; set; }

    public bool Fast
    {
        get => Session.Fast;
        set => Session.Fast = value;
    }

    public Member? Who(Who who)
    {
        foreach (var m in Members) if (m.Picked && m.Who == who && !m.Lost) return m;
        return null;
    }

    public Scale Scale
    {
        get
        {
            var n = N;
            if (_scale is null || _scaleOf != n) (_scale, _scaleOf) = (Scales.Of(n), n);
            return _scale;
        }
    }

    public Figure? Figure(int slot) => Session.FigureOf(slot);
    public double Now() => _clock.Now();
    public void SetLaunch(double? at) => Session.SetLaunch(at);

    public void Update(double dt)
    {
        _clock.Update(dt);
        Session.Update();
        // Offers see their key first.
        Ui.Keys(dt);
        Repair.Keys(dt);
    }

    public void Late(double dt) => Session.Late();

    // ---------- Named decisions of a stage ----------

    public void Claim(string key, params double[] v)
    {
        if (!_keys.Done.ContainsKey(key)) Fast = false;
        _keys.Claim(Me, key, v);
    }

    public void Unclaim(string key) => _keys.Unclaim(Me, key);
    public IReadOnlyList<int> Claims(string key) => _keys.Claims(key);
    public double[]? Said(string key, int slot) => _keys.Said(key, slot);

    public Rec? Met(string key, By by = By.Any)
    {
        var claims = _keys.Claims(key);
        if (claims.Count == 0) return null;
        if (by != By.Any && !Agreed(claims, by)) return null;
        return new Rec(claims[0], _keys.Said(key, claims[0])!);
    }

    /// <summary>An empty round never fulfils "all".</summary>
    private bool Agreed(IReadOnlyList<int> claims, By by)
    {
        var active = Active;
        var n = 0;
        for (var i = 0; i < active.Count; i++)
            for (var j = 0; j < claims.Count; j++) if (claims[j] == active[i].Slot) n++;
        return active.Count > 0 && (by == By.All ? n == active.Count : n * 2 > active.Count);
    }

    public Rec? Rec(string key)
    {
        var rec = _keys.Rec(key) ?? Session.Rumor(key);
        // Here is something to decide: caught up.
        if (rec is null) Fast = false;
        return rec;
    }

    public void Guard(string key, Func<double[], bool> ok) => Session.Guards[key] = ok;

    public void Settle(string key, Rec rec)
    {
        if (Host) _keys.Settle(key, rec);
    }

    public void Revoke(string key)
    {
        if (Host) _keys.Revoke(key);
    }

    public void Signal(Signal name, params double[]? v) => Session.Signal(name, v);
    public IReadOnlyDictionary<int, double[]> Signals(Signal name) => Session.Signals(name);
    public void Event(EventKind kind, params double[] v) => Session.Event(kind, v);
    public Action OnEvent(Action<int, EventKind, double[]> handler) => Session.OnEvent(handler);

    public GameTask<(int I, int J)?> Gate(int i, int j) => Session.Gate(i, j);
    public void TakeSeat() => Session.TakeSeat();
    public void LeaveSeat() => Session.LeaveSeat();
    public void HandOver() => Session.HandOver();
    /// <summary>The window is minimised, or shown again.</summary>
    public void SetHidden(bool hidden) => Session.SetHidden(hidden);

    // ---------- Who is outside ----------

    /// <summary>Outside is whoever is in the same space as I am: terrain or dive.</summary>
    private bool Outside(Member m) => m.Body is { } b && !m.Lost && b.Dive == (g.Mode == "dive");

    public bool AnyOut()
    {
        foreach (var m in Members) if (m.Body is not null && !m.Lost) return true;
        return false;
    }

    public IReadOnlyList<Member> Within(in DVec3 p, double r)
    {
        List<Member>? near = null;
        foreach (var m in Members) if (Outside(m) && m.Body!.Pos.DistanceTo(p) < r) (near ??= []).Add(m);
        return near ?? (IReadOnlyList<Member>)[];
    }

    public Member? Nearest(in DVec3 p)
    {
        Member? best = null;
        var least = double.PositiveInfinity;
        foreach (var m in Members)
        {
            if (!Outside(m)) continue;
            var d = m.Body!.Pos.DistanceTo(p);
            if (d >= least) continue;
            least = d;
            best = m;
        }
        return best;
    }

    public void Put<T>(FeedKey<T> key, T? value) where T : class => Session.Put(key, value);
    public T? Feed<T>(FeedKey<T> key) where T : class => Session.Feed(key);
    public IReadOnlyList<Rival> Rivals(string machine) => Session.Rivals(machine);
    public bool ShowShip() => Session.ShowShip();
    public void Keep(SaveFile save) => Session.Keep(save);

    // ---------- Leaving ----------

    public void Leave()
    {
        if (_left) return;
        _left = true;
        try
        {
            g.Get<StorySystem>("story")?.Autosave();
        }
        catch (Exception e)
        {
            // Leaving must always be possible.
            g.Warn("Saving", e);
        }
        Session.Quit(() => Left?.Invoke());
    }

    /// <summary>The window closes right now ("pagehide" in the browser version): says goodbye at once.</summary>
    public void Gone()
    {
        if (!_left) Session.Gone();
    }
}
