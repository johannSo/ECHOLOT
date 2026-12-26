using Echolot.Core;
using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Core.World;

namespace Echolot.Tests.Crew;

/// <summary>
/// Stands in for the crew system: members, claims, signals and feeds are set by the test, the parts under test are the real ones.
/// Nothing goes over a network; own signals and events are seen at once.
/// </summary>
internal sealed class FakeCrew : ICrew
{
    private readonly GameCore g;
    private readonly Dictionary<Signal, Dictionary<int, double[]>> _signals = [];
    private static readonly Dictionary<int, double[]> None = [];
    private readonly Dictionary<string, object?> _feeds = [];
    private readonly Dictionary<string, List<(int Slot, double[] V)>> _claims = [];
    private readonly Dictionary<string, Rec> _recs = [];
    private readonly List<Action<int, EventKind, double[]>> _hear = [];
    private readonly List<Member> _members = [];

    public FakeCrew(GameCore game, int players = 3, int me = 1, int pilot = 0)
    {
        g = game;
        Me = me;
        for (var i = 0; i < players; i++) Join(i, i == pilot ? Station.Pilot : Station.None);
        Radio = new Radio(g);
        Heads = new Heads(g);
        Seats = new Seats(g);
        Finds = new Finds(g);
        Mark = new Mark(g);
        Figures = new Figures(g);
        Cabin = new CabinCrew(g);
        Tags = new Tags(g);
        Pings = new Pings(g);
        Help = new Help(g);
        Capsules = new Capsules(g);
        Brawl = new Brawl(g);
        IceCrew = new IceCrew(g);
        Ropes = new Ropes(g);
        Repair = new Repair(g);
        g.Crew = this;
    }

    public static readonly string[] Names = ["Jo", "Bea", "Cem", "Dora"];

    public Member Join(int slot, Station station = Station.None)
    {
        var m = new Member { Slot = slot, Name = Names[slot], Me = slot == Me, Who = (Who)slot, Picked = true, Station = station, Color = CrewTables.Color[slot] };
        _members.RemoveAll(x => x.Slot == slot);
        _members.Add(m);
        _members.Sort((a, b) => a.Slot - b.Slot);
        return m;
    }

    public Member this[int slot]
    {
        get
        {
            // Asked in every frame: no lambda, some tests count what is allocated.
            foreach (var m in _members) if (m.Slot == slot) return m;
            return null!;
        }
    }

    // ---------- Set by the test ----------

    public double Clock { get; set; } = 100;
    public Dictionary<int, Figure> Shown { get; } = [];
    public List<(EventKind Kind, double[] V)> Sent { get; } = [];
    /// <summary>Calls to TakeSeat (+1) and LeaveSeat (−1).</summary>
    public List<int> SeatCalls { get; } = [];
    public Func<bool>? ShipShown { get; set; }
    /// <summary>What the others say about machines.</summary>
    public List<Rival> Others { get; } = [];

    /// <summary>An event of somebody else arrives.</summary>
    public void Hear(int from, EventKind kind, params double[] v)
    {
        foreach (var f in _hear.ToArray()) f(from, kind, v);
    }

    /// <summary>Signal of somebody else; null takes it back.</summary>
    public void Say(int slot, Signal name, params double[]? v)
    {
        if (!_signals.TryGetValue(name, out var of)) _signals[name] = of = [];
        if (v is null) of.Remove(slot);
        else of[slot] = v;
    }

    /// <summary>The host gives the pilot's seat to somebody; whoever wished for it has it now.</summary>
    public void GiveSeat(int slot)
    {
        foreach (var m in _members) if (m.Station == Station.Pilot) m.Station = Station.None;
        this[slot].Station = Station.Pilot;
        Say(slot, Core.Crew.Signal.Seat, null);
    }

    public void Claims(string key, int slot, params double[] v)
    {
        if (!_claims.TryGetValue(key, out var list)) _claims[key] = list = [];
        list.RemoveAll(x => x.Slot == slot);
        list.Add((slot, v));
    }

    /// <summary>Nobody claims this any more.</summary>
    public void Drop(string key) => _claims.Remove(key);

    /// <summary>Has left the ship for good.</summary>
    public void Remove(int slot) => _members.RemoveAll(m => m.Slot == slot);

    // ---------- ICrew ----------

    public string Name => "crew";
    public int Me { get; }
    public bool Host { get; set; }
    public int? Boss => 0;
    public bool Pilot => My.Station == Station.Pilot;
    public int N => Math.Max(1, Active.Count);
    public IReadOnlyList<Member> Members => _members;
    private readonly List<Member> _active = [];
    public IReadOnlyList<Member> Active
    {
        get
        {
            _active.Clear();
            foreach (var m in _members) if (!m.Lost && !m.Away) _active.Add(m);
            return _active;
        }
    }

    public Member? Who(Who who) => _members.Find(m => m.Who == who);
    public Member My => this[Me];
    /// <summary>Only for tests that ask for the lobby.</summary>
    public ILobby? Berth { get; set; }
    public ILobby Lobby => Berth ?? throw new NotSupportedException();
    public Run At { get; set; } = new();
    public void SetLaunch(double? at) => At = At with { Launch = at };
    public Scale Scale => Scales.Of(N);
    public bool Quiet { get; set; }
    public double Now() => Clock;
    public Figure? Figure(int slot) => Shown.GetValueOrDefault(slot);
    public CrewSave Book { get; } = new();
    public void Claim(string key, params double[] v) => Claims(key, Me, v);
    public void Unclaim(string key) => _claims.GetValueOrDefault(key)?.RemoveAll(x => x.Slot == Me);
    public IReadOnlyList<int> Claims(string key) => _claims.TryGetValue(key, out var list) ? [.. list.Select(x => x.Slot)] : [];
    public double[]? Said(string key, int slot) => _claims.GetValueOrDefault(key)?.Find(x => x.Slot == slot).V;

    public Rec? Met(string key, By by = By.Any)
    {
        if (!_claims.TryGetValue(key, out var list) || list.Count == 0) return null;
        var need = by switch { By.Any => 1, By.All => N, _ => N / 2 + 1 };
        return list.Count >= need ? new Rec(list[0].Slot, list[0].V) : null;
    }

    public Rec? Rec(string key) => _recs.GetValueOrDefault(key);
    public void Guard(string key, Func<double[], bool> ok) { }
    public void Settle(string key, Rec rec) => _recs[key] = rec;
    public void Revoke(string key) => _recs.Remove(key);
    public void Signal(Signal name, params double[]? v) => Say(Me, name, v);
    public IReadOnlyDictionary<int, double[]> Signals(Signal name) => _signals.TryGetValue(name, out var of) ? of : None;

    public void Event(EventKind kind, params double[] v)
    {
        Sent.Add((kind, v));
        Hear(Me, kind, v);
    }

    public Action OnEvent(Action<int, EventKind, double[]> handler)
    {
        _hear.Add(handler);
        return () => _hear.Remove(handler);
    }

    public GameTask<(int I, int J)?> Gate(int i, int j) => throw new NotSupportedException();
    public bool Fast { get; set; }

    public void TakeSeat()
    {
        SeatCalls.Add(1);
        Say(Me, Core.Crew.Signal.Seat, 1);
    }

    public void LeaveSeat()
    {
        SeatCalls.Add(-1);
        Say(Me, Core.Crew.Signal.Seat, null);
    }

    public bool AnyOut() => _members.Exists(m => m.Body is not null);
    public IReadOnlyList<Member> Within(in DVec3 p, double r)
    {
        var at = p;
        return [.. _members.Where(m => m.Body is { } b && b.Pos.DistanceTo(at) < r)];
    }

    public Member? Nearest(in DVec3 p)
    {
        var at = p;
        return _members.Where(m => !m.Me && m.Body is not null).MinBy(m => m.Body!.Pos.DistanceTo(at));
    }

    public void Put<T>(FeedKey<T> key, T? value) where T : class => _feeds[key.Name] = value;
    public T? Feed<T>(FeedKey<T> key) where T : class => _feeds.GetValueOrDefault(key.Name) as T;
    public IReadOnlyList<Rival> Rivals(string machine) => Others;
    public bool ShowShip() => ShipShown?.Invoke() ?? false;
    public void Keep(SaveFile save) { }
    public void Leave() { }
    public Action? Left { get; set; }
    public void HandOver() { }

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
    public IRepair Repair { get; }
    ICrewUi ICrew.Ui => Ui;
    ICrewSound ICrew.Sound => Voice ?? Sound;
    /// <summary>The real sounds instead of the list.</summary>
    public ICrewSound? Voice { get; set; }
    public FakeCrewUi Ui { get; } = new();
    public FakeCrewSound Sound { get; } = new();
    public Radio Radio { get; }

    internal sealed class FakeCrewUi : ICrewUi
    {
        private GameTask<bool>? _task;
        public Offer? Open { get; private set; }
        public string Name => "crewui";
        public string? Asking => Open?.Id;

        public GameTask<bool> Offer(Offer offer)
        {
            Answer(false);
            Open = offer;
            return _task = new GameTask<bool>();
        }

        public void Withdraw(string id)
        {
            if (Asking == id) Answer(false);
        }

        /// <summary>The player presses the key, or lets the time pass.</summary>
        public void Answer(bool yes)
        {
            Open = null;
            _task?.Resolve(yes);
            _task = null;
        }

        public void Vote(CrewVote? vote) { }
        public void Role(string? text, string? hint = null) { }
        public void Tasks(IReadOnlyList<CrewTask> list) { }
        public void Count(double? seconds) { }
        public void Join(JoinStep? step) { }
        public string? WhoDid(string key) => null;
        public void Keys(double dt) { }
    }

    internal sealed class FakeCrewSound : ICrewSound
    {
        public List<string> Played { get; } = [];
        public string Name => "crewsound";
        public void Crew(string name, DVec3? pos = null, int? from = null) => Played.Add(name);
        public void Ignition(int holding) { }
        public bool Hush => false;
    }
}

/// <summary>A game with a stand-in for the crew: real flight, suit, scan and parts over a smooth or hilly body, 30 frames per second.</summary>
internal sealed class PartBench
{
    public const double Dt = 1 / 30.0;

    public GameCore G { get; } = new(new MemoryStorage(), 12345);
    public FakeCrew Crew { get; }
    public FakeUi Ui { get; } = new();
    public FakeStory Story { get; } = new();
    public Flight Flight { get; }
    public Eva Eva { get; }
    /// <summary>Only with dive: true, under a smooth ceiling of ice.</summary>
    public Dive Dive { get; } = null!;
    public Heads Heads => (Heads)Crew.Heads;
    /// <summary>What stays pressed.</summary>
    public Dictionary<string, double> Keys { get; } = [];
    public Action? Before { get; set; }

    /// <param name="height">Height of the terrain above the mean radius at a direction; null = no terrain at all.</param>
    public PartBench(int players = 3, int me = 1, int pilot = 0, string body = "moon", double alt = 9e5, Func<DVec3, double>? height = null, bool dive = false)
    {
        G.Warn = (what, e) => Assert.Fail($"{what}: {e}");
        G.SetRef(body);
        var r = G.World.Ref.R;
        G.Ship.Pos = new DVec3(0.36, 0.48, 0.8) * (r + alt);
        G.Ship.Vel = DVec3.Zero;
        G.Ship.Quat = MathX.LookQuat(new DVec3(0.8, 0, -0.36), G.Ship.Pos.Normalized());
        G.Ship.Alt = G.Ship.RadarAlt = alt;
        if (height is not null)
        {
            G.Terrain = new Relief(r, height);
            G.SurfaceId = body;
            G.SurfaceReady = true;
        }
        Crew = new FakeCrew(G, players, me, pilot);
        // The others do not send a ship: it stays where the test puts it.
        Crew.ShipShown = () => true;
        G.Add(Crew);
        G.Add(new Cruise(G) { Now = () => G.Time * 1000 });
        G.Add(new Guide(G));
        Flight = G.Add(new Flight(G));
        G.Add(Crew.Heads);
        Eva = G.Add(new Eva(G));
        if (dive) Dive = G.Add(new Dive(G, () => GameTask.FromResult(SmoothIce())));
        G.Add(new Interact(G));
        G.Add(new Scan(G));
        G.Add(new Receiver(G));
        G.Add(new Machines(G));
        G.Add(new IceFight(G));
        G.Add(new Logbook(G));
        foreach (var part in new IGameSystem[] { Crew.Seats, Crew.Finds, Crew.Mark, Crew.Capsules, Crew.Cabin, Crew.Help, Crew.Pings }) G.Add(part);
        G.Add(Story);
        G.Add(Ui);
        G.Input.Locked = true;
        _ = G.Init();
        G.Tasks.Run();
        G.SetMode("flight");
    }

    public void Step(double dt = Dt)
    {
        Crew.Clock += dt;
        foreach (var (key, v) in Keys) G.Input.Virtual[key] = v;
        Before?.Invoke();
        // What the crew system knows about the own suit.
        if (Crew.My.Body is { Dive: false } body && Eva.Active) (body.Pos, body.Up, body.Fwd, body.Face) = (Eva.Pos, Eva.Up, Eva.Fwd, Eva.Face);
        if (Crew.My.Body is { Dive: true } capsule) (capsule.Pos, capsule.Vel, capsule.Fwd, capsule.Lamp) = (Dive.Pos, Dive.Vel, Dive.Forward, Dive.Lamp);
        Crew.My.O2 = Eva.O2;
        G.Step(dt);
        G.Input.Virtual.Clear();
    }

    public void Run(double seconds)
    {
        for (var i = 0; i < (int)Math.Round(seconds / Dt); i++) Step();
    }

    public void Press(string action)
    {
        G.Input.Press(action);
        Step();
    }

    /// <summary>Puts the player outside, on the ground, so many metres east and north of the ship.</summary>
    public void Outside(double east = 0, double north = 0)
    {
        G.SetMode("eva");
        Eva.Active = true;
        Eva.Locked = false;
        Eva.SetPose(Ground(east, north));
        Crew.My.Station = Station.None;
        Crew.My.Body = new CrewBody { Pos = Eva.Pos };
    }

    /// <summary>Everybody goes down through the ice; the others appear where the test puts them.</summary>
    public void GoDown()
    {
        Crew.My.Station = Station.None;
        _ = Dive.Begin();
        G.Tasks.Run();
        for (var i = 0; i < 1500 && Dive.Phase != DivePhase.Water; i++) Step();
        Assert.Equal(DivePhase.Water, Dive.Phase);
        Crew.My.Body = new CrewBody { Dive = true, Pos = Dive.Pos };
    }

    /// <summary>A friend in a capsule; local place.</summary>
    public CrewBody Capsule(int slot, double x, double y, double z)
    {
        Crew[slot].Station = Station.None;
        return Crew[slot].Body = new CrewBody { Dive = true, Lamp = true, Pos = new DVec3(x, y + DiveLayout.RY, z) };
    }

    /// <summary>The two tiles of the ceiling without their relief: the models of the game are not needed for this.</summary>
    private static IceUnderside SmoothIce()
    {
        const string json = """
            {"nodes":[{"name":"ceiling","mesh":0}],"meshes":[{"primitives":[{"attributes":{"POSITION":0},"indices":1}]}],
            "accessors":[{"bufferView":0,"componentType":5126,"count":4},{"bufferView":1,"componentType":5125,"count":6}],
            "bufferViews":[{"byteOffset":0},{"byteOffset":48}]}
            """;
        var text = System.Text.Encoding.UTF8.GetBytes(json.PadRight((json.Length + 3) / 4 * 4));
        using var file = new MemoryStream();
        using var w = new BinaryWriter(file);
        w.Write(0x46546c67);
        w.Write(2);
        w.Write(20 + text.Length + 8 + 72);
        w.Write(text.Length);
        w.Write(0x4e4f534a);
        w.Write(text);
        w.Write(72);
        w.Write(0x004e4942);
        foreach (var v in (float[])[-30, 0, -30, 30, 0, -30, -30, 0, 30, 30, 0, 30]) w.Write(v);
        foreach (var i in (int[])[0, 2, 1, 1, 2, 3]) w.Write(i);
        using var tile = new GlbFile(file.ToArray());
        return new IceUnderside(tile, tile);
    }

    /// <summary>Place on the ground, so many metres east and north of the ship.</summary>
    public DVec3 Ground(double east, double north, double above = 0)
    {
        var up = G.Ship.Pos.Normalized();
        var (e, n) = MathX.EastNorth(up);
        var d = G.Ship.Pos.AddScaled(e, east).AddScaled(n, north).Normalized();
        return d * (G.World.Ref.R + (G.Terrain?.HeightAt(d) ?? 0) + above);
    }

    /// <summary>A friend stands there.</summary>
    public CrewBody Friend(int slot, in DVec3 pos)
    {
        Crew[slot].Station = Station.None;
        return Crew[slot].Body = new CrewBody { Pos = pos, Up = pos.Normalized() };
    }

    internal sealed class Relief(double r, Func<DVec3, double> height) : ITerrain
    {
        /// <summary>For places that are steeper than the heights say.</summary>
        public Func<DVec3, DVec3>? Normal { get; set; }
        public int Pending => 0;
        public int Drawn => 99;
        public bool NearReady => true;
        public double? SeaLevel { get; set; }
        public double HeightAt(in DVec3 dir) => height(dir.Normalized());
        public double Altitude(in DVec3 pos) => pos.Length - r - HeightAt(pos);

        public DVec3 NormalAt(in DVec3 pos, double eps)
        {
            if (Normal is { } given) return given(pos);
            var up = pos.Normalized();
            var (e, n) = MathX.EastNorth(up);
            double x = HeightAt(up.AddScaled(e, eps / r)) - HeightAt(up.AddScaled(e, -eps / r)), y = HeightAt(up.AddScaled(n, eps / r)) - HeightAt(up.AddScaled(n, -eps / r));
            return up.AddScaled(e, -x / (2 * eps)).AddScaled(n, -y / (2 * eps)).Normalized();
        }
    }

    internal sealed class FakeStory : IStoryGoal
    {
        public string Name => "story";
        public Goal Goal { get; set; } = new() { Kind = "wait" };
        public Goal ActiveGoal => Goal;
        public bool Recovering { get; set; }
        public bool Done { get; set; }
        public bool Cine { get; set; }
        public bool Choosing => false;
        public string? Step { get; set; } = "m1";
        public bool RadioBusy { get; set; }
        public bool Running { get; set; } = true;
        public Func<DVec3?>? LandTarget { get; set; }
        public string? LandPlace { get; set; }
        public double Stuck { get; set; }
    }

    internal sealed class FakeUi : IUi
    {
        public List<string> Notes { get; } = [];
        public Dictionary<string, MarkerDef> Markers { get; } = [];
        public Dictionary<string, (string Text, PromptOpts? Opts)> Prompts { get; } = [];
        IEnumerable<MarkerDef> IUi.Markers => Markers.Values;
        public string Name => "ui";
        public bool MenuOpen { get; set; }
        public bool Read(string part) => Notes.Exists(n => n.Contains(part, StringComparison.Ordinal));
        public void Notify(string text, string kind) => Notes.Add(text);

        public void Prompt(string id, string? text, PromptOpts? opts)
        {
            if (text is null) Prompts.Remove(id);
            else Prompts[id] = (text, opts);
        }

        public void Marker(string id, MarkerDef? marker)
        {
            if (marker is null) Markers.Remove(id);
            else Markers[id] = marker;
        }

        public GameTask Fade(double to, double seconds, DVec3? color) => GameTask.Completed;
        public void Subtitle(string who, string text, double seconds) { }
        public void Objective(string? text, string? hint) { }
        public GameTask Title(string big, string? small, double seconds) => GameTask.Completed;
        public GameTask<string> Choice(string question, IReadOnlyList<ChoiceOption> options) => GameTask.FromResult("");
        public void Letterbox(bool on) { }
        public void Hud(bool visible) { }
        public GameTask Credits() => GameTask.Completed;
        public void OpenMap() { }
        public void OpenLog(string? id) { }
    }
}
