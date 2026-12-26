using System.Globalization;
using Echolot.Core.Crew;
using Echolot.Core.Game;

namespace Echolot.Core.Ui;

/// <summary>Entry of a menu without what it does. Id: continue, new, crew, free, settings, controls, credits, resume, map, log, photo, menu, leave, quit.</summary>
public sealed record MenuEntry(string Id, string Label, string? Hint = null, bool Disabled = false);

/// <summary>A question before something is lost.</summary>
public sealed record Question(string Title, string Text, string Yes);

/// <summary>Port of the texts in src/ui/menus.ts and endScreen() of src/ui/credits.ts: entries, hints and questions of the menus.</summary>
/// <remarks>"Beenden / Quit" is new: a program has no tab to close.</remarks>
public static class MenuTexts
{
    public static string Cancel => Loc.L("Abbrechen", "Cancel");
    private static MenuEntry Quit => new("quit", Loc.L("Beenden", "Quit"));

    // ---------- Main menu ----------

    public static List<MenuEntry> Main(SaveSummary? save)
    {
        var items = new List<MenuEntry>();
        if (save is not null) items.Add(new MenuEntry("continue", Loc.L("Fortsetzen", "Continue"), $"{save.Title}. {SavedOn(save)}"));
        items.Add(new MenuEntry("new", Loc.L("Neue Reise", "New journey"), Loc.L("Erster März 2080. Jemand hat etwas gehört.", "The first of March, 2080. Somebody has heard something.")));
        items.Add(new MenuEntry("crew", CrewTexts.Title, CrewTexts.Hint));
        items.Add(new MenuEntry("free", Loc.L("Freie Erkundung", "Free exploration"), save?.Done == true
            ? Loc.L("Das ganze System steht dir offen.", "The whole system is open to you.")
            : Loc.L("Alle Ziele offen, ohne Handlung. Besser nach der Geschichte: Hier siehst du Dinge, die sie erst enthüllt.", "Every destination open, no plot. Better after the story: here you will see things it has yet to reveal.")));
        items.Add(new MenuEntry("settings", Loc.L("Einstellungen", "Settings")));
        items.Add(new MenuEntry("controls", Loc.L("Steuerung", "Controls")));
        items.Add(new MenuEntry("credits", CreditsText.Title));
        items.Add(Quit);
        return items;
    }

    private static string SavedOn(SaveSummary save) =>
        DateTime.TryParse(save.Date, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var date)
            ? Fmt.Date((date - DateTime.UnixEpoch).TotalDays + 2440587.5) : save.Date;

    public static Question NewJourney(SaveSummary save) => new(
        Loc.L("Neue Reise beginnen?", "Start a new journey?"),
        save.Done
            ? Loc.L("Deine abgeschlossene Reise mit Logbuch und freier Erkundung wird dabei überschrieben.", "This overwrites your completed journey, along with its logbook and free exploration.")
            : Loc.L($"Der gespeicherte Stand „{save.Title}“ wird dabei überschrieben.", $"This overwrites your saved game “{save.Title}”."),
        Loc.L("Neue Reise beginnen", "Start new journey"));

    public static Question FreeFlight(SaveSummary? save) => new(
        Loc.L("Ohne die Geschichte losfliegen?", "Set off without the story?"),
        save is not null
            ? Loc.L($"Alle Ziele sind sofort offen, aber der gespeicherte Stand „{save.Title}“ geht verloren.", $"Every destination is open at once, but your saved game “{save.Title}” will be lost.")
            : Loc.L("Alle Ziele sind sofort offen. Die Geschichte kannst du danach jederzeit neu beginnen, einige ihrer Überraschungen kennst du dann schon.",
                "Every destination is open at once. You can start the story any time afterwards, but you will already know some of its surprises."),
        Loc.L("Frei erkunden", "Explore freely"));

    // ---------- Pause ----------

    /// <param name="crew">Flying together: with a page about the crew, and leaving the ship instead of going to the main menu.</param>
    public static List<MenuEntry> Pause(string mode, bool crew = false) =>
    [
        new("resume", Loc.L("Weiter", "Resume")),
        new("map", Loc.L("Systemkarte", "System map"), Disabled: mode == "dive"),
        new("log", Loc.L("Logbuch", "Logbook")),
        new("photo", Loc.L("Fotomodus", "Photo mode"), Disabled: mode == "cruise" || (crew && mode == "cinematic")),
        .. crew ? (MenuEntry[])[new("crew", CrewPage.Title)] : [],
        new("settings", Loc.L("Einstellungen", "Settings")),
        new("controls", Loc.L("Steuerung", "Controls")),
        crew ? new("leave", CrewTexts.Leave) : new("menu", Loc.L("Zum Hauptmenü", "To main menu")),
        Quit,
    ];

    public static string Paused => Loc.L("Pause", "Paused");
    /// <summary>Heading of the same menu in a crew: nothing stands still there.</summary>
    public static string Menu => Loc.L("Menü", "Menu");

    /// <summary>Lines below the heading: the date and where one is.</summary>
    public static string[] PauseLines(GameCore g) =>
        [Date(g.World.Jd), Where(g), .. g.Crew is { N: > 1 } ? (string[])[Loc.L("Die anderen fliegen weiter.", "The others carry on.")] : []];

    private static string Date(double jd) => $"{Loc.L("Tag", "Day")} {Fmt.Number(Fmt.Day(jd))}, {Fmt.Date(jd)}";

    private static string Where(GameCore g)
    {
        var body = g.World.Ref;
        var name = body.Id switch
        {
            "sun" => Loc.L("der Sonne", "the Sun"),
            "earth" => Loc.L("der Erde", body.Name.En),
            "moon" => Loc.L("dem Mond", "the Moon"),
            "venus" => Loc.L("der Venus", body.Name.En),
            "mercury" or "mars" or "jupiter" or "saturn" or "uranus" or "neptune" => Loc.L("dem " + body.Name.De, body.Name.En),
            _ => (string)body.Name,
        };
        return g.Mode switch
        {
            "cruise" => Loc.L("Unterwegs", "Under way"),
            "dive" => Loc.L("Unter dem Eis von Europa", "Under the ice of Europa"),
            _ when g.Mode == "eva" || g.Ship.Landed => Loc.L($"Auf {name}", $"On {name}"),
            _ => Loc.L($"Bei {name}", $"Near {name}"),
        };
    }

    /// <param name="yes">"menu" or "quit": where the way leads.</param>
    public static Question Interrupt(string yes) => new(
        Loc.L("Reise unterbrechen?", "Interrupt your journey?"),
        Loc.L("Gespeichert ist der Beginn des aktuellen Abschnitts. Dort geht es weiter, wenn du im Hauptmenü „Fortsetzen“ wählst.",
            "The start of the current section is saved. Choose “Continue” in the main menu to pick up from there."),
        yes == "menu" ? Loc.L("Zum Hauptmenü", "To main menu") : Quit.Label);

    /// <summary>Closing the program while flying together.</summary>
    public static Question QuitCrew(ICrew crew, bool carries) => CrewPage.Leaving(crew, carries) with { Title = Loc.L("Spiel beenden?", "Quit the game?"), Yes = Quit.Label };

    // ---------- After the credits ----------

    public static string Home => Loc.L("Wieder zu Hause", "Home again");
    public static string HomeLine(double jd) => Date(jd);

    public static List<MenuEntry> End() => [new("free", Loc.L("Weiter erkunden", "Keep exploring")), new("menu", Loc.L("Zum Hauptmenü", "To main menu"))];

    /// <summary>Page of the end: title, text and what has been achieved.</summary>
    /// <param name="answered">The decision at the end of the story, null = unknown.</param>
    public static (string Title, string Text, List<(string Label, string Value)> Facts) EndPage(double jd, double playTime, int entries, int allEntries, bool? answered)
    {
        var facts = new List<(string, string)>();
        var day = Fmt.Day(jd);
        if (playTime > 0) facts.Add((Loc.L("Deine Zeit an Bord", "Your time on board"), Fmt.Span(playTime)));
        facts.Add((Loc.L("Zeit für Mika", "Time for Mika"), Fmt.Number(day) + (day == 1 ? Loc.L(" Tag", " day") : Loc.L(" Tage", " days"))));
        facts.Add((Loc.L("Logbuch", "Logbook"), Loc.L($"{entries} von {allEntries} Einträgen", $"{entries} of {allEntries} entries")));
        if (answered is { } a) facts.Add((Loc.L("Deine Entscheidung", "Your decision"), a ? Loc.L("Du hast geantwortet", "You answered") : Loc.L("Du hast gelauscht", "You listened")));
        var text = entries < allEntries
            ? Loc.L("Einige Welten hast du noch nicht betreten, und das Logbuch hat noch leere Seiten.", "There are worlds you haven't set foot on yet, and the logbook still has empty pages.")
            : Loc.L("Die Karte zeigt jetzt alle Ziele, auch die abseits der Geschichte.", "The map now shows every destination, including those away from the story.");
        return (Loc.L("Das ganze System steht dir offen", "The whole system is open to you"), text, facts);
    }
}
