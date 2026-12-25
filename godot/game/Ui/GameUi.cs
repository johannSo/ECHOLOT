using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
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
    private readonly MenuFlow _flow;
    private readonly Markers _markers;
    private readonly Readouts _readouts;
    private readonly IceReadout _ice; // Phase E1: draws it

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
    private readonly LandingPart _landing;
    private readonly SuitPart _suit;
    private readonly SuitRightPart _suitRight;
    private readonly TripPart _trip;
    private readonly ListenerPart _listener;

    private Metrics _m;
    private float _hudAlpha;
    private double _real;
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
    public bool MenuOpen => State.MenuOpen;

    private static Control Plane() => new() { MouseFilter = Control.MouseFilterEnum.Ignore };

    // ---------- Building ----------

    public override void _Ready()
    {
        AddChild(_hud);
        AddChild(_film);
        AddChild(_top);
        foreach (var p in (Part[])[_visor, _markersPart, _warnings, _landing, _speed, _horizon, _altitude, _suit, _suitRight, _trip, _listener, _goal, _prompts]) AddPart(_hud, p);
        foreach (var p in (Part[])[_bars, _title, _notes, _subtitle]) AddPart(_film, p);
        _hud.Visible = false;
        GetViewport().SizeChanged += Resize;
        Resize();
        _last = Time.GetTicksUsec();
    }

    private void AddPart(Control plane, Part part)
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
    }

    /// <summary>The language has changed: every display draws its words again.</summary>
    public void Relabel()
    {
        _readouts.Relabel();
        foreach (var part in _parts) part.Fit(_m);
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
        g.Events.On<bool>("autoland", on =>
        {
            if (on) Notify(Loc.L("Landeautomatik übernimmt", "Autoland taking over"));
            else _autolandEnded = State.Clock + 0.4;
        });
        g.Events.On<bool>("decouple", on => Notify(on
            ? Loc.L("Antriebsregelung gelöst. Das Schiff treibt.", "Drive control decoupled. The ship is drifting.")
            : Loc.L("Antriebsregelung aktiv", "Drive control active")));
    }

    private double _autolandEnded = double.PositiveInfinity;

    // ---------- Screens ----------

    public void Push(MenuScreen screen)
    {
        // Buttons that are still held do not count in the menu.
        if (_screens.Count == 0) _padBefore = -1;
        State.Push(screen);
        _screens.Add(screen);
        _top.AddChild(screen);
        screen.Fit(_m);
        CaptureMouse?.Invoke(false);
    }

    public void Pop(MenuScreen screen, bool relock = true)
    {
        if (!State.Pop(screen)) return;
        _screens.Remove(screen);
        screen.Closed();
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
        if (_screens.Count == 0 || e is not InputEventKey key) return;
        GetViewport().SetInputAsHandled();
        if (!key.Pressed || key.CtrlPressed || key.MetaPressed) return;
        var code = KeyCodes.Of(key);
        if (key.Echo && !code.StartsWith("Arrow", StringComparison.Ordinal)) return;
        Send(code);
    }

    private void Send(string code)
    {
        if (_screens.Count == 0 || _flow.Leaving) return;
        var top = _screens[^1];
        if (top.Key(code)) return;
        if (code == "Escape" && !top.Back()) Pop(top);
    }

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
        if ((fresh & 1) != 0) Send("ArrowUp");
        if ((fresh & 2) != 0) Send("ArrowDown");
        if ((fresh & 4) != 0) Send("ArrowLeft");
        if ((fresh & 8) != 0) Send("ArrowRight");
        if ((fresh & 16) != 0) Send("Enter");
        if ((fresh & 32) != 0) Send("Escape");
    }

    /// <summary>Main menu over the title picture. Call it once everything is loaded.</summary>
    public void OpenMainMenu() => _menus.MainMenu();

    public void OpenPause()
    {
        if (!MenuOpen) _menus.Pause();
    }

    // ---------- IUi ----------

    public void Subtitle(string who, string text, double seconds) => State.Subtitle(who, text, seconds);
    public void Objective(string? text, string? hint = null) => State.Objective(text, hint);
    public void Prompt(string id, string? text, PromptOpts? opts = null) => State.Prompt(id, text, opts);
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

    // Phase E: the real map, logbook and credits.
    public void OpenMap() => NotYet(Loc.L("Die Systemkarte", "The system map"));
    public void OpenLog(string? id = null) => NotYet(Loc.L("Das Logbuch", "The logbook"));

    public GameTask Credits()
    {
        NotYet(Loc.L("Der Abspann", "The credits"));
        return GameTask.Completed;
    }

    private void NotYet(string what) => Notify(what + Loc.L(" kommt in einer späteren Fassung.", " will come in a later version."));

    // ---------- Frame ----------

    public void Update(double dt)
    {
        var now = Time.GetTicksUsec();
        Step(dt, Math.Min(0.1, (now - _last) / 1e6));
        _last = now;
    }

    /// <summary>Update with a given real time, for tests.</summary>
    public void Step(double dt, double real)
    {
        _real = real;
        State.Update(dt, real);
        if (State.Clock > _autolandEnded)
        {
            _autolandEnded = double.PositiveInfinity;
            // Not needed after touchdown.
            if (!g.Ship.Landed && g.Mode == "flight") Notify(Loc.L("Landeautomatik aus", "Autoland off"));
        }
        if (MenuOpen) PadInMenu();
        else if (State.Playing) Keys();
        _menus.Tick((float)real);
        _flow.Update(dt > 0 ? dt : real);
        for (var i = 0; i < _screens.Count; i++) _screens[i].Tick((float)real);
    }

    private void Keys()
    {
        var input = g.Input;
        if (input.Pressed("pause") || input.Pressed("help")) OpenPause();
        else if (input.Pressed("map") && g.Mode != "dive" && g.Get<IStoryGoal>("story")?.Choosing != true) OpenMap();
        else if (input.Pressed("log")) OpenLog();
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
        ShowFilm(visible, real);
        foreach (var part in _parts) part.Tick(real);
    }

    /// <summary>Fight with a prospector.</summary>
    private bool Duel => g.Mode == "eva" && g.Get<Scan>("scan")?.Fight == true;
    private bool LandingAid => State.HudShown && _readouts.Landing;

    private void ShowHud(float real)
    {
        _markers.Update(_m.Width, _m.Height, _m.Rem, State.Talking);
        _readouts.Update();
        _ice.Update(g.Get<IIce>("ice") as IIceDisplay, _readouts.Outside, _m.Width, _m.Height, _m.Rem);
        _markersPart.Refresh();
        _goal.Refresh(State.ObjectiveText, State.ObjectiveHint, State.ObjectiveFresh);
        _prompts.Refresh(State, (float)HudLayout.PromptBottom(_m.Height, _m.Rem, State.Boxed, LandingAid, State.Talking, Duel), real);
        _warnings.Refresh(_readouts, real);
        _speed.Refresh(_readouts.Outside, _readouts.FlightVersion);
        _horizon.Refresh();
        _altitude.Refresh(_readouts.Outside, _readouts.FlightVersion);
        _landing.Refresh();
        _visor.On = _readouts.Helmet;
        _suit.Refresh(_readouts.OnFoot, _readouts.SuitVersion);
        _suitRight.Refresh(_readouts.OnFoot, _readouts.SuitVersion);
        _trip.Refresh();
        _listener.Refresh(_sources.Listener);
    }

    private void ShowFilm(bool hud, float real)
    {
        if (_film.Visible == State.Covered) _film.Visible = !State.Covered;
        _bars.Refresh(State.Boxed, real);
        _title.Refresh(State, (float)HudLayout.TitleBottom(_m.Height, State.Talking), real);
        _notes.Refresh(State);
        _subtitle.Refresh(State, (float)HudLayout.SubtitleBottom(_m.Height, _m.Rem, State.Boxed, hud && _readouts.Cruising, LandingAid));
    }
}
