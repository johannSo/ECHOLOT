namespace Echolot.Core.Crew;

/// <summary>Why it does not go on right now. (Stop in src/crew/ui/lobby.ts.)</summary>
public enum Stop
{
    /// <summary>Over the internet, but there is no address of a relay.</summary>
    NotSetUp,
    /// <summary>The relay does not answer.</summary>
    NoRelay,
    /// <summary>The game under this address at home does not answer.</summary>
    NoShip,
    /// <summary>No port could be opened for the others.</summary>
    NotOpened,
    TooOften, Nobody, Full, Locked, Removed, Asleep,
    /// <summary>This game is the older one.</summary>
    Outdated,
    /// <summary>The ship has the older game.</summary>
    ShipOutdated,
    Gone,
}

/// <summary>What is said, and below it what helps.</summary>
public readonly record struct Notice(string Say, string More = "");

/// <summary>Port of STOP in src/crew/ui/lobby.ts: every refusal in plain words. What spoke of pages and of Node speaks of the game here.</summary>
public static class Stops
{
    public static Notice Text(Stop stop) => stop switch
    {
        Stop.NotSetUp => new(
            Loc.L("Übers Internet geht es noch nicht: Es ist keine Vermittlung eingerichtet.", "This doesn't work over the internet yet: no relay is set up."),
            Loc.L("Im selben Netz geht es sofort, wähle dafür „Zu Hause“. Hat dir jemand die Adresse einer Vermittlung genannt? Trag sie in den Einstellungen ein.",
                "On the same network it works right away, choose “At home” for that. Has someone given you the address of a relay? Enter it in the settings.")),
        Stop.NoRelay => new(
            Loc.L("Die Vermittlung im Internet antwortet nicht.", "The relay on the internet isn't answering."),
            Loc.L("Versuch es später noch einmal. Im selben Netz geht es ohne sie, wähle dafür „Zu Hause“.", "Try again later. On the same network you can do without it, choose “At home” for that.")),
        Stop.NoShip => new(
            Loc.L("Unter dieser Adresse antwortet kein Schiff.", "No ship is answering at this address."),
            Loc.L("Stimmt die Adresse, und seid ihr im selben Netz? Oft fragt die Firewall auf dem anderen Computer, ob ECHOLOT im privaten Netz gesehen werden darf.",
                "Is the address right, and are you on the same network? Often the firewall on the other computer asks whether ECHOLOT may be seen on private networks.")),
        Stop.NotOpened => new(
            Loc.L("Das Spiel konnte sich nicht für euer Netz öffnen.", "The game couldn't open itself to your network."),
            Loc.L("Vielleicht läuft es schon mehrmals. Schließ die anderen Fenster und versuch es noch einmal.", "Perhaps it is already running several times. Close the other windows and try again.")),
        Stop.TooOften => new(
            Loc.L("Zu viele Versuche hintereinander.", "Too many attempts in a row."),
            Loc.L("Warte eine Minute und sieh dir den Code noch einmal genau an.", "Wait a minute and have another close look at the code.")),
        Stop.Nobody => new(
            Loc.L("Unter diesem Code wartet niemand.", "Nobody is waiting under this code."),
            Loc.L("Stimmt der Code? Sobald das Schiff da ist, geht es hier von selbst weiter.", "Is the code right? As soon as the ship is there, this goes on by itself.")),
        Stop.Full => new(
            Loc.L("Das Schiff ist voll.", "The ship is full."),
            Loc.L("Vier Leute passen hinein. Wird ein Platz frei, geht es hier von selbst weiter.", "It holds four people. If a seat becomes free, this goes on by itself.")),
        Stop.Locked => new(
            Loc.L("Das Schiff ist verschlossen.", "The ship is locked."),
            Loc.L("Wer das Schiff bereitgestellt hat, kann es wieder aufschließen.", "Whoever opened the ship can unlock it again.")),
        Stop.Removed => new(
            Loc.L("Du bist nicht mehr an Bord.", "You are no longer on board."),
            Loc.L("Der Host hat deinen Platz frei gemacht. Du kannst selbst ein Schiff bereitstellen.", "The host has freed your seat. You can open a ship of your own.")),
        Stop.Asleep => new(
            Loc.L("Der Host antwortet gerade nicht. Du kommst an Bord, sobald er wieder da ist.", "The host isn't answering right now. You'll come aboard as soon as they are back."),
            Loc.L("Host heißt: die Person, die das Schiff bereitgestellt hat.", "The host is the person who opened the ship.")),
        Stop.Outdated => new(
            Loc.L("Dein Spiel ist älter als das auf dem Schiff.", "Your game is older than the one on the ship."),
            Loc.L("Hol dir die neueste Fassung, dann kannst du an Bord.", "Get the latest version, then you can come aboard.")),
        Stop.ShipOutdated => new(
            Loc.L("Auf dem Schiff läuft eine ältere Fassung des Spiels als bei dir.", "The ship is running an older version of the game than yours."),
            Loc.L("Die Person, die es bereitgestellt hat, braucht die neueste Fassung.", "The person who opened it needs the latest version.")),
        Stop.Gone => new(
            Loc.L("Die Verbindung zum Schiff ist abgerissen.", "The connection to the ship has broken off."),
            Loc.L("Mit „Noch einmal versuchen“ kommst du auf deinen Platz zurück.", "“Try again” takes you back to your seat.")),
        _ => throw new ArgumentOutOfRangeException(nameof(stop)),
    };

    public static Stop Of(VersionInfo other) => Check.Older(other) ? Stop.ShipOutdated : Stop.Outdated;
}
