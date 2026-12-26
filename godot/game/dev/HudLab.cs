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
        .. CrewStates,
        "hud", "white", "aid", "eva", "cruise", "choice", "title", "lone", "markers", "dark",
        "dive", "lot", "fight", "ice", "icein",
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
        _hub = null;
        _friends.Clear();
        var crew = CrewStates.Contains(state);
        _nav = new TravelTarget("moon", "daedalus");
        _log.Clear();
        g = new GameCore(new MemoryStorage(), 1) { Warn = (what, e) => GD.PushError($"{what}: {e}") };
        g.Add(new Cruise(g));
        g.Add(new Flight(g));
        g.Add(new Eva(g));
        _story = null;
        if (crew) AddRest(g);
        if (crew || StoryStates.Contains(state))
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
            OpenNet = OpenNet,
        };
        _back = new Backdrop { Pipeline = g.Pipeline, MouseFilter = Control.MouseFilterEnum.Ignore };
        AddChild(_back);
        _ui = g.Add(new GameUi(g, sources, actions));
        _ui.State.NeverAskForMouse = true;
        _ui.Stepped = true;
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
        if (CrewStates.Contains(state))
        {
            if (state.StartsWith("crew", StringComparison.Ordinal)) Board();
            CrewState(state);
            return;
        }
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
            case "dive":
                Diving();
                break;
            case "lot":
                InTheCapsule();
                break;
            case "fight":
                Fighting();
                break;
            case "ice" or "icein":
                InTheIce(state == "ice");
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
        if (g.Crew is not null || _friends.Count > 0)
        {
            // With a crew all systems have to run, or nobody would hear of anybody.
            CrewFrame(real);
            g.Step(real);
            _back.Follow();
            return;
        }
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

    internal void Send(InputEvent e) => GetViewport().PushInput(e);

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
}
