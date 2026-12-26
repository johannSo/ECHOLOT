using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Ui;
using Echolot.Game.Dev;
using Echolot.Game.Ui;
using Godot;

namespace Echolot.Game.Checks;

/// <summary>
/// Everything in the interface can be reached without a mouse: with the keyboard, and the menus with the gamepad as well.
/// Every entry, every setting, every body and destination of the map, every page of the logbook, the photo mode.
/// </summary>
public sealed class Ui_KeyboardOnly : Check
{
    private UiBench _bench = null!;
    private HudLab Lab => _bench.Lab;
    private GameUi Ui => _bench.Ui;
    private GameCore G => _bench.Lab.Game;
    private Shell Menu => (Shell)Ui.TopScreen!;

    protected override async Task Run()
    {
        var before = Loc.Lang;
        try
        {
            _bench = new UiBench(Root, 1280, 720);
            await Boot();
            MainMenu();
            Settings();
            LongPages();
            Pause();
            Map();
            Log();
            await Photo();
            Rest();
            Gamepad();
        }
        finally
        {
            Loc.Lang = before;
            _bench.Close();
        }
        await NextFrame();
    }

    private void Set(string state)
    {
        Lab.Set(state);
        _bench.Frames(20);
    }

    private void Keys(params string[] names)
    {
        foreach (var name in names)
        {
            Lab.Keys(name);
            _bench.Frames(1);
        }
    }

    /// <summary>Goes down until an entry is marked.</summary>
    private void GoTo(string id)
    {
        for (var i = 0; i < 20 && Menu.CurrentId != id; i++) Keys("ArrowDown");
        Expect(Menu.CurrentId == id, $"the keys do not lead to \"{id}\"");
    }

    private async Task Boot()
    {
        Loc.Lang = Lang.De;
        Set("boot");
        Expect(Ui.MenuOpen, "the loading screen does not take the keys");
        Keys("ArrowRight");
        Expect(Ui.Boot!.OnLanguage, "the choice of language cannot be reached while loading");
        Keys("ArrowRight", "Enter");
        // The change is put off to the end of the frame.
        await NextFrame(2);
        Expect(Loc.En && Ui.Booting, $"the language does not change while loading (English: {Loc.En}, still loading: {Ui.Booting})");
        Set("bootfail");
        Keys("Enter");
        Expect(Lab.Asked.SequenceEqual(["again"]), "after a failure Enter does not start afresh");
        Loc.Lang = Lang.De;
    }

    private void MainMenu()
    {
        foreach (var (id, asked) in ((string, string)[])[("continue", "continue"), ("new", "new"), ("free", "free"), ("quit", "quit")])
        {
            Set("menu");
            GoTo(id);
            Keys("Enter");
            if (id is "new" or "free")
            {
                Expect(Lab.Asked.Count == 0 && Menu.Open is { Active: true }, $"{id} does not ask first");
                Keys("ArrowRight", "Enter");
                Expect(Menu.Open is null && Lab.Asked.Count == 0, $"{id}: cancel does not close the question");
                Keys("Enter", "Enter");
            }
            _bench.Frames(150);
            Expect(Lab.Asked.SequenceEqual([asked]), $"{id} leads to {string.Join(' ', Lab.Asked)}");
        }
    }

    private void Settings()
    {
        Set("menu");
        GoTo("settings");
        Keys("Enter", "ArrowRight");
        var rows = 0;
        foreach (var group in SettingsPage.Groups(G.Settings, () => { }))
        {
            foreach (var row in group.Rows)
            {
                Keys("ArrowDown");
                rows++;
                var before = Value(row);
                // One of the two ways always changes something; the choice needs Enter as well.
                Keys("ArrowRight", "Enter");
                if (Value(row) == before) Keys("ArrowLeft", "Enter");
                Expect(Value(row) != before, $"\"{row.Label}\" does not change with the keys");
                if (Menu.Open is not { Active: true }) Fail($"\"{row.Label}\": the keys have left the page");
            }
        }
        Expect(rows == 13, $"{rows} settings");
        Expect(Echolot.Core.Settings.Load(G.Storage).Resolution == G.Settings.Resolution, "settings are not stored");
        Keys("Escape");
        Expect(Menu.Open is null && Ui.MenuOpen, "Esc does not close the page");
    }

    private static double Value(SettingRow row) => row switch { RangeRow r => r.Get(), ChoiceRow c => c.Get(), _ => 0 };

    /// <summary>Pages that only have text are moved by the keys.</summary>
    private void LongPages()
    {
        foreach (var id in (string[])["controls", "credits"])
        {
            Set("menu");
            GoTo(id);
            Keys("Enter", "ArrowRight");
            var area = Menu.FindChildren("*", "", true, false).OfType<ScrollArea>().Last();
            Expect(area.Range > 0, $"{id} is expected to be longer than the window");
            Keys("ArrowDown", "PageDown");
            Expect(area.At > 0, $"{id} does not move");
            for (var i = 0; i < 200 && area.At < area.Range; i++) Keys("PageDown");
            Expect(area.At == area.Range, $"the end of {id} cannot be reached");
            Keys("ArrowLeft");
            Expect(Menu.Open is { Active: false }, $"{id}: left does not lead back to the entries");
        }
    }

    private void Pause()
    {
        foreach (var (id, open) in ((string, Type)[])[("map", typeof(MapScreen)), ("log", typeof(LogScreen)), ("photo", typeof(PhotoScreen))])
        {
            Set("pause");
            GoTo(id);
            Keys("Enter");
            Expect(Ui.TopScreen?.GetType() == open && Ui.State.Screens.Count == 1, $"pause, {id}: {Ui.TopScreen} is open");
            Keys("Escape");
            Expect(!Ui.MenuOpen && !G.Paused, $"Esc in {id} does not lead back into the game");
        }
        Set("pause");
        Keys("Enter");
        Expect(!Ui.MenuOpen, "\"continue\" does not close the pause");
        foreach (var id in (string[])["settings", "controls"])
        {
            Set("pause");
            GoTo(id);
            Keys("Enter");
            Expect(Menu.Open is not null, $"pause, {id}: no page");
        }
        foreach (var (id, asked) in ((string, string[])[])[("menu", ["save", "leave"]), ("quit", ["save", "quit"])])
        {
            Set("pause");
            GoTo(id);
            Keys("Enter", "Enter");
            Expect(Lab.Asked.SequenceEqual(asked), $"pause, {id}: {string.Join(' ', Lab.Asked)}");
        }
        Set("lone");
        Keys("F1");
        Expect(Ui.TopScreen is Shell { CurrentId: "controls", Open: not null }, "F1 does not open the controls");
        Keys("F1");
        Expect(!Ui.MenuOpen, "F1 does not close them again");
        // While flying: every key opens its screen, the same key closes it.
        foreach (var key in (string[])["M", "J", "P"])
        {
            Set("log");
            Keys("Escape");
            Keys(key);
            Expect(Ui.MenuOpen, $"{key} opens nothing");
            Keys(key);
            Expect(!Ui.MenuOpen, $"{key} does not close it again");
        }
    }

    private void Map()
    {
        Set("mapfree");
        TravelTarget? travel = null;
        G.Events.On<TravelTarget>("travel", t => travel = t);
        var map = ((MapScreen)Ui.TopScreen!).Map;
        while (map.LevelId != "sun") Keys("Escape");
        var seen = new HashSet<string>();
        for (var i = 0; i < 12; i++)
        {
            Keys("ArrowRight");
            if (!seen.Add(map.Selected)) continue;
            var planet = map.Selected;
            Keys("Enter");
            if (map.LevelId == "sun")
            {
                Expect(map.Row >= 0, $"{planet}: Enter leads neither to moons nor to a destination");
                Keys("ArrowLeft");
                continue;
            }
            _bench.Frames(20);
            for (var k = 0; k < 10; k++)
            {
                Keys("ArrowRight");
                seen.Add(map.Selected);
            }
            Keys("Escape");
            while (map.Selected != planet && seen.Count < 100) Keys("ArrowRight");
        }
        var missing = Echolot.Core.World.Bodies.All.Where(b => !seen.Contains(b.Id)).Select(b => b.Id).ToArray();
        Expect(missing.Length == 0, "not reached on the map: " + string.Join(' ', missing));

        while (map.Selected != "mars") Keys("ArrowRight");
        map.Go("mars");
        Keys("Enter");
        for (var i = 0; i < map.Info.Destinations.Count - 1; i++) Keys("ArrowDown");
        Keys("Enter");
        var last = map.Info.Destinations[^1];
        Expect(map.Info.Place == last.Id, $"the destination {last.Name} is not chosen");
        Keys("ArrowDown", "Enter");
        Expect(map.Info.Open == (travel is { Body: "mars" } && !Ui.MenuOpen), $"the button does not set the course ({map.Info.Advice})");
        Expect(travel?.Place == last.Id, "the course leads to " + travel);
    }

    private void Log()
    {
        Set("log");
        var screen = (LogScreen)Ui.TopScreen!;
        foreach (var tab in LogPages.Tabs)
        {
            Expect(screen.Tab == tab, $"Tab leads to {screen.Tab} instead of {tab}");
            var first = screen.CurrentId;
            var pages = new HashSet<string>();
            for (var i = 0; i < screen.Items.Count; i++)
            {
                pages.Add(screen.CurrentId);
                Expect(screen.Open is not null, $"{screen.CurrentId} has no page");
                Keys("ArrowDown");
            }
            Expect(pages.Count == screen.Items.Count && screen.CurrentId == first, $"{tab}: {pages.Count} of {screen.Items.Count} entries reached");
            if (tab == LogTab.Radio)
            {
                Keys("ArrowRight", "Enter");
                Expect(screen.FindChildren("*", "", true, false).OfType<UiButton>().Any(b => b.Checked && b.Label.Length == 0), "Enter does not play a recording");
                Keys("ArrowLeft");
            }
            Keys("Tab");
        }
        Expect(screen.Tab == LogTab.Places, "Tab does not come back to the first list");
    }

    private async Task Photo()
    {
        Set("photo");
        var sliders = Ui.TopScreen!.FindChildren("*", "", true, false).OfType<Echolot.Game.Ui.Slider>().ToArray();
        Expect(sliders.Length == 3, $"{sliders.Length} sliders");
        var fov = G.View.Fov;
        Keys("Tab", "ArrowRight", "ArrowRight", "ArrowRight");
        _bench.Frames(3);
        Expect(G.View.Fov < fov, "the focal length does not change with the keys");
        var bias = G.Pipeline.ExposureBias;
        Keys("Tab", "ArrowRight");
        _bench.Frames(3);
        Expect(G.Pipeline.ExposureBias > bias, "the exposure does not change with the keys");
        Keys("Tab", "Tab", "Tab", "Enter");
        Expect(!Ui.MenuOpen && G.Pipeline.ExposureBias == bias, "the button \"close\" cannot be reached, or leaves the exposure");
        await NextFrame();
    }

    private void Rest()
    {
        Set("choice");
        string? chosen = null;
        G.Events.On<IdEvent>("choice", e => chosen = e.Id);
        Keys("ArrowRight", "ArrowRight", "ArrowLeft", "Enter");
        Expect(chosen is not null && !Ui.MenuOpen, "a choice cannot be made with arrows and Enter");
        Set("choice");
        G.Events.On<IdEvent>("choice", e => chosen = e.Id);
        ((IUi)Ui).Pick("listen");
        Expect(chosen == "listen" && !Ui.MenuOpen, "Pick does not take an answer");
        Set("credits");
        Keys("Escape");
        Expect(!Ui.MenuOpen, "Esc does not end the credits");
        Set("end");
        Keys("ArrowDown", "Enter");
        Expect(Lab.Asked.SequenceEqual(["save", "leave"]), "the last page does not lead to the main menu");
        Set("end");
        Keys("Escape");
        Expect(!Ui.MenuOpen, "Esc on the last page does not lead back into the game");
    }

    // ---------- Gamepad ----------

    private void Hold(int button, int frames)
    {
        G.Input.Pad.Buttons[button] = 1;
        _bench.Frames(frames);
        G.Input.Pad.Buttons[button] = 0;
        _bench.Frames(1);
    }

    private void Gamepad()
    {
        const int a = 0, b = 1, down = 13, left = 14, right = 15;
        Set("menu");
        G.Input.Pad.Connected = true;
        _bench.Frames(1);
        for (var i = 0; i < 10 && Menu.CurrentId != "settings"; i++) Hold(down, 1);
        Hold(a, 1);
        Hold(right, 1);
        Hold(down, 1);
        Hold(down, 1);
        var before = G.Settings.Resolution;
        Hold(left, 1);
        Expect(Math.Abs(before - 0.05 - G.Settings.Resolution) < 1e-9, $"the d-pad does not move a slider ({G.Settings.Resolution})");
        Expect(Ui.TopScreen!.Repeats, "a held button is not to repeat on a slider");
        Hold(b, 1);
        Expect(Menu.Open is null, "B does not close the page");

        Set("photo");
        G.Input.Pad.Connected = true;
        _bench.Frames(30);
        var view = G.View.Pos;
        G.Input.Pad.Axes[0] = 1;
        _bench.Frames(20);
        G.Input.Pad.Axes[0] = 0;
        // The camera runs out softly.
        _bench.Frames(60);
        var after = G.View.Pos;
        Expect((after - view).Length > 1, "the stick does not turn the camera of the photo mode");
        _bench.Frames(60);
        Expect((G.View.Pos - after).Length < 0.1, "the camera goes on turning after the stick is let go");
        Hold(b, 1);
        Expect(!Ui.MenuOpen, "B does not close the photo mode");
    }
}
