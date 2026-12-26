using System.Text.Json.Nodes;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story.Coop;
using Echolot.Core.Story.Missions;
using Echolot.Core.World;

namespace Echolot.Core.Story;

/// <summary>What the title screen says about the save game.</summary>
public sealed record SaveInfo(string Step, string Title, string Date, bool Done, double PlayTime);

/// <summary>Whether something is possible, and if not, why.</summary>
public readonly record struct Permission(bool Ok, string? Reason = null);

/// <summary>
/// Port of src/story/story.ts: plays the missions as async methods in game time that can be broken off, saves at every
/// stage, and picks the player up after accidents.
/// </summary>
/// <remarks>
/// Has to be the last system. The Godot side draws <see cref="Props"/> and <see cref="Carry"/>, and calls
/// <see cref="Autosave"/> before the window closes and before it goes back to the title screen.
/// </remarks>
public sealed class StorySystem : IStoryGoal
{
    private sealed class Waiter
    {
        public required Func<bool> Check;
        public required GameTask<bool> Task;
        /// <summary>Stage it belongs to, −1 = none: it survives a change of stage and an accident.</summary>
        public required int Token;
        public double Left;
        public bool Fulfilled;
    }

    /// <summary>What stands in the display, to notice changes.</summary>
    private readonly record struct Display(string Kind, string? Text, string? Hint, bool Landed = false, bool OnFoot = false);

    /// <summary>From which mission on a world is open.</summary>
    private static readonly Dictionary<string, int> Opens = new()
    {
        ["moon"] = 0, ["earth"] = 0, ["jupiter"] = 4, ["io"] = 4, ["ganymede"] = 4, ["callisto"] = 4, ["europa"] = 5,
        ["saturn"] = 6, ["uranus"] = 8, ["neptune"] = 9, ["pluto"] = 99, ["charon"] = 99,
    };

    private readonly Dictionary<string, SiteRef> _sites = [];
    private readonly List<string> _freePoints = [];
    private readonly List<Waiter> _ready = [];
    private List<Waiter> _waiters = [];
    private Ctx? _ctx;
    private string? _saveStage;
    private bool _toldNotSaved;
    private SavedShip? _lastShip;
    private Txt _text, _hint;
    private Display _shown;
    private double _shownFor;
    private TravelTarget? _away;
    private Goal? _wayBack;
    private Func<DVec3?>? _look;
    private double _lookNow, _lookWant, _lookFov = 1;
    private DVec3 _lastDir = new(0, 0, -1);
    /// <summary>Body on which autoland is wanted while the terrain still loads.</summary>
    private string? _wantAuto;
    /// <summary>The next gate is entered to catch up.</summary>
    private bool _follows;
    private Bord? _bord;

    public StorySystem(GameCore game)
    {
        G = game;
        Radio = new Radio(game);
        Barks = new Barks(game, this);
        Carry = new Carry(game, this);
        Roam = new FreeRoam(game, this);
    }

    public string Name => "story";
    public GameCore G { get; }
    public Radio Radio { get; }
    public bool RadioBusy => Radio.Busy;
    public Barks Barks { get; }
    /// <summary>What is carried, and what stays where it was put down.</summary>
    public Carry Carry { get; }
    public FreeRoam Roam { get; }
    /// <summary>Single pieces of the running stage (<see cref="Ctx.Prop"/>).</summary>
    public HashSet<Prop> Props { get; } = [];
    /// <summary>Circles of light on the ice (<see cref="LightRing"/>).</summary>
    public HashSet<LightRing> Rings { get; } = [];
    /// <summary>Countdown, suggested courses, keeping pace: only in co-op.</summary>
    public Bord Bord => _bord ??= new Bord(this);
    /// <summary>The next stage is entered to catch up (<see cref="Follow"/>).</summary>
    public bool Follows => _follows;
    /// <summary>What this player has found beside the story in this session.</summary>
    internal JobMemory JobMemory { get; } = new();
    internal Ctx? Ctx => _ctx;

    /// <summary>Everything the save game remembers besides fixed fields. Another save game is another object.</summary>
    public JsonObject Flags { get; internal set; } = [];
    public Mission? Mission { get; internal set; }
    public Stage? Stage { get; private set; }
    /// <summary>The story is over.</summary>
    public bool Done { get; internal set; }
    public bool Running { get; internal set; }
    public Goal Goal { get; set; } = new() { Kind = "wait" };
    /// <summary>Course the story asks for.</summary>
    public TravelTarget? Nav { get; set; }
    /// <summary>Crew: so many seconds the next cruise has to last, so that talk and finds have room in it.</summary>
    public Func<double>? Trip { get; set; }
    /// <summary>Where the landing autopilot shall land.</summary>
    public Func<DVec3?>? LandTarget { get; set; }
    /// <summary>Crew: the place it belongs to, the same for all, whatever each of them has to do just now.</summary>
    public string? LandPlace { get; set; }
    public bool Cine { get; set; }
    /// <summary>The player has to decide.</summary>
    public bool Choosing { get; set; }
    public bool Recovering { get; private set; }
    /// <summary>In s.</summary>
    public double PlayTime { get; internal set; }
    public double Dt { get; private set; }
    /// <summary>Changes whenever everything running is given up.</summary>
    public int Token { get; private set; }
    /// <summary>Stages that have failed.</summary>
    public List<string> Errors { get; } = [];
    /// <summary>The lamp was switched on at the receiver cabinet (m1).</summary>
    internal bool RackLamp { get; set; }

    /// <summary>"m0" to "m10", "free", or null before the start.</summary>
    public string? Step => Done ? "free" : Mission?.Id;

    /// <summary>Index of the running mission.</summary>
    public int Index => Done ? 99 : Mission is null ? 0 : MissionList.IndexOf(Mission.Id);

    private static string FreeTitle => Loc.L("Freies Erkunden", "Free exploration");

    /// <summary>Name in a sentence: in English "the Moon", "the Sun".</summary>
    public static string InText(string body) => (Loc.En && body is ("moon" or "sun") ? "the " : "") + Bodies.Get(body).Name;

    public GameTask Init()
    {
        var e = G.Events;
        Poi.Add(G);
        Barks.Init();
        Roam.Init();
        e.On<TravelTarget>("travel", t => Travel(t));
        e.On("crash", _ => _ = Crash());
        e.On<bool>("autoland", on =>
        {
            if (on && G.Get<Flight>("flight")?.Auto is { Target: null } auto) auto.Target = LandTarget?.Invoke();
        });
        e.On("cruiseEnd", _ => Autosave());
        e.On("eva:enter", _ => Autosave());
        e.On("log", _ => Autosave());
        return GameTask.Completed;
    }

    // ---------- Start, loading, saving ----------

    /// <summary>The save game on the disk, or null. The title is in the current language.</summary>
    public SaveInfo? HasSave()
    {
        if (G.Crew is not null || SaveFile.Load(G.Storage) is not { } s) return null;
        var i = MissionList.IndexOf(s.Step);
        if (!s.Done && i < 0) return null;
        return new SaveInfo(s.Step, s.Done ? FreeTitle : MissionList.All[i].Title, s.Date, s.Done, s.PlayTime);
    }

    public void NewGame()
    {
        if (G.Crew is null) SaveGame.Clear(G.Storage);
        Reset();
        Flags = [];
        Done = false;
        PlayTime = 0;
        G.Get<Logbook>("log")?.Restore([]);
        G.Get<Scan>("scan")?.Done.Clear();
        Radio.Heard.Clear();
        SetWorld(WorldModel.JdStart, "earth");
        OrbitStart();
        var s = G.Ship;
        s.Fuel = 0.92;
        s.Gear = s.GearTarget = 0;
        s.Landed = s.Lights = s.Decoupled = false;
        Cue("new_game");
        G.SetMode("flight");
        _ = Play("m0");
    }

    /// <summary>from: save game of the crew; alone the own one counts.</summary>
    public async GameTask ContinueGame(SaveFile? from = null)
    {
        if ((G.Crew is null ? SaveFile.Load(G.Storage) : from) is not { } d)
        {
            NewGame();
            return;
        }
        Reset();
        var s = G.Ship;
        G.Pipeline.Fade = 0;
        Flags = d.Flags;
        if (Flags["machines"] is JsonObject machines) Schuerfer.Restore(G, machines.Select(m => m.Key));
        Done = d.Done;
        PlayTime = d.PlayTime;
        G.Get<Logbook>("log")?.Restore(d.Log);
        if (G.Get<Scan>("scan") is { } scan) Fill(scan.Done, d.Scanned);
        Fill(Radio.Heard, d.Heard);
        G.Get<Receiver>("receiver")?.Toggle(d.Receiver);
        SetWorld(d.Jd, d.Ship?.Ref ?? "earth");
        if (d.Ship is { } q)
        {
            s.Pos = q.Pos;
            s.Quat = q.Quat;
            s.Vel = s.Rate = DVec3.Zero;
            s.Fuel = Math.Max(0.3, q.Fuel);
            s.Gear = s.GearTarget = q.Gear > 0.5 ? 1 : 0;
            s.Landed = q.Landed;
            s.Lights = q.Lights;
        }
        else
        {
            // The stages lead the player back to where they play.
            OrbitStart();
            s.Gear = s.GearTarget = 0;
            s.Landed = s.Lights = false;
        }
        s.Decoupled = false;
        G.SetMode("flight");
        G.Pipeline.ResetExposure = true;
        Recovering = true;
        var wait = G.World.Ref.Landable && s.Pos.Length < G.World.Ref.R * 1.05;
        await Sys(() => !wait || G.SurfaceReady, 25);
        await SysDelay(0.4);
        Recovering = false;
        // The beginning fades in by itself.
        if (Done || d.Step != "m0" || d.Stage is not (null or "boot")) _ = Fade(1, 1.4);
        if (Done) Free();
        else _ = Play(d.Step, d.Stage);
    }

    private static void Fill(IdSet set, IEnumerable<string> ids)
    {
        set.Clear();
        foreach (var id in ids) set.Add(id);
    }

    private void SetWorld(double jd, string body)
    {
        var w = G.World;
        w.Jd = jd;
        w.Update(0);
        if (w.Ref.Id != body) G.SetRef(body);
        w.Update(0);
    }

    /// <summary>The first picture: morning above the central Pacific, 412 km high, a low sun at the top left, the edge of the Earth across the lower third.</summary>
    private void OrbitStart()
    {
        const double pitch = -0.13;
        var w = G.World;
        var s = G.Ship;
        var up = MathX.LatLonToDir(8, -166);
        var sun = w.SunDir.AddScaled(up, -w.SunDir.Dot(up)).Normalized().RotateAxisAngle(up, -0.4);
        s.Pos = up * (w.Ref.R + 4.12e5);
        s.Vel = s.Rate = DVec3.Zero;
        s.Quat = MathX.LookQuat((sun * Math.Cos(pitch)).AddScaled(up, Math.Sin(pitch)).Normalized(), up);
        G.Get<Flight>("flight")?.ResetHead();
        G.Pipeline.ResetExposure = true;
    }

    private SavedShip? SnapShip()
    {
        var s = G.Ship;
        if (G.Mode == "cruise" || Recovering) return _lastShip;
        return _lastShip = new SavedShip(G.World.Ref.Id, s.Pos, s.Quat, s.Fuel, s.Gear, s.Landed, s.Lights);
    }

    public void Autosave()
    {
        if (Mission is not null && Running) Save(_saveStage);
        else if (Done) Save();
    }

    internal void Save(string? stage = null)
    {
        if (!Done) stage ??= _saveStage;
        if (stage is not null) _saveStage = stage;
        if (SnapShip() is not { } ship) return;
        var file = new SaveFile
        {
            Step = Step ?? "m0", Stage = stage, Title = Done ? FreeTitle : Mission?.Title ?? "", Date = Day(), Done = Done, Flags = Flags,
            Log = G.Get<Logbook>("log")?.List ?? [], Scanned = G.Get<Scan>("scan")?.Done ?? (IReadOnlyCollection<string>)[], Heard = Radio.Heard,
            Jd = G.World.Jd, PlayTime = PlayTime, Receiver = G.Get<Receiver>("receiver")?.On == true, Ship = ship,
        };
        if (G.Crew is { } crew) crew.Keep(file);
        else if (!file.Store(G.Storage)) NotSaved();
        G.Events.Emit("save", new SaveEvent(file.Step, stage));
    }

    /// <summary>Disk full or read-only. The player has to know, but only once.</summary>
    private void NotSaved()
    {
        G.Warn("Speichern", null);
        if (_toldNotSaved) return;
        _toldNotSaved = true;
        Note(Loc.L("Der Spielstand lässt sich nicht speichern. Ist der Datenträger voll oder schreibgeschützt?", "Your progress can't be saved. Is the disk full or write-protected?"));
    }

    /// <summary>An impossible date must not prevent saving.</summary>
    private string Day()
    {
        try
        {
            return G.World.Date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        }
        catch (ArgumentException)
        {
            return "";
        }
    }

    /// <summary>Gives up the running stage.</summary>
    internal void Reset()
    {
        if (_bord is not null) _bord.Gating = false;
        Token++;
        Carry.Drop();
        foreach (var id in _freePoints) G.Get<Scan>("scan")?.Remove(id);
        _freePoints.Clear();
        _ctx?.Dispose();
        _ctx = null;
        Radio.Clear();
        var waiting = _waiters;
        _waiters = [];
        foreach (var w in waiting) if (w.Token >= 0) w.Task.Reject(new StageCancelled());
        _sites.Clear();
        Nav = null;
        SetAway(null);
        LandTarget = null;
        LandPlace = null;
        SetObjective();
        Goal = new Goal { Kind = "wait" };
        Running = false;
        Look(null);
    }

    // ---------- Course of the story ----------

    /// <summary>A save game that is already behind a stage in which a post is built: the post stands all the same.</summary>
    private void GrantBuilt(string step, string? stage = null)
    {
        if (G.Get<IPosts>("posts") is not { } posts) return;
        foreach (var m in MissionList.All)
        {
            foreach (var s in m.Stages)
            {
                if (m.Id == step && (stage is null || s.Id == stage || m.Stages.All(q => q.Id != stage))) return;
                if (s.Built is not null && !posts.Has(s.Built)) posts.Grant(s.Built);
            }
        }
    }

    /// <summary>Jumps to a mission or stage (development).</summary>
    public GameTask Go(string step, string? stage = null)
    {
        if (step != "free") return Play(step, stage);
        Reset();
        Free();
        _ = Fade(1, 1.5);
        return GameTask.Completed;
    }

    public async GameTask Play(string step, string? stage = null)
    {
        Reset();
        GrantBuilt(step, stage);
        var token = Token;
        Running = true;
        Done = false;
        for (var i = Math.Max(0, MissionList.IndexOf(step)); i < MissionList.All.Count; i++)
        {
            var m = MissionList.All[i];
            Mission = m;
            var first = stage is null ? 0 : Math.Max(0, Array.FindIndex(m.Stages, s => s.Id == stage));
            stage = null;
            for (var j = first; j < m.Stages.Length; j++)
            {
                if (G.Crew is not null)
                {
                    if (await Gate(i, j, token) is not { } at) return;
                    while (i < at.I) Flags["done_" + MissionList.All[i++].Id] = true;
                    if (at.I >= MissionList.All.Count)
                    {
                        Free(true);
                        return;
                    }
                    (i, j) = at;
                    if (m != MissionList.All[i])
                    {
                        _sites.Clear();
                        Mission = m = MissionList.All[i];
                    }
                }
                var st = m.Stages[j];
                Stage = st;
                if (st.Saves) SaveStage(st.Save ?? st.Id);
                G.Events.Emit("story", new StoryStep(m.Id, st.Id, m.Title));
                if (!await RunStage(m, st, token)) return;
            }
            Flags["done_" + m.Id] = true;
            _sites.Clear();
        }
        Free();
    }

    /// <summary>What goes wrong while saving must not stop the stage of a crew: the others would go on without this player.</summary>
    private void SaveStage(string stage)
    {
        try
        {
            Save(stage);
        }
        catch (Exception e) when (G.Crew is not null)
        {
            _saveStage = stage;
            G.Warn("Speichern", e);
        }
    }

    /// <summary>Tests only: a stage for a crew that is not in <see cref="CrewStages.All"/> yet.</summary>
    internal Func<string, Func<CrewCtx, GameTask>?>? StandIn { get; set; }

    /// <summary>Plays a stage; one that fails gets a second try. False = given up.</summary>
    private async GameTask<bool> RunStage(Mission m, Stage st, int token)
    {
        for (var n = 0; n < 2; n++)
        {
            var name = $"{m.Id}/{st.Id}";
            var run = G.Crew is null ? null : CrewStages.All.GetValueOrDefault(name) ?? StandIn?.Invoke(name);
            var c = _ctx = run is null ? new Ctx(this, token) : new CrewCtx(this, token);
            try
            {
                await (run is null ? st.Run(c) : run((CrewCtx)c));
                return token == Token;
            }
            catch (Exception e)
            {
                if (e is StageCancelled || token != Token) return false;
                Errors.Add($"{m.Id}/{st.Id}: {e}");
                G.Warn($"Mission {m.Id}/{st.Id}", e);
                await SysDelay(1);
            }
            finally
            {
                c.Dispose();
            }
        }
        return true;
    }

    /// <summary>The gate in front of every stage: the host counts on, all others take over their stage. Null = broken off.</summary>
    private async GameTask<(int I, int J)?> Gate(int i, int j, int token)
    {
        var crew = G.Crew!;
        var follows = _follows;
        _follows = false;
        crew.Fast = false;
        Bord.Gating = true;
        (int I, int J)? passed;
        try
        {
            passed = await crew.Gate(i, j);
        }
        finally
        {
            if (token == Token) Bord.Gating = false;
        }
        if (passed is not { } at || token != Token) return null;
        Bord.Run = crew.At.No;
        if (follows && !crew.Host && at.I < MissionList.All.Count) crew.Fast = true;
        return at;
    }

    /// <summary>Jumps to where the host is right now, and catches up there (getting in, coming back, too far behind).</summary>
    public void Follow()
    {
        if (G.Crew is not { } crew) return;
        var (i, j) = (crew.At.I, crew.At.J);
        if (i >= MissionList.All.Count)
        {
            Reset();
            _follows = true;
            Free();
        }
        else
        {
            _follows = true;
            var m = MissionList.All[i];
            _ = Play(m.Id, m.Stages[Math.Min(j, m.Stages.Length - 1)].Id);
        }
        if (G.Pipeline.Fade < 1) _ = Fade(1, 1);
    }

    /// <summary>Free exploration is the last "stage" of a crew (mission 11).</summary>
    private async GameTask FreeCrew()
    {
        if (await Gate(MissionList.All.Count, 0, Token) is not { } at) return;
        if (at.I < MissionList.All.Count) _ = Play(MissionList.All[at.I].Id, MissionList.All[at.I].Stages[at.J].Id);
        else Free(true);
    }

    private void Free(bool entered = false)
    {
        if (G.Crew is not null && !entered)
        {
            _ = FreeCrew();
            return;
        }
        GrantBuilt("free");
        Done = true;
        Running = false;
        Stage = null;
        LifePoints();
        Cue("free");
        G.Events.Emit("story", new StoryStep("free", "", FreeTitle));
        Save();
        if (G.Crew is null) return;
        var c = new CrewCtx(this, Token);
        _ctx = c;
        Frei.Roam(c);
    }

    /// <summary>After (or without) the story, life can still be found: targets for the beam where it lives.</summary>
    private void LifePoints()
    {
        Add("rostschleier", Site("candor").At("biofilm", -85, 70, 1.5), 1.6, 9, new LText("Belag an der Wand", "Coating on the wall"));
        Add("faecher", Site("damascus").At("fans", 70, 60, 1.4), 2, 14, new LText("Fächerkolonie", "Fan colony"));
        Add("filmtreiber", Site("ligeia").At("film", 85, 60, 0.3), 4, 60, new LText("Schimmernde Haut", "Shimmering skin"));
        Add("lichtchor", Site("triton_feld").At("klareis", 20, 40, 0.1), 9, 45, new LText("Licht im Eis", "Light in the ice"));
        var herd = Site("jupiter_wolken").At("schweber", 0, 0, 0, true);
        Add("schweber", () => G.World.Ref.Id == "jupiter" ? herd() : null, 120, 2200, new LText("Schwebendes Wesen", "Floating creature"));

        void Add(string id, Func<DVec3?> pos, double radius, double range, LText label)
        {
            var entry = "leben_" + id;
            if (G.Get<Scan>("scan") is not { } scan || scan.Has(id) || G.Get<Logbook>("log")?.Has(entry) == true) return;
            scan.Add(new ScanPoint { Id = id, Pos = pos, Radius = radius, Range = () => range, Label = label.ToString, Log = entry, Life = true });
            _freePoints.Add(id);
        }
    }

    public SiteRef Site(string id)
    {
        if (!_sites.TryGetValue(id, out var site)) _sites[id] = site = new SiteRef(G, id);
        return site;
    }

    public void Cue(string id) => G.Events.Emit("cue", new IdEvent(id));

    /// <summary>Asks once per frame of game time. True = fulfilled, false = time is up; fails if the stage is given up.</summary>
    internal GameTask<bool> WaitFor(Func<bool> condition, double timeout, int token)
    {
        var task = new GameTask<bool>();
        _waiters.Add(new Waiter { Check = condition, Task = task, Token = token, Left = timeout });
        return task;
    }

    private GameTask<bool> Sys(Func<bool> condition, double timeout = double.PositiveInfinity) => WaitFor(condition, timeout, -1);

    private GameTask<bool> SysDelay(double seconds)
    {
        double t = 0;
        return Sys(() => (t += Dt) >= seconds);
    }

    /// <summary>0 = black, 1 = picture.</summary>
    public GameTask Fade(double to, double seconds)
    {
        if (G.Ui is { } ui) return GameTask.Race(ui.Fade(to, seconds), SysDelay(seconds + 2));
        var from = G.Pipeline.Fade;
        double t = 0;
        return Sys(() =>
        {
            t = Math.Min(1, t + Dt / Math.Max(0.01, seconds));
            G.Pipeline.Fade = from + (to - from) * t;
            return t >= 1;
        });
    }

    // ---------- Loop ----------

    public void Late(double dt)
    {
        foreach (var prop in Props) prop.Late();
    }

    public void Update(double dt)
    {
        Dt = dt;
        if (dt > 0 && G.Mode is not ("menu" or "boot"))
        {
            PlayTime += dt;
            Radio.Update(dt);
            Barks.Update(dt);
            Carry.Update(dt);
            Roam.Update();
            if (G.Crew is not null) Bord.Update(dt);
            Keys();
            CheckWaiters(dt);
            _shownFor += dt;
            if (_shownFor > 0.4)
            {
                _shownFor = 0;
                CheckAway();
                ShowObjective();
            }
        }
        LeadView(dt);
    }

    private void CheckWaiters(double dt)
    {
        var halt = Recovering || (G.Crew is not null && Bord.Down);
        // A check may start a new stage, which replaces the list.
        var waiters = _waiters;
        for (var i = waiters.Count - 1; i >= 0; i--)
        {
            var w = waiters[i];
            if (w.Token >= 0 && halt) continue;
            try
            {
                w.Fulfilled = w.Check();
            }
            catch (Exception e)
            {
                waiters.RemoveAt(i);
                w.Task.Reject(e);
                continue;
            }
            w.Left -= dt;
            if (!w.Fulfilled && w.Left > 0) continue;
            waiters.RemoveAt(i);
            _ready.Add(w);
        }
        // In the order in which they began to wait.
        for (var i = _ready.Count - 1; i >= 0; i--) _ready[i].Task.Resolve(_ready[i].Fulfilled);
        _ready.Clear();
    }

    private void Keys()
    {
        var i = G.Input;
        var ui = G.Ui;
        if (ui?.MenuOpen == true) return;
        // Gamepad: A starts the cruise when there is nothing to use at the moment.
        var padA = i.PadTap("interact");
        if (G.Mode == "cruise")
        {
            if (!i.Pressed("cruise") && !padA) return;
            if (G.Crew is null) G.Get<Cruise>("cruise")?.Skip();
            else Bord.Vote();
            return;
        }
        if (G.Mode != "flight" || G.Get<Guide>("guide")?.Used == true) return;
        var s = G.Ship;
        var flight = G.Get<Flight>("flight");
        if (i.Pressed("cruise") || (padA && Nav is not null && !s.Landed && G.Get<Interact>("interact")?.Current is null && flight?.Locked != true))
        {
            if (Nav is not null) Travel(Nav);
            else ui?.OpenMap();
        }
        if (G.Crew is { Pilot: false }) return;
        var body = G.World.Ref;
        if (i.Pressed("autoland") && flight?.Auto is null && !s.Landed && i.Held("brake") < 0.5)
        {
            if (!body.Landable)
            {
                Note(NoLanding(body));
            }
            else if (G.Terrain is null)
            {
                if (G.World.Camera.Length < 9 * body.R)
                {
                    _wantAuto = body.Id;
                    ui?.Notify(Loc.L("Landeautomatik tastet den Boden ab", "Autoland is scanning the ground"));
                }
                else
                {
                    Note(Loc.L("Für die Landeautomatik sind wir noch zu weit weg.", "We're still too far away for autoland."));
                }
            }
        }
        if (_wantAuto is null || (_wantAuto == body.Id && G.Terrain is null)) return;
        if (G.Terrain is not null && G.SurfaceId == _wantAuto && flight?.Auto is null) flight?.StartAuto(null);
        _wantAuto = null;
    }

    private static string NoLanding(BodyDef body) => body.Id switch
    {
        "earth" => Loc.L("Für die Erde fehlt uns der Hitzeschutz. Nur Umlaufbahn.", "We don't have the heat shield for Earth. Orbit only."),
        "venus" => Loc.L("Am Venusboden überlebt das Schiff nicht. Nur die Wolken.", "The ship wouldn't survive on the surface of Venus. Clouds only."),
        _ when body.Kind == "rocky" => Loc.L($"Auf {body.Name} ist keine Landung vorgesehen.", $"No landing is planned on {InText(body.Id)}."),
        _ => Loc.L($"{body.Name} hat keinen Boden, auf dem wir stehen könnten.", $"There is no ground on {InText(body.Id)} for us to stand on."),
    };

    private void Note(string text) => G.Ui?.Notify(text, "warn");

    // ---------- Navigation ----------

    /// <summary>Is the course cleared? The outer system opens with the story.</summary>
    public Permission CanTravel(string body, string? place = null)
    {
        if (Bodies.Find(body) is not { } b) return new Permission(false, Loc.L("Unbekanntes Ziel", "Unknown destination"));
        if (Done || Nav?.Body == body) return new Permission(true);
        var n = Index;
        var need = Opens.TryGetValue(body, out var own) ? own : b.Parent is not (null or "sun") && Opens.TryGetValue(b.Parent, out var parent) ? parent : 2;
        if (n == 0 && body != "moon") need = Math.Max(need, 1);
        if (place is not null && Places.Find(place)?.Mission is { } mission) need = Math.Max(need, MissionList.IndexOf(mission));
        if (n >= need) return new Permission(true);
        return new Permission(false, need switch
        {
            >= 99 => Loc.L("So weit reicht unser Treibstoff erst nach Abschluss der Mission.", "Our fuel won't stretch that far until the mission is complete."),
            <= 3 when need <= 2 || n < 2 => Loc.L("Erst der Speicherkern vom Mond. Darmstadt wartet.", "First the memory core from the Moon. Darmstadt is waiting."),
            3 => Loc.L("Candor Chasma kommt nach der Venus. Erst die Vergleichsmessung dort.", "Candor Chasma comes after Venus. First the comparison reading at Venus."),
            5 when n == 4 => Loc.L("Erst unter Jupiters Wolken. Danach ist Europa dran.", "Below Jupiter's clouds first. Europa comes after that."),
            <= 5 => Loc.L("Darmstadt gibt Jupiter erst frei, wenn die Peilung steht.", "Darmstadt won't clear us for Jupiter until we have the bearing."),
            <= 7 => Loc.L("Dorthin haben wir noch keinen Grund. Folge zuerst dem Signal.", "We have no reason to go there yet. Follow the signal first."),
            _ => Loc.L("Zu weit draußen. Folge zuerst dem Echo.", "Too far out. Follow the echo first."),
        });
    }

    /// <summary>Ready for the cruise?</summary>
    public Permission CanLaunch()
    {
        var s = G.Ship;
        if (G.Crew is { } crew && G.Mode != "eva")
        {
            foreach (var m in crew.Active) if (m.Body is { Dive: false }) return new Permission(false, Loc.L("Erst müssen alle an Bord sein.", "Everyone has to be on board first."));
        }
        if (G.Mode == "eva") return new Permission(false, Loc.L("Erst zurück an Bord.", "Back on board first."));
        if (Step == "m0" && Stage is { Id: not "kurs" })
        {
            return new Permission(false, Stage.Id == "boot"
                ? Loc.L("Erst die Bordsysteme hochfahren.", "Power up the ship's systems first.")
                : Loc.L("Erst die Einweisung abschließen.", "Finish the briefing first."));
        }
        if (s.Landed) return new Permission(false, Loc.L("LEER  Abheben, danach T  Reiseflug", "LEER  lift off, then T  cruise"));
        if (G.World.Ref.Landable && s.Alt < 4000)
        {
            var km = Loc.Dec(s.Alt / 1000);
            return new Permission(false, Loc.L($"Auf 4 km steigen, dann T  Reiseflug ({km} km)", $"Climb to 4 km, then T  cruise ({km} km)"));
        }
        return new Permission(G.Mode == "flight");
    }

    /// <summary>Starts a cruise; says why not if that is impossible.</summary>
    public bool Travel(TravelTarget t)
    {
        if (G.Mode == "cruise") return false;
        if (G.Crew is { Pilot: false }) return Bord.Suggest(t);
        var allowed = CanTravel(t.Body, t.Place);
        if (allowed.Ok) allowed = CanLaunch();
        if (!allowed.Ok)
        {
            if (allowed.Reason is not null) Note(allowed.Reason);
            return false;
        }
        if (t.Place is null && Nav?.Body == t.Body) t = Nav;
        if (t.Body == G.World.Ref.Id && t.Place is null)
        {
            Note(Loc.L($"Wir sind schon bei {Bodies.Get(t.Body).Name}.", $"We're already at {InText(t.Body)}."));
            return false;
        }
        Autosave();
        G.Get<Flight>("flight")?.CancelAuto();
        return G.Get<Cruise>("cruise") is { } cruise && cruise.Start(t, TripSeconds(cruise, t.Body));
    }

    /// <summary>Crew: the cruise of the story lasts as long as its conversation; null = as always.</summary>
    private double? TripSeconds(Cruise cruise, string body) =>
        G.Crew is not null && Trip is { } trip && Nav?.Body == body && body != G.World.Ref.Id ? Math.Max(cruise.Estimate(body).Dist < 3e9 ? 22 : 36, trip()) : null;

    // ---------- Accident ----------

    private async GameTask Crash()
    {
        if (Recovering || G.Crew is { Pilot: false }) return;
        Recovering = true;
        var s = G.Ship;
        var flight = G.Get<Flight>("flight");
        if (flight is not null) flight.Locked = true;
        G.Pipeline.Hurt = 1;
        flight?.AddShake(1.6);
        Cue("crash");
        await Fade(0, 0.35);
        await SysDelay(1.5);
        s.Landed = false;
        flight?.Place(s.Pos.Normalized(), Math.Min(3500, G.World.Ref.R * 0.02 + 600));
        s.Gear = s.GearTarget = 1;
        s.Fuel = Math.Max(0.45, s.Fuel);
        flight?.CancelAuto();
        await SysDelay(0.3);
        G.Pipeline.Hurt = 0;
        if (flight is not null) flight.Locked = false;
        Recovering = false;
        _ = Fade(1, 1.2);
        if (G.Crew is not { } crew) _ = Radio.Say("bark_crash");
        else if (crew.Host) Radio.Shout("bark_crash");
    }

    // ---------- Display ----------

    public void SetObjective(Txt text = default, Txt hint = default)
    {
        _text = text;
        _hint = hint;
        ShowObjective();
    }

    /// <summary>The player has left the place of the stage: where to go back to.</summary>
    public TravelTarget? Away => _away;

    public Goal ActiveGoal => _wayBack ?? Goal;

    private void SetAway(TravelTarget? target)
    {
        _away = target;
        // One object as long as the player is away: the guide takes another one for a new goal.
        _wayBack = target is null ? null : new Goal { Kind = "travel", Body = target.Body, Place = target.Place };
    }

    /// <summary>Briefing, taking a bearing, silence: no side tasks (measuring bodies) are offered.</summary>
    public bool Lesson => (Step == "m0" && Stage?.Id != "kurs") || Goal.Kind is "quiet" or "still" or "aim";

    private void CheckAway()
    {
        var at = Stage?.At;
        var off = at is not null && Running && G.World.Ref.Id != at.Body && G.Mode is ("flight" or "cruise" or "eva")
            && (Nav is null || ReferenceEquals(Nav, _away));
        if (off && _away is null)
        {
            Nav = at;
            SetAway(at);
        }
        else if (!off && _away is not null)
        {
            if (ReferenceEquals(Nav, _away)) Nav = null;
            SetAway(null);
        }
    }

    private void ShowObjective()
    {
        if (_away is not null)
        {
            ShowWayBack(_away);
            return;
        }
        var text = _text.Now;
        var hint = _hint.Now;
        if (!string.IsNullOrEmpty(text)) hint = G.Get<Guide>("guide")?.Hint(hint) ?? hint;
        var now = new Display("goal", text, hint);
        if (now == _shown) return;
        _shown = now;
        G.Ui?.Objective(text, hint);
        G.Events.Emit("objective", new ObjectiveChange(text, hint));
    }

    private void ShowWayBack(TravelTarget away)
    {
        var name = (string)Bodies.Get(away.Body).Name;
        var now = new Display("away", name, null, G.Ship.Landed, G.Mode == "eva");
        if (now == _shown) return;
        _shown = now;
        G.Ui?.Objective(Loc.L($"Zurück: {name}", $"Back to {InText(away.Body)}"),
            now.OnFoot ? Loc.L("Zurück an Bord, dann Reiseflug", "Back on board, then cruise")
            : now.Landed ? Loc.L("LEER  Abheben, danach T  Reiseflug", "LEER  lift off, then T  cruise")
            : Loc.L("T  Reiseflug   ·   M  Systemkarte", "T  cruise   ·   M  system map"));
    }

    /// <summary>Gentle lead of the view in wide pictures. With a weight below 1 the player keeps control.</summary>
    public void Look(Func<DVec3?>? at, double weight = 0.6, double fov = 0.86)
    {
        _look = at;
        _lookWant = at is null ? 0 : weight;
        if (at is not null) _lookFov = fov;
    }

    public DVec3? LookAt => _look?.Invoke();

    private void LeadView(double dt)
    {
        var v = G.View;
        _lookNow = MathX.Damp(_lookNow, _lookWant, 0.9, dt);
        if (_lookNow < 0.003) return;
        if (_look?.Invoke() is { } p)
        {
            var d = p - v.Pos;
            if (d.LengthSq > 0.01) _lastDir = d.Normalized();
        }
        var up = G.Mode is "eva" or "dive" ? v.Pos.Normalized() : DVec3.UnitY.Rotate(v.Quat);
        v.Quat = TurnView(v.Quat, _lastDir, up, MathX.Saturate(_lookNow));
        v.Fov *= 1 + (_lookFov - 1) * Math.Min(1, _lookNow / 0.6);
    }

    /// <summary>
    /// Turns the view by the share w towards a direction. Side and height turn separately around the vertical, so that the
    /// horizon never tilts (slerp would roll).
    /// </summary>
    public static DQuat TurnView(in DQuat q, in DVec3 to, in DVec3 up, double w)
    {
        var f = new DVec3(0, 0, -1).Rotate(q);
        var e0 = Math.Asin(MathX.Clamp(f.Dot(up), -1, 1));
        var e1 = MathX.Clamp(Math.Asin(MathX.Clamp(to.Dot(up), -1, 1)), -1.35, 1.35);
        var h0 = f.AddScaled(up, -f.Dot(up));
        var h1 = to.AddScaled(up, -to.Dot(up));
        if (h0.LengthSq < 1e-4) return q;
        h0 = h0.Normalized();
        h1 = h1.LengthSq < 1e-4 ? h0 : h1.Normalized();
        // What is left is swaying and rolling of the camera; it is kept.
        var rest = MathX.LookQuat(f, up).Inverse() * q;
        var turn = Math.Atan2(h0.Cross(h1).Dot(up), h0.Dot(h1)) * w;
        var height = e0 + (e1 - e0) * w;
        var dir = (h0.RotateAxisAngle(up, turn) * Math.Cos(height)).AddScaled(up, Math.Sin(height));
        return MathX.LookQuat(dir, up) * rest;
    }
}
