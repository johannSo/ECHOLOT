namespace Echolot.Core.Crew;

/// <summary>Port of the texts in src/crew/ui/{lobby,hud,end}.ts that more than one page uses.</summary>
public static class CrewTexts
{
    public static string Title => Loc.L("Gemeinsam fliegen", "Fly together");
    public static string Hint => Loc.L("Zu zweit, zu dritt oder zu viert auf der Kormoran.", "Two, three or four of you aboard the Kormoran.");
    public static string Leave => Loc.L("Schiff verlassen", "Leave the ship");
    public static string Ship => Loc.L("Schiff", "Ship");
    public static string SameRoom => Loc.L("Wir sitzen im selben Raum", "We are in the same room");
    public static string Lock => Loc.L("Schiff abschließen", "Lock the ship");
    public static string Remove => Loc.L("Entfernen", "Remove");
    public static string CopyCode => Loc.L("Code kopieren", "Copy code");
    public static string CopyAddress => Loc.L("Adresse kopieren", "Copy address");
    public static string Copied => Loc.L("Kopiert", "Copied");
    private static string Lost => Loc.L("keine Verbindung", "no connection");
    private static string Loading => Loc.L("lädt", "loading");
    private static string Away => Loc.L("kurz weg", "away");

    /// <summary>The line of text on a card. (LINE in the browser version.)</summary>
    public static string LineOf(Who who) => who switch
    {
        Who.Mika => Loc.L("Fliegt die Kormoran. Die Mutter hat einmal eine Sonde nach Europa geschickt, die nie geantwortet hat.",
            "Flies the Kormoran. Their mother once sent a probe to Europa, and it never answered."),
        Who.Robin => Loc.L("Horcht. Die eigene Mutter sitzt in Darmstadt am Pult und verschweigt etwas.",
            "Listens. Robin's own mother is at the desk in Darmstadt, and there is something she isn't saying."),
        Who.Kim => Loc.L("Repariert. Hat früher bei Nordkolk Maschinen das Horchen beigebracht und eine Zeile offen gelassen.",
            "Repairs. Once taught machines to listen at Nordkolk, and left one line unfinished."),
        Who.Sascha => Loc.L("Nimmt Proben. Eine Doktorarbeit über Leben auf der Venus, abgelehnt, weil nicht überprüfbar.",
            "Takes samples. Wrote a thesis on life on Venus, rejected because it couldn't be tested."),
        _ => throw new ArgumentOutOfRangeException(nameof(who)),
    };

    /// <summary>Where is somebody, what are they doing? The most important thing first.</summary>
    public static string WhereIs(Member m)
    {
        if (m.Lost || m.Gap > CrewTime.Grey) return Lost;
        if (m.Loading) return Loading;
        if (m.Away) return Away;
        if (m.Station == Station.Down) return Loc.L("liegt ohne Luft", "down, out of air");
        if (m.Body is { } body) return body.Dive ? Loc.L("in der Kapsel", "in the capsule") : Loc.L("draußen", "outside");
        return m.Station switch
        {
            Station.Pilot => Loc.L("am Steuer", "at the controls"),
            Station.Mast => Loc.L("Sensorkopf am Mast", "sensor head on the mast"),
            Station.Belly => Loc.L("Sensorkopf am Bauch", "sensor head on the belly"),
            Station.Stern => Loc.L("Sensorkopf am Heck", "sensor head on the stern"),
            _ => Loc.L("in der Kabine", "in the cabin"),
        };
    }

    /// <summary>Who belongs to the crew, also who is not there right now, in the order of the cards.</summary>
    public static IReadOnlyList<(Who Who, string Name)> People(ICrew crew)
    {
        var all = new List<(Who, string)>();
        foreach (var who in CrewTables.Everybody)
        {
            var name = crew.Who(who)?.Name ?? crew.Book.Names.GetValueOrDefault(who);
            if (!string.IsNullOrEmpty(name)) all.Add((who, name));
        }
        return all;
    }
}
