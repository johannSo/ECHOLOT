using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Ui;
using Godot;

namespace Echolot.Game.Ui;

/// <summary>
/// Port of src/ui/menus.ts, small version for Gate 1: main menu and pause with the most important settings.
/// </summary>
/// <remarks>
/// Phase E adds entries in <see cref="MainMenu"/> and <see cref="Pause"/> (free exploration, map, logbook, photo mode, controls,
/// sources) and settings in <see cref="SettingsPane"/>; Shell and Pane stay as they are. Phase G: "Fly together".
/// </remarks>
public sealed class Menus(GameCore g, GameUi ui, MenuFlow flow, MenuActions actions)
{
    private static readonly string[] Qualities = ["niedrig", "mittel", "hoch"];
    private Shell? _main;

    // ---------- Main menu ----------

    /// <summary>Opens the main menu over the title picture.</summary>
    public void MainMenu(string? open = null)
    {
        flow.ToMenu();
        var shell = new Shell(title: true) { Foot = L("Am besten mit Kopfhörern und im Vollbild", "Best with headphones and in full screen") };
        var items = new List<MenuItem>();
        var save = actions.Saved();
        if (save is not null) items.Add(new MenuItem("continue", L("Fortsetzen", "Continue"), () => Begin(actions.Continue), $"{save.Title}. {SavedOn(save)}"));
        items.Add(new MenuItem("new", L("Neue Reise", "New journey"), () =>
        {
            if (save is null) Begin(actions.NewGame);
            else ConfirmNew(shell, save);
        }, L("Erster März 2080. Jemand hat etwas gehört.", "The first of March, 2080. Somebody has heard something.")));
        items.Add(new MenuItem("settings", L("Einstellungen", "Settings"), () => shell.ShowPane(SettingsPane(false))));
        items.Add(new MenuItem("quit", L("Beenden", "Quit"), () => actions.Quit?.Invoke()));
        shell.SetItems(items, LanguageRow(false));
        _main = shell;
        ui.Push(shell);
        if (open is not null) shell.Choose(open);
    }

    private static string L(string de, string en) => Loc.L(de, en);

    private static string SavedOn(SaveSummary save) =>
        DateTime.TryParse(save.Date, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var date)
            ? Fmt.Date((date - DateTime.UnixEpoch).TotalDays + 2440587.5) : save.Date;

    private void ConfirmNew(Shell shell, SaveSummary save) => Confirm(shell,
        L("Neue Reise beginnen?", "Start a new journey?"),
        save.Done ? L("Deine abgeschlossene Reise mit Logbuch und freier Erkundung wird dabei überschrieben.", "This overwrites your completed journey, along with its logbook and free exploration.")
            : L($"Der gespeicherte Stand „{save.Title}“ wird dabei überschrieben.", $"This overwrites your saved game “{save.Title}”."),
        L("Neue Reise beginnen", "Start new journey"), () => Begin(actions.NewGame));

    private static void Confirm(Shell shell, string question, string text, string yes, Action go)
    {
        var pane = new Pane(question).Text(text).Buttons(
            new UiButton(UiButton.Look.Go, yes, go),
            new UiButton(UiButton.Look.Plain, L("Abbrechen", "Cancel"), () => shell.ShowPane(null)));
        shell.ShowPane(pane);
        pane.Enter();
    }

    private void Begin(Func<GameTask>? start)
    {
        if (flow.Leaving) return;
        // At once, as in the browser version: no mouse pointer over the first picture, and nobody has to click before steering.
        ui.CaptureMouse?.Invoke(true);
        _ = flow.Leave(start, ui.PopAll);
    }

    public void Tick(float real)
    {
        if (flow.Leaving && _main is { } menu && GodotObject.IsInstanceValid(menu)) menu.Presence = Mathf.Max(0, menu.Presence - real / 0.9f);
    }

    // ---------- Pause ----------

    public void Pause()
    {
        var day = L($"Tag {Fmt.Number(Fmt.Day(g.World.Jd))}, {Fmt.Date(g.World.Jd)}", $"Day {Fmt.Number(Fmt.Day(g.World.Jd))}, {Fmt.Date(g.World.Jd)}");
        var shell = new Shell(title: false) { Heading = L("Pause", "Paused"), HeadingLines = [day, Where()] };
        shell.SetItems(
        [
            new MenuItem("resume", L("Weiter", "Resume"), () => ui.Pop(shell)),
            new MenuItem("settings", L("Einstellungen", "Settings"), () => shell.ShowPane(SettingsPane(true))),
            new MenuItem("menu", L("Zum Hauptmenü", "To main menu"), () => Interrupt(shell, L("Zum Hauptmenü", "To main menu"), BackToMain)),
            new MenuItem("quit", L("Beenden", "Quit"), () => Interrupt(shell, L("Beenden", "Quit"), () =>
            {
                actions.Autosave?.Invoke();
                actions.Quit?.Invoke();
            })),
        ]);
        ui.Push(shell);
    }

    private static void Interrupt(Shell shell, string yes, Action go) => Confirm(shell,
        L("Reise unterbrechen?", "Interrupt your journey?"),
        L("Gespeichert ist der Beginn des aktuellen Abschnitts. Dort geht es weiter, wenn du im Hauptmenü „Fortsetzen“ wählst.", "The start of the current section is saved. Choose “Continue” in the main menu to pick up from there."),
        yes, go);

    private string Where()
    {
        var body = g.World.Ref;
        var name = body.Id switch
        {
            "sun" => L("der Sonne", "the Sun"),
            "earth" => L("der Erde", body.Name.En),
            "moon" => L("dem Mond", "the Moon"),
            "venus" => L("der Venus", body.Name.En),
            "mercury" or "mars" or "jupiter" or "saturn" or "uranus" or "neptune" => L("dem " + body.Name.De, body.Name.En),
            _ => (string)body.Name,
        };
        return g.Mode switch
        {
            "cruise" => L("Unterwegs", "Under way"),
            "dive" => L("Unter dem Eis von Europa", "Under the ice of Europa"),
            _ when g.Mode == "eva" || g.Ship.Landed => L($"Auf {name}", $"On {name}"),
            _ => L($"Bei {name}", $"Near {name}"),
        };
    }

    /// <summary>Saves, leaves the game and shows the main menu. The browser version loaded its page anew here.</summary>
    private void BackToMain()
    {
        actions.Autosave?.Invoke();
        ui.PopAll();
        actions.LeaveGame?.Invoke();
        g.Pipeline.Fade = 1;
        MainMenu();
    }

    // ---------- Settings ----------

    private SegmentRow LanguageRow(bool inGame) => new(["Deutsch", "English"], Loc.En ? 1 : 0, i =>
    {
        // Only after this key press or click has been dealt with: the menu it came from is replaced.
        Callable.From(() => SetLanguage(i == 1 ? Lang.En : Lang.De, inGame)).CallDeferred();
    });

    private void SetLanguage(Lang language, bool inGame)
    {
        if (language == Loc.Lang) return;
        // The story has its texts from the old language; so the way leads over the main menu, as in the browser version.
        if (inGame) actions.Autosave?.Invoke();
        var open = _main is not null && GodotObject.IsInstanceValid(_main) && _main.Open is not null ? _main.CurrentId : null;
        Loc.Lang = language;
        Settings.StoreLanguage(g.Storage);
        ui.PopAll();
        ui.Relabel();
        if (inGame)
        {
            actions.LeaveGame?.Invoke();
            g.Pipeline.Fade = 1;
        }
        MainMenu(inGame ? null : open);
    }

    private Pane SettingsPane(bool inGame)
    {
        string[] note = inGame
            ? [L("Das Spiel kehrt ins Hauptmenü zurück. Über „Fortsetzen“ geht es am letzten Speicherpunkt weiter.", "The game returns to the main menu. “Continue” takes you on from the last save point."),
                L("The game returns to the main menu. “Continue” takes you on from the last save point.", "Das Spiel kehrt ins Hauptmenü zurück. Über „Fortsetzen“ geht es am letzten Speicherpunkt weiter.")]
            : [];
        var quality = new SegmentRow([L("Niedrig", "Low"), L("Mittel", "Medium"), L("Hoch", "High")], Math.Max(0, Array.IndexOf(Qualities, g.Settings.Quality)), i =>
        {
            g.Settings.Quality = Qualities[i];
            g.Settings.Store(g.Storage);
            g.Events.Emit("settings", g.Settings);
        });
        var full = new SegmentRow([L("An", "On"), L("Aus", "Off")], ui.FullScreen ? 0 : 1, i => ui.FullScreen = i == 0);
        return new Pane(L("Einstellungen", "Settings"))
            .Setting("Sprache / Language", LanguageRow(inGame), note)
            .Heading(L("Bild", "Picture"))
            .Setting(L("Qualität", "Quality"), quality)
            .Setting(L("Vollbild", "Full screen"), full);
    }
}
