using Echolot.Core;
using Echolot.Core.Audio;
using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Core.Ui;
using Godot;

namespace Echolot.Game.Ui;

/// <summary>
/// The system "ui": port of src/ui/ui.ts. What is to be seen is decided in Core (UiState, Markers, Readouts); this layer
/// above the 3D picture draws it. Add it after all other systems, so that it sees their state of the same frame.
/// </summary>
/// <remarks>
/// GameCore calls Update and Late, nothing here runs by itself. The renderer applies PipelineState.Fade to the 3D
/// picture; the displays fade with it on their own, while subtitles, notes and titles stay readable in the dark.
/// </remarks>
public sealed partial class GameUi : CanvasLayer, IUi
{
    private const float HudFade = 0.45f;

    private readonly GameCore g;
    private readonly HudSources _sources;
    private readonly Control _hud = Plane(), _film = Plane(), _top = Plane();
    private readonly List<MenuScreen> _screens = [];
    private readonly List<Part> _parts = [];
    private readonly Menus _menus;
    /// <summary>How to get aboard a ship.</summary>
    internal Boarding Boarding => _menus.Boarding;
    private readonly MenuFlow _flow;
    private BootScreen? _boot;
    private Func<double> _loaded = () => 1;
    private bool _begun;
    private readonly Markers _markers;
    private readonly Readouts _readouts;
    private readonly IceReadout _ice;

    private readonly GoalPart _goal = new();
    private readonly PromptsPart _prompts = new();
    private readonly WarningsPart _warnings = new();
    private readonly NotesPart _notes = new();
    private readonly SubtitlePart _subtitle = new();
    private readonly TitlePart _title = new();
    private readonly FilmBars _bars = new();
    private readonly VisorPart _visor = new();
    private readonly MarkersPart _markersPart;
    private readonly SpeedPart _speed;
    private readonly HorizonPart _horizon;
    private readonly AltitudePart _altitude;
    private readonly DivePart _dive;
    private readonly DiveRightPart _diveRight;
    private readonly SamplePart _sample;
    private readonly SightPart _sight;
    private readonly LockPart _lock;
    private readonly LandingPart _landing;
    private readonly SuitPart _suit;
    private readonly SuitRightPart _suitRight;
    private readonly TripPart _trip;
    private readonly ListenerPart _listener;
    private readonly TagsPart _tags = new();
    private readonly CrewStripPart _strip = new();
    private readonly CrewSidePart _side = new();
    private readonly CountPart _count = new();
    private readonly PromptsPart _filmPrompts = new();
    private readonly HeadLidPart _lid = new();
    private readonly PhraseWheelPart _wheel = new();
    private readonly PhraseLinePart _phrase = new();
    private readonly DownPart _down = new();
    // Only with a crew, from the first frame on: see BuildHead.
    private HeadDisplay? _head;
    private HeadPart? _headPart;
    private HeadKeysPart? _headKeys;
    private HeadWayPart? _headWay;
    private HullRollPart? _roll;
    private RepairVeilPart? _veil;
    private RepairPart? _repair;
    private readonly CoverPart _cover = new();

    private Metrics _m;
    private float _hudAlpha;
    private double _real, _dt;
    private ulong _last;
    private int _padBefore;

    public GameUi(GameCore game, HudSources? sources = null, MenuActions? actions = null)
    {
        g = game;
        _sources = sources ?? new HudSources();
        State = new UiState(g);
        _flow = new MenuFlow(g, State);
        _menus = new Menus(g, this, _flow, actions ?? new MenuActions());
        _markers = new Markers(g, _sources);
        _readouts = new Readouts(g, _sources);
        _ice = new IceReadout(g);
        _markersPart = new MarkersPart(_markers);
        _speed = new SpeedPart(_readouts);
        _horizon = new HorizonPart(_readouts);
        _altitude = new AltitudePart(_readouts);
        _dive = new DivePart(_readouts);
        _diveRight = new DiveRightPart(_readouts);
        _sample = new SamplePart(_ice);
        _sight = new SightPart(_ice);
        _lock = new LockPart(_ice);
        _landing = new LandingPart(_readouts);
        _suit = new SuitPart(_readouts);
        _suitRight = new SuitRightPart(_readouts);
        _trip = new TripPart(_readouts);
        _listener = new ListenerPart(_readouts);
        Layer = 10;
        Listen();
    }

    /// <summary>What is being shown, for tests and for whoever wants to know.</summary>
    public UiState State { get; }
    /// <summary>Takes the mouse for the game (true) or gives it back. Set by the InputBridge.</summary>
    public Action<bool>? CaptureMouse { get; set; }
    /// <summary>True while the first stage opens with a black picture by itself; the menu then does not fade in.</summary>
    public Func<bool>? Opening { get => _flow.Opening; set => _flow.Opening = value; }

    string IGameSystem.Name => "ui";
    public bool MenuOpen => State.MenuOpen || Booting;

    public GameTask Init() => Thumbs.Load();

    private static Control Plane() => new() { MouseFilter = Control.MouseFilterEnum.Ignore };

    // ---------- Building ----------

    public override void _Ready()
    {
        AddChild(_hud);
        AddChild(_film);
        AddChild(_top);
        foreach (var p in (Part[])[_lid, _down, _tags, _visor, _markersPart, _sight, _lock, _sample, _warnings, _landing, _speed, _horizon, _altitude, _suit, _suitRight, _dive, _diveRight, _trip, _listener, _goal, _prompts, _strip, _side, _phrase, _wheel]) AddPart(_hud, p);
        foreach (var p in (Part[])[_bars, _title, _filmPrompts, _subtitle, _count]) AddPart(_film, p);
        AddPart(this, _notes); // above the pages: with a crew the news go on there
        AddPart(this, _cover);
        _hud.Visible = false;
        GetViewport().SizeChanged += Resize;
        Resize();
        _last = Time.GetTicksUsec();
    }

    private void AddPart(Node plane, Part part)
    {
        plane.AddChild(part);
        _parts.Add(part);
    }

    public override void _ExitTree() => GetViewport().SizeChanged -= Resize;

    private void Resize()
    {
        _m = Metrics.Of(GetViewport().GetVisibleRect().Size);
        State.PageLength = HudLayout.PageLength(_m.Width, _m.Rem);
        foreach (var part in _parts) part.Fit(_m);
        foreach (var screen in _screens) screen.Fit(_m);
        _boot?.Fit(_m);
    }

    /// <summary>The language has changed: every display draws its words again.</summary>
    public void Relabel()
    {
        _readouts.Relabel();
        foreach (var part in _parts) part.Fit(_m);
        _boot?.Relabel();
    }

    /// <summary>A setting has changed: applies and stores all of them.</summary>
    public void ApplySettings()
    {
        g.Input.Sensitivity = g.Settings.Sensitivity;
        g.Input.InvertY = g.Settings.InvertY;
        g.Settings.Store(g.Storage);
        // Size and quality of the picture follow by themselves; whoever makes the sound listens to this.
        g.Events.Emit("settings", g.Settings);
    }

    public bool FullScreen
    {
        get => GetWindow().Mode is Window.ModeEnum.Fullscreen or Window.ModeEnum.ExclusiveFullscreen;
        set => GetWindow().Mode = value ? Window.ModeEnum.Fullscreen : Window.ModeEnum.Windowed;
    }

    private void Listen()
    {
        // The way back on foot, if nobody else shows the ship.
        var home = new MarkerDef(() => g.Mode == "eva" && g.Ship.Landed && !_markers.Has("ship") ? g.Get<IEva>("eva")?.HatchPos() ?? g.Ship.Pos : null, "Kormoran", "ship", 18);
        g.Events.On<ModeChange>("mode", m => Marker("ui:heim", m.To == "eva" ? home : null));
        g.Events.On<StoryStep>("story", s =>
        {
            if (s.Step != "free" || !_rolled) return;
            _rolled = false;
            _endAt = State.Clock + 4;
        });
        g.Events.On<bool>("autoland", on =>
        {
            if (on) Notify(Loc.L("Landeautomatik übernimmt", "Autoland taking over"));
            else _autolandEnded = State.Clock + 0.4;
        });
        g.Events.On<bool>("decouple", on => Notify(on
            ? Loc.L("Antriebsregelung gelöst. Das Schiff treibt.", "Drive control decoupled. The ship is drifting.")
            : Loc.L("Antriebsregelung aktiv", "Drive control active")));
    }

    private double _autolandEnded = double.PositiveInfinity, _endAt = double.PositiveInfinity;
    /// <summary>The credits have been shown; once the story is over the last page follows.</summary>
    private bool _rolled;

    // ---------- Loading screen ----------

    /// <summary>The loading screen is there and takes all input.</summary>
    public bool Booting => _boot is { Gone: false };
    /// <summary>For tests.</summary>
    public BootScreen? Boot => _boot;

    /// <summary>Shows the loading screen until <see cref="OpenMainMenu"/> has been called and the picture below is complete.</summary>
    /// <param name="loaded">How much of the picture is loaded, 0…1.</param>
    /// <param name="again">Starts the game afresh after a failure.</param>
    public void StartBoot(Func<double> loaded, Action again)
    {
        _loaded = loaded;
        _boot = new BootScreen(i => Callable.From(() => _menus.SetLanguage(i == 1 ? Lang.En : Lang.De, false)).CallDeferred(), again);
        _top.AddChild(_boot);
        _boot.Fit(_m);
    }

    /// <summary>System i of n is being prepared (GameCore.Init).</summary>
    public void Loading(int i, int n, string name) => _boot?.Progress.Stage(i, n, name);

    /// <summary>The game could not start.</summary>
    public void Fail(string message) => _boot?.Fail(message);

    private void TickBoot(float real)
    {
        if (_boot is not { } boot) return;
        var before = boot.Gone;
        boot.Tick(real, _begun, before ? 1 : _loaded());
        // Whoever is choosing a language stays there, or the next Enter would begin the game.
        if (boot.Gone && !before && boot.OnLanguage && TopScreen is Shell menu) menu.GoToExtra();
        if (!boot.Over) return;
        boot.QueueFree();
        _boot = null;
    }

    // ---------- Screens ----------

    public void Push(MenuScreen screen)
    {
        // Buttons that are still held do not count in the menu.
        if (_screens.Count == 0) _padBefore = -1;
        State.Push(screen);
        _screens.Add(screen);
        screen.CloseSelf = () => Pop(screen);
        _top.AddChild(screen);
        _boot?.MoveToFront();
        screen.Fit(_m);
        CaptureMouse?.Invoke(false);
    }

    public void Pop(MenuScreen screen, bool relock = true)
    {
        if (!_screens.Remove(screen)) return;
        State.Pop(screen);
        screen.QueueFree();
        if (relock && _screens.Count == 0 && State.Playing) CaptureMouse?.Invoke(true);
    }

    public void PopAll()
    {
        while (_screens.Count > 0) Pop(_screens[^1], false);
    }

    /// <summary>While a screen is open it gets every key, and the game none.</summary>
    public override void _Input(InputEvent e)
    {
        if (!MenuOpen || e is not InputEventKey key) return;
        GetViewport().SetInputAsHandled();
        var code = KeyCodes.Of(key);
        if (!key.Pressed)
        {
            if (_screens.Count > 0) _screens[^1].KeyUp(code);
            return;
        }
        if (!Booting && _screens.Count > 0 && !_flow.Leaving && _screens[^1].Write(key)) return;
        if (key.CtrlPressed || key.MetaPressed) return;
        // Held keys go on through lists and pages; the photo mode knows itself what is held.
        if (key.Echo && !code.StartsWith("Arrow", StringComparison.Ordinal) && !code.StartsWith("Page", StringComparison.Ordinal)) return;
        Send(code == "Tab" && key.ShiftPressed ? "Shift+Tab" : code);
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMWindowFocusOut && _screens.Count > 0) _screens[^1].LetGo();
    }

    /// <summary>
    /// For the sounds of a button, of whatever lies in the interface (dom() in src/audio/director.ts); null without sound and as
    /// long as the game loads.
    /// </summary>
    public static Sound? SoundOf(Node node)
    {
        if (!node.IsInsideTree()) return null;
        for (var n = node; n is not null; n = n.GetParent()) if (n is GameUi ui) return ui.Booting ? null : ui.g.Get<Sound>("sound");
        return null;
    }

    private void Send(string code)
    {
        if (Booting)
        {
            _boot!.Key(code);
            return;
        }
        if (_screens.Count == 0 || _flow.Leaving) return;
        var top = _screens[^1];
        if (code == "Escape") SoundOf(this)?.UiBack();
        if (top.Key(code)) return;
        if (code == "Escape" && !top.Back()) Pop(top);
    }

    private double _repeatAt;

    /// <summary>Menus with the gamepad: d-pad or left stick, A, B.</summary>
    private void PadInMenu()
    {
        var pad = g.Input.Pad;
        if (!pad.Connected) return;
        var now = 0;
        if (pad.Buttons[12] > 0.5 || pad.Axes[1] < -0.6) now |= 1;
        if (pad.Buttons[13] > 0.5 || pad.Axes[1] > 0.6) now |= 2;
        if (pad.Buttons[14] > 0.5 || pad.Axes[0] < -0.6) now |= 4;
        if (pad.Buttons[15] > 0.5 || pad.Axes[0] > 0.6) now |= 8;
        if (pad.Buttons[0] > 0.5) now |= 16;
        if (pad.Buttons[1] > 0.5 || pad.Buttons[9] > 0.5) now |= 32;
        var fresh = now & ~_padBefore;
        _padBefore = now;
        var top = Booting || _screens.Count == 0 ? null : _screens[^1];
        if (top is { TakesStick: true })
        {
            fresh &= 48;
            top.Stick(Lean(pad.Axes[0], pad.Buttons[15] - pad.Buttons[14]), Lean(pad.Axes[1], pad.Buttons[13] - pad.Buttons[12]));
        }
        // A slider goes on while the button is held.
        var time = Time.GetTicksUsec() / 1e6;
        if ((fresh & 12) != 0) _repeatAt = time + 0.42;
        else if (top is { Repeats: true } && (now & 12) != 0 && time > _repeatAt)
        {
            fresh |= now & 12;
            _repeatAt = time + 0.07;
        }
        if ((fresh & 1) != 0) Send("ArrowUp");
        if ((fresh & 2) != 0) Send("ArrowDown");
        if ((fresh & 4) != 0) Send("ArrowLeft");
        if ((fresh & 8) != 0) Send("ArrowRight");
        if ((fresh & 16) != 0) Send("Enter");
        if ((fresh & 32) != 0) Send("Escape");
    }

    private static double Lean(double axis, double buttons) => Math.Abs(axis) > 0.15 ? axis : buttons;

    /// <summary>Main menu over the title picture. Call it once everything is loaded.</summary>
    public void OpenMainMenu()
    {
        _begun = true;
        _menus.MainMenu();
        _menus.Arrive();
    }

    /// <param name="page">"controls" or "settings": begins with this page.</param>
    public void OpenPause(string? page = null)
    {
        if (!MenuOpen) _menus.Pause(page);
    }

    public void OpenPhoto()
    {
        if (!MenuOpen && g.Mode != "cruise") Push(new PhotoScreen(g, this));
    }

    /// <summary>What lies on top, for tests.</summary>
    public MenuScreen? TopScreen => _screens.Count > 0 ? _screens[^1] : null;

    // ---------- IUi ----------

    public void Subtitle(string who, string text, double seconds) => State.Subtitle(who, text, seconds);
    public void Objective(string? text, string? hint = null) => State.Objective(text, hint);
    public void Prompt(string id, string? text, PromptOpts? opts = null) => State.Prompt(id, text, opts);
    public void SkipVotes(string? votes) => State.SkipVotes = votes;
    bool IUi.Talking => State.Talking;
    public void Marker(string id, MarkerDef? marker) => _markers.Set(id, marker);
    public void Notify(string text, string kind = "info") => State.Notify(text, kind);
    GameTask IUi.Title(string big, string? small, double seconds) => State.Title(big, small, seconds);
    public GameTask Fade(double to, double seconds, DVec3? color = null) => State.Fade(to, seconds, color);
    public void Letterbox(bool on) => State.Boxed = on;
    public void Hud(bool visible) => State.HudOn = visible;

    public GameTask<string> Choice(string question, IReadOnlyList<ChoiceOption> options)
    {
        var result = new GameTask<string>();
        ChoiceScreen screen = null!;
        screen = new ChoiceScreen(question, options, id =>
        {
            if (!_screens.Contains(screen)) return;
            Pop(screen);
            g.Events.Emit("choice", new IdEvent(id));
            result.Resolve(id);
        });
        Push(screen);
        return result;
    }

    public void Pick(string id)
    {
        foreach (var screen in _screens)
        {
            if (screen is not ChoiceScreen choice) continue;
            choice.Pick(id);
            return;
        }
    }

    public IEnumerable<MarkerDef> Markers => _markers.Defs;

    public void OpenMap()
    {
        if (!MenuOpen) Push(new MapScreen(g));
    }

    public void OpenLog(string? id = null)
    {
        if (MenuOpen || g.Get<Logbook>("log") is not { } log) return;
        var story = g.Get<StorySystem>("story");
        Push(new LogScreen(g, new LogPages(log, line => story?.Radio.Heard.Contains(line) == true, story?.Done == true, g.Crew), id));
    }

    /// <summary>The rolling credits. Once the story stands at "free" the last page follows.</summary>
    public GameTask Credits()
    {
        _rolled = true;
        var result = new GameTask();
        RollScreen screen = null!;
        screen = new RollScreen(() =>
        {
            Pop(screen, false);
            result.Resolve();
        }, g.Crew);
        Push(screen);
        return result;
    }

    // ---------- Frame ----------

    public void Update(double dt)
    {
        var now = Time.GetTicksUsec();
        Step(dt, Stepped ? g.RealDt : Math.Min(0.1, (now - _last) / 1e6));
        _last = now;
    }

    /// <summary>Tests draw their frames faster or slower than they last.</summary>
    internal bool Stepped { get; set; }

    /// <summary>Update with a given real time, for tests.</summary>
    public void Step(double dt, double real)
    {
        _real = real;
        _dt = dt;
        State.Update(dt, real);
        if (State.Clock > _autolandEnded)
        {
            _autolandEnded = double.PositiveInfinity;
            // Not needed after touchdown.
            if (!g.Ship.Landed && g.Mode == "flight") Notify(Loc.L("Landeautomatik aus", "Autoland off"));
        }
        if (State.Clock > _endAt && !MenuOpen)
        {
            _endAt = double.PositiveInfinity;
            _menus.End();
        }
        if (MenuOpen) PadInMenu();
        else if (State.Playing) Keys();
        _menus.Tick((float)real);
        _flow.Update(dt > 0 ? dt : real);
        for (var i = 0; i < _screens.Count; i++) _screens[i].Tick((float)real);
        TickBoot((float)real);
    }

    private void Keys()
    {
        var input = g.Input;
        if (input.Pressed("pause")) OpenPause();
        else if (input.Pressed("map") && g.Mode != "dive" && g.Get<IStoryGoal>("story")?.Choosing != true) OpenMap();
        else if (input.Pressed("log")) OpenLog();
        else if (input.Pressed("photo")) OpenPhoto();
        else if (input.Pressed("help")) OpenPause("controls");
    }

    public void Late(double dt)
    {
        var real = (float)_real;
        State.Late();
        var visible = State.HudShown;
        _hudAlpha = Mathf.Clamp(_hudAlpha + (visible ? real : -real) / HudFade, 0, 1);
        var alpha = visible ? _hudAlpha * (float)State.HudOpacity : _hudAlpha;
        if (_hud.Visible != alpha > 0) _hud.Visible = alpha > 0;
        if (_hud.Modulate.A != alpha) _hud.Modulate = new Color(1, 1, 1, alpha);
        if (visible) ShowHud(real);
        var crew = g.Crew?.Ui as CrewHud;
        ShowFilm(visible, real, crew);
        if (crew is not null)
        {
            _cover.Refresh(crew, real);
            MeasureCrew(visible);
        }
        foreach (var part in _parts) part.Tick(real);
    }

    /// <summary>Fight with a prospector.</summary>
    private bool Duel => g.Mode == "eva" && g.Get<Scan>("scan")?.Fight == true;
    private bool LandingAid => State.HudShown && _readouts.Landing && !AtHead;

    /// <summary>With a crew the way for others is measured: names, notes and Listener move, and markers step aside (rooms() in src/ui/markers.ts).</summary>
    private void MeasureCrew(bool hud)
    {
        float middleX = _m.Width / 2, middleY = _m.Height / 2;
        var any = (hud && _strip.On) || _notes.Any;
        var left = Mathf.Min(hud && _strip.On ? _strip.Left : _m.Width, _notes.Any ? _notes.Left : _m.Width);
        var bottom = _notes.Any ? _notes.Bottom : _strip.Bottom;
        _markers.List = any ? (left - middleX, bottom - middleY) : null;
        var (ear, top, end) = _listener.Extent;
        _markers.Ear = _readouts.ListenerOn ? (ear - middleX, top - middleY, end - middleY) : null;
        var (high, half) = _prompts.Extent;
        var (right, highKeys, lowKeys) = _headKeys?.Extent ?? default;
        _markers.HeadKeys = _headKeys?.On == true ? (right - middleX, highKeys - middleY, lowKeys - middleY) : null;
        _markers.Asking = _prompts.On ? (half, high - middleY, _prompts.Position.Y - middleY) : null;
    }

    /// <summary>Upper edge of the Listener below the notes.</summary>
    private float? ListenerTop => g.Crew is null ? null : Mathf.Max(0.42f * _m.Height, _notes.Any ? _notes.Bottom + 0.032f * _m.Height : 0);

    private float PromptBottom => g.Crew is not null && State.Talking && Duel ? 11.6f * _m.Rem : g.Crew is not null && _readouts.Cruising && State.Talking ? 17 * _m.Rem
        : (float)HudLayout.PromptBottom(_m.Height, _m.Rem, State.Boxed, LandingAid, State.Talking, Duel);

    private void ShowCrew(CrewHud crew)
    {
        _strip.Refresh(crew);
        _side.Refresh(crew, _goal.Bottom);
        if (g.Crew!.Tags is not Tags tags) return;
        tags.Screen = (_m.Width, _m.Height, _m.Rem);
        tags.Markers = _markers;
        _tags.Refresh(tags);
        ShowHead();
        if (g.Crew.Pings is Pings pings)
        {
            _wheel.Refresh(pings);
            _phrase.Refresh(pings, _prompts.On ? _prompts.Extent.Top : _m.Height - PromptBottom);
        }
        if (g.Crew.Help is Help help) _down.Refresh(help);
    }

    private void ShowHead()
    {
        if (g.Crew!.Heads is not Heads heads) return;
        if (_head is null) BuildHead(heads);
        _head!.Update(_dt, true, _m.Width / _m.Height);
        _lid.Refresh(_head);
        _headPart!.Refresh(_readouts.Cruising);
        _headKeys!.Refresh(_readouts.Cruising);
        _headWay!.Refresh();
        _roll!.Refresh();
        _veil?.Refresh((float)_dt);
        _repair?.Refresh((float)_dt);
    }

    private void BuildHead(Heads heads)
    {
        _head = new HeadDisplay(g, heads);
        AddPart(_hud, _headPart = new HeadPart(_head, () => g.Crew?.Members ?? []));
        _hud.MoveChild(_headPart, _lid.GetIndex() + 1);
        AddPart(_hud, _headKeys = new HeadKeysPart(_head));
        AddPart(_hud, _headWay = new HeadWayPart(_head));
        AddPart(_hud, _roll = new HullRollPart(_head));
        foreach (var part in (Part[])[_headPart, _headKeys, _headWay, _roll]) part.Fit(_m);
        if (g.Crew!.Repair is not Repair repair) return;
        AddPart(_hud, _veil = new RepairVeilPart(repair));
        _hud.MoveChild(_veil, 0);
        AddPart(_hud, _repair = new RepairPart(repair));
        _veil.Fit(_m);
        _repair.Fit(_m);
    }

    /// <summary>The picture comes from a sensor head: the instruments of the pilot are not in it, only the height (.headon).</summary>
    private bool AtHead => _head?.On == true;

    private void ShowHud(float real)
    {
        _markers.Update(_m.Width, _m.Height, _m.Rem, State.Talking);
        _readouts.Update();
        _ice.Update(g.Get<IIce>("ice") as IIceDisplay, _readouts.Outside, _m.Width, _m.Height, _m.Rem);
        _markersPart.HideFlight = AtHead;
        _markersPart.Refresh(real);
        _sight.Refresh();
        _lock.Refresh();
        _sample.Refresh(State.Talking);
        _goal.Refresh(State.ObjectiveText, State.ObjectiveHint, State.ObjectiveFresh);
        if (g.Crew?.Ui is CrewHud crew) ShowCrew(crew);
        _prompts.Refresh(State, PromptBottom, real);
        _warnings.Refresh(_readouts, real);
        if (AtHead) _warnings.On = false;
        _speed.Refresh(_readouts.Outside && !AtHead, _readouts.FlightVersion);
        _horizon.Refresh();
        _altitude.Refresh(_readouts.Outside, _readouts.FlightVersion);
        _landing.Refresh();
        if (AtHead) _landing.On = false;
        _visor.On = _readouts.Helmet;
        _suit.Refresh(_readouts.OnFoot, _readouts.SuitVersion);
        _suitRight.Refresh(_readouts.OnFoot, _readouts.SuitVersion);
        _dive.Refresh(_readouts.Diving, _readouts.DiveVersion);
        _diveRight.Refresh(_readouts.Diving, _readouts.DiveVersion);
        _trip.Refresh();
        _listener.Refresh(_sources.Listener, ListenerTop, real);
    }

    private void ShowFilm(bool hud, float real, CrewHud? crew)
    {
        // What belongs to a scene stays visible while the displays are off.
        _filmPrompts.Refresh(State, hud ? 0 : State.Boxed ? Mathf.Max(0.3f * _m.Height, 0.12f * _m.Height + 8.2f * _m.Rem) : PromptBottom, real, filmOnly: true);
        if (hud) _filmPrompts.On = false;
        if (crew is not null)
        {
            _count.Refresh(crew);
            _notes.Down = (hud && _strip.On ? _strip.Tall : 0) + 0.5f * _m.Rem;
            _subtitle.Crewed = true;
        }
        if (_film.Visible == State.Covered) _film.Visible = !State.Covered;
        // Whole sentences on black stand alone, and in the credits there are only names.
        var notes = crew is null ? !State.Covered : !(State.TitleShown && State.TitleIsSentence) && TopScreen is not (RollScreen or PhotoScreen);
        if (_notes.Visible != notes) _notes.Visible = notes;
        // On an open page there is room at the lower right.
        _notes.Low = crew is not null && State.MenuOpen;
        _bars.Refresh(State.Boxed, real);
        _title.Refresh(State, (float)HudLayout.TitleBottom(_m.Height, State.Talking), real);
        _notes.Refresh(State);
        _subtitle.Refresh(State, AtHead && _readouts.Landing ? 4.2f * _m.Rem : (float)HudLayout.SubtitleBottom(_m.Height, _m.Rem, State.Boxed, hud && _readouts.Cruising, LandingAid));
    }
}
