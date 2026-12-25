using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Core.Ui;
using Echolot.Core.World;
using Echolot.Game.Ui;
using Godot;

namespace Echolot.Game.Dev;

/// <summary>
/// Test bench of the interface without a renderer: every state over a grey gradient, the same ones as in tests/ui-stub.mjs.
/// </summary>
/// <remarks>
/// godot … res://dev/hud.tscn -- --out dir --lang de,en state…   one picture per state and language
/// godot … res://dev/hud.tscn -- --perf                          time per frame with and without the displays
/// godot … res://dev/hud.tscn -- --check                         input, menus, focus loss, allocations; exits with 0 or 1
/// Without arguments the scene can be played with: 1–9 switch the states.
/// </remarks>
public partial class HudLab : Node
{
    private static readonly string[] All =
    [
        "hud", "white", "aid", "eva", "cruise", "choice", "title", "lone", "markers", "dark",
        "boot", "bootfail", "menu", "menu1", "settings", "controls", "sources", "confirm", "free",
        "pause", "pausesettings", "pausecontrols", "pausequit", "map", "jupiter", "saturn", "mapfree",
        "logempty", "log", "funk", "leben", "technik", "photo", "credits", "credits2", "end",
    ];

    /// <summary>All states, for the checks that go through them.</summary>
    internal static IReadOnlyList<string> States => All;
    /// <summary>A check sets the states and draws the frames.</summary>
    internal bool Driven { get; init; }
    internal GameUi Interface => _ui;
    internal GameCore Game => g;
    /// <summary>What the menus have asked for.</summary>
    internal IReadOnlyList<string> Asked => _log;

    private GameCore g = null!;
    private GameUi _ui = null!;
    private InputBridge _bridge = null!;
    private IUi Ui => _ui;
    private Backdrop _back = null!;
    private bool _manual;

    // ---------- Stand-ins for systems of other tasks ----------

    private sealed class Slope : ITerrain
    {
        public int Pending => 0;
        public int Drawn => 99;
        public bool NearReady => true;
        public double? SeaLevel => null;
        public double HeightAt(in DVec3 dir) => 0;
        public double Altitude(in DVec3 pos) => pos.Length - 1737400;
        public DVec3 NormalAt(in DVec3 pos, double eps) => pos.Normalized().RotateAxisAngle(DVec3.UnitX, 0.09);
    }

    /// <summary>The 3D picture: a gradient that fades as the renderer would do it.</summary>
    private sealed partial class Backdrop : Control
    {
        public PipelineState Pipeline = null!;
        private double _fade = -1;

        public void Follow()
        {
            if (_fade == Pipeline.Fade) return;
            _fade = Pipeline.Fade;
            QueueRedraw();
        }

        public override void _Draw()
        {
            var size = GetViewportRect().Size;
            Pen.Gradient(this, new Rect2(Vector2.Zero, size), true, (0, new Color("9a9a9a")), (1, new Color("2c2c2c")));
            var c = Pipeline.FadeColor;
            DrawRect(new Rect2(Vector2.Zero, size), new Color((float)c.X, (float)c.Y, (float)c.Z, 1 - (float)Pipeline.Fade));
        }
    }

    private static readonly float[] Wave = MakeWave();

    private static float[] MakeWave()
    {
        var rng = new Rng(3);
        var wave = new float[256];
        for (var i = 0; i < wave.Length; i++)
        {
            double p = i % 96 / 96.0, a = (p - 0.2) / 0.035, b = (p - 0.36) / 0.035;
            wave[i] = (float)((Math.Exp(-a * a) + 0.75 * Math.Exp(-b * b)) * Math.Sin(i * 1.9) * 0.85 + (rng.Next() - 0.5) * 0.07);
        }
        return wave;
    }

    private bool _listening, _saved;
    private DVec3? _bearing;
    private TravelTarget? _nav;
    private readonly List<string> _log = [];
    private static readonly string[] StoryStates = ["map", "jupiter", "saturn", "mapfree", "logempty", "log", "funk", "leben", "technik", "photo", "end", "pause"];
    private StorySystem? _story;

    /// <summary>A new game with a new interface.</summary>
    private void Fresh(string state)
    {
        foreach (var old in (Node?[])[_bridge, _ui, _back])
        {
            if (old is null) continue;
            RemoveChild(old);
            old.QueueFree();
        }
        (_listening, _saved, _bearing) = (false, false, null);
        _nav = new TravelTarget("moon", "daedalus");
        _log.Clear();
        g = new GameCore(new MemoryStorage(), 1) { Warn = (what, e) => GD.PushError($"{what}: {e}") };
        g.Add(new Cruise(g));
        g.Add(new Flight(g));
        g.Add(new Eva(g));
        _story = null;
        if (StoryStates.Contains(state))
        {
            g.Add(new Logbook(g));
            _story = g.Add(new StorySystem(g));
        }
        var sources = new HudSources
        {
            Nav = () => _nav,
            Listener = new ListenerSource { Shown = () => _listening, Level = () => 0.6, Wave = Wave, Bearing = () => _bearing },
        };
        var actions = new MenuActions
        {
            Saved = () => _saved ? new SaveSummary("Nereus", "2080-09-14", false) : null,
            NewGame = () => Log("new"),
            Continue = () => Log("continue"),
            FreeFlight = () => Log("free"),
            Autosave = () => _log.Add("save"),
            LeaveGame = () => _log.Add("leave"),
            Quit = () => _log.Add("quit"),
        };
        _back = new Backdrop { Pipeline = g.Pipeline, MouseFilter = Control.MouseFilterEnum.Ignore };
        AddChild(_back);
        _ui = g.Add(new GameUi(g, sources, actions));
        _ui.State.NeverAskForMouse = true;
        AddChild(_ui);
        _bridge = new InputBridge(g, _ui);
        AddChild(_bridge);
        g.Ship.Pos = new DVec3(0, 0, 6.8e6);
        g.View.Pos = new DVec3(0, 0, 8e6);
        g.SetMode("flight");

        GameTask Log(string what)
        {
            _log.Add(what);
            return GameTask.Completed;
        }
    }

    // ---------- States ----------

    internal void Set(string state)
    {
        Fresh(state);
        var s = g.Ship;
        var flight = g.Get<Flight>("flight")!;
        string L(string de, string en) => Loc.L(de, en);
        switch (state)
        {
            case "hud":
                flight.Cam = "chase";
                Ui.Objective(L("Fliege zum Mond", "Fly to the Moon"), L("M  Systemkarte öffnen, Ziel wählen. Danach T  Reiseflug.", "M  Open the system map, choose a destination. Then T  cruise."));
                Ui.Subtitle("falk", L("Kurz die Lage. Seit elf Tagen hört unser Teleskop auf der Mondrückseite etwas, das in Jupiters Radiorauschen nicht hineingehört. Einen Rhythmus.", "Here is where we stand. For eleven days our telescope on the far side of the Moon has been hearing something that does not belong in Jupiter's radio noise. A rhythm."), 9);
                Ui.Prompt("t", L("Messen: Mond", "Scan: Moon"), new PromptOpts("R", 0.6));
                Ui.Notify(L("Logbuch: Station Daedalus", "Logbook: Daedalus station"), "log");
                Ui.Notify(L("Funkspruch aus Darmstadt, Laufzeit 43 min", "Radio message from Darmstadt, delay 43 min"));
                Listen("jupiter");
                (s.Speed, s.Alt, s.VSpeed, s.Warp, s.ThrMain) = (12640, 4.31e5, -212, 3.4, 0.6);
                s.Vel = new DVec3(300, -90, -9000);
                break;
            case "white":
                flight.Cam = "chase";
                Ui.Objective(L("Lande bei der Spalte", "Land near the crevasse"), L("Fahrwerk mit G  ausfahren.", "Lower the gear with G  first."));
                Ui.Subtitle("lot", L("Ohne Anzug würdest du hier keine tausend Gramm wiegen. Ein beherzter Schritt, und du bist minutenlang unterwegs. Bleib tief, bleib langsam.", "Without the suit you would weigh less than a kilogram here. One bold step and you are off for minutes. Stay low, stay slow."), 9);
                Listen("jupiter");
                (s.Speed, s.Alt, s.RadarAlt, s.VSpeed, s.Fuel) = (8.4, 640, 612, -7.9, 0.17);
                s.Warnings.AddRange(["TREIBSTOFF", "SINKRATE"]);
                break;
            case "aid":
                Landing(flight);
                break;
            case "eva":
                Walking();
                Ui.Objective(L("Geh zum Empfängerschrank", "Walk to the receiver cabinet"));
                Ui.Prompt("interact", L("Klappe öffnen", "Open the hatch"), new PromptOpts("F", 0.45));
                Ui.Subtitle("lot", L("Du wiegst hier ein Sechstel. Nicht gehen, eher federn. Die Apollo-Leute haben es auch erst lernen müssen.", "You weigh a sixth here. Don't walk, bounce. The Apollo crews had to learn it too."), 9);
                break;
            case "cruise":
                s.Pos = new DVec3(0, 0, -7e6);
                if (!g.Get<Cruise>("cruise")!.Start(new TravelTarget("jupiter"))) GD.PushError("cruise did not start");
                Ui.Subtitle("lot", L("Kurs liegt an. Zeitraffer läuft.", "Course is set. Time-lapse running."), 40);
                for (var i = 0; i < 500; i++) g.Step(1 / 30.0);
                break;
            case "choice":
                Ui.Choice(L("Der Klopfer ist bereit.", "The knocker is ready."),
                    [new ChoiceOption("answer", L("Antworten", "Answer"), L("Deinen eigenen Puls ins Eis senden.", "Send your own pulse into the ice.")), new ChoiceOption("listen", L("Lauschen", "Listen"), L("Den Klopfer einpacken. Hören, was ohne uns geschieht.", "Pack up the knocker. Hear what happens without us."))]);
                break;
            case "title":
                Ui.Letterbox(true);
                Ui.Hud(false);
                Ui.Title(L("Rückseite", "Far side"), L("Mond · Krater Daedalus", "Moon · Daedalus crater"), 30);
                Ui.Subtitle("lot", L("Mondorbit. Die Rückseite. Kein Funk zur Erde.", "Lunar orbit. The far side. No radio to Earth."), 20);
                break;
            case "lone":
                flight.Cam = "chase";
                Ui.Prompt("interact", L("Einsteigen", "Climb aboard"), new PromptOpts("F"));
                Ui.Prompt("mission", L("LEER  Abheben", "LEER  Lift off"));
                Ui.Prompt("b", L("Nur Text", "Only text"));
                Ui.Notify(L("Kein Weg zurück? F  halten: LOT steuert den Anzug zum Schiff.", "No way back? F  hold: LOT steers the suit to the ship."), "warn");
                break;
            case "boot" or "bootfail":
                g.SetMode("menu");
                _ui.StartBoot(() => 0, () => _log.Add("again"));
                _ui.Loading(3, 6, "shipView");
                if (state == "bootfail") _ui.Fail(L("Datei fehlt: res://assets/props/kormoran.glb", "File missing: res://assets/props/kormoran.glb"));
                break;
            case "menu" or "menu1" or "settings" or "controls" or "sources" or "confirm" or "free":
                _saved = state != "menu1";
                _ui.OpenMainMenu();
                if (state != "menu" && state != "menu1") Choose(state switch { "sources" => "credits", "confirm" => "new", _ => state });
                if (state == "settings") Keys("ArrowRight", "ArrowDown");
                break;
            case "pause":
                _ui.OpenPause();
                break;
            case "pausesettings":
                _ui.OpenPause("settings");
                break;
            case "pausecontrols":
                _ui.OpenPause("controls");
                break;
            case "pausequit":
                _ui.OpenPause();
                Choose("quit");
                break;
            case "map" or "jupiter" or "saturn" or "mapfree":
                OpenMap(state);
                break;
            case "logempty" or "log" or "funk" or "leben" or "technik":
                OpenLog(state);
                break;
            case "photo":
                flight.Cam = "chase";
                _ui.OpenPhoto();
                break;
            case "credits" or "credits2":
                Ui.Credits();
                for (var i = 0; i < (state == "credits" ? 60 : 400); i++) Frame(0.1);
                break;
            case "end":
                _story!.Flags["branch"] = "answer";
                _ = Ui.Credits();
                Keys("Escape");
                g.Events.Emit("story", new StoryStep("free", "", ""));
                for (var i = 0; i < 50; i++) Frame(0.1);
                break;
            case "markers":
                MarkerKinds();
                break;
            case "dark":
                // Half faded out: the displays go with the picture, subtitle and note stay.
                Landing(flight);
                Ui.Notify(L("Landeautomatik übernimmt", "Autoland taking over"));
                g.Pipeline.Fade = 0.3;
                break;
            default:
                throw new ArgumentException("unknown state " + state);
        }
    }

    /// <summary>Opens an entry of the menu that is open.</summary>
    internal void Choose(string id) => ((Shell)_ui.TopScreen!).Choose(id);

    private void OpenMap(string state)
    {
        if (state == "mapfree")
        {
            typeof(StorySystem).GetProperty(nameof(StorySystem.Done))!.SetValue(_story, true); // only the story itself can end
            g.SetRef("mars");
        }
        _ui.OpenMap();
        var map = ((MapScreen)_ui.TopScreen!).Map;
        if (state is not ("jupiter" or "saturn")) return;
        map.Pick(state);
        map.Enter(state);
        map.Pick(state == "jupiter" ? "europa" : "enceladus");
    }

    /// <summary>Entries and recordings as in tests/ui-shots.mjs; FillLog has everything.</summary>
    private void OpenLog(string state)
    {
        var log = g.Get<Logbook>("log")!;
        if (state != "logempty")
        {
            log.Restore(log.Entries.Take(14).Select(e => e.Id));
            foreach (var id in (string[])["m0_02", "m0_03", "m0_04", "m1_10", "m1_11", "m5_14", "m5_15"]) _story!.Radio.Heard.Add(id);
        }
        LogPages.LastTab = state switch { "funk" => LogTab.Radio, "leben" => LogTab.Life, "technik" => LogTab.Knowledge, _ => LogTab.Places };
        _ui.OpenLog();
    }

    /// <summary>Everything found and heard, for going through all pages.</summary>
    internal void FillLog()
    {
        var log = g.Get<Logbook>("log")!;
        log.Restore(log.Entries.Select(e => e.Id));
        foreach (var line in Lines.All) _story!.Radio.Heard.Add(line.Id);
    }

    private void Listen(string body)
    {
        _listening = true;
        _bearing = g.World.BodyPos(body);
    }

    private DVec3 OnMoon(double height)
    {
        g.World.SetRef("moon");
        return MathX.LatLonToDir(0, 20) * (1737400 + height);
    }

    private void Landing(Flight flight)
    {
        var s = g.Ship;
        flight.Cam = "chase";
        s.Pos = OnMoon(84);
        (g.Terrain, g.SurfaceId) = (new Slope(), "moon");
        DVec3 up = s.Pos.Normalized(), north = DVec3.UnitY, side = north.Cross(up);
        s.Quat = MathX.LookQuat(side.Normalized(), up);
        s.Vel = up * -4.2 + north * 1.8 + side * 2.6;
        (s.Speed, s.Alt, s.RadarAlt, s.VSpeed, s.Gear, s.GearTarget, s.ThrLift) = (5.4, 87, 84, -4.2, 1, 1, 0.4);
        Ui.Objective(Loc.L("Lande bei der Station Daedalus", "Land at Daedalus station"), Loc.L("Unter 2 m/s aufsetzen.", "Touch down below 2 m/s."));
        Ui.Subtitle("lot", Loc.L("Fahrwerk nicht vergessen. Unter zwei Metern pro Sekunde aufsetzen, dann bleiben wir Freunde.", "Don't forget the gear. Touch down below two metres per second and we stay friends."), 8);
        var ground = up * 1737400;
        g.View.Pos = up * (1737400 + 100) + new DVec3(0, -40, 0);
        g.View.Quat = MathX.LookQuat(north, up) * DQuat.FromAxisAngle(DVec3.UnitX, -0.3);
        Mark("goal", ground + new DVec3(0, 140, 0), Loc.L("Station Daedalus", "Daedalus station"), "goal");
        Mark("p", ground + new DVec3(0, 140, 0) + side * -90, Loc.L("Felsblock", "Boulder"), "poi");
        Mark("l", ground + new DVec3(0, 140, 0) + side * 80, "Biofilm", "life");
        Mark("s", ground + new DVec3(0, -300, 0) + side * 500, "Kormoran", "ship");
    }

    private void Mark(string id, DVec3 at, string label, string kind)
    {
        DVec3? pos = at;
        Ui.Marker(id, new MarkerDef(() => pos, label, kind));
    }

    private void Walking()
    {
        var eva = g.Get<Eva>("eva")!;
        eva.Pos = OnMoon(0);
        var up = eva.Pos.Normalized();
        (eva.O2, eva.Gas, eva.Lamp, eva.Visor, eva.View, eva.Active) = (0.84, 0.7, true, false, "first", true);
        g.Ship.Pos = eva.Pos + new DVec3(0, 70, 0);
        g.Ship.Landed = true;
        g.View.Quat = MathX.LookQuat(new DVec3(-0.8, 0.6, 0), up);
        g.View.Pos = eva.Pos + up * 1.7;
        g.SetMode("eva");
        Listen("jupiter");
    }

    /// <summary>All kinds, labels that would overlap, and one marker beyond every edge.</summary>
    private void MarkerKinds()
    {
        g.Ship.Pos = g.View.Pos = OnMoon(1.7e6);
        (g.Ship.Alt, g.Ship.Speed) = (1.7e6, 0);
        var up = g.View.Pos.Normalized();
        g.View.Quat = MathX.LookQuat((g.World.BodyPos("earth") - g.View.Pos).Normalized(), up) * DQuat.FromAxisAngle(DVec3.UnitY, 0.25);
        _nav = new TravelTarget("mars");
        DVec3 At(double x, double y, double z) => g.View.Pos + new DVec3(x, y, -z).Rotate(g.View.Quat);
        Mark("1", At(-240, 0, 600), Loc.L("Station Daedalus", "Daedalus station"), "goal");
        Mark("2", At(-60, 30, 600), "Kormoran", "ship");
        Mark("3", At(-30, 38, 600), Loc.L("Felsblock", "Boulder"), "poi");
        Mark("4", At(-45, 60, 600), "Biofilm", "life");
        Mark("5", At(120, -80, 600), Loc.L("Landeplatz", "Landing site"), "target");
        Mark("6", At(-3000, -200, 600), Loc.L("Links", "Left"), "goal");
        Mark("7", At(3000, -150, 600), Loc.L("Rechts", "Right"), "ship");
        Mark("8", At(20, 3000, 600), Loc.L("Oben", "Above"), "target");
        Mark("9", At(20, -3000, 600), Loc.L("Unten", "Below"), "goal");
        Mark("10", At(400, 100, -600), Loc.L("Hinten", "Behind"), "ship");
    }

    // ---------- Running ----------

    public override async void _Ready()
    {
        if (Driven) return;
        var args = OS.GetCmdlineUserArgs();
        string? Option(string name)
        {
            var i = Array.IndexOf(args, "--" + name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
        try
        {
            // The window reaches its final size only after a few frames.
            for (var i = 0; i < 10; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (args.Contains("--check")) await Check();
            else if (args.Contains("--perf")) await Perf();
            else if (Option("out") is { } folder) await Pictures(folder, (Option("lang") ?? "de").Split(','), args);
            else
            {
                Set("hud");
                _manual = true;
            }
        }
        catch (Exception e)
        {
            GD.PrintErr(e);
            GetTree().Quit(1);
        }
    }

    public override void _Process(double delta)
    {
        if (!_manual) return;
        Frame(delta);
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (_manual && e is InputEventKey { Pressed: true, Echo: false } key && key.Keycode is >= Key.Key1 and <= Key.Key9) Set(All[(int)(key.Keycode - Key.Key1)]);
    }

    /// <summary>One frame of the interface; the other systems stand still, so that every value stays as it was set.</summary>
    internal void Frame(double real)
    {
        _bridge.Poll();
        g.Input.BeginFrame(real);
        _ui.Step(g.Paused ? 0 : real, real);
        _ui.Late(0);
        _back.Follow();
        g.Input.EndFrame();
        g.Tasks.Run();
    }

    internal void Keys(params string[] names)
    {
        foreach (var name in names)
        {
            var key = name switch { "ArrowUp" => Key.Up, "ArrowDown" => Key.Down, "ArrowLeft" => Key.Left, "ArrowRight" => Key.Right, "Enter" => Key.Enter, "Escape" => Key.Escape, "Tab" => Key.Tab, "PageDown" => Key.Pagedown, "PageUp" => Key.Pageup, "Space" => Key.Space, _ => OS.FindKeycodeFromString(name) };
            Press(key, true);
            Press(key, false);
        }
    }

    private void Press(Key key, bool down, bool echo = false) =>
        GetViewport().PushInput(new InputEventKey { PhysicalKeycode = key, Keycode = key, Pressed = down, Echo = echo });

    private async Task Pictures(string folder, string[] languages, string[] args)
    {
        var names = All.Where(args.Contains).ToArray();
        if (names.Length == 0) names = All;
        DirAccess.MakeDirRecursiveAbsolute(folder);
        var missing = 0;
        foreach (var language in languages)
        {
            Loc.Lang = Loc.Parse(language, Lang.De);
            foreach (var name in names)
            {
                Set(name);
                for (var i = 0; i < 90; i++) Frame(1 / 60.0);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                var image = GetViewport().GetTexture().GetImage();
                var path = $"{folder}/{name}_{language}_{image.GetWidth()}.png";
                if (image.SavePng(path) != Error.Ok) missing++;
                GD.Print(path);
            }
        }
        GetTree().Quit(missing > 0 ? 1 : 0);
    }

    // ---------- Checks that need the engine ----------

    private int _failed;

    private void Expect(bool good, string what)
    {
        GD.Print((good ? "ok      " : "FAILED  ") + what);
        if (!good) _failed++;
    }

    private async Task Check()
    {
        CheckInput();
        CheckMenus();
        await CheckLanguage();
        await CheckResize();
        CheckAllocations();
        GD.Print(_failed == 0 ? "all checks passed" : $"{_failed} checks failed");
        GetTree().Quit(_failed == 0 ? 0 : 1);
    }

    private void CheckInput()
    {
        Set("lone");
        var input = g.Input;
        Press(Key.W, true);
        Expect(input.Held("forward") == 1, "W is held");
        Press(Key.G, true);
        Press(Key.G, true, echo: true);
        Expect(input.Pressed("gear"), "G is pressed");
        input.EndFrame();
        Press(Key.G, true, echo: true);
        Expect(!input.Pressed("gear"), "a key repeat is no press");
        GetViewport().PushInput(new InputEventKey { PhysicalKeycode = Key.Shift, Location = KeyLocation.Right, Pressed = true });
        Expect(input.Held("boost") == 1, "right Shift is boost");
        GetViewport().PushInput(new InputEventMouseMotion { Relative = new Vector2(50, 20), ScreenRelative = new Vector2(50, 20) });
        Expect(input.MouseDX == 0, "a free mouse does not turn the view");
        input.SetLocked(true);
        GetViewport().PushInput(new InputEventMouseMotion { Relative = new Vector2(50, 20), ScreenRelative = new Vector2(50, 20) });
        Expect(input.MouseDX == 50 && input.MouseDY == 20, "a captured mouse turns the view");
        GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.WheelDown, Pressed = true });
        Expect(input.Wheel == 1, "wheel towards the player counts up, as in browsers");
        GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true });
        GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = true });
        Expect(input.Pressed("scan") && input.RightMouse, "left button scans, right button looks around");
        _bridge.Notification((int)NotificationWMWindowFocusOut);
        Expect(input.Held("forward") == 0 && !input.Locked && !input.RightMouse, "losing the focus releases everything");
        Expect(Godot.Input.MouseMode == Godot.Input.MouseModeEnum.Visible && _ui.MenuOpen && g.Paused, "losing the focus frees the mouse and pauses");
        Expect(KeyCodes.Of(new InputEventKey { PhysicalKeycode = Key.Key7 }) == "Digit7" && KeyCodes.Of(new InputEventKey { PhysicalKeycode = Key.F1 }) == "F1", "names of digits and function keys");
        var unknown = GameInput.Bindings.Values.SelectMany(x => x).Where(x => !x.StartsWith("Mouse", StringComparison.Ordinal)).Where(name => !Enum.GetValues<Key>().Any(key => KeyCodes.Of(new InputEventKey { PhysicalKeycode = key }) == name) && name != "ShiftRight").ToArray();
        Expect(unknown.Length == 0, "every bound key exists in Godot " + string.Join(' ', unknown));
    }

    private void CheckMenus()
    {
        Set("lone");
        Press(Key.Escape, true);
        Frame(0.016);
        Expect(_ui.MenuOpen && g.Paused, "Esc opens the pause");
        Press(Key.W, true);
        Expect(g.Input.Raw("forward") == 0, "keys do not reach the game while a menu is open");
        Keys("Escape");
        Expect(!_ui.MenuOpen && !g.Paused, "Esc closes it again");
        Frame(0.016);
        Expect(!_ui.MenuOpen, "and the same key press does not open it anew");

        Set("menu");
        Keys("Enter");
        for (var i = 0; i < 260; i++) Frame(1 / 60.0);
        Expect(_log.SequenceEqual(["continue"]) && !_ui.MenuOpen && g.Mode == "flight" && g.Pipeline.Fade == 1, "Continue starts the saved game");

        Set("confirm");
        Keys("ArrowRight", "Enter");
        Expect(_ui.MenuOpen && _log.Count == 0, "Cancel leaves the saved game alone");
        Keys("Enter", "Enter");
        for (var i = 0; i < 260; i++) Frame(1 / 60.0);
        Expect(_log.SequenceEqual(["new"]) && !_ui.MenuOpen, "New journey asks first, then starts");

        Set("settings");
        Keys("ArrowRight", "ArrowRight", "Enter");
        Expect(g.Settings.Quality == "hoch" && Settings.Load(g.Storage).Quality == "hoch", "quality is changed and stored");

        Set("pause");
        Keys("ArrowUp", "ArrowUp", "Enter", "Enter");
        Expect(_log.SequenceEqual(["save", "leave"]) && g.Mode == "menu" && _ui.MenuOpen, "back to the main menu saves first");

        Set("choice");
        string? chosen = null;
        g.Events.On<IdEvent>("choice", e => chosen = e.Id);
        Keys("Escape");
        Expect(_ui.MenuOpen, "a choice cannot be left with Esc");
        Keys("2");
        Expect(chosen == "listen" && !_ui.MenuOpen, "a digit chooses an answer");

        Set("settings");
        // One further down: the resolution.
        Keys("ArrowDown", "ArrowLeft", "ArrowLeft");
        Expect(Math.Abs(g.Settings.Resolution - 0.9) < 1e-9, $"left moves a slider ({g.Settings.Resolution})");
    }

    private T Find<T>(Node from, Func<T, bool> fits) where T : Node =>
        from.FindChildren("*", "", true, false).OfType<T>().First(fits);

    /// <summary>A click with the mouse on a button of the menu.</summary>
    private void Click(string label)
    {
        var button = Find<UiButton>(_ui, b => b.Label == label && !b.IsQueuedForDeletion());
        var at = button.GetGlobalRect().GetCenter();
        GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at });
        foreach (var down in (bool[])[true, false]) GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = down, Position = at, GlobalPosition = at });
    }

    private async Task CheckLanguage()
    {
        Set("menu");
        Click("English");
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Expect(Loc.En && g.Storage.Get(Settings.LangKey) == "en", "a click changes the language and stores it");
        Expect(_ui.State.Screens.Count == 1 && Find<UiButton>(_ui, b => b.Label == "New journey") is not null, "the main menu is built anew in English");
        Click("Settings");
        Click("High");
        Expect(g.Settings.Quality == "hoch", "a click changes the quality");
        Set("hud");
        _ui.OpenPause();
        Click("Settings");
        Click("Deutsch");
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Expect(!Loc.En && g.Mode == "menu" && _log.SequenceEqual(["save", "leave"]), "during the game the language change saves and leads to the main menu");
        Loc.Lang = Lang.De;
    }

    private async Task CheckResize()
    {
        Set("hud");
        for (var i = 0; i < 60; i++) Frame(1 / 60.0);
        var before = Find<SubtitlePart>(_ui, _ => true).Position;
        var window = GetWindow();
        var mode = window.Mode;
        window.Mode = Window.ModeEnum.Windowed;
        window.Size = new Vector2I(1000, 600);
        for (var i = 0; i < 20; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Frame(1 / 60.0);
        var size = GetViewport().GetVisibleRect().Size;
        var after = Find<SubtitlePart>(_ui, _ => true).Position;
        Expect(size.X < 1100 && after != before && Mathf.Abs(after.X - size.X / 2) <= 1, $"displays follow the window ({size.X} × {size.Y})");
        window.Mode = mode;
        for (var i = 0; i < 20; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    /// <summary>Compare the lines with each other: the empty picture costs time as well.</summary>
    private async Task Perf()
    {
        var viewport = GetViewport().GetViewportRid();
        RenderingServer.ViewportSetMeasureRenderTime(viewport, true);
        foreach (var (state, moving) in ((string, bool)[])[("empty", false), ("nothing", false), ("aid", false), ("aid", true), ("eva", false), ("markers", false)])
        {
            Set(state is "empty" or "nothing" ? "markers" : state);
            Ui.Hud(state != "nothing");
            _ui.Visible = state != "empty";
            for (var i = 0; i < 60; i++) await One(i);
            double gpu = 0, cpu = 0;
            const int frames = 300;
            for (var i = 0; i < frames; i++)
            {
                await One(i);
                gpu += RenderingServer.ViewportGetMeasuredRenderTimeGpu(viewport);
                cpu += RenderingServer.ViewportGetMeasuredRenderTimeCpu(viewport);
            }
            GD.Print($"{state,-8}{(moving ? "moving" : "still"),-8}rendering {cpu / frames:F3} ms CPU, {gpu / frames:F3} ms GPU");

            async Task One(int i)
            {
                if (moving)
                {
                    // Everything changes at once, as during a landing.
                    var s = g.Ship;
                    s.Quat = DQuat.FromAxisAngle(s.Pos.Normalized(), 0.004) * s.Quat * DQuat.FromAxisAngle(DVec3.UnitZ, 0.004 * Math.Sin(i * 0.05));
                    s.Speed = 5 + Math.Sin(i * 0.01) * 4;
                    s.RadarAlt = s.Alt = 80 + 60 * Math.Sin(i * 0.013);
                    s.VSpeed = -4 + 3 * Math.Sin(i * 0.02);
                    g.View.Quat *= DQuat.FromAxisAngle(DVec3.UnitY, 0.002 * Math.Sin(i * 0.03));
                }
                Frame(1 / 60.0);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
        }
        GetTree().Quit();
    }

    private void CheckAllocations()
    {
        foreach (var state in (string[])["hud", "aid", "eva", "markers", "menu"])
        {
            Set(state);
            _ui.State.Subtitle("lot", "", 0);
            for (var i = 0; i < 600; i++) Frame(1 / 60.0);
            var before = GC.GetAllocatedBytesForCurrentThread();
            var start = Time.GetTicksUsec();
            for (var i = 0; i < 600; i++) Frame(1 / 60.0);
            var micros = (Time.GetTicksUsec() - start) / 600.0;
            var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Expect(bytes == 0, $"{state}: {bytes} bytes in 600 frames without changes, {micros:F0} µs per frame");
        }
    }
}
