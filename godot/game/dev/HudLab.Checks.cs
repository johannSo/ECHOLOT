using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Core.Ui;
using Echolot.Core.World;
using Echolot.Game.Ui;
using Godot;

namespace Echolot.Game.Dev;

/// <summary>Input, menus, change of language, allocations and time per frame.</summary>
public partial class HudLab
{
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
        // The old menu is only gone at the end of the frame.
        for (var i = 0; i < 2; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Expect(Loc.En && g.Storage.Get(Settings.LangKey) == "en", "a click changes the language and stores it");
        Expect(_ui.State.Screens.Count == 1 && Find<UiButton>(_ui, b => b.Label == "New journey") is not null, "the main menu is built anew in English");
        Click("Settings");
        Click("High");
        Expect(g.Settings.Quality == "hoch", "a click changes the quality");
        Set("hud");
        _ui.OpenPause();
        Click("Settings");
        Click("Deutsch");
        for (var i = 0; i < 2; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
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
        foreach (var state in (string[])["hud", "aid", "eva", "markers", "dive", "fight", "ice", "menu"])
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
